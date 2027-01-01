using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Fields;

namespace Cadence.Tests.UIEngine;

/// <summary>Typing in an open list moves its highlight to the option the typed text finds, choosing nothing, and keeps the typing from hotkeys and from the focused element under it.</summary>
[TestClass]
[DoNotParallelize]
public sealed class DropdownTypeAheadTests
{
    private static readonly string[] Colours = ["Red", "Green", "Blue", "Grey"];

    private static DropdownOption Plain(string label, Action? onSelect = null) => new(label, null, Enabled: true, onSelect ?? (static () => { }));

    private static DropdownField OpenField(ControlTestHarness harness)
    {
        var field = harness.AddRoot<DropdownField>(new Vector2(100, 100), new Vector2(180, 24), field => field.SetOptions([.. Colours], 0));
        harness.Click(field);
        Assert.IsTrue(field.IsListOpen);
        return field;
    }

    [TestMethod]
    public void TypingInAnOpenFieldsList_HighlightsTheMatch_AndEnterChoosesIt()
    {
        var harness = new ControlTestHarness();
        var field = OpenField(harness);

        harness.Type("g");
        Assert.AreEqual(1, harness.Dropdowns.Menu.HighlightedIndex);
        harness.Type("g");
        Assert.AreEqual(3, harness.Dropdowns.Menu.HighlightedIndex);
        Assert.AreEqual(0, field.SelectedIndex, "Typing only highlights.");

        harness.Press(Keys.Enter);

        Assert.AreEqual(3, field.SelectedIndex);
        Assert.IsFalse(harness.Dropdowns.IsOpen);
    }

    [TestMethod]
    public void TypingSeveralLetters_SearchesForThemAsAPrefix()
    {
        var harness = new ControlTestHarness();
        OpenField(harness);

        harness.Type("gre");
        Assert.AreEqual(1, harness.Dropdowns.Menu.HighlightedIndex);
        harness.Type("y");

        Assert.AreEqual(3, harness.Dropdowns.Menu.HighlightedIndex);
    }

    [TestMethod]
    public void AnArrowKey_StartsTheSearchAgain()
    {
        var harness = new ControlTestHarness();
        OpenField(harness);

        harness.Type("g");
        harness.Press(Keys.Down);
        Assert.AreEqual(2, harness.Dropdowns.Menu.HighlightedIndex);
        harness.Type("r");

        Assert.AreEqual(0, harness.Dropdowns.Menu.HighlightedIndex, "A fresh R finds Red; the search \"gr\" would have found Grey.");
    }

    [TestMethod]
    public void TypingInASubmenu_SearchesItsOwnOptions_AndChoosesNothing()
    {
        var harness = new ControlTestHarness();
        var chosen = new List<string>();
        harness.Dropdowns.OpenAt(new Vector2(300, 200),
        [
            Plain("Inspect", () => chosen.Add("Inspect")),
            DropdownOption.Opening("Grant", [Plain("Common", () => chosen.Add("Common")), Plain("Rare", () => chosen.Add("Rare"))]),
            Plain("Rename", () => chosen.Add("Rename")),
        ]);
        var root = harness.Dropdowns.Menu;
        harness.Click(root.OptionRows[1]!);
        var submenu = harness.Dropdowns.OpenMenus[1];

        harness.Type("r");

        Assert.AreEqual(1, submenu.HighlightedIndex);
        Assert.AreEqual(1, root.OpenSubmenuIndex);
        Assert.IsEmpty(chosen);
    }

    [TestMethod]
    public void ASearchableChoiceField_KeepsItsOwnTyping()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new SearchableChoiceField(TestElementServices.For(harness.Pool, TestFonts.Shared), harness.Dropdowns));
        var field = harness.AddRoot<SearchableChoiceField>(new Vector2(100, 100), new Vector2(200, 24), field => field.Configure(["Plain", "Pleated", "Rough"], -1, allowsFreeText: false));
        harness.Click(field);

        harness.Type("pl");

        Assert.IsFalse(harness.Dropdowns.TakesTypedText);
        Assert.AreEqual("pl", field.OriginalText);
    }

    [TestMethod]
    public void ALetterHotkey_DoesNotFireWhileAListIsOpen_AndDoesOnceItCloses()
    {
        var harness = new ControlTestHarness();
        var letterPresses = 0;
        var whileTypingPresses = 0;
        harness.Input.AddInputHandler(new KeyPressInputHandler(Keys.I, () => letterPresses++));
        harness.Input.AddInputHandler(new KeyPressInputHandler(Keys.F5, () => whileTypingPresses++, firesWhileTyping: true));
        harness.Dropdowns.OpenAt(new Vector2(300, 200), [Plain("Inspect"), Plain("Rename")]);

        harness.Press(Keys.I);
        harness.Press(Keys.F5);
        Assert.AreEqual(0, letterPresses);
        Assert.AreEqual(1, whileTypingPresses);

        harness.Press(Keys.Escape);
        Assert.IsFalse(harness.Dropdowns.IsOpen);
        harness.Press(Keys.I);

        Assert.AreEqual(1, letterPresses);
    }

    [TestMethod]
    public void AContextMenuOverAFocusedTextBox_TakesTheTyping()
    {
        var harness = new ControlTestHarness();
        var textBox = harness.Pool.CreateElement<TextBox>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 100), Size = new Vector2(200, 24), MaximumSize = ControlTestHarness.ScreenSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
        });
        textBox.Initialize();
        harness.Layers.Add(UiLayer.DynamicHud, textBox);
        harness.Input.FocusElement(textBox);
        harness.Dropdowns.OpenAt(new Vector2(120, 130), [Plain("Cut"), Plain("Copy"), Plain("Paste")]);

        harness.Type("co");

        Assert.AreEqual(1, harness.Dropdowns.Menu.HighlightedIndex);
        Assert.AreEqual(string.Empty, textBox.OriginalText);
    }

    private static DropdownField FocusedClosedField(ControlTestHarness harness, IReadOnlyList<string> labels, int selectedIndex, List<int> changes)
    {
        var field = harness.AddRoot<DropdownField>(new Vector2(100, 100), new Vector2(180, 24), field => field.SetOptions([.. labels], selectedIndex));
        field.SelectionChanged += changes.Add;
        harness.Input.FocusElement(field);
        return field;
    }

    [TestMethod]
    public void TypingIntoAFocusedClosedField_ChoosesTheMatch_WithoutOpeningIt()
    {
        var harness = new ControlTestHarness();
        var changes = new List<int>();
        var field = FocusedClosedField(harness, Colours, 0, changes);

        harness.Type("g");
        Assert.AreEqual(1, field.SelectedIndex);
        harness.Type("g");

        Assert.AreEqual(3, field.SelectedIndex);
        CollectionAssert.AreEqual(new[] { 1, 3 }, changes);
        Assert.IsFalse(field.IsListOpen);
    }

    [TestMethod]
    public void TypingAPrefix_RaisesSelectionChanged_OnlyWhenTheValueChanges()
    {
        var harness = new ControlTestHarness();
        var changes = new List<int>();
        var field = FocusedClosedField(harness, Colours, 0, changes);

        harness.Type("gre");

        Assert.AreEqual(1, field.SelectedIndex);
        CollectionAssert.AreEqual(new[] { 1 }, changes);
    }

    [TestMethod]
    public void SpaceDuringASearch_IsPartOfIt_AndDoesNotOpenTheList()
    {
        var harness = new ControlTestHarness();
        var field = FocusedClosedField(harness, ["Dark", "Dark Red", "Green"], 2, []);

        harness.Type("dark");
        harness.Input.OnTextInput(' ');
        harness.Press(Keys.Space);
        harness.Type("r");

        Assert.IsFalse(field.IsListOpen);
        Assert.AreEqual(1, field.SelectedIndex);
    }

    [TestMethod]
    public void SpaceAlone_StillOpensTheList()
    {
        var harness = new ControlTestHarness();
        var field = FocusedClosedField(harness, Colours, 0, []);

        harness.Input.OnTextInput(' ');
        harness.Press(Keys.Space);

        Assert.IsTrue(field.IsListOpen);
    }

    [TestMethod]
    public void LosingFocus_StartsTheFieldsSearchAgain()
    {
        var harness = new ControlTestHarness();
        var field = FocusedClosedField(harness, Colours, 0, []);
        var other = harness.AddRoot<DropdownField>(new Vector2(100, 200), new Vector2(180, 24), other => other.SetOptions([.. Colours], 0));

        harness.Type("g");
        harness.Input.FocusElement(other);
        harness.Input.FocusElement(field);
        harness.Type("r");

        Assert.AreEqual(0, field.SelectedIndex, "A fresh R finds Red; the search \"gr\" would have stayed on Green.");
    }

    [TestMethod]
    public void UpOrDown_StartsTheFieldsSearchAgain()
    {
        var harness = new ControlTestHarness();
        var field = FocusedClosedField(harness, Colours, 0, []);

        harness.Type("g");
        harness.Press(Keys.Down);
        Assert.AreEqual(2, field.SelectedIndex);
        harness.Type("r");

        Assert.AreEqual(0, field.SelectedIndex, "A fresh R finds Red; the search \"gr\" would have found Grey.");
    }

    [TestMethod]
    public void ALetterHotkey_DoesNotFireWhileAClosedFieldHasFocus()
    {
        var harness = new ControlTestHarness();
        var letterPresses = 0;
        harness.Input.AddInputHandler(new KeyPressInputHandler(Keys.I, () => letterPresses++));
        FocusedClosedField(harness, Colours, 0, []);

        harness.Press(Keys.I);

        Assert.AreEqual(0, letterPresses);
        Assert.IsTrue(harness.Input.IsTakingTypedText);
    }

    [TestMethod]
    public void ADisabledFieldOrAMultiChoiceField_TakesNoTypedText()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new MultiChoiceField(TestElementServices.For(harness.Pool, TestFonts.Shared), harness.Dropdowns));
        var disabled = harness.AddRoot<DropdownField>(new Vector2(100, 100), new Vector2(180, 24), field => field.SetOptions([.. Colours], 0));
        disabled.Enabled = false;
        var multiChoice = harness.AddRoot<MultiChoiceField>(new Vector2(100, 200), new Vector2(180, 24));

        Assert.IsFalse(disabled.TakesTypedText);
        Assert.IsFalse(multiChoice.TakesTypedText);
    }

    [TestMethod]
    public void TextInput_IsStartedWhileAListIsOpen_AndStoppedOnceItCloses()
    {
        var harness = new ControlTestHarness();
        var starts = 0;
        var stops = 0;
        harness.Input.StartTextInput = () => starts++;
        harness.Input.StopTextInput = () => stops++;

        harness.Dropdowns.OpenAt(new Vector2(300, 200), [Plain("Inspect"), Plain("Rename")]);
        harness.Frame();
        Assert.AreEqual(1, starts);
        Assert.AreEqual(0, stops);

        harness.Press(Keys.Escape);

        Assert.AreEqual(1, starts);
        Assert.AreEqual(1, stops);
    }
}
