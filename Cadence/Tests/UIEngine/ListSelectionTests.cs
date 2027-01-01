using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI.Selection;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class ListSelectionTests
{
    private static readonly string[] Items = ["a", "b", "c", "d", "e", "f"];

    private static ListSelection<string> Multiple() => new() { Mode = SelectionMode.Multiple };

    private static string[] SelectedOf(ListSelection<string> selection) => [.. selection.SelectedInOrder(Items)];

    [TestMethod]
    public void AClick_SelectsOnlyThatItem_AsAnchorAndFocus()
    {
        var selection = Multiple();
        selection.Click("b", KeyModifiers.None, Items);
        selection.Click("d", KeyModifiers.None, Items);

        CollectionAssert.AreEqual(new[] { "d" }, SelectedOf(selection));
        Assert.AreEqual("d", selection.Anchor);
        Assert.AreEqual("d", selection.Focused);
    }

    [TestMethod]
    public void AListOfValues_TellsNoFocusFromItsDefaultValue()
    {
        int[] numbers = [3, 0, 7];
        var selection = new ListSelection<int> { Mode = SelectionMode.Multiple };
        Assert.IsFalse(selection.ToggleFocused());

        selection.SelectAll(numbers);
        Assert.AreEqual(3, selection.Focused);
        Assert.AreEqual(3, selection.Anchor);

        selection.Click(0, KeyModifiers.None, numbers);
        selection.SelectAll(numbers);
        selection.Click(7, KeyModifiers.Shift, numbers);
        CollectionAssert.AreEqual(new[] { 0, 7 }, selection.SelectedInOrder(numbers).ToArray());

        selection.Clear();
        Assert.IsFalse(selection.ToggleFocused());
    }

    [TestMethod]
    public void ControlClick_TogglesOneItem_KeepingTheRest()
    {
        var selection = Multiple();
        selection.Click("b", KeyModifiers.None, Items);
        selection.Click("d", KeyModifiers.Control, Items);
        CollectionAssert.AreEqual(new[] { "b", "d" }, SelectedOf(selection));

        selection.Click("b", KeyModifiers.Control, Items);
        CollectionAssert.AreEqual(new[] { "d" }, SelectedOf(selection));
        Assert.AreEqual("b", selection.Focused, "The focus stays on the item unselected.");
        Assert.IsNull(selection.FocusedIfSelected);
    }

    [TestMethod]
    public void ShiftClick_SelectsTheRangeFromTheAnchor_ReplacingTheSelection_AndKeepsTheAnchor()
    {
        var selection = Multiple();
        selection.Click("a", KeyModifiers.None, Items);
        selection.Click("f", KeyModifiers.Control, Items);
        selection.Click("c", KeyModifiers.None, Items);
        selection.Click("e", KeyModifiers.Shift, Items);
        CollectionAssert.AreEqual(new[] { "c", "d", "e" }, SelectedOf(selection));

        selection.Click("b", KeyModifiers.Shift, Items);
        CollectionAssert.AreEqual(new[] { "b", "c" }, SelectedOf(selection), "The anchor stayed on c.");
        Assert.AreEqual("c", selection.Anchor);
        Assert.AreEqual("b", selection.Focused);
    }

    [TestMethod]
    public void ControlShiftClick_AddsTheRange()
    {
        var selection = Multiple();
        selection.Click("a", KeyModifiers.None, Items);
        selection.Click("e", KeyModifiers.Control, Items);
        selection.Click("f", KeyModifiers.Control | KeyModifiers.Shift, Items);

        CollectionAssert.AreEqual(new[] { "a", "e", "f" }, SelectedOf(selection));
    }

    [TestMethod]
    public void ShiftWithKeys_ExtendsFromTheAnchor_ControlMovesTheFocusOnly_AndControlSpaceToggles()
    {
        var selection = Multiple();
        selection.Click("b", KeyModifiers.None, Items);
        selection.TryMoveByKey(Keys.Down, KeyModifiers.Shift, Items, 3, out _);
        selection.TryMoveByKey(Keys.Down, KeyModifiers.Shift, Items, 3, out _);
        CollectionAssert.AreEqual(new[] { "b", "c", "d" }, SelectedOf(selection));

        selection.TryMoveByKey(Keys.Down, KeyModifiers.Control, Items, 3, out var reached);
        Assert.AreEqual("e", reached);
        CollectionAssert.AreEqual(new[] { "b", "c", "d" }, SelectedOf(selection), "Ctrl moves the focus only.");

        Assert.IsTrue(selection.ToggleFocused());
        CollectionAssert.AreEqual(new[] { "b", "c", "d", "e" }, SelectedOf(selection));

        selection.TryMoveByKey(Keys.Home, KeyModifiers.None, Items, 3, out _);
        CollectionAssert.AreEqual(new[] { "a" }, SelectedOf(selection), "A plain move selects only the item reached.");
    }

    [TestMethod]
    public void SelectAll_ThenEscape_LeavesOnlyTheFocusedItem()
    {
        var selection = Multiple();
        selection.Click("c", KeyModifiers.None, Items);
        Assert.IsTrue(selection.SelectAll(Items));
        Assert.AreEqual(Items.Length, selection.Count);
        Assert.AreEqual("c", selection.Focused);

        Assert.IsTrue(selection.CollapseToFocused());
        CollectionAssert.AreEqual(new[] { "c" }, SelectedOf(selection));
        Assert.IsFalse(selection.CollapseToFocused(), "With one selected, Escape goes on.");
    }

    [TestMethod]
    public void AContextClick_KeepsASelectedItemsSelection_AndSelectsAnyOtherAlone()
    {
        var selection = Multiple();
        selection.Click("a", KeyModifiers.None, Items);
        selection.Click("c", KeyModifiers.Shift, Items);

        selection.ContextClick("b");
        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, SelectedOf(selection));
        Assert.AreEqual("b", selection.Focused);

        selection.ContextClick("e");
        CollectionAssert.AreEqual(new[] { "e" }, SelectedOf(selection));
    }

    [TestMethod]
    public void ASingleSelection_IgnoresEveryModifier()
    {
        var selection = new ListSelection<string>();
        selection.Click("a", KeyModifiers.None, Items);
        selection.Click("c", KeyModifiers.Control, Items);
        selection.Click("e", KeyModifiers.Shift, Items);
        selection.TryMoveByKey(Keys.Down, KeyModifiers.Shift, Items, 3, out _);

        CollectionAssert.AreEqual(new[] { "f" }, SelectedOf(selection));
        Assert.IsFalse(selection.SelectAll(Items));
        Assert.IsFalse(selection.ToggleFocused());
    }

    [TestMethod]
    public void TurningSingle_KeepsOnlyTheFocusedItem()
    {
        var selection = Multiple();
        selection.Click("a", KeyModifiers.None, Items);
        selection.Click("c", KeyModifiers.Shift, Items);

        selection.Mode = SelectionMode.Single;

        CollectionAssert.AreEqual(new[] { "c" }, SelectedOf(selection));
    }

    [TestMethod]
    public void AnItemTheListNoLongerShows_StaysSelected_AndIsCountedHidden()
    {
        var selection = Multiple();
        selection.Click("a", KeyModifiers.None, Items);
        selection.Click("d", KeyModifiers.Shift, Items);
        string[] filtered = ["a", "c", "e"];

        Assert.AreEqual(4, selection.Count);
        Assert.AreEqual(2, selection.HiddenCount(filtered));
        CollectionAssert.AreEqual(new[] { "a", "c" }, selection.SelectedInOrder(filtered).ToArray());

        selection.Keep(item => item != "b");
        Assert.AreEqual(3, selection.Count, "Keep lets go of an item that is gone.");
    }

    [TestMethod]
    public void Changed_IsRaisedOncePerGesture_AndNotForOneThatChangesNothing()
    {
        var selection = Multiple();
        var raised = 0;
        selection.Changed += () => raised++;

        selection.Click("a", KeyModifiers.None, Items);
        selection.Click("f", KeyModifiers.Shift, Items);
        Assert.AreEqual(2, raised);

        selection.SelectAll(Items);
        Assert.AreEqual(2, raised, "Everything was already selected.");

        selection.TryMoveByKey(Keys.Down, KeyModifiers.Shift, Items, 3, out _);
        Assert.AreEqual(2, raised, "At the end, nothing moved.");
    }

    [TestMethod]
    public void Escape_WithNothingSelected_SelectsNothing_AndGoesOn()
    {
        var selection = Multiple();
        selection.Click("c", KeyModifiers.None, Items);
        selection.Click("c", KeyModifiers.Control, Items);
        Assert.AreEqual(0, selection.Count);

        Assert.IsFalse(selection.CollapseToFocused());
        Assert.AreEqual(0, selection.Count);
    }

    [TestMethod]
    public void Unselect_KeepsTheFocus()
    {
        var selection = Multiple();
        selection.Click("c", KeyModifiers.None, Items);

        selection.Unselect("c");

        Assert.AreEqual(0, selection.Count);
        Assert.AreEqual("c", selection.Focused);
    }
}
