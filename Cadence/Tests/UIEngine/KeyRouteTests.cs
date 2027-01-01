using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Fields;
using UIEngine.UI.Selection;

namespace Cadence.Tests.UIEngine;

/// <summary>One key press does one thing: the first step of UiInputController's route that uses it keeps it from the rest.</summary>
[TestClass]
[DoNotParallelize]
public sealed class KeyRouteTests
{
    /// <summary>Past the hold that closes every closable window.</summary>
    private const int LongHoldFrames = 40;

    private sealed class HeldKeyRecorder(ElementServices services) : Element(services)
    {
        public int FrameCount { get; private set; }

        public bool HoldsW { get; private set; }

        protected override void OnKeysHeldAction(FrameKeys keys)
        {
            FrameCount++;
            HoldsW = keys.IsHeld(Keys.W);
        }
    }

    private readonly ControlTestHarness _ui = new();

    private readonly List<Keys> _keysReachingTheWindow = [];

    public KeyRouteTests() => _ui.Pool.RegisterFactory(() => new HeldKeyRecorder(TestElementServices.For(_ui.Pool, TestFonts.Shared)));

    private Window AddWindow(bool canUserClose = true)
    {
        var window = _ui.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 300), chrome: new ElementChromeOptions { ShowTitle = true, CanUserClose = canUserClose });
        window.OnKeyPressed = key =>
        {
            _keysReachingTheWindow.Add(key);
            return false;
        };
        return window;
    }

    private T AddChild<T>(Window window, Vector2 size, float y = 10)
        where T : Element
    {
        var child = _ui.Pool.CreateElement<T>(window, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(10, y), Size = size, DisplayMode = ElementDisplayMode.Fixed },
        });
        window.AddChild(child);
        return child;
    }

    private TextBox AddFocusedTextBox(Window window)
    {
        var textBox = AddChild<TextBox>(window, new Vector2(200, 24));
        _ui.Input.FocusElement(textBox);
        return textBox;
    }

    private void OpenDialog(Action onDefault) =>
        ModalDialog.Show(_ui.Pool, _ui.Layers, ControlTestHarness.ScreenBounds, new ModalDialogRequest(
            "Question",
            [new DialogButton("Yes", onDefault), new DialogButton("No", static () => { })],
            CancelButtonIndex: 1)
        {
            Message = "Go on?",
            DefaultButtonIndex = 0,
        });

    private static DropdownOption Option(string label) => new(label, null, true, static () => { });

    private void HoldEscape()
    {
        for (var frame = 0; frame < LongHoldFrames; frame++)
        {
            _ui.Input.Update(new KeyboardState(Keys.Escape), new MouseState());
        }

        _ui.Input.Update(new KeyboardState(), new MouseState());
    }

    [TestMethod]
    [DataRow(Keys.Delete)]
    [DataRow(Keys.Insert)]
    [DataRow(Keys.Down)]
    public void BehindAnOpenDialog_TheFocusedControlGetsNoKey(Keys key)
    {
        var window = AddWindow();
        _ui.Input.FocusElement(AddChild<Toggle>(window, new Vector2(100, 24)));
        OpenDialog(static () => { });

        _ui.Press(key);

        Assert.IsEmpty(_keysReachingTheWindow);
    }

    [TestMethod]
    public void BehindAnOpenDialog_EnterChoosesItsDefaultButton()
    {
        var window = AddWindow();
        _ui.Input.FocusElement(AddChild<Toggle>(window, new Vector2(100, 24)));
        var answers = 0;
        OpenDialog(() => answers++);

        _ui.Press(Keys.Enter);

        Assert.AreEqual(1, answers);
        Assert.IsEmpty(_keysReachingTheWindow);
    }

    [TestMethod]
    public void EscapeInAListWithSeveralRowsSelected_KeepsOneRow_AndOnlyTheNextClosesTheWindow()
    {
        var window = AddWindow();
        var list = AddChild<ListView>(window, new Vector2(300, ListView.HeaderHeight + ListView.RowHeight * 5));
        list.SetColumns([new ListViewColumn("Name", 120)], showIconColumn: false);
        list.SetRows([.. Enumerable.Range(0, 5).Select(static index => new ListViewRow([$"Row {index}"]))]);
        list.SelectionMode = SelectionMode.Multiple;
        _ui.Frame();
        _ui.Input.FocusElement(list);
        _ui.Press(Keys.Down);
        _ui.Press(Keys.LeftControl, Keys.A);
        Assert.HasCount(5, list.SelectedRows.ToList());

        _ui.Press(Keys.Escape);
        Assert.HasCount(1, list.SelectedRows.ToList());
        Assert.IsTrue(window.IsVisible);

        _ui.Press(Keys.Escape);
        Assert.IsFalse(window.IsVisible);
    }

    [TestMethod]
    public void SpaceOnAFocusedButton_PressesItAndFiresNoSpaceHotkey()
    {
        var hotkeyPresses = 0;
        var buttonPresses = 0;
        _ui.Input.AddInputHandler(new KeyPressInputHandler(Keys.Space, () => hotkeyPresses++));
        var button = AddChild<Button>(AddWindow(), new Vector2(100, 24));
        button.Clicked += _ => buttonPresses++;
        _ui.Input.FocusElement(button);

        _ui.Press(Keys.Space);

        Assert.AreEqual(1, buttonPresses);
        Assert.AreEqual(0, hotkeyPresses);
    }

    [TestMethod]
    [DataRow(typeof(TextBox), false)]
    [DataRow(typeof(ListView), false)]
    [DataRow(typeof(DropdownField), false)]
    [DataRow(typeof(Button), true)]
    public void ALetterHotkey_FiresOnlyWhereNothingIsTyped_AndF5AndControlSAnywhere(Type focusedType, bool firesLetter)
    {
        var letterPresses = 0;
        var whileTypingPresses = 0;
        _ui.Input.AddInputHandler(new KeyPressInputHandler(Keys.I, () => letterPresses++));
        _ui.Input.AddInputHandler(new KeyPressInputHandler(Keys.F5, () => whileTypingPresses++, firesWhileTyping: true));
        _ui.Input.AddInputHandler(new KeyPressInputHandler(Keys.S, () => whileTypingPresses++, firesWhileTyping: true, KeyModifiers.Control));
        _ui.Input.FocusElement(AddChildOfType(focusedType));

        _ui.Press(Keys.I);
        _ui.Press(Keys.F5);
        _ui.Press(Keys.LeftControl, Keys.S);

        Assert.AreEqual(firesLetter ? 1 : 0, letterPresses);
        Assert.AreEqual(2, whileTypingPresses);
    }

    private Element AddChildOfType(Type type)
    {
        var size = new Vector2(200, 100);
        if (type == typeof(TextBox))
        {
            return AddChild<TextBox>(AddWindow(), size);
        }

        if (type == typeof(Button))
        {
            return AddChild<Button>(AddWindow(), size);
        }

        if (type == typeof(ListView))
        {
            var list = AddChild<ListView>(AddWindow(), size);
            list.SetColumns([new ListViewColumn("Name", 120)], showIconColumn: false);
            list.SetRows([new ListViewRow(["Apple"]), new ListViewRow(["Pear"])]);
            return list;
        }

        var field = AddChild<DropdownField>(AddWindow(), size);
        field.SetOptions(["Apple", "Pear"], 0);
        return field;
    }

    [TestMethod]
    [DataRow(false, 0)]
    [DataRow(true, 1)]
    public void UndoInATextBoxThatLeavesItToItsOwner_IsTheOwners(bool leavesUndoToOwner, int expectedCommandUndos)
    {
        var commandUndos = 0;
        _ui.Input.AddInputHandler(new KeyPressInputHandler(Keys.Z, () => commandUndos++, firesWhileTyping: true, KeyModifiers.Control));
        var textBox = AddFocusedTextBoxHolding("abc");
        textBox.LeavesUndoToOwner = leavesUndoToOwner;

        _ui.Press(Keys.LeftControl, Keys.Z);

        Assert.AreEqual(leavesUndoToOwner ? "abc" : string.Empty, textBox.OriginalText);
        Assert.AreEqual(expectedCommandUndos, commandUndos);
        Assert.AreEqual(!leavesUndoToOwner, textBox.BuildContextMenuOptions().Any(static option => option.Label.Text == "Undo"));
    }

    [TestMethod]
    public void ControlZInATextBox_UndoesOnce()
    {
        var commandUndos = 0;
        _ui.Input.AddInputHandler(new KeyPressInputHandler(Keys.Z, () => commandUndos++, firesWhileTyping: true, KeyModifiers.Control));
        var textBox = AddFocusedTextBox(AddWindow());
        _ui.Type("abc");

        _ui.Press(Keys.LeftControl, Keys.Z);

        Assert.AreEqual(string.Empty, textBox.OriginalText);
        Assert.AreEqual(0, commandUndos);
    }

    private HeldKeyRecorder AddHeldKeyRecorder(float x = 100) => _ui.AddRoot<HeldKeyRecorder>(new Vector2(x, 100), new Vector2(200, 100));

    private void HoldKeys(int frames, params Keys[] keys)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            _ui.Input.Update(new KeyboardState(keys), new MouseState());
        }
    }

    private TextBox AddFocusedTextBoxHolding(string text)
    {
        var textBox = AddFocusedTextBox(AddWindow());
        _ui.Type(text);
        return textBox;
    }

    [TestMethod]
    public void AKeyTypedIntoAnOpenMenu_IsHeldForNothingElse_UntilPressedAgain()
    {
        var recorder = AddHeldKeyRecorder();
        _ui.Input.FocusElement(recorder);
        _ui.Dropdowns.OpenAt(new Vector2(300, 200), [Option("Walk here"), Option("Inspect")]);

        HoldKeys(1, Keys.W);
        Assert.IsFalse(recorder.HoldsW);
        _ui.Dropdowns.Close();
        HoldKeys(2, Keys.W);
        Assert.IsFalse(recorder.HoldsW, "Still the press that was typed.");

        HoldKeys(1);
        HoldKeys(1, Keys.W);
        Assert.IsTrue(recorder.HoldsW);
    }

    [TestMethod]
    public void AKeyHeldBeforeAMenuOpens_StaysHeld()
    {
        var recorder = AddHeldKeyRecorder();
        _ui.Input.FocusElement(recorder);
        HoldKeys(1, Keys.W);

        _ui.Dropdowns.OpenAt(new Vector2(300, 200), [Option("Walk here"), Option("Inspect")]);
        HoldKeys(2, Keys.W);

        Assert.IsTrue(recorder.HoldsW);
    }

    [TestMethod]
    public void OnlyTheFocusedElement_IsToldTheHeldKeys_AndNotBehindAMenuWindow()
    {
        var focused = AddHeldKeyRecorder();
        var other = AddHeldKeyRecorder(x: 600);
        HoldKeys(1, Keys.W);
        Assert.AreEqual(0, focused.FrameCount, "Nothing is focused yet.");

        _ui.Input.FocusElement(focused);
        HoldKeys(1, Keys.W);
        Assert.AreEqual(1, focused.FrameCount);
        Assert.AreEqual(0, other.FrameCount);

        OpenDialog(static () => { });
        HoldKeys(1, Keys.W);
        Assert.AreEqual(1, focused.FrameCount);
    }

    [TestMethod]
    public void AHeldEditingKey_RepeatsAfterTheDelay_AndAHeldEnterDoesNot()
    {
        var textBox = AddFocusedTextBoxHolding("abcdef");
        var submitted = 0;
        textBox.TextSubmitted += _ => submitted++;

        HoldKeys(KeyRepeat.InitialDelayFrames, Keys.Back);
        Assert.AreEqual("abcde", textBox.OriginalText);
        HoldKeys(KeyRepeat.IntervalFrames + 1, Keys.Back);
        Assert.AreEqual("abc", textBox.OriginalText);

        HoldKeys(1);
        HoldKeys(KeyRepeat.InitialDelayFrames + KeyRepeat.IntervalFrames + 1, Keys.Enter);
        Assert.AreEqual(1, submitted);
    }

    [TestMethod]
    public void AKeyHeldWhileFocusMoves_DoesNothingToWhatItMovesTo_NorOnReturning()
    {
        var first = AddFocusedTextBoxHolding("abc");
        var second = AddChild<TextBox>(AddWindow(), new Vector2(200, 24));
        _ui.Input.FocusElement(second);
        _ui.Type("xyz");
        _ui.Input.FocusElement(first);
        HoldKeys(1, Keys.Back);

        _ui.Input.FocusElement(second);
        HoldKeys(KeyRepeat.InitialDelayFrames * 2, Keys.Back);
        _ui.Input.FocusElement(first);
        HoldKeys(KeyRepeat.InitialDelayFrames * 2, Keys.Back);

        Assert.AreEqual("ab", first.OriginalText);
        Assert.AreEqual("xyz", second.OriginalText);
    }

    [TestMethod]
    public void EditingKeys_StopRepeatingUnderAContextMenu_ButGoOnUnderTheBoxsOwnList()
    {
        var textBox = AddFocusedTextBoxHolding("abcdef");
        HoldKeys(1, Keys.Back);
        _ui.Dropdowns.OpenAt(new Vector2(300, 200), [Option("Paste")]);
        HoldKeys(KeyRepeat.InitialDelayFrames * 2, Keys.Back);
        Assert.AreEqual("abcde", textBox.OriginalText);
        HoldKeys(1);

        _ui.Dropdowns.OpenBelow(textBox, [Option("Paste")]);
        Assert.IsTrue(_ui.Dropdowns.IsOpen);
        HoldKeys(KeyRepeat.InitialDelayFrames + 1, Keys.Back);
        Assert.AreEqual("abc", textBox.OriginalText);
    }

    [TestMethod]
    public void WithAListOpenUnderATextBox_DownMovesItsHighlight_AndTheBoxsOwnerHearsNothing()
    {
        _ui.Pool.RegisterFactory(() => new SearchableChoiceField(TestElementServices.For(_ui.Pool, TestFonts.Shared), _ui.Dropdowns));
        var ownerKeys = new List<Keys>();
        var field = _ui.AddRoot<SearchableChoiceField>(new Vector2(100, 100), new Vector2(200, 24), field => field.Configure(["Plain", "Pleated", "Rough"], -1, allowsFreeText: false));
        _ui.Click(field);
        field.OnKeyPressed = key =>
        {
            ownerKeys.Add(key);
            return true;
        };
        Assert.IsTrue(_ui.Dropdowns.IsOpen);
        var highlighted = _ui.Dropdowns.Menu.HighlightedIndex;

        _ui.Press(Keys.Down);

        Assert.AreNotEqual(highlighted, _ui.Dropdowns.Menu.HighlightedIndex);
        Assert.IsEmpty(ownerKeys);
    }

    [TestMethod]
    public void EscapeWithAContextMenuOpenOverAMenuWindow_ClosesTheContextMenu_AndHeldClosesTheWindowToo()
    {
        var window = AddWindow();
        _ui.Layers.OpenMenuWindow(window);
        _ui.Dropdowns.OpenAt(new Vector2(300, 200), [Option("Inspect")]);

        _ui.Press(Keys.Escape);
        Assert.IsFalse(_ui.Dropdowns.IsOpen);
        Assert.IsTrue(window.IsVisible);

        _ui.Dropdowns.OpenAt(new Vector2(300, 200), [Option("Inspect")]);
        HoldEscape();
        Assert.IsFalse(window.IsVisible);
    }

    [TestMethod]
    public void EscapeInATextBox_ClosesItsWindow_AndReachesNothingAroundTheBox()
    {
        var window = AddWindow();
        AddFocusedTextBox(window);

        _ui.Press(Keys.Escape);

        Assert.IsFalse(window.IsVisible);
        Assert.IsEmpty(_keysReachingTheWindow);
    }

    [TestMethod]
    public void TabWithTheFocusedControlsListOpen_ClosesTheListAndMovesOn()
    {
        var window = AddWindow();
        var field = AddChild<DropdownField>(window, new Vector2(200, 24));
        field.SetOptions(["One", "Two"], 0);
        var next = AddChild<TextBox>(window, new Vector2(200, 24), y: 50);
        _ui.Input.FocusElement(field);
        _ui.Press(Keys.Space);
        Assert.IsTrue(field.IsListOpen);

        _ui.Press(Keys.Tab);

        Assert.IsFalse(field.IsListOpen);
        Assert.AreSame(next, _ui.Input.FocusedElement);
        Assert.AreEqual(0, field.SelectedIndex);
    }

    [TestMethod]
    public void EnterThatMovesFocusOnFromATextBox_PressesNothingItMovesTo()
    {
        var window = AddWindow();
        AddFocusedTextBox(window);
        var next = AddChild<TextBox>(window, new Vector2(200, 24), y: 50);
        var submitted = 0;
        next.TextSubmitted += _ => submitted++;

        _ui.Press(Keys.Enter);

        Assert.AreSame(next, _ui.Input.FocusedElement);
        Assert.AreEqual(0, submitted);
    }
}
