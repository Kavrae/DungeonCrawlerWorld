using Engine.Settings;
using Game.Bootstrap;
using Game.Modules.Actions;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.Settings;
using Presentation.UI.Chrome;
using Presentation.UI.Options;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Tests.Presentation;

/// <summary>The Settings window's Keybinds tab over a real store in the test's own folder.</summary>
[TestClass]
[DoNotParallelize]
public sealed class KeybindsSettingsTests
{
    private static readonly InputAction BaseSlot1 = GameInputActions.ForSlot(HotkeySlot.Base1)!;
    private static readonly InputAction BaseSlot2 = GameInputActions.ForSlot(HotkeySlot.Base2)!;

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"KeybindsSettingsTests-{Guid.NewGuid():N}");
    private readonly ControlTestHarness _ui = new();

    [TestCleanup]
    public void DeleteDirectory()
    {
        if (Directory.Exists(_directory))
        {
            TestDirectory.TryDelete(_directory);
        }
    }

    private string FilePath => Path.Combine(_directory, "settings.json");

    private UserSettingsStore OpenStore() => UserSettingsStore.Open(FilePath, TestPlayerSettings.All, static problem => Assert.Fail(problem));

    private ModalDialog? Question => _ui.Layers[UiLayer.DynamicHud].OfType<ModalDialog>().SingleOrDefault();

    private (SettingsWindow Window, KeybindsSettingsContent Tab) Open(UserSettingsStore settings, UserSettingsStore? characterSettings = null)
    {
        var home = new PlayerFolders(_directory);
        SettingsWindowTests.RegisterControls(_ui.Pool, settings, new PlayerSaveLocation(settings, home, home), _ui.Pointer, characterSettings);
        var window = _ui.AddRoot<SettingsWindow>(new Vector2(100, 100), SettingsChrome.WindowSize,
            settingsWindow => settingsWindow.Configure(
                request => _ui.Input.FocusElement(ModalDialog.Show(_ui.Pool, _ui.Layers, ControlTestHarness.ScreenBounds, request)), _ui.Layers),
            new ElementChromeOptions { ShowBorder = true, ShowTitle = true, TitleText = "Settings" });
        _ui.Click(Descendants(window).OfType<Button>().Single(static button => button.Text == "Keybinds"));
        return (window, window.Keybinds);
    }

    private static IEnumerable<Element> Descendants(Element element) => element.ChildElements.SelectMany(static child => Descendants(child).Prepend(child));

    private void Click(Element element)
    {
        element.BringIntoView();
        _ui.Frame();
        _ui.Click(element);
    }

    private void Choose(KeybindsSettingsContent tab, InputAction action, params Keys[] keys)
    {
        Click(tab.RowOf(action).Field);
        _ui.Press(keys);
    }

    private void Answer(int buttonIndex)
    {
        _ui.Click(Question!.Buttons[buttonIndex]);
        _ui.Frame();
        Assert.IsNull(Question);
    }

    private static string TextOf(KeybindsSettingsContent tab, InputAction action) => tab.RowOf(action).Field.Text;

    [TestMethod]
    public void EveryActionIsListed_WithItsKey_AndNoTooltip()
    {
        var (window, tab) = Open(OpenStore());

        foreach (var action in GameInputActions.All)
        {
            var name = Descendants(window).OfType<Label>().Single(label => label.Text == action.Name);
            Assert.IsNull(name.TooltipText, action.Name);
            Assert.IsFalse(name.ShowsTooltipIndicator, action.Name);
            Assert.IsFalse(name.IsCut, action.Name);
            Assert.AreEqual(InputBindingText.LongNameOf(action.Setting.DefaultValue), TextOf(tab, action));
            Assert.AreEqual(!action.IsFixed, tab.RowOf(action).Field.Enabled);
        }

        Assert.IsFalse(tab.ResetButton.Enabled);
    }

    [TestMethod]
    public void AFreeKey_IsGivenAtOnce_AndSaved_AndResetPutsTheDefaultBack()
    {
        var settings = OpenStore();
        var (_, tab) = Open(settings);
        var row = tab.RowOf(GameInputActions.Pause);
        Assert.IsFalse(row.Reset!.IsVisible);

        Choose(tab, GameInputActions.Pause, Keys.LeftControl, Keys.K);

        Assert.IsNull(Question);
        Assert.AreEqual("Ctrl+K", row.Field.Text);
        Assert.AreEqual(InputBinding.Of(Keys.K, KeyModifiers.Control), OpenStore().Get(GameInputActions.Pause.Setting));
        Assert.IsTrue(row.Reset.IsVisible);

        Click(row.Reset);
        Assert.AreEqual("Space", row.Field.Text);
        Assert.IsTrue(settings.IsDefault(GameInputActions.Pause.Setting));
        Assert.IsFalse(row.Reset.IsVisible);
    }

    [TestMethod]
    public void ResettingARowFromTheKeyboard_LeavesFocusOnItsField()
    {
        var (_, tab) = Open(OpenStore());
        Choose(tab, GameInputActions.Pause, Keys.K);
        var row = tab.RowOf(GameInputActions.Pause);
        _ui.Input.FocusElement(row.Reset!);
        _ui.Frame();

        _ui.Press(Keys.Space);
        _ui.Frame();

        Assert.AreEqual("Space", row.Field.Text);
        Assert.IsFalse(row.Reset!.IsVisible);
        Assert.AreSame(row.Field, _ui.Input.FocusedElement);
        Assert.IsFalse(row.Field.IsWaiting);
    }

    [TestMethod]
    public void AKeyInUse_IsTakenOnlyWhenTheAnswerIsYes()
    {
        var (_, tab) = Open(OpenStore());

        Choose(tab, GameInputActions.Pause, Keys.E);
        Assert.AreEqual("Space", TextOf(tab, GameInputActions.Pause));
        Answer(1);
        Assert.AreEqual("Space", TextOf(tab, GameInputActions.Pause));
        Assert.AreEqual("E", TextOf(tab, BaseSlot2));

        Choose(tab, GameInputActions.Pause, Keys.E);
        Answer(0);
        Assert.AreEqual("E", TextOf(tab, GameInputActions.Pause));
        Assert.AreEqual(KeybindField.NoKeyText, TextOf(tab, BaseSlot2));
        var saved = new InputActionMap(GameInputActions.All, OpenStore(), static problem => Assert.Fail(problem));
        Assert.AreEqual(InputBinding.Of(Keys.E), saved.BindingOf(GameInputActions.Pause));
        Assert.IsTrue(saved.BindingOf(BaseSlot2).IsNone);
    }

    [TestMethod]
    public void ResettingARow_AsksWhenAnotherActionHasItsDefault()
    {
        var (_, tab) = Open(OpenStore());
        Choose(tab, GameInputActions.Pause, Keys.E);
        Answer(0);

        Click(tab.RowOf(BaseSlot2).Reset!);
        Assert.IsNotNull(Question);
        Answer(0);

        Assert.AreEqual("E", TextOf(tab, BaseSlot2));
        Assert.AreEqual(KeybindField.NoKeyText, TextOf(tab, GameInputActions.Pause));
    }

    [TestMethod]
    public void AKeySeveralActionsWant_GoesToTheOneItIsChosenFor()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, $$"""{ "{{BaseSlot1.Setting.QualifiedName}}": "Key.K", "{{BaseSlot2.Setting.QualifiedName}}": "Key.K" }""");
        var (_, tab) = Open(OpenStore());
        Assert.AreEqual(KeybindField.NoKeyText, TextOf(tab, BaseSlot2));

        Choose(tab, GameInputActions.Pause, Keys.K);
        Answer(0);

        Assert.AreEqual("K", TextOf(tab, GameInputActions.Pause));
        Assert.AreEqual(KeybindField.NoKeyText, TextOf(tab, BaseSlot1));
        Assert.AreEqual(KeybindField.NoKeyText, TextOf(tab, BaseSlot2));
    }

    [TestMethod]
    public void ClearingARow_LeavesItWithoutAKey()
    {
        var (_, tab) = Open(OpenStore());
        var row = tab.RowOf(BaseSlot1);

        Click(row.Clear!);

        Assert.AreEqual(KeybindField.NoKeyText, row.Field.Text);
        Assert.IsFalse(row.Clear!.Enabled);
        Assert.IsTrue(OpenStore().Get(BaseSlot1.Setting).IsNone);
    }

    [TestMethod]
    public void EveryRefusal_IsReadInFull_AndTheWaitGoesOn()
    {
        var (_, tab) = Open(OpenStore());
        CheckRefused(GameInputActions.Pause, "Tab can't be used.", Keys.Tab);
        CheckRefused(GameInputActions.Pause, "Alt can't be used: it is Force Move.", Keys.LeftAlt, Keys.Q);
        CheckRefused(GameInputActions.Pause, "Ctrl+A is always Select All Items.", Keys.LeftControl, Keys.A);
        CheckRefused(GameInputActions.MoveUp, "Movement keys can't have Ctrl, Shift or Alt.", Keys.LeftShift, Keys.K);

        void CheckRefused(InputAction action, string reason, params Keys[] keys)
        {
            var row = tab.RowOf(action);
            Choose(tab, action, keys);
            Assert.AreEqual(reason, row.Field.Text);
            Assert.IsFalse(row.Field.ChildElements.OfType<Label>().Single().IsCut, reason);
            Assert.IsTrue(row.Field.IsWaiting);
            Assert.IsFalse(row.Clear!.IsVisible || row.Reset!.IsVisible, "The field covers them.");
            _ui.Press(Keys.Escape);
            Assert.IsFalse(row.Field.IsWaiting);
            Assert.IsTrue(row.Clear.IsVisible);
            Assert.IsNull(Question);
        }
    }

    [TestMethod]
    public void AMouseButton_IsGivenAndTakenAsAKeyIs()
    {
        var (_, tab) = Open(OpenStore());
        var row = tab.RowOf(GameInputActions.Pause);
        Click(row.Field);
        Assert.IsFalse(row.Field.ChildElements.OfType<Label>().Single().IsCut, KeybindField.WaitingText);
        _ui.PressButton(MouseButton.Side1, Keys.LeftControl);
        Assert.AreEqual("Ctrl+Side Button 1", row.Field.Text);
        Assert.IsFalse(row.Field.ChildElements.OfType<Label>().Single().IsCut);

        Click(tab.RowOf(BaseSlot1).Field);
        _ui.PressButton(MouseButton.Side1, Keys.LeftControl);
        Answer(0);
        Assert.AreEqual(KeybindField.NoKeyText, row.Field.Text);
        Assert.AreEqual(InputBinding.Of(MouseButton.Side1, KeyModifiers.Control), OpenStore().Get(BaseSlot1.Setting));
    }

    [TestMethod]
    [DataRow(900, 400)]
    [DataRow(0, 0)]
    [DataRow(1919, 1079)]
    public void TheKeyInUseQuestion_OpensAtTheCursor_WithoutCoveringIt(int cursorX, int cursorY)
    {
        var (_, tab) = Open(OpenStore());
        Click(tab.RowOf(GameInputActions.Pause).Field);
        var cursor = new Point(cursorX, cursorY);
        _ui.MoveTo(cursor);

        _ui.Press(Keys.E);

        var question = Question!.Rectangle;
        Assert.IsTrue(ControlTestHarness.ScreenBounds.Contains(question));
        Assert.IsFalse(question.Contains(cursor));
        Assert.IsTrue(cursorX >= question.Left && cursorX <= question.Right);
        var opensBelow = question.Top >= cursorY + (int)PopupChrome.CursorHeight;
        Assert.AreEqual(cursorY < 1000, opensBelow);
        Assert.IsLessThanOrEqualTo(PopupChrome.CursorHeight + 1, opensBelow ? question.Top - cursorY : cursorY - question.Bottom);
    }

    [TestMethod]
    public void TheLongestQuestion_FitsItsDialog()
    {
        var (_, tab) = Open(OpenStore());
        Click(tab.RowOf(GameInputActions.SwitchTargetingMode).Field);
        _ui.PressButton(MouseButton.Side2, Keys.LeftControl, Keys.LeftShift);
        Click(tab.RowOf(GameInputActions.ForSlot(HotkeySlot.Slot20)!).Field);
        _ui.PressButton(MouseButton.Side2, Keys.LeftControl, Keys.LeftShift);

        var message = Question!.Body.ChildElements.OfType<TextWindow>().Single();
        Assert.IsLessThanOrEqualTo(message.ContentSize.Y, message.TextLayout.Height);
    }

    [TestMethod]
    public void EveryDefaultKeysName_FitsItsField()
    {
        var (_, tab) = Open(OpenStore());
        foreach (var action in GameInputActions.All)
        {
            Assert.IsFalse(tab.RowOf(action).Field.ChildElements.OfType<Label>().Single().IsCut, action.Name);
        }
    }

    [TestMethod]
    public void ResetAll_AsksFirst()
    {
        var settings = OpenStore();
        var (_, tab) = Open(settings);
        Choose(tab, GameInputActions.Pause, Keys.K);
        Click(tab.RowOf(BaseSlot1).Clear!);

        Click(tab.ResetButton);
        Answer(1);
        Assert.AreEqual("K", TextOf(tab, GameInputActions.Pause));

        Click(tab.ResetButton);
        Answer(0);
        Assert.IsTrue(PlayerSettings.Keybinds.All(settings.IsDefault));
        Assert.AreEqual("Space", TextOf(tab, GameInputActions.Pause));
        Assert.AreEqual("Q", TextOf(tab, BaseSlot1));
        Assert.IsFalse(tab.ResetButton.Enabled);
    }

    [TestMethod]
    public void AKeyThatCannotBeSaved_StillWorks_AndSaysSoOnce()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "file"), string.Empty);
        var (_, tab) = Open(UserSettingsStore.Open(Path.Combine(_directory, "file", "settings.json"), TestPlayerSettings.All, static _ => { }));

        Choose(tab, GameInputActions.Pause, Keys.K);
        Assert.AreEqual("K", TextOf(tab, GameInputActions.Pause));
        Answer(0);

        Choose(tab, GameInputActions.Pause, Keys.L);
        Assert.IsNull(Question);
    }

    private (UserSettingsStore Shared, UserSettingsStore Character, KeybindsSettingsContent Tab) OpenBoth()
    {
        var shared = UserSettingsStore.Open(FilePath, PlayerSettings.Application, static problem => Assert.Fail(problem));
        var character = UserSettingsStore.Open(Path.Combine(_directory, "character", "settings.json"), PlayerSettings.Character, static problem => Assert.Fail(problem), below: shared);
        return (shared, character, Open(shared, character).Tab);
    }

    private void ShowThisCharacter(KeybindsSettingsContent tab, bool isShown = true)
    {
        tab.KeysFor.BringIntoView();
        _ui.Frame();
        _ui.Click(tab.KeysFor.OptionButton(isShown ? 1 : 0));
    }

    private static InputBinding KeyInUse(UserSettingsStore character, InputAction action) => new InputActionMap(GameInputActions.All, character).BindingOf(action);

    [TestMethod]
    public void TheTabOpensOnAllCharacters_WhoseKeysACharacterFollows_InGrey()
    {
        var (shared, character, tab) = OpenBoth();
        Assert.AreEqual(0, tab.KeysFor.SelectedIndex);

        Choose(tab, GameInputActions.Pause, Keys.K);

        Assert.AreEqual(InputBinding.Of(Keys.K), shared.Get(GameInputActions.Pause.Setting));
        Assert.IsFalse(character.IsSet(GameInputActions.Pause.Setting));
        Assert.AreEqual(string.Empty, tab.RowOf(GameInputActions.Pause).Note!.Text);
        ShowThisCharacter(tab);
        var row = tab.RowOf(GameInputActions.Pause);
        Assert.AreEqual("K", row.Field.Text);
        Assert.IsTrue(row.Field.IsDimmed);
        Assert.IsFalse(row.Reset!.IsVisible);
        Assert.IsFalse(tab.ResetButton.Enabled);
    }

    [TestMethod]
    public void AnOverride_StaysWhenTheSharedKeyChanges_IsSaidForAllCharacters_AndResetReturnsToTheSharedKey()
    {
        var (shared, character, tab) = OpenBoth();
        ShowThisCharacter(tab);
        Choose(tab, GameInputActions.Pause, Keys.K);
        var row = tab.RowOf(GameInputActions.Pause);
        Assert.IsFalse(row.Field.IsDimmed);
        Assert.IsTrue(shared.IsDefault(GameInputActions.Pause.Setting));

        ShowThisCharacter(tab, isShown: false);
        Assert.AreEqual("Space", row.Field.Text);
        Assert.AreEqual("This character: K", row.Note!.Text);
        Assert.IsFalse(row.Note.IsCut);
        Choose(tab, GameInputActions.Pause, Keys.L);
        Assert.AreEqual(InputBinding.Of(Keys.K), KeyInUse(character, GameInputActions.Pause));

        ShowThisCharacter(tab);
        Assert.AreEqual(string.Empty, row.Note.Text);
        Click(row.Reset!);
        Assert.AreEqual("L", row.Field.Text);
        Assert.IsTrue(row.Field.IsDimmed);
        Assert.IsFalse(character.IsSet(GameInputActions.Pause.Setting));
    }

    [TestMethod]
    public void TheSharedKeyChosenForACharacter_BecomesTheirs()
    {
        var (shared, character, tab) = OpenBoth();
        ShowThisCharacter(tab);

        Choose(tab, GameInputActions.Pause, Keys.Space);
        shared.Set(GameInputActions.Pause.Setting, InputBinding.Of(Keys.K));

        Assert.AreEqual(InputBinding.Of(Keys.Space), KeyInUse(character, GameInputActions.Pause));
    }

    [TestMethod]
    public void TheSharedMouseButtonClickedForACharacter_BecomesTheirs_ButNotForAllCharacters()
    {
        var (shared, character, tab) = OpenBoth();
        Click(tab.MoveWith.OptionButton(tab.MoveWith.SelectedIndex));
        Assert.IsFalse(shared.IsSet(PlayerSettings.MoveWith));
        ShowThisCharacter(tab);

        Click(tab.MoveWith.OptionButton(tab.MoveWith.SelectedIndex));

        Assert.IsTrue(character.IsSet(PlayerSettings.MoveWith));
        Assert.IsTrue(tab.MoveWithReset.IsVisible);
        Assert.IsFalse(shared.IsSet(PlayerSettings.MoveWith));
    }

    [TestMethod]
    public void AKeyThatTheQueueCouldNotSave_SaysSoOnceItWasTried()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "file"), string.Empty);
        using var queue = new Engine.Persistence.FileWriteQueue();
        using var isHeld = new ManualResetEventSlim();
        var (_, tab) = Open(UserSettingsStore.Open(Path.Combine(_directory, "file", "settings.json"), TestPlayerSettings.All, static _ => { }, writes: queue));
        queue.Enqueue(isHeld.Wait);

        Choose(tab, GameInputActions.Pause, Keys.K);
        _ui.Frame();
        Assert.IsNull(Question);
        Assert.AreEqual(string.Empty, tab.SaveProblemText);
        isHeld.Set();
        queue.Flush();
        _ui.Frame();

        StringAssert.StartsWith(tab.SaveProblemText, "Not saved");
        Answer(0);
    }

    [TestMethod]
    public void AKeyClearedForACharacter_StaysClear_AndIsSaidForAllCharacters()
    {
        var (shared, character, tab) = OpenBoth();
        ShowThisCharacter(tab);
        Click(tab.RowOf(GameInputActions.Pause).Clear!);
        shared.Set(GameInputActions.Pause.Setting, InputBinding.Of(Keys.K));

        ShowThisCharacter(tab, isShown: false);

        Assert.IsTrue(KeyInUse(character, GameInputActions.Pause).IsNone);
        Assert.AreEqual("K", TextOf(tab, GameInputActions.Pause));
        Assert.AreEqual("This character: No key", tab.RowOf(GameInputActions.Pause).Note!.Text);
    }

    [TestMethod]
    public void AKeyTakenForACharacter_ChangesOnlyTheirs()
    {
        var (shared, character, tab) = OpenBoth();
        ShowThisCharacter(tab);

        Choose(tab, GameInputActions.Pause, Keys.E);
        Answer(0);

        Assert.AreEqual("E", TextOf(tab, GameInputActions.Pause));
        Assert.AreEqual(KeybindField.NoKeyText, TextOf(tab, BaseSlot2));
        Assert.IsTrue(PlayerSettings.Keybinds.All(shared.IsDefault));
        Assert.IsTrue(character.IsSet(BaseSlot2.Setting));
    }

    [TestMethod]
    public void ASharedKeyACharacterUsesElsewhere_IsNotTakenFromThem_AndTheRowSaysSo()
    {
        var (_, character, tab) = OpenBoth();
        ShowThisCharacter(tab);
        Choose(tab, GameInputActions.Pause, Keys.K);
        ShowThisCharacter(tab, isShown: false);

        Choose(tab, BaseSlot1, Keys.K);

        Assert.IsNull(Question, "No shared key is K.");
        Assert.AreEqual("K", TextOf(tab, BaseSlot1));
        Assert.AreEqual("This character: No key", tab.RowOf(BaseSlot1).Note!.Text);
        Assert.AreEqual(InputBinding.Of(Keys.K), KeyInUse(character, GameInputActions.Pause));
        ShowThisCharacter(tab);
        Assert.AreEqual(KeybindField.NoKeyText, TextOf(tab, BaseSlot1));
        Assert.IsFalse(tab.RowOf(BaseSlot1).Field.IsDimmed);

        Click(tab.RowOf(BaseSlot1).Reset!);
        Answer(0);
        Assert.AreEqual("K", TextOf(tab, BaseSlot1));
        Assert.AreEqual(KeybindField.NoKeyText, TextOf(tab, GameInputActions.Pause));
    }

    [TestMethod]
    public void ResetAll_ResetsOnlyWhatTheTabShows()
    {
        var (shared, character, tab) = OpenBoth();
        Choose(tab, GameInputActions.Pause, Keys.K);
        ShowThisCharacter(tab);
        Choose(tab, BaseSlot1, Keys.L);

        Click(tab.ResetButton);
        Answer(0);
        Assert.IsFalse(PlayerSettings.Keybinds.Any(character.IsSet));
        Assert.IsTrue(shared.IsSet(GameInputActions.Pause.Setting));

        Choose(tab, BaseSlot1, Keys.L);
        ShowThisCharacter(tab, isShown: false);
        Click(tab.ResetButton);
        Answer(0);
        Assert.IsFalse(PlayerSettings.Keybinds.Any(shared.IsSet));
        Assert.IsTrue(character.IsSet(BaseSlot1.Setting));
    }

    [TestMethod]
    public void TheMapsButtons_AreSharedAndOverriddenAsKeysAre()
    {
        var (shared, character, tab) = OpenBoth();
        ShowThisCharacter(tab);
        Assert.IsFalse(tab.MoveWithReset.IsVisible);

        Click(tab.MoveWith.OptionButton(1));

        Assert.AreEqual(InputBinding.Of(MouseButton.Right), character.Get(PlayerSettings.MoveWith));
        Assert.IsTrue(shared.IsDefault(PlayerSettings.MoveWith));
        Assert.IsTrue(tab.MoveWithReset.IsVisible);
        ShowThisCharacter(tab, isShown: false);
        Assert.AreEqual(0, tab.MoveWith.SelectedIndex);
        Assert.AreEqual("This character: Right Button", tab.MoveWithNote.Text);

        ShowThisCharacter(tab);
        Click(tab.MoveWithReset);
        Assert.AreEqual(0, tab.MoveWith.SelectedIndex);
        Assert.IsFalse(character.IsSet(PlayerSettings.MoveWith));
    }

    [TestMethod]
    public void AQuestionAnsweredAfterTheWindowClosed_StillCounts()
    {
        var settings = OpenStore();
        var (window, tab) = Open(settings);
        Choose(tab, GameInputActions.Pause, Keys.E);
        var question = Question!;

        window.Close();
        question.Choose(0);
        _ui.Frame();

        Assert.AreEqual(InputBinding.Of(Keys.E), settings.Get(GameInputActions.Pause.Setting));
    }
}
