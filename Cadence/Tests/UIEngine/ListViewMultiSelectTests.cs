using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Selection;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class ListViewMultiSelectTests
{
    private static ListViewRow[] CreateRows() => [.. Enumerable.Range(0, 8).Select(index => new ListViewRow([$"Row {index}", index.ToString()]))];

    private static ListView AddList(ControlTestHarness harness, IReadOnlyList<ListViewRow> rows, SelectionMode mode = SelectionMode.Multiple) =>
        harness.AddRoot<ListView>(new Vector2(100, 100), new Vector2(400, ListView.HeaderHeight + ListView.RowHeight * 10), list =>
        {
            list.SetColumns([new ListViewColumn("Name", 120), new ListViewColumn("Count", 80)], showIconColumn: false);
            list.SetRows(rows);
            list.SelectionMode = mode;
        });

    private static Point RowAt(ListView list, int displayIndex) =>
        new(list.ContentRectangle.X + 60, list.ContentRectangle.Y + (int)(ListView.HeaderHeight + displayIndex * ListView.RowHeight + ListView.RowHeight / 2));

    private static string[] SelectedNames(ListView list) => [.. list.SelectedRows.Select(static row => row.Cells[0].Text)];

    [TestMethod]
    public void ShiftClickThenControlClick_SelectsExactlyTheExpectedRows()
    {
        var harness = new ControlTestHarness();
        var rows = CreateRows();
        var list = AddList(harness, rows);

        harness.Click(RowAt(list, 1));
        harness.Click(RowAt(list, 4), Keys.LeftShift);
        harness.Click(RowAt(list, 6), Keys.LeftControl);
        harness.Click(RowAt(list, 2), Keys.RightControl);

        CollectionAssert.AreEqual(new[] { "Row 1", "Row 3", "Row 4", "Row 6" }, SelectedNames(list));
        Assert.AreSame(rows[2], list.FocusedRow);
        Assert.IsNull(list.SelectedRow, "The focused row was just unselected.");
    }

    [TestMethod]
    public void ShiftDownExtends_ControlDownMovesTheFocus_ControlSpaceToggles()
    {
        var harness = new ControlTestHarness();
        var rows = CreateRows();
        var list = AddList(harness, rows);
        harness.Click(RowAt(list, 2));
        harness.Input.FocusElement(list);

        harness.Press(Keys.LeftShift, Keys.Down);
        harness.Press(Keys.LeftShift, Keys.Down);
        CollectionAssert.AreEqual(new[] { "Row 2", "Row 3", "Row 4" }, SelectedNames(list));

        harness.Press(Keys.LeftControl, Keys.Down);
        Assert.AreSame(rows[5], list.FocusedRow);
        CollectionAssert.AreEqual(new[] { "Row 2", "Row 3", "Row 4" }, SelectedNames(list));

        harness.Press(Keys.LeftControl, Keys.Space);
        CollectionAssert.AreEqual(new[] { "Row 2", "Row 3", "Row 4", "Row 5" }, SelectedNames(list));
    }

    [TestMethod]
    public void ControlA_SelectsEveryRow_AndEscapeLeavesOnlyTheFocusedOne()
    {
        var harness = new ControlTestHarness();
        var rows = CreateRows();
        var list = AddList(harness, rows);
        harness.Click(RowAt(list, 3));
        harness.Input.FocusElement(list);

        harness.Press(Keys.LeftControl, Keys.A);
        Assert.AreEqual(rows.Length, list.SelectedRows.Count());

        harness.Press(Keys.Escape);
        CollectionAssert.AreEqual(new[] { "Row 3" }, SelectedNames(list));
    }

    [TestMethod]
    public void ASingleList_SelectsOneRow_WhateverIsHeld()
    {
        var harness = new ControlTestHarness();
        var rows = CreateRows();
        var list = AddList(harness, rows, SelectionMode.Single);
        harness.Click(RowAt(list, 1));
        harness.Click(RowAt(list, 4), Keys.LeftShift);
        harness.Click(RowAt(list, 6), Keys.LeftControl);
        harness.Input.FocusElement(list);
        harness.Press(Keys.LeftControl, Keys.A);

        CollectionAssert.AreEqual(new[] { "Row 6" }, SelectedNames(list));
        Assert.AreSame(rows[6], list.SelectedRow);
    }

    [TestMethod]
    public void SelectionChanged_IsRaisedOncePerGesture()
    {
        var harness = new ControlTestHarness();
        var rows = CreateRows();
        var list = AddList(harness, rows);
        var raised = 0;
        list.SelectionChanged += _ => raised++;

        harness.Click(RowAt(list, 0));
        harness.Click(RowAt(list, 5), Keys.LeftShift);

        Assert.AreEqual(2, raised);
    }

    [TestMethod]
    public void NewRows_KeepEverySelectedRowTheyStillHold()
    {
        var harness = new ControlTestHarness();
        var rows = CreateRows();
        var list = AddList(harness, rows);
        harness.Click(RowAt(list, 1));
        harness.Click(RowAt(list, 3), Keys.LeftShift);

        list.SetRows([rows[0], rows[1], rows[3], rows[4]]);

        CollectionAssert.AreEqual(new[] { "Row 1", "Row 3" }, SelectedNames(list));
    }

    [TestMethod]
    public void SelectedRowsClipboardText_IsOneLinePerRow_InTheOrderShown()
    {
        ListViewRow[] rows = [new(["Wand", "3"]), new(["Potion", "5"])];

        Assert.AreEqual("Wand\t3\nPotion\t5", ListView.ClipboardTextOf(rows));
    }
}
