using Engine.ECS.Components;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Containers.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Presentation.UI;
using Presentation.UI.Inventory;
using UIEngine.Input;

namespace Tests.Presentation;

/// <summary>The names over item piles and lootable corpses while Left Alt is held, through a real MapWindow, and what a press on one does.</summary>
[TestClass]
[DoNotParallelize]
public sealed class MapItemLabelsTests
{
    private static readonly GameTime OneFrame = new(TimeSpan.Zero, TimeSpan.FromSeconds(1 / 60.0));

    private static TestMapWindows.MapWindowHarness CreateHarness(IMapSight? sight = null)
    {
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), sight: sight);
        harness.MapWindow.Update(OneFrame);
        return harness;
    }

    private static void Place(TestMapWindows.MapWindowHarness harness, int entityId, int x, int y, int gold, bool isBlocking = false)
    {
        var position = new Vector3Int(x, y, 0);
        var transform = new TransformComponent(position, new Vector2Byte(1, 1));
        harness.ComponentManager.Merge(entityId, transform);
        harness.World.PlaceEntityOnMap(entityId, position, ref transform);
        if (!isBlocking)
        {
            harness.ComponentManager.GetMultiPool<NonBlockingComponent>().Add(entityId, new NonBlockingComponent(NonBlockingKind.None));
            harness.World.ConvertToNonBlocking(entityId, ref transform);
        }

        harness.World.EntityKeys.Issue(entityId);
        if (gold > 0)
        {
            harness.ComponentManager.Merge(entityId, new CurrencyComponent(gold, 0));
        }
    }

    private static void PlacePile(TestMapWindows.MapWindowHarness harness, int entityId, int x, int y, int gold = 5)
    {
        Place(harness, entityId, x, y, gold);
        harness.ComponentManager.Merge(entityId, new ContainerComponent());
    }

    private static MapItemLabels ShownLabels(TestMapWindows.MapWindowHarness harness)
    {
        harness.PointerState.HeldModifiers = KeyModifiers.Alt;
        harness.MapWindow.Update(OneFrame);
        return harness.MapWindow.ItemLabels;
    }

    [TestMethod]
    public void HoldingAlt_NamesPilesAndLootableCorpses_ButNoChestOrEmptyCorpse()
    {
        var harness = CreateHarness();
        PlacePile(harness, 10, 102, 100);
        Place(harness, 11, 98, 100, gold: 7);
        harness.ComponentManager.Merge(11, new DeadComponent(Game.World.ActionSource.Admin, 0));
        Place(harness, 12, 98, 98, gold: 0);
        harness.ComponentManager.Merge(12, new DeadComponent(Game.World.ActionSource.Admin, 0));
        Place(harness, 13, 102, 98, gold: 9, isBlocking: true);
        harness.ComponentManager.Merge(13, new ContainerComponent());
        Assert.IsEmpty(harness.MapWindow.ItemLabels.Labels, "Nothing is shown until Alt is held.");

        var labels = ShownLabels(harness).Labels;

        CollectionAssert.AreEquivalent(new[] { 10, 11 }, labels.Select(static label => label.EntityId).ToArray());
        Assert.AreEqual("Gold x5", labels.Single(static label => label.EntityId == 10).Text);

        harness.PointerState.HeldModifiers = KeyModifiers.None;
        harness.MapWindow.Update(OneFrame);
        Assert.IsEmpty(harness.MapWindow.ItemLabels.Labels);
    }

    [TestMethod]
    public void AChest_IsNamedLikeAPile_OnceOpened_WhileItHoldsSomething_AndPressingTheNameOpensIt()
    {
        var harness = CreateHarness();
        var opened = new List<int>();
        harness.MapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        Place(harness, 10, 101, 100, gold: 9, isBlocking: true);
        harness.ComponentManager.Merge(10, new ContainerComponent());
        Place(harness, 11, 98, 98, gold: 0, isBlocking: true);
        harness.ComponentManager.Merge(11, new ContainerComponent());
        harness.ComponentManager.Merge(11, new LootedComponent());
        Assert.IsEmpty(ShownLabels(harness).Labels);

        harness.ComponentManager.Merge(10, new LootedComponent());
        var label = ShownLabels(harness).Labels.Single();
        Assert.AreEqual((10, "Gold x9"), (label.EntityId, label.Text));

        var origin = harness.MapWindow.ContentAbsolutePosition;
        harness.MapWindow.HandlePress(new Point((int)origin.X + label.Area.Center.X, (int)origin.Y + label.Area.Center.Y), KeyModifiers.Alt);
        CollectionAssert.AreEqual(new[] { 10 }, opened);
    }

    [TestMethod]
    public void APileThePlayerCannotSee_HasNoLabel()
    {
        var harness = CreateHarness(new TestMapSight([TestMapWindows.PlayerEntityId]));
        PlacePile(harness, 10, 102, 100);

        Assert.IsEmpty(ShownLabels(harness).Labels);
    }

    [TestMethod]
    public void LabelsNeverOverlap()
    {
        var harness = CreateHarness();
        for (var index = 0; index < 9; index++)
        {
            PlacePile(harness, 10 + index, 101 + index % 3, 100 + index / 3, gold: 1000 + index);
        }

        var labels = ShownLabels(harness).Labels;

        Assert.HasCount(9, labels);
        for (var first = 0; first < labels.Count; first++)
        {
            for (var second = first + 1; second < labels.Count; second++)
            {
                Assert.IsFalse(labels[first].Area.Intersects(labels[second].Area), $"{labels[first]} over {labels[second]}");
            }
        }
    }

    [TestMethod]
    public void PressingALabel_OpensItsPile_ThoughAltIsHeld()
    {
        var harness = CreateHarness();
        var opened = new List<int>();
        harness.MapWindow.OnOpenContainerRequested = (entityId, _) => opened.Add(entityId);
        PlacePile(harness, 10, 101, 100);
        var label = ShownLabels(harness).Labels.Single();
        var origin = harness.MapWindow.ContentAbsolutePosition;

        harness.MapWindow.HandlePress(new Point((int)origin.X + label.Area.Center.X, (int)origin.Y + label.Area.Center.Y), KeyModifiers.Alt);

        CollectionAssert.AreEqual(new[] { 10 }, opened);
        Assert.IsFalse(harness.PlayerMovement.Walk?.IsWalking ?? false);
    }

    private static readonly Guid PotionItemId = Guid.NewGuid();
    private static readonly Vector3Int PileTile = new(101, 100, 0);

    /// <summary>A pile at PileTile, a potion to drop and an action to aim, with the cursor on the pile's label where the ground under it is another tile; Alt isn't held yet.</summary>
    private static (TestMapWindows.MapWindowHarness Harness, uint StackInstanceId, Vector3Int GroundTile) CreateWithCursorOnALabelOffItsTile(TargetingMode mode, IItemDropPlacement? dropPlacement = null)
    {
        var actionCatalog = new ActionCatalog();
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [], Effects: []));
        var harness = TestMapWindows.Create(300, 300, 1, new Vector3Int(100, 100, 0), actionCatalog, itemCatalog, dropPlacement);
        harness.MapWindow.Update(OneFrame);
        harness.MapViewState.TargetingMode = mode;
        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, TestMapWindows.PlayerEntityId, PotionItemId, quantity: 3);
        var actionId = Guid.NewGuid();
        actionCatalog.Register(new ActionDefinition(
            actionId, "Test Bolt", null, "*", default, [], Effects: [Game.Effects.Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 10), new ActionTiming(ActionTimingCategory.Immediate, 30, null))));
        harness.ComponentManager.Merge(TestMapWindows.PlayerEntityId, new ActionInstanceComponent(actionId, overrideDefinition: null));
        harness.ComponentManager.Merge(TestMapWindows.PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot5, actionId));

        PlacePile(harness, 10, PileTile.X, PileTile.Y, gold: 100000);
        var area = ShownLabels(harness).Labels.Single().Area;
        harness.PointerState.HeldModifiers = KeyModifiers.None;
        harness.MapWindow.Update(OneFrame);

        var origin = harness.MapWindow.ContentAbsolutePosition;
        for (var x = area.Left; x < area.Right; x++)
        {
            var cursor = new Point((int)origin.X + x, (int)origin.Y + area.Top + 1);
            if (harness.MapWindow.TryGetPointerHit(cursor, out var hit) && hit.PickedEntityId is null && hit.GroundTile != PileTile)
            {
                harness.PointerState.CursorPosition = cursor;
                harness.MapWindow.IsPointerOver = true;
                return (harness, stackInstanceId, hit.GroundTile);
            }
        }

        throw new AssertFailedException("The label lies wholly over its own tile.");
    }

    private static void HoldAlt(TestMapWindows.MapWindowHarness harness)
    {
        harness.PointerState.HeldModifiers = KeyModifiers.Alt;
        harness.MapWindow.Update(OneFrame);
    }

    [TestMethod]
    public void AnArmedDropOnALabel_GoesIntoWhatItNames_FromTheFrameAltGoesDown_AsAPressAndADragDo()
    {
        var drops = new TestPlayerItemDrops();
        var (harness, stackInstanceId, groundTile) = CreateWithCursorOnALabelOffItsTile(TargetingMode.Ground, drops);
        harness.ActionTargetingController.ArmDrop(ItemDrop.OneUnitOf(stackInstanceId));
        harness.MapWindow.Update(OneFrame);
        Assert.AreEqual(groundTile, harness.MapViewState.HoveredTile, "No label shows without Alt.");

        HoldAlt(harness);

        var cursor = harness.PointerState.CursorPosition;
        Assert.AreEqual(PileTile, harness.MapViewState.HoveredTile);
        Assert.IsTrue(harness.MapWindow.TryGetPointerHit(cursor, out var hit));
        Assert.AreEqual((PileTile, 10, true), (hit.Tile, hit.PickedEntityId, hit.IsOnItemLabel));
        Assert.AreEqual(PileTile, ((MapPointerHit)harness.MapWindow.DropTargetFor(new object(), cursor)!).Tile);

        harness.MapWindow.HandleClick(cursor, KeyModifiers.Alt);
        Assert.AreEqual((ItemDrop.OneUnitOf(stackInstanceId), PileTile), drops.PlacedDrops.Single());
    }

    [TestMethod]
    [DataRow(TargetingMode.Target)]
    [DataRow(TargetingMode.Ground)]
    public void AnArmedActionOnALabel_PointsAtWhatItNamesInTargetMode_AndAtTheGroundInGroundMode(TargetingMode mode)
    {
        var (harness, _, groundTile) = CreateWithCursorOnALabelOffItsTile(mode);
        harness.ActionTargetingController.HandleHotkeySlotPress(HotkeySlot.Slot5);
        Assert.IsTrue(harness.MapViewState.IsAnythingArmed);

        HoldAlt(harness);

        Assert.AreEqual(mode == TargetingMode.Target ? PileTile : groundTile, harness.MapViewState.HoveredTile);
    }

    [TestMethod]
    public void TheHoveredMark_IsRoundThePickedFootprint_ElseTheTile_AndNeverAnUnexploredOne()
    {
        var harness = CreateHarness();
        Place(harness, 10, 103, 100, gold: 0, isBlocking: true);

        Assert.AreEqual(new Point(105, 100), MarkAt(harness, 105, 100).Single().Position);

        harness.MapWindow.IsPointerOver = false;
        var marks = new List<MapGroundMark>();
        harness.MapWindow.AddHoveredMark(marks);
        Assert.IsEmpty(marks);

        var blind = CreateHarness(new TestMapSight([TestMapWindows.PlayerEntityId], static tile => false));
        Assert.IsEmpty(MarkAt(blind, 105, 100));
    }

    private static List<MapGroundMark> MarkAt(TestMapWindows.MapWindowHarness harness, int x, int y)
    {
        var onScreen = harness.Camera.TileToScreen(new Vector2(x + 0.5f, y + 0.5f)) + harness.MapWindow.ContentAbsolutePosition;
        harness.PointerState.CursorPosition = new Point((int)onScreen.X, (int)onScreen.Y);
        harness.MapWindow.IsPointerOver = true;
        var marks = new List<MapGroundMark>();
        harness.MapWindow.AddHoveredMark(marks);
        return marks;
    }
}
