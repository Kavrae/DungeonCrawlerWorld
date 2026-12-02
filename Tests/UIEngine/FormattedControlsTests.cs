using Engine.Text;
using Engine.Utilities;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Content;
using UIEngine.UI.Fields;

namespace Tests.UIEngine;

/// <summary>Controls show their words with formatting, and search, sort, choose and copy by the characters alone.</summary>
[TestClass]
[DoNotParallelize]
public sealed class FormattedControlsTests
{
    private static readonly FormattedText[] Choices = [FormattedText.Parse("[b]Un[/b]known"), FormattedText.Parse("un[b]believ[/b]able"), "Plain"];

    private static ElementServices Services(ControlTestHarness harness) => TestElementServices.For(harness.Pool, TestFonts.Shared);

    private static IEnumerable<Element> Descendants(Element element) =>
        element.ChildElements.SelectMany(child => Descendants(child).Prepend(child));

    private static FormattedText ShownText(Element element) => Descendants(element).OfType<Label>().Single().FormattedText;

    [TestMethod]
    public void AListSort_ReadsTheCharactersAlone()
    {
        var harness = new ControlTestHarness();
        var list = harness.AddRoot<ListView>(new Vector2(100, 100), new Vector2(400, 200), list =>
        {
            list.SetColumns([new ListViewColumn(FormattedText.Parse("[b]Name[/b]"), 120), new ListViewColumn("Count", 80)], showIconColumn: false);
            list.SetRows(
            [
                new ListViewRow([FormattedText.Parse("[b]b[/b]eta"), FormattedText.Parse("[i]10[/i]")]),
                new ListViewRow(["Alpha", "9"]),
                new ListViewRow([FormattedText.Parse("g[color=#FF0000]amma[/color]"), FormattedText.Parse("1[b]00[/b]")]),
            ]);
        });

        list.SortBy(0);
        CollectionAssert.AreEqual(new[] { "Alpha", "beta", "gamma" }, list.RowsInDisplayOrder.Select(row => row.Cells[0].Text).ToArray());

        list.SortBy(1);
        CollectionAssert.AreEqual(new[] { "9", "10", "100" }, list.RowsInDisplayOrder.Select(row => row.Cells[1].Text).ToArray(), "As numbers, whatever their formatting.");
    }

    [TestMethod]
    public void ACopiedListRow_IsTheCharactersAlone()
    {
        var row = new ListViewRow([FormattedText.Parse("[b]Wand[/b]"), "3", FormattedText.Parse("r[i]ar[/i]e")]);

        Assert.AreEqual("Wand\t3\trare", ListView.ClipboardTextOf(row));
    }

    [TestMethod]
    public void TypingAWordThatIsPartlyBold_FindsItsChoice_AndChoosesItsCharacters()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new SearchableChoiceField(Services(harness), harness.Dropdowns));
        var field = harness.AddRoot<SearchableChoiceField>(new Vector2(100, 100), new Vector2(200, 24), field => field.Configure(Choices, -1, allowsFreeText: false));
        (int Index, string Text)? chosen = null;
        field.Chosen += (index, text) => chosen = (index, text);
        harness.Click(field);

        harness.Type("nbelieva");

        var row = harness.Dropdowns.Menu.OptionRows.Single()!;
        Assert.AreEqual(Choices[1], ShownText(row), "The choice is listed with its formatting.");

        harness.Click(row);

        Assert.AreEqual((1, "unbelievable"), chosen);
        Assert.AreEqual("unbelievable", field.OriginalText);
    }

    [TestMethod]
    public void TypingAChoicesWholeText_WhateverItsFormatting_ChoosesIt()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new SearchableChoiceField(Services(harness), harness.Dropdowns));
        var field = harness.AddRoot<SearchableChoiceField>(new Vector2(100, 100), new Vector2(200, 24), field => field.Configure(Choices, -1, allowsFreeText: false));
        harness.Click(field);
        harness.Type("unknown");

        field.CommitTypedText();

        Assert.AreEqual(0, field.SelectedIndex);
        Assert.AreEqual("Unknown", field.CommittedText);
    }

    [TestMethod]
    public void ASearchableRow_ShowsAValueChangedElsewhere_WithoutCommittingIt()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new SearchableChoiceField(Services(harness), harness.Dropdowns));
        harness.Pool.RegisterFactory(() => new FieldRow(Services(harness)));
        var description = new FieldEditorDescription("Choice", FieldValueKind.SearchableChoice) { Choices = Choices, AllowsFreeText = true };
        var row = harness.AddRoot<FieldRow>(new Vector2(100, 100), new Vector2(500, FieldRow.RowHeight), row => row.Configure(description, FieldValue.OfChoice(0)));
        var field = Descendants(row).OfType<SearchableChoiceField>().Single();
        var committedCount = 0;
        row.Committed += _ => committedCount++;

        row.ShowValue(FieldValue.OfChoice(1));
        Assert.AreEqual(Choices[1], field.FormattedText);
        Assert.AreEqual(1, field.SelectedIndex);

        row.ShowValue(FieldValue.OfChoice(-1, "Something else"));
        Assert.AreEqual("Something else", field.OriginalText);

        row.ShowValue(FieldValue.OfChoice(0));
        Assert.AreEqual(Choices[0], field.FormattedText);
        Assert.AreEqual(0, committedCount);
        Assert.IsFalse(harness.Dropdowns.IsOpen);
    }

    /// <summary>Admin Mode's Revert: the owner puts the old value back and shows it, once the field has lost focus.</summary>
    [TestMethod]
    public void AChosenValuePutBackByItsOwner_IsShown()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new SearchableChoiceField(Services(harness), harness.Dropdowns));
        harness.Pool.RegisterFactory(() => new FieldRow(Services(harness)));
        var description = new FieldEditorDescription("Choice", FieldValueKind.SearchableChoice) { Choices = Choices };
        var row = harness.AddRoot<FieldRow>(new Vector2(100, 100), new Vector2(500, FieldRow.RowHeight), row =>
        {
            row.Configure(description, FieldValue.OfChoice(0));
            row.RevertRequested += () => row.ShowValue(FieldValue.OfChoice(0));
        });
        var field = Descendants(row).OfType<SearchableChoiceField>().Single();
        harness.Click(field);
        harness.Click(harness.Dropdowns.Menu.OptionRows[2]!);
        Assert.AreEqual("Plain", field.OriginalText);
        harness.Input.FocusElement(harness.AddRoot<Window>(new Vector2(800, 100), new Vector2(50, 50)));
        row.SetChangeMarker(isMarked: true, note: null, revertTooltip: "Undo");

        harness.Click(row.RevertButton);
        harness.Frame();

        Assert.AreEqual(Choices[0], field.FormattedText);
    }

    [TestMethod]
    public void ADropdown_ShowsItsPlaceholderAndItsChoiceWithTheirFormatting()
    {
        var harness = new ControlTestHarness();
        var field = harness.AddRoot<DropdownField>(new Vector2(100, 100), new Vector2(200, 24), field => field.SetOptions(Choices, -1));
        Assert.IsNull(field.SelectedLabel, "Nothing is chosen.");

        field.Placeholder = FormattedText.Parse("Choose [b]one[/b]");
        Assert.AreEqual(FormattedText.Parse("Choose [b]one[/b]"), ShownText(field));

        field.SetSelectedIndex(1);
        Assert.AreEqual(Choices[1], ShownText(field));
    }

    [TestMethod]
    public void AMultiChoice_ShowsItsChoicesWithTheirFormatting()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new MultiChoiceField(Services(harness), harness.Dropdowns));

        var field = harness.AddRoot<MultiChoiceField>(new Vector2(100, 100), new Vector2(300, 24), field => field.Configure(Choices, [0, 1]));

        Assert.AreEqual(FormattedText.Parse("[b]Un[/b]known, un[b]believ[/b]able"), ShownText(field));
    }

    [TestMethod]
    public void AFieldRowsTooltip_KeepsEachPartsFormatting_OnALineOfItsOwn()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new FieldRow(Services(harness)));
        var description = new FieldEditorDescription("Count", FieldValueKind.ReadOnlyText) { Hint = FormattedText.Parse("[i]How many[/i]"), Tooltip = string.Empty };
        var row = harness.AddRoot<FieldRow>(new Vector2(100, 100), new Vector2(500, FieldRow.RowHeight), row => row.Configure(description, FieldValue.OfText("3")));

        row.SetProblem(FormattedText.Parse("[b]Too many[/b]"), isWarning: false);
        Assert.AreEqual(FormattedText.Parse("[b]Too many[/b]\n[i]How many[/i]"), row.TooltipText);

        row.SetProblem(null, isWarning: false);
        row.SetHint(null);
        Assert.IsNull(row.TooltipText, "With nothing to say, there is no tooltip rather than an empty one.");
    }

    [TestMethod]
    public void ATooltip_ShownAgainWithOnlyItsFormattingChanged_ShowsTheNewFormatting()
    {
        var tooltip = new Tooltip(TestElementServices.For(new ElementPoolService(), TestFonts.Shared));
        tooltip.Build(null, new ElementOptions { Layout = new ElementLayoutOptions { MaximumSize = new Vector2(400, 400), DisplayMode = ElementDisplayMode.WrapContent } });
        tooltip.Initialize();
        Show("Deals 12 fire damage");
        var plainLayout = tooltip.TextLayout;

        var formatted = FormattedText.Parse("Deals [b]12[/b] fire damage");
        Show(formatted);

        Assert.AreNotSame(plainLayout, tooltip.TextLayout);
        Assert.AreEqual(formatted, tooltip.TextLayout.Text);

        void Show(FormattedText body) => tooltip.ShowNear(new Rectangle(100, 100, 10, 10), PopupAnchor.East, Vector2.Zero, body, screenBounds: ControlTestHarness.ScreenBounds);
    }

    [TestMethod]
    public void TooltipRows_StartTheirMiddleColumn_PastTheWidestLeftTextAsDrawn()
    {
        var plainLeft = MiddleColumnLeft("Understocked");
        var boldLeft = MiddleColumnLeft(FormattedText.Parse("[b]Understocked[/b]"));

        Assert.IsGreaterThan(plainLeft, boldLeft);

        static float MiddleColumnLeft(FormattedText leftText)
        {
            TooltipRow[] rows = [new(leftText, string.Empty, Color.White, MiddleText: "10-14")];
            var rowLayouts = new List<TooltipRowLayouts>();
            TooltipRowDrawing.LayOutRows(TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(12)), rows, rowLayouts);
            return TooltipRowDrawing.MeasureMiddleColumnLeft(rows, rowLayouts);
        }
    }

    [TestMethod]
    public void TabsReplacedWithOnlyTheirFormattingChanged_KeepTheTabShown_AndASearchReadsTheCharactersAlone()
    {
        var harness = new ControlTestHarness();
        var first = new EmptyContent();
        var tabs = new TabbedContent([new("All", first), new("Spells", new EmptyContent())], harness.Pool, TestFonts.Shared);
        var window = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(500, 300), window => window.SetContent(tabs));
        harness.Click(Tile("Spells")!);

        var spells = new EmptyContent();
        tabs.SetTabs([new("All", new EmptyContent()), new(FormattedText.Parse("Sp[b]el[/b]ls"), spells), new(FormattedText.Parse("[b]Potions[/b]"), new EmptyContent())]);

        Assert.IsTrue(spells.IsShown, "The tab shown is still Spells.");

        harness.Click(Descendants(window).OfType<TextBox>().Single());
        harness.Type("pell");
        for (var frame = 0; frame < GameTiming.FramesForSeconds(0.5f); frame++)
        {
            harness.Frame();
        }

        Assert.IsNotNull(Tile("Spells"));
        Assert.IsNull(Tile("Potions"));

        Button? Tile(string label) => Descendants(window).OfType<Button>().SingleOrDefault(button => button.Text == label);
    }

    private sealed class EmptyContent : IElementContent
    {
        public bool IsShown { get; private set; }

        public void Initialize(Window hostWindow) => IsShown = true;

        public void Update(GameTime gameTime)
        {
        }

        public void DrawContent(GameTime gameTime)
        {
        }

        public void Deactivate() => IsShown = false;
    }

    [TestMethod]
    public void AWindowAsWideAsItsTitle_IsAsWideAsItsTitleIsDrawn()
    {
        Assert.IsGreaterThan(WidthOf("A fairly long title"), WidthOf(FormattedText.Parse("[b]A fairly long title[/b]")));

        static float WidthOf(FormattedText title)
        {
            var window = new Window(TestElementServices.For(new ElementPoolService(), TestFonts.Shared));
            window.Build(null, new ElementOptions
            {
                Layout = new ElementLayoutOptions { MaximumSize = new Vector2(800, 400), DisplayMode = ElementDisplayMode.WrapContent },
                Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = title },
            });
            window.Initialize();
            return window.CurrentSize.X;
        }
    }
}
