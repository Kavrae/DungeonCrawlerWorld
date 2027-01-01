using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Trees;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class TreeViewTests
{
    private const int Animals = 0;
    private const int Birds = 1;
    private const int Owl = 2;
    private const int Wren = 3;
    private const int Fish = 4;
    private const int Group = 5;
    private const int Moss = 6;

    private const int EveryRow = 7;

    private static readonly TreeChoiceNode[] Nodes =
    [
        new("Animals", ChoiceIndex: Animals) { Tooltip = "Moves by itself.", EndText = "7" },
        new("Birds", Animals, Birds),
        new("Owl", Birds, Owl),
        new("Wren", Birds, Wren),
        new("Fish", Animals, Fish),
        new("Group"),
        new("Moss", Group, Moss),
    ];

    private readonly List<string> _reports = [];

    private (ControlTestHarness Harness, TreeView Tree) BuildTree(bool allowsSeveral = true, int rowsShown = EveryRow, params int[] chosen)
    {
        var harness = new ControlTestHarness();
        harness.Pool.RegisterFactory(() => new TreeRow(TestElementServices.For(harness.Pool, TestFonts.Shared)));
        harness.Pool.RegisterFactory(() => new TreeView(TestElementServices.For(harness.Pool, TestFonts.Shared)));
        var tree = harness.AddRoot<TreeView>(
            new Vector2(100, 100),
            new Vector2(300, rowsShown * TreeView.DefaultRowHeight),
            view => view.Configure(Nodes, allowsSeveral, chosen, Color.Black),
            new ElementChromeOptions { ShowBorder = false, ShowTitle = false });
        tree.ChoicesChanged += choices => _reports.Add(string.Join(",", choices));
        harness.Frame();
        return (harness, tree);
    }

    private static Point MarkerOf(TreeRow row) => new(row.Rectangle.X + row.MarkerRectangle.Center.X, row.Rectangle.Center.Y);

    private static void AssertShown(TreeView tree, params int[] expected)
    {
        CollectionAssert.AreEqual(expected, tree.ShownNodes.ToArray());
        for (var position = 0; position < expected.Length; position++)
        {
            var row = tree.RowOf(expected[position]);
            Assert.IsTrue(row.IsVisible);
            Assert.AreEqual(tree.ContentRectangle.Y + position * (int)TreeView.DefaultRowHeight - (int)tree.ScrollOffset.Y, row.Rectangle.Y);
        }
    }

    private static void AssertFocused(ControlTestHarness harness, TreeView tree, int nodeIndex) =>
        Assert.AreSame(tree.RowOf(nodeIndex), harness.Input.FocusedElement);

    [TestMethod]
    public void Click_OnAMarker_ClosesAndOpensTheBranch_ChoosingNothing()
    {
        var (harness, tree) = BuildTree();

        harness.Click(MarkerOf(tree.RowOf(Birds)));
        AssertShown(tree, Animals, Birds, Fish, Group, Moss);

        harness.Click(MarkerOf(tree.RowOf(Birds)));
        AssertShown(tree, Animals, Birds, Owl, Wren, Fish, Group, Moss);
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void Click_OnAChild_TicksItAndDropsItsTickedParent_InOneReport()
    {
        var (harness, tree) = BuildTree(chosen: Birds);

        harness.Click(tree.RowOf(Owl).ChildElements.OfType<Label>().First().Rectangle.Center);

        CollectionAssert.AreEqual(new[] { "2" }, _reports);
        AssertFocused(harness, tree, Owl);
    }

    [TestMethod]
    public void Click_OnAParent_TicksItAndDropsEverythingTickedUnderIt_InOneReport()
    {
        var (harness, tree) = BuildTree(chosen: [Owl, Fish, Moss]);

        harness.Click(tree.RowOf(Animals));

        CollectionAssert.AreEqual(new[] { "0,6" }, _reports);
    }

    [TestMethod]
    public void Click_AnywhereOnAGroupingRow_ClosesIt_AndItHasNoCheckbox()
    {
        var (harness, tree) = BuildTree();

        harness.Click(tree.RowOf(Group));

        AssertShown(tree, Animals, Birds, Owl, Wren, Fish, Group);
        Assert.IsFalse(tree.RowOf(Group).HasCheckbox);
        Assert.IsTrue(tree.RowOf(Moss).HasCheckbox);
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void WithOneAllowed_AClickReplacesTheChoice_AndNoRowHasACheckbox()
    {
        var (harness, tree) = BuildTree(allowsSeveral: false, chosen: Owl);

        harness.Click(tree.RowOf(Animals));
        harness.Click(tree.RowOf(Animals));

        CollectionAssert.AreEqual(new[] { "0" }, _reports);
        Assert.IsFalse(Enumerable.Range(0, Nodes.Length).Any(index => tree.RowOf(index).HasCheckbox));
    }

    [TestMethod]
    [DataRow(Keys.Down, Birds, Owl)]
    [DataRow(Keys.Up, Birds, Animals)]
    [DataRow(Keys.Up, Animals, Animals)]
    [DataRow(Keys.End, Birds, Moss)]
    [DataRow(Keys.Home, Fish, Animals)]
    [DataRow(Keys.PageDown, Animals, Moss)]
    [DataRow(Keys.PageUp, Moss, Animals)]
    [DataRow(Keys.Right, Birds, Owl, DisplayName = "Right on an open branch enters it")]
    [DataRow(Keys.Right, Owl, Owl, DisplayName = "Right on a leaf stays")]
    [DataRow(Keys.Left, Wren, Birds, DisplayName = "Left on a leaf goes to its parent")]
    public void AKey_MovesFocus_ChoosingNothing(Keys key, int from, int expected)
    {
        var (harness, tree) = BuildTree(chosen: Owl);
        harness.Input.FocusElement(tree.RowOf(from));

        harness.Press(key);

        AssertFocused(harness, tree, expected);
        Assert.HasCount(Nodes.Length, tree.ShownNodes);
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void LeftThenRight_CloseAndOpenTheFocusedBranch_AndDownPassesOverWhatIsHidden()
    {
        var (harness, tree) = BuildTree();
        harness.Input.FocusElement(tree.RowOf(Birds));

        harness.Press(Keys.Left);
        AssertShown(tree, Animals, Birds, Fish, Group, Moss);
        AssertFocused(harness, tree, Birds);

        harness.Press(Keys.Down);
        AssertFocused(harness, tree, Fish);

        harness.Press(Keys.Up);
        harness.Press(Keys.Right);
        AssertShown(tree, Animals, Birds, Owl, Wren, Fish, Group, Moss);
        AssertFocused(harness, tree, Birds);
    }

    [TestMethod]
    [DataRow(Keys.Space)]
    [DataRow(Keys.Enter)]
    public void SpaceAndEnter_TickAndUntick_AndCloseAGroupingRow(Keys key)
    {
        var (harness, tree) = BuildTree();
        harness.Input.FocusElement(tree.RowOf(Owl));
        harness.Press(key);
        harness.Press(key);
        CollectionAssert.AreEqual(new[] { "2", string.Empty }, _reports);

        harness.Input.FocusElement(tree.RowOf(Group));
        harness.Press(key);

        AssertShown(tree, Animals, Birds, Owl, Wren, Fish, Group);
    }

    [TestMethod]
    public void Typing_FocusesTheRowWhoseLabelStartsWithIt()
    {
        var (harness, tree) = BuildTree();
        harness.Input.FocusElement(tree.RowOf(Animals));

        harness.Type("mo");

        AssertFocused(harness, tree, Moss);
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void ClosingABranchHoldingFocus_MovesFocusToItsHeading()
    {
        var (harness, tree) = BuildTree();
        harness.Input.FocusElement(tree.RowOf(Animals));
        harness.Press(Keys.Down);
        harness.Press(Keys.Down);
        AssertFocused(harness, tree, Owl);

        tree.ToggleOpen(Animals);
        harness.Frame();

        AssertFocused(harness, tree, Animals);
    }

    [TestMethod]
    public void SetSearchText_ShowsMatchesUnderTheirAncestors_AndClearingItRestoresTheTree()
    {
        var (harness, tree) = BuildTree();
        harness.Click(MarkerOf(tree.RowOf(Animals)));

        tree.SetSearchText("wren");
        AssertShown(tree, Animals, Birds, Wren);

        tree.SetSearchText(string.Empty);
        AssertShown(tree, Animals, Group, Moss);
    }

    [TestMethod]
    public void Tab_StopsOnceOnTheTree_AtTheFirstChosenRow_ThenWhereItWasLeft()
    {
        var (harness, tree) = BuildTree(chosen: [Wren, Moss]);
        CollectionAssert.AreEqual(new[] { tree.RowOf(Wren) }, TabStopsOf(tree));

        harness.Input.FocusElement(tree);
        AssertFocused(harness, tree, Wren);

        harness.Press(Keys.Down);
        CollectionAssert.AreEqual(new[] { tree.RowOf(Fish) }, TabStopsOf(tree));
    }

    [TestMethod]
    public void ATreeTooTall_Scrolls_FitsItsRowsBesideTheBar_AndKeepsTheFocusedRowInView()
    {
        var (harness, tree) = BuildTree(rowsShown: 3);
        Assert.IsTrue(tree.ShowVerticalScrollbar);
        Assert.AreEqual(tree.ContentSize.X, tree.RowOf(Animals).CurrentSize.X);

        harness.Input.FocusElement(tree.RowOf(Animals));
        harness.Press(Keys.End);

        Assert.AreEqual(tree.ContentRectangle.Bottom, tree.RowOf(Moss).Rectangle.Bottom);

        harness.Click(MarkerOf(tree.RowOf(Group)));
        harness.Press(Keys.Home);
        harness.Press(Keys.Left);

        AssertShown(tree, Animals, Group);
        Assert.IsFalse(tree.ShowVerticalScrollbar);
        Assert.AreEqual(tree.ContentSize.X, tree.RowOf(Animals).CurrentSize.X);
    }

    [TestMethod]
    public void ScrolledByPartOfAPixel_TheFocusBorderStaysAroundTheCheckbox()
    {
        var (_, tree) = BuildTree(rowsShown: 3);

        tree.ScrollBy(new Vector2(0, 10.25f));

        var row = tree.RowOf(tree.ShownNodes[1]);
        var mark = row.MarkRectangle();
        var drawnAt = row.ContentDrawOrigin + new Vector2(mark.X, mark.Y);
        var border = row.FocusBorderRectangle!.Value;
        Assert.AreEqual(10.25f, tree.ScrollOffset.Y);
        var gap = (border.Width - mark.Width) / 2;
        Assert.IsGreaterThan(0, gap);
        Assert.AreEqual(drawnAt - new Vector2(gap, gap), new Vector2(border.X, border.Y));
        Assert.AreEqual((mark.Width + gap * 2, mark.Height + gap * 2), (border.Width, border.Height));
    }

    [TestMethod]
    public void EndText_StandsClearOfTheScrollbar()
    {
        var (_, tree) = BuildTree(rowsShown: 3);

        var endLabel = tree.RowOf(Animals).ChildElements.OfType<Label>().Last();

        Assert.AreEqual("7", endLabel.Text);
        Assert.IsLessThan(tree.VerticalScrollbarTrackRectangle.Left, endLabel.Rectangle.Right);
    }

    [TestMethod]
    public void AChosenRowBelowTheFold_IsInViewFromTheStart()
    {
        var (_, tree) = BuildTree(rowsShown: 3, chosen: Moss);

        Assert.IsTrue(tree.ContentRectangle.Contains(tree.RowOf(Moss).Rectangle));
    }

    [TestMethod]
    public void SetChosen_ShowsTheChoices_RaisingNothing()
    {
        var (_, tree) = BuildTree();

        tree.SetChosen([Owl]);

        CollectionAssert.AreEqual(new[] { Owl }, tree.Chosen.ToArray());
        Assert.IsEmpty(_reports);
    }

    private static List<Element> TabStopsOf(TreeView tree)
    {
        var tabStops = new List<Element>();
        tree.CollectTabStops(tabStops);
        return tabStops;
    }
}
