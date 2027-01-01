using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Filtering;
using UIEngine.UI.Trees;

namespace Cadence.Tests.UIEngine;

/// <summary>A filter group chosen in a tree: its counts, and the popup its menu row opens under the button.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ListFilterTreeTests
{
    private const int Animals = 0;
    private const int Birds = 1;
    private const int Owl = 2;
    private const int Fish = 3;
    private const int Moss = 4;

    private const int TreeRowInMenu = 1;

    private readonly record struct Thing(string Path, bool IsLarge, string? SecondPath = null)
    {
        public bool IsIn(string path) => IsUnder(Path, path) || (SecondPath is not null && IsUnder(SecondPath, path));

        private static bool IsUnder(string path, string ancestor) => path == ancestor || path.StartsWith(ancestor + ".", StringComparison.Ordinal);
    }

    private static readonly Thing[] Things =
    [
        new("Animals.Birds.Owl", IsLarge: false),
        new("Animals.Birds", IsLarge: true),
        new("Animals.Birds.Owl", IsLarge: true, SecondPath: "Moss"),
        new("Moss", IsLarge: false),
    ];

    private static readonly string[] Paths = ["Animals", "Animals.Birds", "Animals.Birds.Owl", "Animals.Fish", "Moss"];

    private static readonly TreeChoiceNode[] Nodes =
    [
        new("Animals", ChoiceIndex: Animals),
        new("Birds", Animals, Birds),
        new("Owl", Birds, Owl),
        new("Fish", Animals, Fish),
        new("Moss", ChoiceIndex: Moss),
    ];

    private static ListFilter<Thing> NewFilter(ListFilterGroupMatch match = ListFilterGroupMatch.AllOf) => new(
    [
        new ListFilterGroup<Thing>("show", "Show only", ListFilterGroupMatch.AllOf, [new ListFilterChoice<Thing>("show:large", "Large", static thing => thing.IsLarge)]),
        new ListFilterGroup<Thing>("in", "In: all of", match, [.. Paths.Select(static path => new ListFilterChoice<Thing>($"in:{path}", path, thing => thing.IsIn(path)))])
        {
            Tree = new ListFilterGroupTree("In...", Nodes),
        },
    ]);

    private static (ControlTestHarness Harness, ListFilterButton Button) BuildButton(ListFilter<Thing> filter, IReadOnlyList<Thing>? things = null)
    {
        var harness = new ControlTestHarness();
        var services = TestElementServices.For(harness.Pool, TestFonts.Shared);
        harness.Pool.RegisterFactory(() => new TreeRow(services));
        harness.Pool.RegisterFactory(() => new TreeView(services));
        harness.Pool.RegisterFactory(() => new TreeChoicePopup(services));
        var button = harness.AddRoot<ListFilterButton>(new Vector2(100, 100), new Vector2(90, 24), control => control.Configure(new ListFilterMenuSource<Thing>(filter, () => things ?? Things)));
        return (harness, button);
    }

    private static PressableElement MenuRow(ControlTestHarness harness, int row) => harness.Dropdowns.Menu.OptionRows.OfType<PressableElement>().ElementAt(row);

    private static TreeChoicePopup OpenTree(ControlTestHarness harness, ListFilterButton button)
    {
        harness.Click(button);
        harness.Click(MenuRow(harness, TreeRowInMenu));
        harness.Frame();
        Assert.IsNotNull(button.TreePopup);
        return button.TreePopup;
    }

    private static string CountOf(TreeChoicePopup popup, int node) => popup.Tree.RowOf(node).ChildElements.OfType<Label>().Last().Text;

    private static string[] CountsOf(TreeChoicePopup popup) => [.. Enumerable.Range(0, Nodes.Length).Select(node => CountOf(popup, node))];

    [TestMethod]
    [DataRow(ListFilterGroupMatch.AllOf, 1)]
    [DataRow(ListFilterGroupMatch.AnyOf, 4)]
    public void CountingAGroupAsIfChecked_IsWhatCheckingItLeaves(ListFilterGroupMatch match, int expected)
    {
        var filter = NewFilter(match);

        Assert.AreEqual(expected, filter.CountMatchingIfGroupChecked(1, [Birds, Moss], Things));
        Assert.AreEqual(Things.Length, filter.CountMatchingIfGroupChecked(1, [], Things));

        filter.SetCheckedIn(1, [Birds, Moss]);
        Assert.AreEqual(expected, filter.CountMatching(Things));
    }

    [TestMethod]
    public void CountingAGroupAsIfChecked_KeepsEveryOtherGroup_AndIgnoresWhatTheGroupHasNow()
    {
        var filter = NewFilter();
        filter.Selection.SetCheckedIds(["show:large", "in:Moss"]);

        Assert.AreEqual(2, filter.CountMatchingIfGroupChecked(1, [Birds], Things));
    }

    [TestMethod]
    public void CheckingWithinAGroup_IsOneChange_AndLeavesTheOthers()
    {
        var filter = NewFilter();
        filter.Selection.SetCheckedIds(["show:large", "in:Animals"]);
        var changes = 0;
        filter.Selection.Changed += _ => changes++;

        filter.SetCheckedIn(1, [Owl, Moss]);
        filter.SetCheckedIn(1, [Owl, Moss]);

        CollectionAssert.AreEqual(new[] { "show:large", "in:Animals.Birds.Owl", "in:Moss" }, filter.Selection.CheckedIds().ToArray());
        CollectionAssert.AreEqual(new[] { Owl, Moss }, filter.CheckedIn(1).ToArray());
        Assert.AreEqual(1, changes);
    }

    [TestMethod]
    public void TheMenu_HasOneRowForTheGroup_WhichOpensTheTreeUnderTheButton()
    {
        var (harness, button) = BuildButton(NewFilter());
        harness.Click(button);
        CollectionAssert.AreEqual(new[] { "Show only", "In: all of" }, MenuRows.HeadingsOf(harness.Dropdowns.Menu).ToArray());
        Assert.AreEqual("In...", MenuRows.LabelOf(MenuRow(harness, TreeRowInMenu)));
        Assert.AreEqual(ListFilterButton.ClearFiltersLabel, MenuRows.LabelOf(MenuRow(harness, TreeRowInMenu + 1)));

        harness.Click(MenuRow(harness, TreeRowInMenu));
        harness.Frame();

        Assert.IsFalse(button.IsMenuOpen);
        Assert.AreEqual(button.Rectangle.Bottom, button.TreePopup!.Rectangle.Top);
        Assert.AreSame(button.TreePopup.SearchBox, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void TheTree_OpensAndTicksFromTheKeyboard_AndEscapeGoesBackToTheButton()
    {
        var filter = NewFilter();
        var (harness, button) = BuildButton(filter);
        harness.Input.FocusElement(button);
        harness.Press(Keys.Space);
        harness.Press(Keys.Down);
        harness.Press(Keys.Down);
        harness.Press(Keys.Enter);
        harness.Frame();
        Assert.IsNotNull(button.TreePopup);
        Assert.IsTrue(filter.Selection.IsEmpty);

        harness.Press(Keys.Down);
        harness.Press(Keys.Space);
        Assert.AreEqual("in:Animals", filter.Selection.CheckedIds().Single());

        harness.Press(Keys.Escape);
        Assert.IsNull(button.TreePopup);
        Assert.IsTrue(button.IsFocused);
    }

    [TestMethod]
    public void EachRow_CountsWhatTickingItWouldLeave_AfterDroppingItsBranch()
    {
        var filter = NewFilter();
        var (harness, button) = BuildButton(filter);
        var popup = OpenTree(harness, button);
        CollectionAssert.AreEqual(new[] { "3", "3", "2", "0", "2" }, CountsOf(popup));

        harness.Click(popup.Tree.RowOf(Owl));
        CollectionAssert.AreEqual(new[] { "3", "3", "", "0", "1" }, CountsOf(popup), "Birds would replace Owl; Moss would join it.");

        harness.Click(popup.Tree.RowOf(Birds));
        CollectionAssert.AreEqual(new[] { "in:Animals.Birds" }, filter.Selection.CheckedIds().ToArray());
        CollectionAssert.AreEqual(new[] { "3", "", "2", "0", "1" }, CountsOf(popup));
        Assert.AreSame(popup, button.TreePopup);
        Assert.AreEqual(ListFilterButton.LabelFor(ListFilterButton.DefaultLabel, 1), button.DrawnLabel);
    }

    [TestMethod]
    public void ARowThatWouldLeaveNothing_CantBeTicked_ButATickedOneCanBeDropped()
    {
        var filter = NewFilter();
        filter.Selection.SetCheckedIds(["in:Moss"]);
        var (harness, button) = BuildButton(filter, things: []);
        var popup = OpenTree(harness, button);
        Assert.IsTrue(popup.Tree.RowOf(Fish).IsDimmed);
        Assert.IsFalse(popup.Tree.RowOf(Moss).IsDimmed);

        harness.Click(popup.Tree.RowOf(Fish));
        harness.Press(Keys.Space);
        Assert.AreEqual("in:Moss", filter.Selection.CheckedIds().Single());

        harness.Click(popup.Tree.RowOf(Moss));
        Assert.IsTrue(filter.Selection.IsEmpty);
        Assert.IsTrue(popup.Tree.RowOf(Moss).IsDimmed);
    }

    [TestMethod]
    public void ItemsThatChange_AreCountedAgain_AndASelectionChangedElsewhereIsShown()
    {
        var things = new List<Thing>(Things);
        var filter = NewFilter();
        var (harness, button) = BuildButton(filter, things);
        var popup = OpenTree(harness, button);

        things.Add(new Thing("Animals.Fish", IsLarge: true));
        button.RefreshMenu();
        Assert.AreEqual("1", CountOf(popup, Fish));
        Assert.IsFalse(popup.Tree.RowOf(Fish).IsDimmed);

        filter.Selection.SetCheckedIds(["show:large", "in:Moss"]);
        CollectionAssert.AreEqual(new[] { Moss }, popup.Tree.Chosen.ToArray());
        Assert.AreEqual("1", CountOf(popup, Owl));
    }

    [TestMethod]
    public void ClosingTheButton_ClosesTheTree()
    {
        var (harness, button) = BuildButton(NewFilter());
        OpenTree(harness, button);

        harness.Layers.Remove(UiLayer.DynamicHud, button);
        harness.Pool.CloseElement(button);

        Assert.IsNull(button.TreePopup);
        Assert.IsFalse(harness.Layers[UiLayer.DynamicHud].OfType<TreeChoicePopup>().Any());
        Assert.IsNull(harness.Layers.TopmostLightDismiss);
    }
}
