using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Fields;

namespace Cadence.Tests.UIEngine;

/// <summary>The gestures of a MultiChoiceField's open list, driven through the real input controller: which choices each leaves chosen, and one ChoicesChanged for each.</summary>
[TestClass]
[DoNotParallelize]
public sealed class MultiChoiceFieldTests
{
    private static readonly string[] Nine = ["One", "Two", "Three", "Four", "Five", "Six", "Seven", "Eight", "Nine"];

    private sealed class OpenField
    {
        public OpenField(IReadOnlyList<string> choices, params int[] chosen)
        {
            Harness.Pool.RegisterFactory(() => new MultiChoiceField(TestElementServices.For(Harness.Pool, TestFonts.Shared), Harness.Dropdowns));
            Field = Harness.AddRoot<MultiChoiceField>(new Vector2(100, 100), new Vector2(180, 24), field => field.Configure([.. choices], chosen));
            Field.ChoicesChanged += indices => Changes.Add([.. indices]);
            Harness.Click(Field);
            Assert.IsTrue(Field.IsListOpen);
        }

        public ControlTestHarness Harness { get; } = new();

        public MultiChoiceField Field { get; }

        public List<int[]> Changes { get; } = [];

        public Dropdown List => Harness.Dropdowns.Menu;

        public void ClickChoice(int index, params Keys[] heldKeys) => Harness.Click(List.OptionRows[index]!.Rectangle.Center, heldKeys);

        public void AssertChosen(int changeCount, params int[] expected)
        {
            CollectionAssert.AreEqual(expected, Field.ChosenIndices.ToArray());
            CollectionAssert.AreEqual(expected, Enumerable.Range(0, List.OptionRows.Count).Where(index => List.OptionRows[index] is Toggle { IsOn: true }).ToArray(), "The rows show what is chosen.");
            Assert.HasCount(changeCount, Changes);
            if (changeCount > 0)
            {
                CollectionAssert.AreEqual(expected, Changes[^1]);
            }

            Assert.IsTrue(Field.IsListOpen);
        }
    }

    [TestMethod]
    public void ShiftClick_SetsEveryChoiceFromTheLastFlipped_ToTheClickedOnesNewState()
    {
        var open = new OpenField(Nine);

        open.ClickChoice(1);
        open.AssertChosen(1, 1);
        open.ClickChoice(5, Keys.LeftShift);
        open.AssertChosen(2, 1, 2, 3, 4, 5);
        open.ClickChoice(4, Keys.RightShift);
        open.AssertChosen(3, 1, 2, 3);
    }

    [TestMethod]
    public void ShiftClickUpward_AndCtrlShiftClick_CoverTheSameRange_LeavingOtherChoicesAlone()
    {
        var open = new OpenField(Nine, 8);

        open.ClickChoice(5);
        open.ClickChoice(3, Keys.LeftShift);
        open.AssertChosen(2, 3, 4, 5, 8);
        open.ClickChoice(1, Keys.LeftControl, Keys.LeftShift);
        open.AssertChosen(3, 1, 2, 3, 4, 5, 8);
    }

    [TestMethod]
    public void ShiftClick_WithNothingFlippedSinceTheListOpened_IsAPlainClick()
    {
        var open = new OpenField(Nine);
        open.ClickChoice(1);
        open.Harness.Press(Keys.Escape);
        open.Harness.Click(open.Field);

        open.ClickChoice(5, Keys.LeftShift);

        open.AssertChosen(2, 1, 5);
    }

    [TestMethod]
    public void CtrlClick_FlipsOneChoice_AsAClickDoes()
    {
        var open = new OpenField(Nine, 2);

        open.ClickChoice(4, Keys.LeftControl);
        open.AssertChosen(1, 2, 4);
    }

    [TestMethod]
    public void Space_FlipsTheHighlightedChoice_AndStartsAShiftClicksRange()
    {
        var open = new OpenField(Nine);
        open.Harness.Press(Keys.Down);
        open.Harness.Press(Keys.Down);

        open.Harness.Press(Keys.Space);
        open.AssertChosen(1, 1);
        open.Harness.Press(Keys.Space);
        open.AssertChosen(2);
        open.Harness.Press(Keys.Enter);
        open.AssertChosen(3, 1);

        open.ClickChoice(3, Keys.LeftShift);
        open.AssertChosen(4, 1, 2, 3);
    }

    [TestMethod]
    public void SpaceDuringASearch_IsPartOfIt_AndFlipsNothing()
    {
        var open = new OpenField(["Wall", "Wall torch", "Water"]);

        open.Harness.Type("wall");
        Assert.AreEqual(0, open.List.HighlightedIndex);
        open.Harness.Press(Keys.Space);
        open.Harness.Type(" t");

        Assert.AreEqual(1, open.List.HighlightedIndex);
        open.AssertChosen(0);
    }

    [TestMethod]
    public void TypingALetterA_StillSearches()
    {
        var open = new OpenField(["Wall", "Arch", "Alcove"]);

        open.Harness.Press(Keys.A);
        open.Harness.Type("al");

        Assert.AreEqual(2, open.List.HighlightedIndex);
        open.AssertChosen(0);
    }

    [TestMethod]
    public void ShiftDown_ChecksTheRowLeftAndTheRowReached_WithThePointerRestingOnTheList()
    {
        var open = new OpenField(Nine);
        open.ClickChoice(1);

        open.Harness.Press(Keys.LeftShift, Keys.Down);
        open.AssertChosen(2, 1, 2);
        open.Harness.Press(Keys.LeftShift, Keys.Down);
        open.AssertChosen(3, 1, 2, 3);
        open.Harness.Press(Keys.LeftShift, Keys.Up);
        open.AssertChosen(3, 1, 2, 3);
        Assert.AreEqual(2, open.List.HighlightedIndex);
    }

    [TestMethod]
    public void ShiftArrows_StopAtTheEnds_AndChangeNothingThere()
    {
        var open = new OpenField(["One", "Two"]);

        open.Harness.Press(Keys.LeftShift, Keys.Down);
        open.AssertChosen(1, 0);
        open.Harness.Press(Keys.LeftShift, Keys.Up);
        Assert.AreEqual(0, open.List.HighlightedIndex);
        open.Harness.Press(Keys.LeftShift, Keys.Down);
        open.Harness.Press(Keys.LeftShift, Keys.Down);

        Assert.AreEqual(1, open.List.HighlightedIndex);
        open.AssertChosen(2, 0, 1);
    }

    [TestMethod]
    public void ShiftHomeAndEnd_CheckEveryRowOnTheWay_InOneChange()
    {
        var open = new OpenField(Nine);
        open.ClickChoice(5);

        open.Harness.Press(Keys.LeftShift, Keys.End);
        open.AssertChosen(2, 5, 6, 7, 8);
        open.Harness.Press(Keys.LeftShift, Keys.Home);
        open.AssertChosen(3, 0, 1, 2, 3, 4, 5, 6, 7, 8);
        Assert.AreEqual(0, open.List.HighlightedIndex);
    }

    [TestMethod]
    public void ShiftArrows_DoNotMoveWhereAShiftClickStarts()
    {
        var open = new OpenField(Nine);
        open.ClickChoice(1);
        open.Harness.Press(Keys.LeftShift, Keys.Down);

        open.ClickChoice(4, Keys.LeftShift);

        open.AssertChosen(3, 1, 2, 3, 4);
    }

    [TestMethod]
    public void CtrlA_ChecksEveryChoice_ThenUnchecksThemAll()
    {
        var open = new OpenField(Nine, 2, 6);

        open.Harness.Press(Keys.LeftControl, Keys.A);
        open.AssertChosen(1, 0, 1, 2, 3, 4, 5, 6, 7, 8);
        open.Harness.Press(Keys.LeftControl, Keys.A);
        open.AssertChosen(2);
    }

    [TestMethod]
    public void AGestureOverSeveral_PassesOverHeadingsAndDisabledOptions()
    {
        var harness = new ControlTestHarness();
        var owner = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(180, 24));
        var changes = new List<int[]>();
        harness.Dropdowns.OpenBelow(owner,
        [
            Checkbox("One"), Checkbox("Two", isEnabled: false), DropdownOption.Header("More"), Checkbox("Three"), Checkbox("Four"),
        ], checksChanged: indices => changes.Add([.. indices]));
        var list = harness.Dropdowns.Menu;

        harness.Click(list.OptionRows[0]!.Rectangle.Center);
        harness.Click(list.OptionRows[4]!.Rectangle.Center, Keys.LeftShift);
        CollectionAssert.AreEqual(new[] { 0, 3, 4 }, changes[^1]);

        harness.Press(Keys.LeftControl, Keys.A);
        Assert.IsEmpty(changes[^1], "Every option that can be checked was.");
        Assert.HasCount(3, changes);
    }

    [TestMethod]
    public void AListWhoseOptionsRunTheirOwn_HasOnlySpace()
    {
        var harness = new ControlTestHarness();
        var flips = new List<string>();
        DropdownOption Flips(string label) => new(label, null, Enabled: true, () => flips.Add(label)) { IsChecked = false };
        harness.Dropdowns.OpenBelow(harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(180, 24)), [Flips("One"), Flips("Two"), Flips("Three")]);
        var list = harness.Dropdowns.Menu;

        harness.Click(list.OptionRows[0]!.Rectangle.Center);
        harness.Click(list.OptionRows[2]!.Rectangle.Center, Keys.LeftShift);
        CollectionAssert.AreEqual(new[] { "One", "Three" }, flips);

        harness.Press(Keys.LeftControl, Keys.A);
        harness.Press(Keys.LeftShift, Keys.Up);
        Assert.HasCount(2, flips);
        Assert.AreEqual(1, list.HighlightedIndex);

        harness.Press(Keys.Space);
        CollectionAssert.AreEqual(new[] { "One", "Three", "Two" }, flips);
    }

    [TestMethod]
    public void AListOpenedAfterAMultiChoiceFields_HasNoneOfItsGestures()
    {
        var open = new OpenField(Nine);
        open.Harness.Press(Keys.Escape);
        open.Harness.Dropdowns.OpenAt(new Vector2(400, 300), [Checkbox("One"), Checkbox("Two")]);

        open.Harness.Press(Keys.LeftControl, Keys.A);

        Assert.IsTrue(open.List.OptionRows.All(row => row is Toggle { IsOn: false }));
        Assert.IsEmpty(open.Changes);
    }

    [TestMethod]
    public void InAFieldRow_ARangeIsOneCommit()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new MultiChoiceField(TestElementServices.For(harness.Pool, TestFonts.Shared), harness.Dropdowns));
        harness.Pool.RegisterFactory(() => new FieldRow(TestElementServices.For(harness.Pool, TestFonts.Shared)));
        var commits = new List<int[]>();
        var row = harness.AddRoot<FieldRow>(new Vector2(100, 100), new Vector2(500, 24), row => row.Configure(new FieldEditorDescription("Tags", FieldValueKind.MultiChoice) { Choices = [.. Nine], IsSet = true }, FieldValue.OfChoices([0])));
        row.Committed += value => commits.Add([.. value.ChoiceIndices!]);
        harness.Click(row.Editor);
        var list = harness.Dropdowns.Menu;

        harness.Click(list.OptionRows[2]!.Rectangle.Center);
        harness.Click(list.OptionRows[6]!.Rectangle.Center, Keys.LeftShift);

        Assert.HasCount(2, commits);
        CollectionAssert.AreEqual(new[] { 0, 2, 3, 4, 5, 6 }, commits[^1]);
    }

    private static DropdownOption Checkbox(string label, bool isEnabled = true) => new(label, null, isEnabled, static () => { }) { IsChecked = false };
}
