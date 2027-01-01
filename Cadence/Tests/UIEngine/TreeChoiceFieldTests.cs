using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Fields;
using UIEngine.UI.Trees;

namespace Cadence.Tests.UIEngine;

/// <summary>A TreeChoiceField and the popup it opens, driven through the real input controller.</summary>
[TestClass]
[DoNotParallelize]
public sealed class TreeChoiceFieldTests
{
    private const int Animals = 0;
    private const int Birds = 1;
    private const int Owl = 2;
    private const int Moss = 3;

    private static readonly TreeChoiceNode[] Nodes =
    [
        new("Animals", ChoiceIndex: Animals),
        new("Birds", Animals, Birds) { FullName = "Animals.Birds" },
        new("Owl", Birds, Owl) { FullName = "Animals.Birds.Owl" },
        new("Moss", ChoiceIndex: Moss),
    ];

    private static readonly TreeChoiceNode[] ManyNodes = [.. Enumerable.Range(0, 60).Select(static index => new TreeChoiceNode($"Node {index}", ChoiceIndex: index))];

    private readonly List<string> _reports = [];

    private static ControlTestHarness BuildHarness()
    {
        var harness = new ControlTestHarness();
        var services = TestElementServices.For(harness.Pool, TestFonts.Shared);
        harness.Pool.RegisterFactory(() => new TreeRow(services));
        harness.Pool.RegisterFactory(() => new TreeView(services));
        harness.Pool.RegisterFactory(() => new TreeChoicePopup(services));
        harness.Pool.RegisterFactory(() => new TreeChoiceField(services, harness.Dropdowns));
        harness.Pool.RegisterFactory(() => new FieldRow(services));
        return harness;
    }

    private (ControlTestHarness Harness, TreeChoiceField Field) BuildField(bool allowsSeveral = true, float top = 100, IReadOnlyList<TreeChoiceNode>? nodes = null, params int[] chosen)
    {
        var harness = BuildHarness();
        var field = harness.AddRoot<TreeChoiceField>(new Vector2(100, top), new Vector2(200, 26), control => control.Configure(nodes ?? Nodes, allowsSeveral, chosen));
        field.ChoicesChanged += choices => _reports.Add(string.Join(",", choices));
        harness.Frame();
        return (harness, field);
    }

    private static TreeChoicePopup Open(ControlTestHarness harness, TreeChoiceField field)
    {
        harness.Click(field);
        Assert.IsNotNull(field.Popup);
        return field.Popup;
    }

    private static void AssertClosed(ControlTestHarness harness, TreeChoiceField field)
    {
        Assert.IsFalse(field.IsListOpen);
        Assert.IsFalse(harness.Layers[UiLayer.DynamicHud].OfType<TreeChoicePopup>().Any());
        Assert.IsNull(harness.Layers.TopmostLightDismiss);
    }

    private static string TextShownBy(Element field) => field.ChildElements.OfType<Label>().Single().Text;

    [TestMethod]
    public void Click_OpensThePopupUnderTheField_WithTheSearchBoxFocused_AndNothingDimmed()
    {
        var (harness, field) = BuildField(chosen: [Owl, Moss]);
        Assert.AreEqual("Animals.Birds.Owl, Moss", TextShownBy(field));

        var popup = Open(harness, field);

        Assert.AreEqual(field.Rectangle.Bottom, popup.Rectangle.Top);
        Assert.AreEqual(field.Rectangle.Left, popup.Rectangle.Left);
        Assert.AreSame(popup.SearchBox, harness.Input.FocusedElement);
        Assert.IsFalse(harness.Layers.IsMenuModeActive);
        Assert.IsFalse(popup.Tree.ShowVerticalScrollbar);
        CollectionAssert.AreEqual(new[] { Owl, Moss }, popup.Tree.Chosen.ToArray());
    }

    [TestMethod]
    [DataRow(Keys.Space)]
    [DataRow(Keys.Enter)]
    [DataRow(Keys.Down)]
    public void AKey_OpensThePopup_AndTypesNothingIntoIt(Keys key)
    {
        var (harness, field) = BuildField();
        harness.Input.FocusElement(field);

        harness.Input.OnTextInput(' ');
        harness.Press(key);

        Assert.AreEqual(string.Empty, field.Popup!.SearchBox.OriginalText);
        Assert.AreSame(field.Popup.SearchBox, harness.Input.FocusedElement);
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    [DataRow(1000f, true)]
    [DataRow(500f, false)]
    public void ALongTree_OpensOnTheSideWithRoom_NeverOverTheField_NorOffTheScreen(float top, bool opensAbove)
    {
        var (harness, field) = BuildField(top: top, nodes: ManyNodes);

        var popup = Open(harness, field);

        Assert.AreEqual(opensAbove ? field.Rectangle.Top : field.Rectangle.Bottom, opensAbove ? popup.Rectangle.Bottom : popup.Rectangle.Top);
        Assert.IsTrue(ControlTestHarness.ScreenBounds.Contains(popup.Rectangle));
        Assert.IsTrue(popup.Tree.ShowVerticalScrollbar);
        Assert.IsTrue(popup.ContentRectangle.Contains(popup.Tree.Rectangle));
    }

    [TestMethod]
    public void TickingSeveral_StaysOpen_ReportsEach_AndTheFieldFollows()
    {
        var (harness, field) = BuildField(chosen: Birds);
        var popup = Open(harness, field);

        harness.Click(popup.Tree.RowOf(Owl));
        harness.Click(popup.Tree.RowOf(Moss));

        CollectionAssert.AreEqual(new[] { "2", "2,3" }, _reports);
        Assert.AreEqual("Animals.Birds.Owl, Moss", TextShownBy(field));
        Assert.AreSame(popup, field.Popup);
    }

    [TestMethod]
    [DataRow(Owl, 1)]
    [DataRow(Moss, 0, DisplayName = "The one already chosen closes it too")]
    public void ChoosingOne_ClosesThePopup_AndTheFieldHasFocusAgain(int node, int reportCount)
    {
        var (harness, field) = BuildField(allowsSeveral: false, chosen: Moss);
        var popup = Open(harness, field);

        harness.Click(popup.Tree.RowOf(node));

        AssertClosed(harness, field);
        Assert.HasCount(reportCount, _reports);
        Assert.AreEqual(Nodes[node].FullName.Text, TextShownBy(field));
        Assert.AreSame(field, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void WithoutTheMouse_SearchDownSpaceEscape_TicksTheFirstMatch()
    {
        var (harness, field) = BuildField();
        harness.Input.FocusElement(field);
        harness.Press(Keys.Space);
        var popup = field.Popup!;

        harness.Type("owl");
        CollectionAssert.AreEqual(new[] { Animals, Birds, Owl }, popup.Tree.ShownNodes.ToArray());
        harness.Press(Keys.Down);
        Assert.AreSame(popup.Tree.RowOf(Owl), harness.Input.FocusedElement);
        harness.Press(Keys.Space);
        harness.Press(Keys.Escape);

        AssertClosed(harness, field);
        CollectionAssert.AreEqual(new[] { "2" }, _reports);
        Assert.AreSame(field, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void EnterInTheSearchBox_ChoosesNothing()
    {
        var (harness, field) = BuildField();
        var popup = Open(harness, field);

        harness.Type("owl");
        harness.Press(Keys.Enter);

        Assert.IsEmpty(_reports);
        Assert.AreSame(popup.SearchBox, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void ASearchFindingNothing_SaysSo_AndDownStaysInTheBox()
    {
        var (harness, field) = BuildField();
        var popup = Open(harness, field);
        var height = popup.CurrentSize.Y;

        harness.Type("zzz");
        harness.Press(Keys.Down);

        Assert.IsTrue(popup.ShowsNothingFound);
        Assert.AreSame(popup.SearchBox, harness.Input.FocusedElement);
        Assert.AreEqual(height, popup.CurrentSize.Y);

        popup.SearchBox.SetText(string.Empty);
        harness.Frame();

        Assert.IsFalse(popup.ShowsNothingFound);
        Assert.HasCount(Nodes.Length, popup.Tree.ShownNodes);
    }

    [TestMethod]
    public void Tab_MovesBetweenTheSearchBoxAndTheTree()
    {
        var (harness, field) = BuildField(chosen: Moss);
        var popup = Open(harness, field);

        harness.Press(Keys.Tab);
        Assert.AreSame(popup.Tree.RowOf(Moss), harness.Input.FocusedElement);

        harness.Press(Keys.Tab);
        Assert.AreSame(popup.SearchBox, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void APressOnTheField_ClosesThePopup_AndDoesNotOpenItAgain()
    {
        var (harness, field) = BuildField();
        Open(harness, field);

        harness.Click(field);
        harness.Frame();

        AssertClosed(harness, field);
        Assert.AreSame(field, harness.Input.FocusedElement);
    }

    [TestMethod]
    public void APressOutside_ClosesThePopup_AndGoesNoFurther()
    {
        var (harness, field) = BuildField();
        var button = harness.AddRoot<Button>(new Vector2(900, 100), new Vector2(80, 26));
        var clicks = 0;
        button.Clicked += _ => clicks++;
        Open(harness, field);

        harness.Click(button);

        AssertClosed(harness, field);
        Assert.AreEqual(0, clicks);
    }

    [TestMethod]
    public void TheFieldClosing_TakesItsPopupWithIt_AndKeysGoToNeither()
    {
        var (harness, field) = BuildField();
        Open(harness, field);
        harness.Press(Keys.Down);

        harness.Layers.Remove(UiLayer.DynamicHud, field);
        field.Close();
        harness.Press(Keys.Space);

        Assert.IsFalse(harness.Layers[UiLayer.DynamicHud].OfType<TreeChoicePopup>().Any());
        Assert.IsNull(harness.Layers.TopmostLightDismiss);
        Assert.IsNull(harness.Input.FocusedElement);
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void AFieldThatScrolls_TakesItsPopupAlong_AndOutOfSightClosesIt()
    {
        var harness = BuildHarness();
        var page = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(400, 300), chrome: new ElementChromeOptions { ShowTitle = false, CanUserScrollVertical = true });
        TreeChoiceField field = null!;
        foreach (var top in new[] { 100f, 1200f })
        {
            field = harness.Pool.CreateElement<TreeChoiceField>(page, new ElementOptions { Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, top), Size = new Vector2(200, 26), DisplayMode = ElementDisplayMode.Fixed } });
            field.Configure(Nodes, allowsSeveral: true, []);
            page.AddChild(field);
        }

        field = page.ChildElements.OfType<TreeChoiceField>().First();
        harness.Frame();
        var popup = Open(harness, field);

        page.ScrollBy(new Vector2(0, 40));
        harness.Frame();
        Assert.AreEqual(field.Rectangle.Bottom, popup.Rectangle.Top);

        page.ScrollBy(new Vector2(0, 400));
        harness.Frame();
        AssertClosed(harness, field);
    }

    [TestMethod]
    public void AScreenThatGrows_KeepsThePopupUnderItsFieldInTheNewRoom()
    {
        var (harness, field) = BuildField();
        var popup = Open(harness, field);
        var screen = ControlTestHarness.ScreenBounds;

        harness.Dropdowns.ScreenBoundsOverrideForTests = new Rectangle(0, 0, screen.Width * 2, screen.Height);
        field.SetRelativePosition(new Vector2(screen.Width + 100, 100));
        harness.Frame();

        Assert.AreEqual(field.Rectangle.Left, popup.Rectangle.Left);
        Assert.AreEqual(field.Rectangle.Bottom, popup.Rectangle.Top);
    }

    [TestMethod]
    public void AScreenThatShrinks_MovesThePopupInsideIt_ThoughItsFieldStays()
    {
        var (harness, field) = BuildField();
        var popup = Open(harness, field);
        var smaller = new Rectangle(0, 0, popup.Rectangle.Right - 50, ControlTestHarness.ScreenBounds.Height);

        harness.Dropdowns.ScreenBoundsOverrideForTests = smaller;
        harness.Frame();

        Assert.IsTrue(smaller.Contains(popup.Rectangle));
        Assert.AreEqual(field.Rectangle.Bottom, popup.Rectangle.Top);
    }

    [TestMethod]
    public void SetChosen_WhileOpen_ShowsInTheFieldAndThePopup_RaisingNothing()
    {
        var (harness, field) = BuildField();
        var popup = Open(harness, field);

        field.SetChosen([Birds]);

        Assert.AreEqual("Animals.Birds", TextShownBy(field));
        CollectionAssert.AreEqual(new[] { Birds }, popup.Tree.Chosen.ToArray());
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void ADisabledField_DoesNotOpen()
    {
        var (harness, field) = BuildField();
        field.Enabled = false;

        harness.Click(field);

        Assert.IsNull(field.Popup);
    }

    [TestMethod]
    [DataRow(FieldValueKind.MultiChoice)]
    [DataRow(FieldValueKind.SearchableChoice)]
    public void AFieldRowWithAChoiceTree_CommitsInItsOwnKindsShape(FieldValueKind kind)
    {
        var harness = BuildHarness();
        var committed = new List<FieldValue>();
        var description = new FieldEditorDescription("Tags", kind) { Choices = [.. Nodes.Select(static node => node.FullName)], ChoiceTree = Nodes };
        var row = harness.AddRoot<FieldRow>(new Vector2(100, 100), new Vector2(600, FieldRow.RowHeight), fieldRow => fieldRow.Configure(description, kind == FieldValueKind.MultiChoice ? FieldValue.OfChoices([Moss]) : FieldValue.OfChoice(Moss)));
        row.Committed += committed.Add;
        harness.Frame();
        var field = (TreeChoiceField)row.Editor;
        Assert.AreEqual("Moss", TextShownBy(field));

        harness.Click(Open(harness, field).Tree.RowOf(Owl));

        var value = committed.Single();
        if (kind == FieldValueKind.MultiChoice)
        {
            CollectionAssert.AreEqual(new[] { Owl, Moss }, value.ChoiceIndices!.ToArray());
        }
        else
        {
            Assert.AreEqual(FieldValue.OfChoice(Owl, "Animals.Birds.Owl"), value);
        }

        row.ShowValue(kind == FieldValueKind.MultiChoice ? FieldValue.OfChoices([Birds]) : FieldValue.OfChoice(Birds));
        if (kind == FieldValueKind.MultiChoice)
        {
            Assert.AreEqual("Animals.Birds", TextShownBy(field));
        }
    }
}
