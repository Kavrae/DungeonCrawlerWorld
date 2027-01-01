using UIEngine.UI.Trees;

namespace Cadence.Tests.UIEngine;

[TestClass]
public sealed class TreeChoicesTests
{
    private const int Animals = 0;
    private const int Birds = 1;
    private const int Owl = 2;
    private const int Wren = 3;
    private const int Fish = 4;
    private const int Group = 5;
    private const int Moss = 6;

    /// <summary>Every node is its own choice, but for Group, which only groups.</summary>
    private static readonly TreeChoiceNode[] Nodes =
    [
        new("Animals", ChoiceIndex: Animals),
        new("Birds", Animals, Birds),
        new("Owl", Birds, Owl) { FullName = "Animals.Birds.Owl" },
        new("Wren", Birds, Wren) { FullName = "Animals.Birds.Wren" },
        new("Fish", Animals, Fish),
        new("Group"),
        new("Moss", Group, Moss),
    ];

    private static TreeChoices Several(params int[] chosen) => new(Nodes, allowsSeveral: true, chosen);

    private static int[] ShownIn(TreeChoices choices) => [.. Enumerable.Range(0, Nodes.Length).Where(choices.IsShown)];

    private static void AssertChosen(TreeChoices choices, params int[] expected) => CollectionAssert.AreEqual(expected, choices.Chosen.ToArray());

    [TestMethod]
    public void NewTree_ShowsEveryNodeOpen()
    {
        var choices = Several();

        CollectionAssert.AreEqual(Enumerable.Range(0, Nodes.Length).ToArray(), ShownIn(choices));
        Assert.IsTrue(choices.IsOpen(Animals));
        Assert.IsFalse(choices.HasChildren(Owl));
        Assert.AreEqual(2, choices.DepthOf(Owl));
    }

    [TestMethod]
    public void Nodes_NotListedDepthFirst_Throw()
    {
        TreeChoiceNode[] nodes = [new("A"), new("B"), new("Under A", 0)];

        Assert.ThrowsExactly<ArgumentException>(() => new TreeChoices(nodes, allowsSeveral: true, []));
    }

    [TestMethod]
    public void SetOpen_Closed_HidesEverythingUnderIt_AndKeepsWhatWasClosedInside()
    {
        var choices = Several();
        choices.SetOpen(Birds, false);
        choices.SetOpen(Animals, false);

        CollectionAssert.AreEqual(new[] { Animals, Group, Moss }, ShownIn(choices));

        choices.SetOpen(Animals, true);

        CollectionAssert.AreEqual(new[] { Animals, Birds, Fish, Group, Moss }, ShownIn(choices));
    }

    [TestMethod]
    public void Choose_AChild_DropsEveryChosenAncestor_AndLeavesTheRest()
    {
        var choices = Several(Animals, Birds, Moss);

        Assert.IsTrue(choices.Choose(Owl));

        AssertChosen(choices, Owl, Moss);
    }

    [TestMethod]
    public void Choose_AParent_DropsEverythingChosenUnderIt_HoweverDeep_AndLeavesTheRest()
    {
        var choices = Several(Owl, Wren, Fish, Moss);

        Assert.IsTrue(choices.Choose(Animals));

        AssertChosen(choices, Animals, Moss);
    }

    [TestMethod]
    public void Choose_AParent_LeavesItsSiblingsAndItsOwnParentsOtherChildren()
    {
        var choices = Several(Owl, Fish);

        choices.Choose(Birds);

        AssertChosen(choices, Birds, Fish);
    }

    [TestMethod]
    public void Choose_AChosenNode_DropsIt_AndChoosesNothingElse()
    {
        var choices = Several(Owl);

        Assert.IsTrue(choices.Choose(Owl));

        AssertChosen(choices);
    }

    [TestMethod]
    [DataRow(Birds, Owl)]
    [DataRow(Owl, Birds)]
    public void AHeldParentAndChild_AreBothKept_AndEitherCanBeDropped(int dropped, int kept)
    {
        var choices = Several(Birds, Owl);

        AssertChosen(choices, Birds, Owl);
        Assert.IsTrue(choices.Choose(dropped));

        AssertChosen(choices, kept);
    }

    [TestMethod]
    public void Choose_KeepsAChosenChoiceNoNodeStandsFor()
    {
        var choices = Several(99);

        choices.Choose(Owl);

        AssertChosen(choices, Owl, 99);
    }

    [TestMethod]
    public void Choose_AGroupingNode_DoesNothing()
    {
        var choices = Several();

        Assert.IsFalse(choices.Choose(Group));
        AssertChosen(choices);
    }

    [TestMethod]
    public void Choose_WithOneAllowed_ReplacesTheOneBefore_EvenItsChild()
    {
        var choices = new TreeChoices(Nodes, allowsSeveral: false, [Owl]);

        Assert.IsTrue(choices.Choose(Animals));
        Assert.IsFalse(choices.Choose(Animals));

        AssertChosen(choices, Animals);
    }

    [TestMethod]
    public void Search_ShowsMatchesAndTheirAncestors_ThroughClosedBranches_AndClosesThemAgainAfter()
    {
        var choices = Several();
        choices.SetOpen(Animals, false);

        choices.SetSearchText("oWL");
        CollectionAssert.AreEqual(new[] { Animals, Birds, Owl }, ShownIn(choices));

        choices.SetOpen(Birds, false);
        CollectionAssert.AreEqual(new[] { Animals, Birds }, ShownIn(choices));

        choices.SetSearchText(string.Empty);
        CollectionAssert.AreEqual(new[] { Animals, Group, Moss }, ShownIn(choices));
        choices.SetOpen(Animals, true);
        Assert.IsTrue(choices.IsOpen(Birds), "Closing it during the search doesn't outlast the search.");
    }

    [TestMethod]
    public void Search_LeavingNothingUnderANode_GivesItNoBranch()
    {
        var choices = Several();

        choices.SetSearchText("Fish");

        Assert.IsTrue(choices.IsOpen(Animals));
        Assert.IsFalse(choices.IsShown(Birds));

        choices.SetSearchText("Group");

        Assert.IsTrue(choices.IsShown(Group));
        Assert.IsFalse(choices.HasChildren(Group));
    }
}
