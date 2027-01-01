using Microsoft.Xna.Framework;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Content;
using UIEngine.UI.Folders;
using Engine.Text;

namespace Cadence.Tests.UIEngine;

/// <summary>Items dragged between a list's folders with the mouse, through a real UiInputController.</summary>
[TestClass]
[DoNotParallelize]
public sealed class FolderedListDraggingTests
{
    private const float RowHeight = 24f;

    private sealed class Host : IListFolderEdits<string>
    {
        private readonly DirectListFolderEdits<string> _edits;

        public Host(params string[] items)
        {
            _edits = new DirectListFolderEdits<string>(Folders);
            Harness.Pool.RegisterFactory(() => new TextDivider(TestElementServices.For(Harness.Pool, TestFonts.Shared)));
            Window = CreateListWindow(new Vector2(100, 100));
            List = new FolderedList<string, string>(Harness.Pool, Window, Folders, static item => item, CreateRow);
            List.SetItems(items);
            Dragging = new FolderedListDragging<string, string>(List, Folders, this, static item => item,
                item => Selected.Contains(item) ? Selected : [item], static dragged => dragged.Count == 1 ? dragged[0] : $"{dragged.Count} items", SelectAsAHostDoes);
            Harness.Input.AddContentDropHandler(Dragging);
        }

        public ControlTestHarness Harness { get; } = new();

        public ListFolders<string> Folders { get; } = new();

        public Window Window { get; }

        public FolderedList<string, string> List { get; }

        public FolderedListDragging<string, string> Dragging { get; }

        public List<string> Selected { get; } = [];

        /// <summary>An item not selected is selected alone, which makes every row again, the one picked up included.</summary>
        private void SelectAsAHostDoes(string item)
        {
            if (!Selected.Contains(item))
            {
                Selected.Clear();
                Selected.Add(item);
                List.RefreshRows();
            }
        }

        public List<string> Clicks { get; } = [];

        public List<string> Moves { get; } = [];

        public Window CreateListWindow(Vector2 position)
        {
            var window = Harness.Pool.CreateElement<Window>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
                Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(300, 200), MaximumSize = new Vector2(300, 200), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserScrollVertical = true },
            });
            window.ContentPadding = Vector2.Zero;
            window.Initialize();
            Harness.Layers.Add(UiLayer.DynamicHud, window);
            return window;
        }

        public Element CreateRow(Element parent, string item, float width, float indent)
        {
            var row = Harness.Pool.CreateElement<Window>(parent, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Horizontal },
                Layout = new ElementLayoutOptions { Size = new Vector2(width, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            });
            row.AddChild(Harness.Pool.CreateElement<Label>(row, new ElementOptions
            {
                Layout = new ElementLayoutOptions { FillsRemaining = true },
                Text = new TextOptions { Text = item },
            }));
            row.Clicked += _ => Clicks.Add(item);
            return row;
        }

        public Guid Create(string name, IReadOnlyList<string> keys) => _edits.Create(name, keys);

        public void Rename(Guid folderId, string name) => _edits.Rename(folderId, name);

        public void Delete(Guid folderId) => _edits.Delete(folderId);

        public string? RefusedItem { get; set; }

        public FormattedText? MoveRefusal(IReadOnlyList<string> keys) => RefusedItem is { } refused && keys.Contains(refused) ? $"{refused} stays" : (FormattedText?)null;

        public void Move(IReadOnlyList<string> keys, Guid? folderId)
        {
            Moves.Add($"{string.Join(",", keys)} -> {(folderId is { } id ? Folders.Find(id)!.Name : "outside")}");
            _edits.Move(keys, folderId);
        }

        public Point NameOf(string item) => List.RowOf(item)!.ChildElements[0].Rectangle.Center;

        /// <summary>Picks item up by its name and holds it at position until its ghost shows.</summary>
        public void HoldOver(string item, Point position)
        {
            Harness.Hold(NameOf(item));
            for (var frame = 0; frame < 30; frame++)
            {
                Harness.MoveHeld(position);
                List.Update();
            }
        }

        public void Release()
        {
            Harness.Release();
            List.Update();
        }

        public bool IsRefused => Harness.Input.CurrentCursor == Microsoft.Xna.Framework.Input.MouseCursor.No;

        public string[] Highlighted => [.. Window.ChildElements.Where(static row => row.OverlayFillColor is not null).Select(static row => row switch
        {
            ListFolderHeader header => header.Folder.Name,
            _ => row.ChildElements.OfType<Label>().First().Text,
        })];
    }

    private static (Host Host, Guid First, Guid Second) TwoFolders()
    {
        var host = new Host("a", "b", "c", "loose");
        var first = host.Create("First", ["a", "b"]);
        var second = host.Create("Second", ["c"]);
        host.List.OpenAll();
        host.List.Update();
        return (host, first, second);
    }

    [TestMethod]
    public void DroppedOnAHeading_OrAmongAFoldersItems_AnItemJoinsIt_AndIsntClicked()
    {
        var (host, first, second) = TwoFolders();

        host.HoldOver("loose", host.List.HeaderOf(second)!.Rectangle.Center);
        CollectionAssert.AreEqual(new[] { "Second", "c" }, host.Highlighted);
        Assert.IsFalse(host.IsRefused);
        host.Release();
        Assert.AreEqual(second, host.Folders.FolderOf("loose")?.Id);
        Assert.IsEmpty(host.Highlighted);

        host.HoldOver("loose", host.NameOf("a"));
        host.Release();
        Assert.AreEqual(first, host.Folders.FolderOf("loose")?.Id);
        Assert.IsEmpty(host.Clicks);
    }

    [TestMethod]
    public void DroppedAmongTheItemsOutsideFolders_OrBelowThem_AnItemLeavesItsFolder()
    {
        var (host, _, _) = TwoFolders();

        host.HoldOver("a", host.NameOf("loose"));
        CollectionAssert.AreEqual(new[] { "loose" }, host.Highlighted);
        host.Release();
        host.HoldOver("b", new Point(200, 295));
        host.Release();

        CollectionAssert.AreEqual(new[] { "a -> outside", "b -> outside" }, host.Moves);
    }

    [TestMethod]
    public void WithNothingOutsideFolders_ADragOffersARowToDropOn_UntilItEnds()
    {
        var host = new Host("a", "b");
        host.Create("Folder", ["a", "b"]);
        host.List.OpenAll();
        host.List.Update();
        var rowCount = host.Window.ChildElements.Count;

        host.HoldOver("a", host.NameOf("b"));
        var offered = host.Window.ChildElements[^1];
        Assert.AreEqual("Drop here to remove from its folder", offered.ChildElements.OfType<Label>().Single().Text);
        host.Harness.MoveHeld(new Point(5, 5));
        host.Release();
        Assert.HasCount(rowCount, host.Window.ChildElements);
        Assert.IsEmpty(host.Moves);

        host.HoldOver("a", host.NameOf("b"));
        host.Harness.MoveHeld(host.Window.ChildElements[^1].Rectangle.Center);
        CollectionAssert.AreEqual(new[] { "Drop here to remove from its folder" }, host.Highlighted);
        host.Release();
        CollectionAssert.AreEqual(new[] { "a -> outside" }, host.Moves);
    }

    [TestMethod]
    public void AnItemTheEditsRefuseToMove_IsRefusedEverywhere_AndItsMenuOptionDisabled()
    {
        var (host, _, second) = TwoFolders();
        host.RefusedItem = "loose";

        host.HoldOver("loose", host.List.HeaderOf(second)!.Rectangle.Center);
        Assert.IsTrue(host.IsRefused);
        Assert.IsEmpty(host.Highlighted);
        host.Release();
        Assert.IsEmpty(host.Moves);

        var menu = new ListFolderMenu<string>(host.Folders, host, host.List, static (_, _) => { });
        var option = Assert.ContainsSingle(menu.OptionsForItems(["loose"]));
        Assert.IsFalse(option.Enabled);
        Assert.AreEqual("loose stays", option.TooltipText?.Text);
    }

    [TestMethod]
    public void AmongTheHostsLeadingRows_ADropIsRefused_AndARowOfTheHostsCanBeDragged()
    {
        var (host, _, second) = TwoFolders();
        Element? leading = null;
        host.List.AddLeadingRows = width =>
        {
            leading = host.CreateRow(host.Window, "pinned", width, 0f);
            leading.DragSource = host.Dragging.SourceFor("a");
            host.Window.AddChild(leading);
        };
        host.List.RefreshRows();
        host.List.Update();

        host.HoldOver("loose", leading!.Rectangle.Center);
        Assert.IsTrue(host.IsRefused);
        host.Release();
        Assert.IsEmpty(host.Moves);

        host.Harness.Hold(leading.ChildElements[0].Rectangle.Center);
        for (var frame = 0; frame < 30; frame++)
        {
            host.Harness.MoveHeld(host.List.HeaderOf(second)!.Rectangle.Center);
            host.List.Update();
        }

        host.Release();
        Assert.AreEqual(second, host.Folders.FolderOf("a")?.Id);
    }

    [TestMethod]
    public void ASelectedItem_TakesTheWholeSelection()
    {
        var (host, _, second) = TwoFolders();
        host.Selected.AddRange(["a", "loose"]);

        host.HoldOver("a", host.List.HeaderOf(second)!.Rectangle.Center);
        host.Release();

        CollectionAssert.AreEqual(new[] { "a,loose -> Second" }, host.Moves);
        CollectionAssert.AreEqual(new[] { "a", "loose" }, host.Selected);
    }

    [TestMethod]
    public void AnUnselectedItem_IsSelectedAloneOnceItsPressIsADrag_AndGoesAlone()
    {
        var (host, _, second) = TwoFolders();
        host.Selected.AddRange(["a", "loose"]);

        host.Harness.Hold(host.NameOf("b"));
        CollectionAssert.AreEqual(new[] { "a", "loose" }, host.Selected, "A press alone changes nothing.");
        host.Release();
        host.Clicks.Clear();

        host.HoldOver("b", host.List.HeaderOf(second)!.Rectangle.Center);
        CollectionAssert.AreEqual(new[] { "b" }, host.Selected);
        CollectionAssert.AreEqual(new[] { "Second", "c" }, host.Highlighted, "The rows were made again under the drag.");
        host.Release();

        CollectionAssert.AreEqual(new[] { "b -> Second" }, host.Moves);
        Assert.IsEmpty(host.Clicks);
    }

    [TestMethod]
    public void TheHeading_IsMarkedMoreStronglyThanItsItems()
    {
        var (host, _, second) = TwoFolders();

        host.HoldOver("loose", host.NameOf("c"));

        Assert.IsGreaterThan(host.List.RowOf("c")!.OverlayFillColor!.Value.A, host.List.HeaderOf(second)!.OverlayFillColor!.Value.A);
    }

    [TestMethod]
    public void DroppedWhereItAlreadyIs_NothingMovesOrIsHighlighted_NorRefused()
    {
        var (host, first, _) = TwoFolders();

        host.HoldOver("a", host.List.HeaderOf(first)!.Rectangle.Center);
        Assert.IsEmpty(host.Highlighted);
        Assert.IsFalse(host.IsRefused);
        host.Release();

        Assert.IsEmpty(host.Moves);
    }

    [TestMethod]
    public void OutsideTheList_AndOnAnotherFolderedList_TheDragIsRefused()
    {
        var (host, _, _) = TwoFolders();
        var otherFolders = new ListFolders<string>();
        var otherWindow = host.CreateListWindow(new Vector2(600, 100));
        var other = new FolderedList<string, string>(host.Harness.Pool, otherWindow, otherFolders, static item => item, (parent, _, width, _) => host.Harness.Pool.CreateElement<Window>(parent, new ElementOptions { Layout = new ElementLayoutOptions { Size = new Vector2(width, RowHeight) } }));
        host.Harness.Input.AddContentDropHandler(new FolderedListDragging<string, string>(other, otherFolders, new DirectListFolderEdits<string>(otherFolders), static item => item, static item => [item], static _ => "other", static _ => { }));

        foreach (var position in new[] { new Point(500, 600), new Point(700, 200) })
        {
            host.HoldOver("a", position);
            Assert.IsTrue(host.IsRefused);
            host.Release();
        }

        Assert.IsEmpty(host.Moves);
    }

    [TestMethod]
    public void AClickOnAName_IsStillAClick()
    {
        var (host, _, _) = TwoFolders();

        host.Harness.Click(host.NameOf("a"));

        CollectionAssert.AreEqual(new[] { "a" }, host.Clicks);
        Assert.IsEmpty(host.Moves);
    }

    [TestMethod]
    public void APressHeldStillNearAnEdge_ScrollsNothing_AndIsStillAClick()
    {
        var items = Enumerable.Range(0, 60).Select(static index => $"item {index:00}").ToArray();
        var host = new Host(items);
        host.List.Update();
        var pressed = items.Last(item => host.List.RowOf(item)!.Rectangle.Bottom <= host.Window.Rectangle.Bottom);

        host.HoldOver(pressed, host.NameOf(pressed));

        Assert.AreEqual(0f, host.Window.ScrollOffset.Y);
        host.Release();
        CollectionAssert.AreEqual(new[] { pressed }, host.Clicks);
    }

    [TestMethod]
    public void HeldNearAnEdge_TheListScrolls_AndTheDropLandsOnWhatIsThereThen()
    {
        var items = Enumerable.Range(0, 60).Select(static index => $"item {index:00}").ToArray();
        var host = new Host(items);
        var last = host.Create("Last", []);
        host.List.Update();
        host.Window.ScrollTo(new Vector2(0, 400));
        var picked = items.First(item => host.List.RowOf(item)!.Rectangle.Top >= 150);

        host.HoldOver(picked, new Point(200, 200));
        Assert.AreEqual(400f, host.Window.ScrollOffset.Y, "Away from the edges it stays.");
        for (var frame = 0; frame < 60; frame++)
        {
            host.Harness.MoveHeld(new Point(200, 104));
        }

        Assert.AreEqual(0f, host.Window.ScrollOffset.Y);
        host.Release();
        Assert.AreEqual(last, host.Folders.FolderOf(picked)?.Id);
    }

    [TestMethod]
    [DataRow(200f, 0f)]
    [DataRow(104f, -1f)]
    [DataRow(296f, 1f)]
    [DataRow(60f, 0f)]
    [DataRow(340f, 0f)]
    public void EdgeScroll_RunsTowardsTheEdgeItIsNear(float y, float direction) =>
        Assert.AreEqual(direction, MathF.Sign(EdgeScroll.PixelsPerSecond(y, 100f, 300f)));

    [TestMethod]
    public void EdgeScroll_IsFasterNearerTheEdge() =>
        Assert.IsGreaterThan(EdgeScroll.PixelsPerSecond(275f, 100f, 300f), EdgeScroll.PixelsPerSecond(295f, 100f, 300f));

    [TestMethod]
    public void TheCursorShowsWhatIsDragged_OnlyWhileItIs()
    {
        var (host, _, _) = TwoFolders();
        var ghost = new TextDragGhostContent(host.Harness.Pointer, TestFonts.Shared);
        host.Selected.AddRange(["a", "b"]);
        Assert.IsNull(ghost.ShownText);

        host.HoldOver("a", host.NameOf("c"));
        Assert.AreEqual("2 items", ghost.ShownText?.Text);

        host.Release();
        Assert.IsNull(ghost.ShownText);
    }

    [TestMethod]
    public void ARemovedHandler_NoLongerTakesDrops()
    {
        var (host, _, second) = TwoFolders();
        Assert.IsTrue(host.Harness.Input.RemoveContentDropHandler(host.Dragging));
        Assert.IsFalse(host.Harness.Input.RemoveContentDropHandler(host.Dragging));

        host.HoldOver("loose", host.List.HeaderOf(second)!.Rectangle.Center);
        host.Release();

        Assert.IsEmpty(host.Moves);
    }
}

/// <summary>What a press picks up when it lands on something inside a drag source.</summary>
[TestClass]
[DoNotParallelize]
public sealed class AncestorDragSourceTests
{
    private sealed class Source : IContentDragSource
    {
        public int Asked { get; private set; }

        public bool TryBeginContentDrag(Point pressPosition, KeyModifiers modifiers, out ContentDragStart start)
        {
            Asked++;
            start = new ContentDragStart("payload", Vector2.One);
            return true;
        }
    }

    [TestMethod]
    [DataRow(false, 1)]
    [DataRow(true, 0)]
    public void APressInsideASource_PicksItUp_UnlessItLandsOnAControl(bool pressesButton, int asked)
    {
        var harness = new ControlTestHarness();
        var source = new Source();
        var window = harness.AddRoot<Window>(new Vector2(100, 100), new Vector2(200, 100), chrome: new ElementChromeOptions { ShowBorder = false, ShowTitle = false });
        window.DragSource = source;
        var options = new ElementOptions { Layout = new ElementLayoutOptions { Size = new Vector2(80, 30), DisplayMode = ElementDisplayMode.Fixed }, Text = new TextOptions { Text = "x" } };
        Element pressed = pressesButton ? harness.Pool.CreateElement<Button>(window, options) : harness.Pool.CreateElement<Label>(window, options);
        window.AddChild(pressed);

        harness.Hold(pressed.Rectangle.Center);

        Assert.AreEqual(asked, source.Asked);
    }
}
