using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class ListViewAndModalDialogTests
{
    private static readonly ListViewColumn[] Columns = [new("Name", 120), new("Count", 80), new("Note", 100, Sortable: false)];

    private static readonly ListViewRow[] Rows =
    [
        new(["beta", "10", "x"]),
        new(["Alpha", "9", "y"], "!", Color.Red),
        new(["gamma", "100", "z"]),
    ];

    private static ListView AddList(ControlTestHarness harness, IReadOnlyList<ListViewRow>? rows = null) =>
        harness.AddRoot<ListView>(new Vector2(100, 100), new Vector2(400, 200), list =>
        {
            list.SetColumns(Columns, showIconColumn: true);
            list.SetRows(rows ?? Rows);
        });

    private static Point HeaderOf(ListView list, int columnIndex)
    {
        var x = ListView.IconColumnWidth + Columns.Take(columnIndex).Sum(column => column.Width) + 10;
        return new Point(list.ContentRectangle.X + (int)x, list.ContentRectangle.Y + (int)(ListView.HeaderHeight / 2));
    }

    private static Point RowAt(ListView list, int displayIndex) =>
        new(list.ContentRectangle.X + 60, list.ContentRectangle.Y + (int)(ListView.HeaderHeight + displayIndex * ListView.RowHeight + ListView.RowHeight / 2));

    private static string[] FirstCells(ListView list) => [.. list.RowsInDisplayOrder.Select(row => row.Cells[0].Text)];

    [TestMethod]
    public void ClickingAHeader_SortsByIt_AndAgainReversesIt()
    {
        var harness = new ControlTestHarness();
        var list = AddList(harness);

        harness.Click(HeaderOf(list, 0));
        CollectionAssert.AreEqual(new[] { "Alpha", "beta", "gamma" }, FirstCells(list), "Text sorts ignoring case.");

        harness.Click(HeaderOf(list, 0));
        CollectionAssert.AreEqual(new[] { "gamma", "beta", "Alpha" }, FirstCells(list));

        harness.Click(HeaderOf(list, 1));
        CollectionAssert.AreEqual(new[] { "Alpha", "beta", "gamma" }, FirstCells(list), "Numbers sort as numbers: 9, 10, 100.");

        harness.Click(HeaderOf(list, 2));
        Assert.AreEqual(1, list.SortColumnIndex, "A column that isn't sortable leaves the sort alone.");
    }

    [TestMethod]
    public void AClickSelects_ASecondClickActivates_AndTheSelectionSurvivesASort()
    {
        var harness = new ControlTestHarness();
        var list = AddList(harness);
        var activated = new List<ListViewRow>();
        list.RowActivated += activated.Add;

        harness.Click(RowAt(list, 1));
        Assert.AreSame(Rows[1], list.SelectedRow);
        Assert.IsEmpty(activated);

        harness.Click(RowAt(list, 1));
        CollectionAssert.AreEqual(new[] { Rows[1] }, activated);

        harness.Click(HeaderOf(list, 0));
        Assert.AreSame(Rows[1], list.SelectedRow);
    }

    [TestMethod]
    public void TheKeyboard_MovesTheSelection_AndEnterActivates()
    {
        var harness = new ControlTestHarness();
        var list = AddList(harness);
        var activated = new List<ListViewRow>();
        list.RowActivated += activated.Add;
        harness.Click(RowAt(list, 0));

        harness.Press(Keys.Down);
        harness.Press(Keys.Down);
        harness.Press(Keys.Down);
        Assert.AreSame(Rows[2], list.SelectedRow, "Stops at the last row.");

        harness.Press(Keys.Home);
        Assert.AreSame(Rows[0], list.SelectedRow);

        harness.Press(Keys.Enter);
        CollectionAssert.AreEqual(new[] { Rows[0] }, activated);
    }

    [TestMethod]
    public void NewRows_KeepTheSelection_OnlyWhileTheyHoldIt()
    {
        var harness = new ControlTestHarness();
        var list = AddList(harness);
        harness.Click(RowAt(list, 0));
        ListViewRow? lastSelection = Rows[0];
        list.SelectionChanged += row => lastSelection = row;

        list.SetRows([Rows[2], Rows[0]]);
        Assert.AreSame(Rows[0], list.SelectedRow);

        list.SetRows([Rows[2]]);
        Assert.IsNull(list.SelectedRow);
        Assert.IsNull(lastSelection);
    }

    [TestMethod]
    public void ManyRows_Scroll_AndSelectingOneOffScreen_ScrollsItIntoView()
    {
        var harness = new ControlTestHarness();
        var rows = Enumerable.Range(0, 100).Select(index => new ListViewRow([$"Row {index}", index.ToString(), ""])).ToArray();
        var list = AddList(harness, rows);
        Assert.IsTrue(list.ShowVerticalScrollbar);

        list.Select(rows[99]);

        Assert.AreEqual(list.MaxScrollOffset.Y, list.ScrollOffset.Y);
    }

    [TestMethod]
    public void Typing_SelectsTheFirstMatchingRowInTheOrderShown_WithoutActivatingOrClickingIt()
    {
        var harness = new ControlTestHarness();
        var list = AddList(harness);
        var selections = new List<ListViewRow?>();
        var activatedOrClicked = 0;
        list.SelectionChanged += selections.Add;
        list.RowActivated += _ => activatedOrClicked++;
        list.RowClicked += _ => activatedOrClicked++;
        harness.Input.FocusElement(list);

        harness.Type("g");

        Assert.AreSame(Rows[2], list.SelectedRow);
        CollectionAssert.AreEqual(new[] { Rows[2] }, selections);
        Assert.AreEqual(0, activatedOrClicked);
    }

    [TestMethod]
    public void ASort_StartsTheSearchAgain_AndTypingSearchesTheNewOrder()
    {
        var harness = new ControlTestHarness();
        var list = AddList(harness);
        harness.Input.FocusElement(list);
        list.SortBy(0);

        harness.Type("a");
        Assert.AreSame(Rows[1], list.SelectedRow);
        list.SortBy(0);
        harness.Type("b");

        Assert.AreSame(Rows[0], list.SelectedRow, "A fresh B finds beta; the search \"ab\" would have found nothing.");
    }

    [TestMethod]
    public void TypeAheadColumnIndex_PicksTheColumnTypingSearches()
    {
        var harness = new ControlTestHarness();
        var list = AddList(harness);
        list.TypeAheadColumnIndex = 2;
        harness.Input.FocusElement(list);

        harness.Type("z");

        Assert.AreSame(Rows[2], list.SelectedRow);
    }

    [TestMethod]
    public void TypingARowOffScreen_SelectsIt_AndScrollsItIntoView()
    {
        var harness = new ControlTestHarness();
        var rows = Enumerable.Range(0, 100).Select(index => new ListViewRow([$"Row {index}", index.ToString(), ""])).ToArray();
        var list = AddList(harness, rows);
        harness.Input.FocusElement(list);

        harness.Type("row 99");

        Assert.AreSame(rows[99], list.SelectedRow);
        Assert.AreEqual(list.MaxScrollOffset.Y, list.ScrollOffset.Y);
    }

    [TestMethod]
    public void AnEmptyList_TakesNoTypedText()
    {
        var harness = new ControlTestHarness();
        var list = AddList(harness, []);

        Assert.IsFalse(list.TakesTypedText);
    }

    private static ModalDialog ShowDialog(ControlTestHarness harness, List<string> answers) =>
        ModalDialog.Show(harness.Pool, harness.Layers, ControlTestHarness.ScreenBounds, new ModalDialogRequest(
            "Disable record",
            [new DialogButton("Cascade", () => answers.Add("Cascade")), new DialogButton("Cancel", () => answers.Add("Cancel"))],
            CancelButtonIndex: 1)
        {
            Message = "Three records use this one.",
        });

    [TestMethod]
    public void ADialog_DimsEverythingElse_AndTheChosenButtonRunsOnce()
    {
        var harness = new ControlTestHarness();
        var behind = AddList(harness);
        var answers = new List<string>();
        var dialog = ShowDialog(harness, answers);

        Assert.IsTrue(harness.Layers.IsMenuModeActive);
        harness.Click(RowAt(behind, 0));
        Assert.IsNull(behind.SelectedRow, "Nothing behind the dialog can be reached.");

        harness.Click(dialog.Buttons[0]);

        CollectionAssert.AreEqual(new[] { "Cascade" }, answers);
        Assert.IsFalse(harness.Layers.IsMenuModeActive);
        Assert.IsFalse(harness.Layers.Contains(UiLayer.DynamicHud, dialog));
    }

    [TestMethod]
    [DataRow("Go?", "Short", 1)]
    [DataRow("Go?", "A title a good deal longer than its message", 1)]
    [DataRow("E is used by Quickslot 2. Move it?", "E Is in Use", 1)]
    [DataRow("This question is long enough that it has to go onto a second line of the dialog, even at the widest it may be.", "Long", 2)]
    public void AMessageDialog_IsOnlyAsLargeAsItNeeds(string message, string title, int expectedLineCount)
    {
        var harness = new ControlTestHarness();
        var measurer = TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(FontChrome.WindowTitleFontSize));
        var widestText = System.Math.Max(measurer.MeasureWidth(message), measurer.MeasureWidth(title));
        var maximumBodySize = new Vector2(expectedLineCount == 1 ? widestText * 2 + 400 : measurer.MeasureWidth(message) / 2, 400);
        var dialog = ModalDialog.Show(harness.Pool, harness.Layers, ControlTestHarness.ScreenBounds, new ModalDialogRequest(
            title,
            [new DialogButton("Yes", static () => { }), new DialogButton("Cancel", static () => { })],
            CancelButtonIndex: 1)
        {
            Message = message,
            BodySize = maximumBodySize,
        });

        var text = dialog.Body.ChildElements.OfType<TextWindow>().Single();
        Assert.AreEqual(expectedLineCount, text.TextLayout.LineCount);
        Assert.AreEqual(Vector2.Zero, text.MaxScrollOffset);
        Assert.IsLessThan(maximumBodySize.Y / 2, dialog.Body.CurrentSize.Y);
        Assert.IsLessThanOrEqualTo(maximumBodySize.X, dialog.Body.CurrentSize.X);
        Assert.IsGreaterThanOrEqualTo(dialog.Body.CurrentSize.Y, dialog.Buttons[0].RelativePosition.Y);
        if (expectedLineCount == 1)
        {
            Assert.IsLessThan(maximumBodySize.X, dialog.Body.CurrentSize.X);
        }
    }

    [TestMethod]
    public void Escape_ClosesTheDialog_AsItsCancelButton()
    {
        var harness = new ControlTestHarness();
        var answers = new List<string>();
        ShowDialog(harness, answers);

        harness.Press(Keys.Escape);

        CollectionAssert.AreEqual(new[] { "Cancel" }, answers);
        Assert.IsFalse(harness.Layers.IsMenuModeActive);
    }

    [TestMethod]
    public void ARowsClipboardText_IsItsCells_TabSeparated()
    {
        var row = new ListViewRow(["Wand", "3", string.Empty, "rare"]);

        Assert.AreEqual("Wand\t3\t\trare", ListView.ClipboardTextOf(row));
    }

    [TestMethod]
    public void TextTyped_WhileADialogIsOpen_DoesntReachTheFocusedBoxBehindIt()
    {
        var harness = new ControlTestHarness();
        var box = harness.AddRoot<TextBox>(new Vector2(20, 20), new Vector2(200, 24));
        harness.Click(box);
        harness.Type("a");

        ShowDialog(harness, []);
        harness.Frame();
        harness.Type("b");

        Assert.AreEqual("a", box.OriginalText);
    }

    [TestMethod]
    public void AColumnOfNumbersAndText_SortsTheSame_WhateverOrderItsRowsCameIn()
    {
        string[] cells = ["9", "10", "1a"];
        var orders = new List<string>();
        foreach (var rotation in Enumerable.Range(0, cells.Length))
        {
            var harness = new ControlTestHarness();
            var list = AddList(harness, [.. Enumerable.Range(0, cells.Length).Select(index => new ListViewRow([cells[(index + rotation) % cells.Length], "0", ""]))]);
            harness.Click(HeaderOf(list, 0));
            orders.Add(string.Join(",", FirstCells(list)));
        }

        Assert.AreEqual("9,10,1a", Assert.ContainsSingle(orders.Distinct()));
    }
}
