using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class RadioGroupTests
{
    private const int DisabledIndex = 1;

    private static ControlTestHarness BuildHarness()
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new RadioButton(TestElementServices.For(harness.Pool)));
        harness.Pool.RegisterFactory(() => new RadioGroup(TestElementServices.For(harness.Pool)));
        return harness;
    }

    private static RadioGroup AddGroup(ControlTestHarness harness, int selectedIndex, params bool[] enabledOptions)
    {
        var options = enabledOptions.Select((isEnabled, index) => new RadioOption($"Option {index}", Enabled: isEnabled)).ToArray();
        var group = harness.AddRoot<RadioGroup>(
            new Vector2(100, 100),
            new Vector2(200, RadioGroup.HeightFor(options.Length)),
            group => group.Configure(options, selectedIndex, Color.Black, Color.Gold, Color.Gray),
            new ElementChromeOptions { ShowBorder = false, ShowTitle = false });
        harness.Frame();
        return group;
    }

    private static (ControlTestHarness Harness, RadioGroup Group, List<int> Choices) BuildGroup(int selectedIndex, params bool[] enabledOptions)
    {
        var harness = BuildHarness();
        var group = AddGroup(harness, selectedIndex, enabledOptions);
        var choices = new List<int>();
        group.SelectionChanged += choices.Add;
        return (harness, group, choices);
    }

    private static int[] ChosenIndices(RadioGroup group) =>
        [.. Enumerable.Range(0, group.OptionCount).Where(index => group.OptionButton(index).IsChosen)];

    private static Point CircleOf(RadioButton button)
    {
        var mark = button.MarkRectangle();
        return new Point(button.Rectangle.X + mark.Center.X, button.Rectangle.Y + mark.Center.Y);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Click_OnTheCircleOrTheLabel_ChoosesThatOptionAlone_AndRaisesOnce(bool onCircle)
    {
        var (harness, group, choices) = BuildGroup(0, true, true, true);
        var button = group.OptionButton(2);

        harness.Click(onCircle ? CircleOf(button) : button.ChildElements.OfType<Label>().Single().Rectangle.Center);

        CollectionAssert.AreEqual(new[] { 2 }, ChosenIndices(group));
        CollectionAssert.AreEqual(new[] { 2 }, choices);
        Assert.AreSame(button, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void Click_OnTheChosenOption_KeepsItAndRaisesNothing()
    {
        var (harness, group, choices) = BuildGroup(1, true, true);

        harness.Click(group.OptionButton(1));

        CollectionAssert.AreEqual(new[] { 1 }, ChosenIndices(group));
        Assert.IsEmpty(choices);
    }

    [TestMethod]
    public void Click_OnTheChosenOption_RaisesChosenAgain_AndOnAnotherDoesNot()
    {
        var (harness, group, _) = BuildGroup(selectedIndex: 0, true, true);
        var chosenAgain = new List<int>();
        group.ChosenAgain += chosenAgain.Add;

        harness.Click(group.OptionButton(1));
        Assert.IsEmpty(chosenAgain);
        harness.Click(group.OptionButton(1));

        CollectionAssert.AreEqual(new[] { 1 }, chosenAgain);
    }

    [TestMethod]
    public void Click_OnADisabledOption_DoesNothing()
    {
        var (harness, group, choices) = BuildGroup(0, true, false, true);

        harness.Click(group.OptionButton(DisabledIndex));

        Assert.AreEqual(0, group.SelectedIndex);
        Assert.IsEmpty(choices);
    }

    [TestMethod]
    public void SetSelectedIndex_ShowsTheOption_RaisingNothing()
    {
        var (_, group, choices) = BuildGroup(0, true, true);

        group.SetSelectedIndex(1);

        CollectionAssert.AreEqual(new[] { 1 }, ChosenIndices(group));
        Assert.IsEmpty(choices);
    }

    [TestMethod]
    [DataRow(Keys.Down, 2)]
    [DataRow(Keys.Right, 2)]
    [DataRow(Keys.Up, 3)]
    [DataRow(Keys.Left, 3)]
    public void Arrow_ChoosesAndFocusesTheNextEnabledOption_Wrapping(Keys key, int expectedIndex)
    {
        var (harness, group, choices) = BuildGroup(0, true, false, true, true);
        harness.Input.FocusElement(group.OptionButton(0));

        harness.Press(key);

        Assert.AreEqual(expectedIndex, group.SelectedIndex);
        Assert.AreSame(group.OptionButton(expectedIndex), harness.Input.FocusedElement);
        CollectionAssert.AreEqual(new[] { expectedIndex }, choices);
    }

    [TestMethod]
    public void Arrow_WithNoOtherEnabledOption_ChangesNothing()
    {
        var (harness, group, choices) = BuildGroup(0, true, false);
        harness.Input.FocusElement(group.OptionButton(0));

        harness.Press(Keys.Down);

        Assert.AreEqual(0, group.SelectedIndex);
        Assert.AreSame(group.OptionButton(0), harness.Input.FocusedElement);
        Assert.IsEmpty(choices);
    }

    [TestMethod]
    public void TabStop_IsTheChosenOptionAlone_AndFollowsIt()
    {
        var (_, group, _) = BuildGroup(1, true, true, true);
        CollectionAssert.AreEqual(new[] { group.OptionButton(1) }, TabStopsOf(group));

        group.SetSelectedIndex(2);
        CollectionAssert.AreEqual(new[] { group.OptionButton(2) }, TabStopsOf(group));
    }

    [TestMethod]
    public void TabStop_WithTheChosenOptionDisabled_IsTheFirstEnabledOne()
    {
        var (_, group, _) = BuildGroup(DisabledIndex, true, false, true);

        CollectionAssert.AreEqual(new[] { group.OptionButton(0) }, TabStopsOf(group));
    }

    private static List<Element> TabStopsOf(RadioGroup group)
    {
        var tabStops = new List<Element>();
        group.CollectTabStops(tabStops);
        return tabStops;
    }

    [TestMethod]
    public void Tab_FromAnOptionTheOwnerMovedTheChoiceAwayFrom_LeavesTheGroup()
    {
        var harness = BuildHarness();
        var window = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 300));
        var group = AddChildGroup(harness, window, 0);
        var groupAfter = AddChildGroup(harness, window, 100);
        harness.Frame();
        harness.Click(group.OptionButton(1));
        group.SetSelectedIndex(0);

        harness.Press(Keys.Tab);

        Assert.AreSame(groupAfter.OptionButton(0), harness.Input.FocusedElement);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Tab_FromAnOptionTheOwnerMovedTheChoicePast_LeavesTheGroup(bool backwards)
    {
        var harness = BuildHarness();
        var window = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 300));
        var groupBefore = AddChildGroup(harness, window, 0);
        var group = AddChildGroup(harness, window, 100);
        var groupAfter = AddChildGroup(harness, window, 200);
        harness.Frame();
        var focusedIndex = backwards ? 1 : 0;
        harness.Click(group.OptionButton(focusedIndex));
        group.SetSelectedIndex(1 - focusedIndex);

        harness.Press(backwards ? [Keys.LeftShift, Keys.Tab] : [Keys.Tab]);

        Assert.AreSame((backwards ? groupBefore : groupAfter).OptionButton(0), harness.Input.FocusedElement);
    }

    [TestMethod]
    public void FocusingTheGroup_FocusesItsChosenOption()
    {
        var (harness, group, _) = BuildGroup(3, false, true, true, true);

        harness.Input.FocusElement(group);

        Assert.AreSame(group.OptionButton(3), harness.Input.FocusedElement);
    }

    [TestMethod]
    public void FocusingTheGroup_WithTheChosenOptionDisabled_FocusesTheFirstEnabledOne()
    {
        var (harness, group, _) = BuildGroup(0, false, true, true);

        harness.Input.FocusElement(group);

        Assert.AreSame(group.OptionButton(1), harness.Input.FocusedElement);
    }

    [TestMethod]
    public void FocusingTheGroup_WithEveryOptionDisabled_FocusesNoOption()
    {
        var (harness, group, _) = BuildGroup(0, false, false);

        harness.Input.FocusElement(group);

        Assert.AreSame(group, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void FocusingAWindowThatStartsWithAGroup_FocusesTheChosenOption()
    {
        var harness = BuildHarness();
        var window = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 300));
        var group = AddChildGroup(harness, window, 0);
        group.SetSelectedIndex(1);

        harness.Input.FocusElement(window);

        Assert.AreSame(group.OptionButton(1), harness.Input.FocusedElement);
    }

    [TestMethod]
    public void Space_OnAFocusedOptionThatIsNotChosen_ChoosesIt()
    {
        var (harness, group, choices) = BuildGroup(0, true, true);
        harness.Input.FocusElement(group.OptionButton(1));

        harness.Press(Keys.Space);

        Assert.AreEqual(1, group.SelectedIndex);
        CollectionAssert.AreEqual(new[] { 1 }, choices);
    }

    private static RadioGroup AddChildGroup(ControlTestHarness harness, Window window, float y)
    {
        var group = harness.Pool.CreateElement<RadioGroup>(window, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, y), Size = new Vector2(200, RadioGroup.HeightFor(2)), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false },
        });
        group.Configure([new RadioOption("First"), new RadioOption("Second")], 0, Color.Black, Color.Gold, Color.Gray);
        window.AddChild(group);
        return group;
    }

    [TestMethod]
    [DataRow(-1)]
    [DataRow(2)]
    public void AnIndexThatNamesNoOption_IsRefused(int index)
    {
        var (harness, group, _) = BuildGroup(0, true, true);

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => group.SetSelectedIndex(index));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AddGroup(harness, index, true, true));
    }

    [TestMethod]
    public void NoOptions_IsRefused()
    {
        var harness = BuildHarness();

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => AddGroup(harness, 0));
    }

    [TestMethod]
    public void AGroupReusedFromThePool_StartsAsConfiguredAgain()
    {
        var (harness, group, choices) = BuildGroup(2, true, true, true);
        group.Close();
        harness.Frame();

        var reused = AddGroup(harness, 0, true, true);
        harness.Click(reused.OptionButton(1));

        Assert.AreEqual(2, reused.OptionCount);
        CollectionAssert.AreEqual(new[] { 1 }, ChosenIndices(reused));
        Assert.IsEmpty(choices);
    }
}
