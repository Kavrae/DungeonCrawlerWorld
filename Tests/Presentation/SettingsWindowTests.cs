using Engine.Settings;
using Game;
using Game.Bootstrap;
using Game.Characters;
using Game.Modules.Actions;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.Settings;
using Presentation.UI;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using Presentation.UI.FloatingText;
using Presentation.UI.Inventory;
using Presentation.UI.Options;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Tests.Presentation;

/// <summary>The Settings window's controls over a real store in the test's own folder, and what its settings put into effect.</summary>
[TestClass]
[DoNotParallelize]
public sealed class SettingsWindowTests
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"SettingsWindowTests-{Guid.NewGuid():N}");
    private readonly ControlTestHarness _ui = new();
    private readonly ItemDetailsModeSetting _detailsMode = new();
    private readonly FloatingTextDisplay _floatingText = new();

    [TestCleanup]
    public void PutBack()
    {
        HoverDelays.SetDelayedSeconds(HoverDelays.DefaultDelayedSeconds);
        if (Directory.Exists(_directory))
        {
            TestDirectory.TryDelete(_directory);
        }
    }

    private UserSettingsStore OpenStore() => UserSettingsStore.Open(Path.Combine(_directory, "settings.json"), TestPlayerSettings.All, static problem => Assert.Fail(problem));

    private PlayerFolders Home => new(_directory);

    private SettingsWindow OpenGeneral(UserSettingsStore settings, PlayerFolders? inUse = null, float? height = null, UserSettingsStore? characterSettings = null, CharacterMods? mods = null)
    {
        RegisterControls(_ui.Pool, settings, new PlayerSaveLocation(settings, Home, inUse ?? Home), _ui.Pointer, characterSettings, mods);
        return _ui.AddRoot<SettingsWindow>(new Vector2(100, 100), new Vector2(SettingsChrome.WindowSize.X, height ?? SettingsChrome.WindowSize.Y),
            window => window.Configure(request => ModalDialog.Show(_ui.Pool, _ui.Layers, ControlTestHarness.ScreenBounds, request), _ui.Layers),
            new ElementChromeOptions { ShowBorder = true, ShowTitle = true, TitleText = "Settings" });
    }

    /// <summary>The window with its Gameplay tab shown.</summary>
    private SettingsWindow OpenWindow(UserSettingsStore settings)
    {
        var window = OpenGeneral(settings);
        ShowTab(window, "Gameplay");
        return window;
    }

    private void ShowTab(SettingsWindow window, string label) =>
        _ui.Click(Descendants(window).OfType<Button>().Single(button => button.ChildElements.OfType<Label>().Any(child => child.Text == label)));

    /// <summary>Runs frames until the tab has finished with the folders it is looking at.</summary>
    private Task Settle(GeneralSettingsContent general) => TestWait.UntilAsync(() =>
    {
        _ui.Frame();
        return !general.IsWorking;
    }, "the General tab has finished with its folders");

    private async Task Enter(GeneralSettingsContent general, string folder)
    {
        _ui.Click(general.SaveLocation);
        _ui.Press(Keys.LeftControl, Keys.A);
        _ui.Type(folder);
        _ui.Press(Keys.Enter);
        await Settle(general);
    }

    private ModalDialog? Question => _ui.Layers[UiLayer.DynamicHud].OfType<ModalDialog>().SingleOrDefault();

    private static void Write(string path, string text = "text")
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [TestMethod]
    public async Task ANewSaveLocation_IsTestedThenKept_ForTheNextStart()
    {
        var settings = OpenStore();
        var general = OpenGeneral(settings).General;
        Assert.AreEqual(_directory, general.SaveLocation.OriginalText);
        Assert.AreEqual(string.Empty, general.NoteText);
        var folder = Path.Combine(_directory, "Chosen", "Files");

        await Enter(general, folder);

        Assert.AreEqual(folder, OpenStore().Get(PlayerStartupSettings.SaveLocation));
        Assert.IsTrue(Directory.Exists(folder));
        Assert.IsEmpty(Directory.EnumerateFileSystemEntries(folder));
        StringAssert.Contains(general.NoteText, "next time the game starts");
        StringAssert.Contains(general.NoteText, _directory);
        Assert.IsTrue(general.ResetButton.Enabled);
    }

    [TestMethod]
    public async Task AFolderThatCannotBeUsed_IsRefusedWithItsReason_AndTheOldOneStays()
    {
        var file = Path.Combine(_directory, "file");
        Write(file);
        var settings = OpenStore();
        var general = OpenGeneral(settings).General;

        await Enter(general, Path.Combine(file, "Under"));
        StringAssert.StartsWith(general.NoteText, "Can't write to this folder");

        await Enter(general, "Relative");
        StringAssert.Contains(general.NoteText, "full path");
        Assert.IsTrue(settings.IsDefault(PlayerStartupSettings.SaveLocation));

        _ui.Click(general.SaveLocation);
        _ui.Type("x");
        StringAssert.Contains(general.NoteText, "Press Enter");
    }

    [TestMethod]
    public async Task MoveExisting_AsksFirst_AndCanBeCancelled()
    {
        Write(Path.Combine(Home.Characters, "One", "save.json"));
        Write(Path.Combine(Home.Mods, "Taken", "mod.dll"));
        var folder = Path.Combine(_directory, "Chosen");
        Write(Path.Combine(folder, PlayerFolders.ModsName, "Taken", "other.dll"));
        var settings = OpenStore();
        var location = new PlayerSaveLocation(settings, Home, Home);
        var general = OpenGeneral(settings).General;
        await Settle(general);
        Assert.IsFalse(general.MoveButton.Enabled, "Nothing is anywhere else yet.");
        await Enter(general, folder);
        Assert.IsTrue(general.MoveButton.Enabled);

        _ui.Click(general.MoveButton);
        await Settle(general);
        Assert.IsNotNull(Question);
        var message = Descendants(Question.Body).OfType<TextWindow>().Single();
        foreach (var expected in new[] { _directory, folder, "1 character, 0 mods and 0 log files", Path.Combine(PlayerFolders.ModsName, "Taken") })
        {
            StringAssert.Contains(message.OriginalText, expected);
        }

        Assert.IsLessThanOrEqualTo(message.CurrentSize.Y, message.TextLayout.LineCount * message.TextLayout.LineHeight, "The whole question shows.");
        _ui.Click(Question.Buttons[1]);
        Assert.IsNull(Question);
        Assert.IsFalse(location.IsMovePending);

        _ui.Click(general.MoveButton);
        await Settle(general);
        _ui.Click(Question!.Buttons[0]);
        Assert.IsTrue(new PlayerSaveLocation(OpenStore(), Home, Home).IsMovePending);
        StringAssert.StartsWith(general.NoteText, "Files will move the next time the game starts");
        Assert.IsTrue(File.Exists(Path.Combine(Home.Characters, "One", "save.json")), "Nothing moves while the game runs.");

        _ui.Click(general.MoveButton);
        Assert.IsFalse(location.IsMovePending);
        StringAssert.StartsWith(general.NoteText, "Takes effect");
    }

    [TestMethod]
    public async Task AMoveThatCannotBeMade_SaysWhy_WithoutAsking()
    {
        Write(Path.Combine(Home.Characters, "One", "save.json"));
        var general = OpenGeneral(OpenStore()).General;
        await Enter(general, Path.Combine(Home.Characters, "Inside"));

        _ui.Click(general.MoveButton);
        await Settle(general);

        Assert.IsNull(Question);
        StringAssert.Contains(general.NoteText, "inside the old Characters folder");
    }

    [TestMethod]
    public async Task LogExpiration_KeepsWithinItsLimits_AndResetPutsTheTabBack()
    {
        var settings = OpenStore();
        var general = OpenGeneral(settings).General;
        await Enter(general, Path.Combine(_directory, "Chosen"));
        _ui.Click(general.LogExpiration);
        _ui.Press(Keys.LeftControl, Keys.A);
        _ui.Type("9999");
        _ui.Press(Keys.Enter);
        Assert.AreEqual(PlayerStartupSettings.MaximumLogExpirationDays, settings.Get(PlayerStartupSettings.LogExpirationDays));

        _ui.Click(general.ResetButton);

        Assert.IsTrue(PlayerStartupSettings.General.All(settings.IsDefault));
        Assert.AreEqual(_directory, general.SaveLocation.OriginalText);
        Assert.AreEqual(PlayerStartupSettings.LogExpirationDays.DefaultValue, general.LogExpiration.Value);
        Assert.IsFalse(general.ResetButton.Enabled);
        await Settle(general);
    }

    [TestMethod]
    public async Task AQuestionAnsweredAfterTheTabClosed_StillCounts_AndTouchesNoControl()
    {
        Write(Path.Combine(Home.Characters, "One", "save.json"));
        var settings = OpenStore();
        settings.Set(PlayerStartupSettings.SaveLocation, Path.Combine(_directory, "Chosen"));
        Directory.CreateDirectory(Path.Combine(_directory, "Chosen"));
        var window = OpenGeneral(settings);
        var general = window.General;
        await Settle(general);
        _ui.Click(general.MoveButton);
        await Settle(general);
        var question = Question!;
        var noteText = general.NoteText;

        window.Close();
        question.Choose(0);
        _ui.Frame();

        Assert.IsTrue(new PlayerSaveLocation(settings, Home, Home).IsMovePending);
        Assert.AreEqual(noteText, general.NoteText);
    }

    /// <summary>Lets pool make the Settings window over settings, and every control in it.</summary>
    internal static void RegisterControls(ElementPoolService pool, UserSettingsStore settings, PlayerSaveLocation saveLocation, PointerState pointerState, UserSettingsStore? characterSettings = null, CharacterMods? mods = null)
    {
        var services = TestElementServices.For(pool, TestFonts.Shared);
        pool.RegisterFactory(() => new RadioGroup(services));
        pool.RegisterFactory(() => new RadioButton(services));
        pool.RegisterFactory(() => new Slider(services));
        pool.RegisterFactory(() => new TextDivider(services));
        pool.RegisterFactory(() => new KeybindField(services));
        var sharedInputActions = new InputActionMap(GameInputActions.All, settings);
        var inputActions = new InputActionMap(GameInputActions.All, characterSettings ?? settings);
        pool.RegisterFactory(() => new SettingsWindow(services, settings, characterSettings ?? settings, mods ?? CharacterMods.None("No mods."), saveLocation, sharedInputActions, inputActions, pointerState));
    }

    private static IEnumerable<Element> Descendants(Element element) => element.ChildElements.SelectMany(static child => Descendants(child).Prepend(child));

    [TestMethod]
    public void EveryTabScrollsToItsEnd_InAWindowTooShortForIt_WithNoTextCut()
    {
        var window = OpenGeneral(OpenStore(), height: 160);
        foreach (var (label, content) in new (string, SettingsTabContent)[] { ("General", window.General), ("Gameplay", window.Gameplay), ("Visual", window.Visual), ("Keybinds", window.Keybinds) })
        {
            ShowTab(window, label);
            var body = Descendants(window).OfType<Window>().Single(candidate => ReferenceEquals(candidate.Content, content));
            Assert.IsGreaterThan(body.Rectangle.Bottom, content.ResetButton.Rectangle.Bottom, label);

            body.ScrollBy(new Vector2(0, 10000));

            Assert.IsLessThanOrEqualTo(body.Rectangle.Bottom, content.ResetButton.Rectangle.Bottom, label);
            Assert.IsEmpty(Descendants(window).OfType<Label>().Where(static candidate => candidate.IsCut).Select(static candidate => candidate.Text));
        }

        Assert.IsEmpty(Descendants(window).OfType<TextBox>(), "A few tabs need no search.");
    }

    private CharacterMods OpenMods(params string[] installed)
    {
        Directory.CreateDirectory(_directory);
        return CharacterMods.Open(Path.Combine(_directory, CharacterMods.FileName), installed, static problem => Assert.Fail(problem));
    }

    [TestMethod]
    public void TheModsTab_ListsEachMod_AndACheckboxSwitchesItForTheNextStart()
    {
        OpenMods("Gone", "Example");
        var mods = OpenMods("Example", "Added");
        var window = OpenGeneral(OpenStore(), mods: mods);
        ShowTab(window, "Mods");
        Assert.IsTrue(window.Mods.ToggleOf("Example").IsOn);
        Assert.IsFalse(window.Mods.ToggleOf("Added").IsOn);
        Assert.IsTrue(window.Mods.ToggleOf("Gone").IsOn);
        Assert.ContainsSingle(Descendants(window).OfType<Label>().Where(static label => label.Text == "Not installed"));
        Assert.IsFalse(Descendants(window).OfType<Label>().Any(static label => label.IsCut));
        Assert.IsFalse(Descendants(window).OfType<Button>().Any(static button => button.ChildElements.OfType<Label>().Any(static label => label.Text == "Reset to defaults")));

        _ui.Click(window.Mods.ToggleOf("Added"));
        _ui.Click(window.Mods.ToggleOf("Example"));

        CollectionAssert.AreEqual(new[] { "Added" }, OpenMods("Example", "Added").ModsToLoad.ToArray());
        ShowTab(window, "General");
        ShowTab(window, "Mods");
        Assert.IsTrue(window.Mods.ToggleOf("Added").IsOn);
    }

    [TestMethod]
    public void TheModsTab_ScrollsToItsLastMod()
    {
        string[] names = [.. Enumerable.Range(10, 30).Select(static index => $"Mod{index}")];
        var mods = OpenMods(names);
        var window = OpenGeneral(OpenStore(), mods: mods);
        ShowTab(window, "Mods");

        window.Mods.ToggleOf(names[^1]).BringIntoView();
        _ui.Frame();
        _ui.Click(window.Mods.ToggleOf(names[^1]));

        Assert.IsFalse(mods.IsOn(names[^1]));
    }

    [TestMethod]
    [DataRow(false, "No mods are installed.")]
    [DataRow(true, "They can't be read.")]
    public void TheModsTab_WithNoMods_SaysWhy(bool isUnreadable, string expected)
    {
        var window = OpenGeneral(OpenStore(), mods: isUnreadable ? CharacterMods.None("They can't be read.") : OpenMods());
        ShowTab(window, "Mods");

        Assert.AreEqual(expected, window.Mods.Note.Text);
    }

    [TestMethod]
    public void SettingsUnderAHeading_AreIndentedAlike_AndRowsOfOneLineAreEvenlySpaced()
    {
        var window = OpenGeneral(OpenStore());
        CheckIndent("Files", window.General.SaveLocation, window.General.LogExpiration);

        ShowTab(window, "Visual");
        var names = CheckIndent("Floating Text", window.Visual.ShowFloatingText, window.Visual.Duration);
        var steps = names.Zip(names.Skip(1), static (above, below) => below.AbsolutePosition.Y - above.AbsolutePosition.Y).Distinct();
        Assert.AreEqual(SettingsChrome.LineHeight + SettingsChrome.OneLineRowGap, steps.Single());

        Label[] CheckIndent(string headingText, params Element[] controls)
        {
            var heading = Descendants(window).OfType<TextDivider>().Single();
            Assert.AreEqual(headingText, heading.Text.Text);
            var tabNames = Descendants(window).OfType<Label>().Where(static label => label.TooltipText is not null).ToArray();
            var nameLeft = heading.AbsolutePosition.X + SettingsChrome.HeadingIndent;
            Assert.IsTrue(tabNames.All(name => name.AbsolutePosition.X == nameLeft));
            Assert.IsTrue(controls.All(control => control.AbsolutePosition.X == nameLeft + SettingsChrome.ControlLeft));
            return tabNames;
        }
    }

    [TestMethod]
    public void EverySettingsExplanation_IsATooltipOnItsName()
    {
        _ui.Pool.RegisterFactory(() => new Tooltip(TestElementServices.For(_ui.Pool, TestFonts.Shared)));
        var tooltipController = new TooltipController { ScreenBoundsOverrideForTests = ControlTestHarness.ScreenBounds };
        tooltipController.Initialize(_ui.Pool, _ui.Layers);
        var tooltip = _ui.Layers[UiLayer.Tooltip].OfType<Tooltip>().Single();
        var input = new UiInputController(_ui.Layers, ControlTestHarness.ScreenSize, new PointerState(), [], [], tooltipController: tooltipController);
        var window = OpenGeneral(OpenStore());
        CheckTooltips(PlayerStartupSettings.General.Count);
        ShowTab(window, "Gameplay");
        CheckTooltips(PlayerSettings.Gameplay.Count);
        ShowTab(window, "Visual");
        CheckTooltips(PlayerSettings.Visual.Count);
        ShowTab(window, "Keybinds");
        CheckTooltips(PlayerSettings.Keybinds.Count - GameInputActions.Settings.Count + 1);

        void CheckTooltips(int settingCount)
        {
            var names = Descendants(window).OfType<Label>().Where(static label => label.TooltipText is not null).ToArray();
            Assert.HasCount(settingCount, names);
            foreach (var name in names)
            {
                CheckTooltip(name);
            }
        }

        void CheckTooltip(Label name)
        {
            name.BringIntoView();
            var pointer = name.Rectangle.Center;
            for (var frame = 0; frame < HoverDelays.FramesFor(HoverActionDelay.Immediate); frame++)
            {
                input.Update(new KeyboardState(), new MouseState(pointer.X, pointer.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
            }

            Assert.IsTrue(name.ShowsTooltipIndicator);
            Assert.IsTrue(tooltip.IsVisible, name.Text);
            Assert.AreEqual(name.TooltipText!.Value.Text, tooltip.OriginalText);
        }
    }

    [TestMethod]
    public void EveryLabel_IsLightOnTheDarkPanel_AndFocusShowsInTheAccent()
    {
        var gameplay = OpenWindow(OpenStore()).Gameplay;
        var body = Descendants(_ui.Layers[UiLayer.DynamicHud].Single()).OfType<Window>().Single(candidate => ReferenceEquals(candidate.Content, gameplay));

        foreach (var label in Descendants(body).OfType<Label>())
        {
            Assert.AreEqual(WindowPalette.ControlLabelTextColor, label.TextColor, label.Text);
        }

        Element[] controls = [gameplay.TargetingMode.OptionButton(0), gameplay.WalkIntoRange.OptionButton(1), gameplay.HoverDelay, gameplay.ResetButton];
        Assert.IsTrue(controls.All(static control => control.FocusBorderColor == GameWindowPalette.ControlAccent));
    }

    [TestMethod]
    public void ChoosingAnOption_ChangesAndSavesTheSetting()
    {
        var settings = OpenStore();
        var window = OpenWindow(settings);

        _ui.Click(window.Gameplay.TargetingMode.OptionButton(1));
        _ui.Click(window.Gameplay.WalkIntoRange.OptionButton(1));

        Assert.AreEqual(TargetingMode.Target, settings.Get(PlayerSettings.DefaultTargetingMode));
        Assert.IsFalse(settings.Get(PlayerSettings.WalkIntoRange));
        var reopened = OpenStore();
        Assert.AreEqual(TargetingMode.Target, reopened.Get(PlayerSettings.DefaultTargetingMode));
        Assert.IsFalse(reopened.Get(PlayerSettings.WalkIntoRange));
    }

    [TestMethod]
    public void TheMapsButtons_AreChosenApart_AndResetTogether()
    {
        var settings = OpenStore();
        var window = OpenGeneral(settings);
        ShowTab(window, "Keybinds");
        var map = TestMapWindows.Create(60, 60, 1, new global::Engine.Math.Vector3Int(20, 20, 0));
        _ = new PlayerSettingsApplier(settings, map.MapViewState, map.ActionTargetingController, _detailsMode, _floatingText);
        var buttons = map.MapViewState.MouseButtons;
        Assert.AreEqual((MapMouseButton.Left, MapMouseButton.Left), (buttons.MoveButton, buttons.ConfirmButton));

        _ui.Click(window.Keybinds.MoveWith.OptionButton(1));
        Assert.AreEqual((MapMouseButton.Right, MapMouseButton.Left), (buttons.MoveButton, buttons.ConfirmButton));
        Assert.AreEqual(InputBinding.Of(MouseButton.Right), OpenStore().Get(PlayerSettings.MoveWith));

        _ui.Click(window.Keybinds.ConfirmWith.OptionButton(1));
        Assert.AreEqual((MapMouseButton.Right, MapMouseButton.Right), (buttons.MoveButton, buttons.ConfirmButton));

        window.Keybinds.ResetButton.BringIntoView();
        _ui.Click(window.Keybinds.ResetButton);
        _ui.Click(Question!.Buttons[0]);
        _ui.Frame();
        Assert.AreEqual((MapMouseButton.Left, MapMouseButton.Left), (buttons.MoveButton, buttons.ConfirmButton));
        Assert.AreEqual(0, window.Keybinds.MoveWith.SelectedIndex);
    }

    [TestMethod]
    public void TheDefaultItemMode_SetsTheModeNow_AndTheModeButtonLeavesTheSetting()
    {
        var settings = OpenStore();
        var map = TestMapWindows.Create(60, 60, 1, new global::Engine.Math.Vector3Int(20, 20, 0));
        _ = new PlayerSettingsApplier(settings, map.MapViewState, map.ActionTargetingController, _detailsMode, _floatingText);
        var window = OpenWindow(settings);
        Assert.AreEqual(DetailsMode.Simple, _detailsMode.Chosen);

        _ui.Click(window.Gameplay.ItemMode.OptionButton(1));
        Assert.AreEqual(DetailsMode.Advanced, _detailsMode.Chosen);

        _detailsMode.Toggle();
        settings.Set(PlayerSettings.WalkIntoRange, false);
        Assert.AreEqual(DetailsMode.Simple, _detailsMode.Chosen, "Another setting leaves the mode the button chose.");
        Assert.AreEqual(DetailsMode.Advanced, OpenStore().Get(PlayerSettings.DefaultItemMode));

        var nextSession = new ItemDetailsModeSetting();
        _ = new PlayerSettingsApplier(OpenStore(), map.MapViewState, map.ActionTargetingController, nextSession, _floatingText);
        Assert.AreEqual(DetailsMode.Advanced, nextSession.Chosen);
    }

    [TestMethod]
    public void EachFloatingTextCheckbox_TurnsOffItsOwnKinds_AndResetTurnsThemBackOn()
    {
        var settings = OpenStore();
        var window = OpenGeneral(settings);
        ShowTab(window, "Visual");
        Assert.AreEqual("Floating Text", Descendants(window).OfType<TextDivider>().Single().Text.Text);
        var map = TestMapWindows.Create(60, 60, 1, new global::Engine.Math.Vector3Int(20, 20, 0));
        _ = new PlayerSettingsApplier(settings, map.MapViewState, map.ActionTargetingController, _detailsMode, _floatingText);
        var tab = window.Visual;
        (Toggle Toggle, FloatingTextKind[] Kinds)[] rows =
        [
            (tab.DamageTaken, [FloatingTextKind.DamageTaken, FloatingTextKind.StatusEffectDamageTaken]),
            (tab.Healing, [FloatingTextKind.Healed]),
            (tab.Regeneration, [FloatingTextKind.Regenerated]),
            (tab.StatusEffects, [FloatingTextKind.StatusEffectStacksAdded]),
            (tab.DodgeAndImmune, [FloatingTextKind.Dodged, FloatingTextKind.Immune, FloatingTextKind.DamageImmune]),
        ];
        var allKinds = Enum.GetValues<FloatingTextKind>();
        foreach (var (toggle, kinds) in rows)
        {
            _ui.Click(toggle);
            CollectionAssert.AreEquivalent(kinds, allKinds.Where(kind => !_floatingText.Shows(kind)).ToArray());
            _ui.Click(toggle);
        }

        _ui.Click(tab.TextSize);
        _ui.Press(Keys.End);
        _ui.Click(tab.Duration);
        _ui.Press(Keys.Home);
        Assert.AreEqual((float)PlayerSettings.MaximumFloatingTextScale, _floatingText.TextScale);
        Assert.AreEqual((int)PlayerSettings.MinimumFloatingTextSeconds * GameFrameRate.FramesPerSecond, _floatingText.LifetimeFrames);

        var names = Descendants(window).OfType<Label>().Where(static label => label.TooltipText is not null).ToArray();
        Assert.IsFalse(names.Any(static name => name.IsShownDisabled));

        _ui.Click(tab.Healing);
        _ui.Click(tab.ShowFloatingText);
        Assert.AreEqual("Show Floating Text", names.Single(static name => !name.IsShownDisabled).Text, "Every disabled setting's name is grey.");
        Assert.IsFalse(allKinds.Any(_floatingText.Shows));
        Assert.IsFalse(rows.Any(static row => row.Toggle.Enabled) || tab.TextSize.Enabled || tab.Duration.Enabled);
        Assert.IsTrue(tab.DamageTaken.IsOn, "The kinds keep their own state.");
        Assert.IsFalse(OpenStore().Get(PlayerSettings.ShowFloatingText));

        _ui.Click(tab.ResetButton);
        Assert.IsTrue(allKinds.All(_floatingText.Shows));
        Assert.IsTrue(names.All(static name => !name.IsShownDisabled) && tab.ShowFloatingText.IsOn && tab.Healing.IsOn && rows.All(static row => row.Toggle.Enabled) && tab.TextSize.Enabled && tab.Duration.Enabled);
        Assert.AreEqual(1f, _floatingText.TextScale);
        Assert.AreEqual(FloatingTextChrome.LifetimeFrames, _floatingText.LifetimeFrames);
    }

    [TestMethod]
    [DataRow("Key.Right")]
    [DataRow("Mouse.Middle")]
    [DataRow("Shift+Mouse.Right")]
    public void ABindingTheMapCannotUse_LeavesTheDefault(string text)
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, "settings.json");
        File.WriteAllText(path, $$"""{ "Keybinds.MoveWith": "{{text}}" }""");
        var reports = new List<string>();

        var settings = UserSettingsStore.Open(path, TestPlayerSettings.All, reports.Add);

        Assert.AreEqual(InputBinding.Of(MouseButton.Left), settings.Get(PlayerSettings.MoveWith));
        Assert.HasCount(1, reports);
    }

    [TestMethod]
    public void EachTab_ChangesItsOwnStore_AndBothTakeEffect()
    {
        var settings = UserSettingsStore.Open(Path.Combine(_directory, "settings.json"), PlayerSettings.Application, static problem => Assert.Fail(problem));
        var characterSettings = UserSettingsStore.Open(Path.Combine(_directory, "character", "settings.json"), PlayerSettings.Character, static problem => Assert.Fail(problem), below: settings);
        var map = TestMapWindows.Create(60, 60, 1, new global::Engine.Math.Vector3Int(20, 20, 0));
        _ = new PlayerSettingsApplier(characterSettings, map.MapViewState, map.ActionTargetingController, _detailsMode, _floatingText);
        var window = OpenGeneral(settings, characterSettings: characterSettings);

        ShowTab(window, "Gameplay");
        _ui.Click(window.Gameplay.WalkIntoRange.OptionButton(1));
        ShowTab(window, "Visual");
        _ui.Click(window.Visual.ShowFloatingText);
        ShowTab(window, "Keybinds");
        _ui.Click(window.Keybinds.MoveWith.OptionButton(1));

        Assert.IsFalse(map.ActionTargetingController.WalksIntoRange);
        Assert.IsFalse(_floatingText.IsOn);
        Assert.AreEqual(MapMouseButton.Right, map.MapViewState.MouseButtons.MoveButton);
        Assert.IsFalse(characterSettings.IsDefault(PlayerSettings.WalkIntoRange));
        Assert.IsFalse(characterSettings.IsDefault(PlayerSettings.ShowFloatingText));
        Assert.IsTrue(settings.IsSet(PlayerSettings.MoveWith));
        Assert.IsFalse(characterSettings.IsSet(PlayerSettings.MoveWith));
    }

    [TestMethod]
    public void TheHoverDelaySlider_SetsTheValueItIsLeftOn()
    {
        var settings = OpenStore();
        var window = OpenWindow(settings);
        _ui.Click(window.Gameplay.HoverDelay);
        var clicked = settings.Get(PlayerSettings.HoverDelaySeconds);
        Assert.AreEqual(window.Gameplay.HoverDelay.Value, clicked);

        _ui.Press(Keys.Home);
        Assert.AreEqual(0d, settings.Get(PlayerSettings.HoverDelaySeconds));

        _ui.Press(Keys.End);
        Assert.AreEqual(PlayerSettings.MaximumHoverDelaySeconds, OpenStore().Get(PlayerSettings.HoverDelaySeconds));
    }

    [TestMethod]
    public void TheControlsOpenOnTheSettingsAsTheyAre_AndResetPutsBothBack()
    {
        var settings = OpenStore();
        settings.Set(PlayerSettings.DefaultTargetingMode, TargetingMode.Target);
        settings.Set(PlayerSettings.WalkIntoRange, false);
        settings.Set(PlayerSettings.HoverDelaySeconds, 2.5);
        var gameplay = OpenWindow(settings).Gameplay;
        Assert.AreEqual(1, gameplay.TargetingMode.SelectedIndex);
        Assert.AreEqual(1, gameplay.WalkIntoRange.SelectedIndex);
        Assert.AreEqual(2.5, gameplay.HoverDelay.Value);
        Assert.IsTrue(gameplay.ResetButton.Enabled);

        _ui.Click(gameplay.ResetButton);

        Assert.IsTrue(TestPlayerSettings.All.All(settings.IsDefault));
        Assert.AreEqual(0, gameplay.TargetingMode.SelectedIndex);
        Assert.AreEqual(0, gameplay.WalkIntoRange.SelectedIndex);
        Assert.AreEqual(PlayerSettings.HoverDelaySeconds.DefaultValue, gameplay.HoverDelay.Value);
        Assert.IsFalse(gameplay.ResetButton.Enabled, "Nothing is left to reset.");
    }

    [TestMethod]
    public void AChangeThatCannotBeSaved_SaysSo()
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(Path.Combine(_directory, "file"), string.Empty);
        var settings = UserSettingsStore.Open(Path.Combine(_directory, "file", "settings.json"), TestPlayerSettings.All, static _ => { });
        var gameplay = OpenWindow(settings).Gameplay;
        Assert.AreEqual(string.Empty, gameplay.SaveProblemText);

        _ui.Click(gameplay.WalkIntoRange.OptionButton(1));

        StringAssert.StartsWith(gameplay.SaveProblemText, "Not saved");
        Assert.IsFalse(settings.Get(PlayerSettings.WalkIntoRange));
    }

    [TestMethod]
    public void TheSettingsApplyAtStart_AndAgainAsTheyChange()
    {
        var settings = OpenStore();
        settings.Set(PlayerSettings.DefaultTargetingMode, TargetingMode.Target);
        settings.Set(PlayerSettings.WalkIntoRange, false);
        settings.Set(PlayerSettings.HoverDelaySeconds, 0d);
        var map = TestMapWindows.Create(60, 60, 1, new global::Engine.Math.Vector3Int(20, 20, 0));

        _ = new PlayerSettingsApplier(settings, map.MapViewState, map.ActionTargetingController, _detailsMode, _floatingText);

        Assert.AreEqual(TargetingMode.Target, map.MapViewState.TargetingMode);
        Assert.IsFalse(map.ActionTargetingController.WalksIntoRange);
        Assert.AreEqual(1, HoverDelays.FramesFor(HoverActionDelay.Delayed));

        settings.Reset(TestPlayerSettings.All);
        Assert.AreEqual(TargetingMode.Ground, map.MapViewState.TargetingMode);
        Assert.IsTrue(map.ActionTargetingController.WalksIntoRange);

        map.MapViewState.TargetingMode = TargetingMode.Target;
        settings.Set(PlayerSettings.WalkIntoRange, false);
        Assert.AreEqual(TargetingMode.Target, map.MapViewState.TargetingMode, "Another setting leaves the mode T chose.");
    }
}
