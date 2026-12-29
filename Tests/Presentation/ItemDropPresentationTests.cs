using Game.Views;
using UIEngine.UI.Content;
using UIEngine.Input;
using Presentation.Input.DragDrop;
using Presentation.Input;
using Engine.ECS.Components;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>Arming a drop and placing it, through the real ActionTargetingController, and where the item windows offer Drop.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ItemDropPresentationTests
{
    private const int PlayerEntityId = TestMapWindows.PlayerEntityId;
    private static readonly Vector3Int PlayerPosition = new(20, 20, 0);
    private static readonly Vector3Int AdjacentTile = new(21, 21, 0);
    private static readonly Vector3Int TwoTilesAway = new(22, 20, 0);
    private static readonly Vector3Int FarTile = new(26, 20, 0);
    private static readonly Vector3Int BesideTheFarTile = new(25, 20, 0);
    private static readonly Vector3Int FarShopTile = new(20, 26, 0);
    private static readonly Guid PotionItemId = Guid.NewGuid();

    private sealed record MapFixture(TestMapWindows.MapWindowHarness Map, uint StackInstanceId, RecordingDropPlacement Placement)
    {
        public ActionTargetingController Targeting => Map.ActionTargetingController;

        public MapViewState State => Map.MapViewState;

        public List<(ItemDrop Drop, Vector3Int Tile)> ConfirmedDrops => Placement.ConfirmedDrops;
    }

    /// <summary>Takes a drop within a tile of the player, refusing any farther as out of reach and any on FarShopTile as a shop's, and records every one it is asked to place.</summary>
    private sealed class RecordingDropPlacement : IItemDropPlacement
    {
        public List<(ItemDrop Drop, Vector3Int Tile)> ConfirmedDrops { get; } = [];

        public Func<Vector3Int> PlayerPositionNow { get; set; } = () => PlayerPosition;

        /// <summary>What refuses a drop in reach, if anything.</summary>
        public ItemDropRefusal RefusalInReach { get; set; }

        public ItemDropRefusal RefusalAt(ItemDrop drop, Vector3Int tile)
        {
            if (tile == FarShopTile)
            {
                return ItemDropRefusal.IntoShop;
            }

            var player = PlayerPositionNow();
            return Math.Abs(tile.X - player.X) <= 1 && Math.Abs(tile.Y - player.Y) <= 1 ? RefusalInReach : ItemDropRefusal.OutOfReach;
        }

        public bool CanLandAt(ItemDrop drop, Vector3Int tile) => RefusalAt(drop, tile) == ItemDropRefusal.None;

        public ItemDropRefusal TryDropAt(ItemDrop drop, Vector3Int tile)
        {
            ConfirmedDrops.Add((drop, tile));
            return RefusalAt(drop, tile);
        }
    }

    private static MapFixture BuildMap()
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [], Effects: []));
        var placement = new RecordingDropPlacement();
        var map = TestMapWindows.Create(60, 60, 1, PlayerPosition, itemCatalog: itemCatalog, dropPlacement: placement);
        map.ComponentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        placement.PlayerPositionNow = () => map.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId).Position;
        var stackInstanceId = InventoryActions.AddItem(map.ComponentManager, PlayerEntityId, PotionItemId, quantity: 3);
        return new MapFixture(map, stackInstanceId, placement);
    }

    private static void ArriveAt(MapFixture fixture, Vector3Int position)
    {
        var components = fixture.Map.ComponentManager;
        var transform = components.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId);
        fixture.Map.World.MoveEntity(PlayerEntityId, position, transform);
        TestTransforms.Set(components, PlayerEntityId, transform with { Position = position });
        var movements = components.GetPackedPool<Game.Modules.Movement.Components.MovementComponent>();
        movements.TrySet(PlayerEntityId, movements.GetReadonly(PlayerEntityId) with { NextMapPosition = null });
        fixture.Targeting.FlushBufferedActivation();
    }

    private static Point ScreenPointOver(MapFixture fixture, Vector3Int tile)
    {
        var bounds = fixture.Map.MapWindow.Rectangle;
        for (var screenY = bounds.Top; screenY < bounds.Bottom; screenY += 4)
        {
            for (var screenX = bounds.Left; screenX < bounds.Right; screenX += 4)
            {
                if (fixture.Map.Camera.TryGetHoveredTile(new Point(screenX, screenY), Vector2.Zero, out var columnRow) && columnRow.X == tile.X && columnRow.Y == tile.Y)
                {
                    return new Point(screenX, screenY);
                }
            }
        }

        throw new AssertFailedException($"{tile} isn't on screen.");
    }

    private static void PlaceWall(MapFixture fixture, Vector3Int tile) =>
        fixture.Map.World.SetStructure(tile, new Game.Terrain.TerrainCell(fixture.Map.World.Terrain.Register(TestTerrain.Define("test:wall", "Wall", "", "#", Color.Gray, BlocksMovement: true))));

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ADropOutOfReach_WalksThere_AndLandsOnArrival_WhetherConfirmedOrDragged(bool isDragged)
    {
        var fixture = BuildMap();
        var drop = ItemDrop.OneUnitOf(fixture.StackInstanceId);
        if (isDragged)
        {
            Assert.IsTrue(fixture.Targeting.CanPutDown(drop, FarTile));
            fixture.Targeting.PutDown(drop, FarTile);
        }
        else
        {
            fixture.Targeting.ArmDrop(drop);
            fixture.State.HoveredTile = FarTile;
            Assert.IsFalse(fixture.Targeting.IsArmedConfirmRefused);
            fixture.Targeting.TryConfirmActivationAtTile(FarTile);
        }

        Assert.IsTrue(fixture.Map.PlayerMovement.Walk!.IsWalking);
        Assert.AreEqual(DropCursorText.DropText, fixture.Map.PlayerMovement.ArrivalLabel);
        Assert.IsNull(fixture.State.ArmedDrop, "The walk carries it.");
        Assert.IsEmpty(fixture.ConfirmedDrops);

        ArriveAt(fixture, BesideTheFarTile);

        CollectionAssert.AreEqual(new[] { (drop, FarTile) }, fixture.ConfirmedDrops);
    }

    [TestMethod]
    public void ShiftHeldForTheDrag_StillWalks_UntilItIsLetGoAndHeldAgain()
    {
        var fixture = BuildMap();
        var drop = ItemDrop.OneUnitOf(fixture.StackInstanceId);
        void Hover(bool isShiftHeld) => fixture.Targeting.UpdateHoveredTile(null, Vector2.Zero, isShiftHeld: isShiftHeld);
        Hover(isShiftHeld: true);
        Assert.IsFalse(fixture.Targeting.CanPutDown(drop, FarTile));

        var arming = new DragDropArming(fixture.Map.MapView, fixture.State, new TestPlayerItemDrops(), fixture.Targeting, new DropCursorText(new CursorTextContent(new PointerState(), TestFonts.Shared), fixture.Targeting), new InventoryView(fixture.Map.ComponentManager, new ItemCatalog(), fixture.Map.World), []);
        var drag = new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: fixture.StackInstanceId, OriginEntityId: PlayerEntityId);
        arming.OnDragStarted(drag);
        Assert.IsFalse(fixture.Targeting.CanPutDown(drop, FarTile), "A plain drag leaves Shift meaning stand still.");
        arming.OnDragStarted(drag.WithAmountFor(KeyModifiers.Shift, 3));
        Assert.IsTrue(fixture.Targeting.CanPutDown(drop, FarTile));
        Hover(isShiftHeld: true);
        Assert.IsTrue(fixture.Targeting.CanPutDown(drop, FarTile), "Shift is still held once the amount is asked.");

        Hover(isShiftHeld: false);
        Hover(isShiftHeld: true);
        Assert.IsFalse(fixture.Targeting.CanPutDown(drop, FarTile));
    }

    [TestMethod]
    public void WhyADropCannotBePutDown_IsWhatStopsItThere()
    {
        var fixture = BuildMap();
        var drop = ItemDrop.OneUnitOf(fixture.StackInstanceId);
        Assert.IsNull(fixture.Targeting.WhyNotPutDown(drop, AdjacentTile));
        Assert.IsNull(fixture.Targeting.WhyNotPutDown(drop, FarTile), "It walks there.");
        Assert.AreEqual(DropRefusalText.UseTheShopWindow, fixture.Targeting.WhyNotPutDown(drop, FarShopTile));
        Assert.AreEqual(DropRefusalText.WrongLayer, fixture.Targeting.WhyNotPutDown(drop, FarTile with { Z = 1 }));

        fixture.State.IsPausedByPlayer = true;
        Assert.AreEqual(DropRefusalText.TooFarAway, fixture.Targeting.WhyNotPutDown(drop, FarTile));
        fixture.State.IsPausedByPlayer = false;

        fixture.State.OpenShopEntityId = 9;
        fixture.Placement.RefusalInReach = ItemDropRefusal.IntoShop;
        Assert.AreEqual(DropRefusalText.CloseTheShopFirst, fixture.Targeting.WhyNotPutDown(drop, AdjacentTile));
        fixture.Placement.RefusalInReach = ItemDropRefusal.CannotTrade;
        Assert.AreEqual(DropRefusalText.PlayerLocked, fixture.Targeting.WhyNotPutDown(drop, AdjacentTile), "Closing the shop would not help.");
    }

    [TestMethod]
    public void ADropRefusedOnArrival_SaysWhy_AndArmsNothing()
    {
        var fixture = BuildMap();
        var refusals = new List<string>();
        fixture.Map.PlayerMovement.WalkRefused += refusals.Add;
        fixture.Targeting.PutDown(ItemDrop.OneUnitOf(fixture.StackInstanceId), FarTile);

        fixture.Placement.RefusalInReach = ItemDropRefusal.LootReserved;
        ArriveAt(fixture, BesideTheFarTile);

        CollectionAssert.AreEqual(new[] { DropRefusalText.LootReserved }, refusals);
        Assert.IsFalse(fixture.State.IsAnythingArmed);
    }

    [TestMethod]
    public void AFarWallOrShop_IsRefused_WithNoWalk()
    {
        var fixture = BuildMap();
        var drop = ItemDrop.OneUnitOf(fixture.StackInstanceId);
        PlaceWall(fixture, FarTile);
        fixture.Targeting.ArmDrop(drop);

        foreach (var tile in new[] { FarTile, FarShopTile })
        {
            fixture.State.HoveredTile = tile;
            Assert.IsTrue(fixture.Targeting.IsArmedConfirmRefused, $"{tile}");
            Assert.IsFalse(fixture.Targeting.CanPutDown(drop, tile), $"{tile}");
            fixture.Targeting.TryConfirmActivationAtTile(tile);
            Assert.IsFalse(fixture.Map.PlayerMovement.Walk!.IsWalking, $"{tile}");
            Assert.AreEqual(drop, fixture.State.ArmedDrop, $"{tile}");
        }
    }

    [TestMethod]
    public void WhilePaused_AFarDropIsRefused_AndOneInReachLands()
    {
        var fixture = BuildMap();
        var drop = ItemDrop.OneUnitOf(fixture.StackInstanceId);
        fixture.State.IsPausedByPlayer = true;

        Assert.IsFalse(fixture.Targeting.CanPutDown(drop, FarTile));
        Assert.IsTrue(fixture.Targeting.CanPutDown(drop, AdjacentTile));
        fixture.Targeting.PutDown(drop, FarTile);

        Assert.IsFalse(fixture.Map.PlayerMovement.Walk!.IsWalking);
    }

    [TestMethod]
    [DataRow("click")]
    [DataRow("re-press")]
    [DataRow("drag")]
    public void WithWalkIntoRangeOff_ADropOutOfReach_IsRefusedAndNeverWalks(string gesture)
    {
        var fixture = BuildMap();
        fixture.Targeting.WalksIntoRange = false;
        var drop = ItemDrop.OneUnitOf(fixture.StackInstanceId);
        var overFarTile = ScreenPointOver(fixture, FarTile);
        fixture.Targeting.ArmDrop(drop, HotkeySlot.Slot1);
        fixture.Targeting.UpdateHoveredTile(overFarTile, Vector2.Zero);
        Assert.IsNull(fixture.Targeting.HoveredWalkAimTile);
        Assert.IsTrue(fixture.Targeting.IsArmedConfirmRefused);
        Assert.IsFalse(fixture.Targeting.CanPutDown(drop, FarTile));

        switch (gesture)
        {
            case "click":
                fixture.Targeting.TryConfirmActivation(overFarTile, Vector2.Zero, isForceMove: true);
                break;
            case "re-press":
                fixture.Targeting.HandleHotkeySlotPress(HotkeySlot.Slot1);
                break;
            default:
                fixture.Targeting.PutDown(drop, FarTile);
                break;
        }

        Assert.IsFalse(fixture.Map.PlayerMovement.Walk!.IsWalking);
        Assert.AreEqual(drop, fixture.State.ArmedDrop);
    }

    [TestMethod]
    public void SpendingShift_DoesNotTurnWalkingBackOn()
    {
        var fixture = BuildMap();
        fixture.Targeting.WalksIntoRange = false;
        fixture.Targeting.UpdateHoveredTile(null, Vector2.Zero, isShiftHeld: true);

        fixture.Targeting.SpendShift();

        Assert.IsFalse(fixture.Targeting.CanPutDown(ItemDrop.OneUnitOf(fixture.StackInstanceId), FarTile));
    }

    [TestMethod]
    public void AFarTileIsLitUnderAnArmedDrop_OnlyWhereAClickWouldWalk()
    {
        var fixture = BuildMap();
        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId));
        var overFarTile = ScreenPointOver(fixture, FarTile);

        fixture.Targeting.UpdateHoveredTile(overFarTile, Vector2.Zero);
        Assert.AreEqual(FarTile, fixture.Targeting.HoveredWalkAimTile);

        fixture.Targeting.UpdateHoveredTile(overFarTile, Vector2.Zero, isShiftHeld: true);
        Assert.IsNull(fixture.Targeting.HoveredWalkAimTile);
        Assert.IsTrue(fixture.Targeting.IsArmedConfirmRefused, "With Shift held a click never walks.");

        PlaceWall(fixture, FarTile);
        fixture.Targeting.UpdateHoveredTile(overFarTile, Vector2.Zero);
        Assert.IsNull(fixture.Targeting.HoveredWalkAimTile);
    }

    [TestMethod]
    public void ArmingADrop_HighlightsThePlayersTileAndTheEightAroundIt()
    {
        var fixture = BuildMap();

        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId));

        Assert.AreEqual(ItemDrop.OneUnitOf(fixture.StackInstanceId), fixture.State.ArmedDrop);
        Assert.IsTrue(fixture.State.IsAnythingArmed);
        var targetable = fixture.State.TargetableTiles!.ToList();
        Assert.HasCount(9, targetable);
        Assert.Contains(PlayerPosition, targetable);
        Assert.Contains(AdjacentTile, targetable);
    }

    [TestMethod]
    public void ConfirmingOnATileInReach_ConfirmsTheDrop_AndDisarms()
    {
        var fixture = BuildMap();
        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId), HotkeySlot.Slot1);
        fixture.State.HoveredTile = AdjacentTile;

        fixture.Targeting.HandleHotkeySlotPress(HotkeySlot.Slot1);

        CollectionAssert.AreEqual(new[] { (ItemDrop.OneUnitOf(fixture.StackInstanceId), AdjacentTile) }, fixture.ConfirmedDrops);
        Assert.IsFalse(fixture.State.IsAnythingArmed);
    }

    [TestMethod]
    public void AnArmedDrop_IsRefusedOverATileThatWouldNotTakeIt_AndOffTheMap()
    {
        var fixture = BuildMap();
        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId));

        fixture.State.HoveredTile = AdjacentTile;
        Assert.IsFalse(fixture.Targeting.IsArmedConfirmRefused);

        fixture.State.HoveredTile = FarShopTile;
        Assert.IsTrue(fixture.Targeting.IsArmedConfirmRefused);

        fixture.State.HoveredTile = null;
        Assert.IsTrue(fixture.Targeting.IsArmedConfirmRefused);
    }

    [TestMethod]
    public void AShiftClickOutOfReach_NeverWalks_AndStaysArmed()
    {
        var fixture = BuildMap();
        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId), HotkeySlot.Slot1);

        fixture.Targeting.TryConfirmActivation(ScreenPointOver(fixture, TwoTilesAway), Vector2.Zero, isShiftHeld: true);

        CollectionAssert.AreEqual(new[] { (ItemDrop.OneUnitOf(fixture.StackInstanceId), TwoTilesAway) }, fixture.ConfirmedDrops, "Any tile is offered: the drop rule decides.");
        Assert.IsFalse(fixture.Map.PlayerMovement.Walk!.IsWalking);
        Assert.IsNotNull(fixture.State.ArmedDrop);
    }

    [TestMethod]
    public void ADropTheGameWouldRefuse_IsNeverArmed()
    {
        var fixture = BuildMap();

        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(stackInstanceId: 12345));

        Assert.IsFalse(fixture.State.IsAnythingArmed);
    }

    [TestMethod]
    public void WhileAShopIsOpen_NothingCanBeDropped()
    {
        var fixture = BuildMap();
        fixture.State.OpenShopEntityId = 50;

        Assert.IsFalse(fixture.Targeting.CanArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId)));
        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId));
        Assert.IsFalse(fixture.State.IsAnythingArmed);
    }

    [TestMethod]
    public void AnArmedDropWhoseStackIsGone_IsDisarmed()
    {
        var fixture = BuildMap();
        fixture.Targeting.ArmDrop(ItemDrop.WholeStackOf(fixture.StackInstanceId));

        fixture.Map.ComponentManager.GetMultiPool<InventoryItemStackComponent>().Remove(PlayerEntityId);
        fixture.Targeting.Tick();

        Assert.IsFalse(fixture.State.IsAnythingArmed);
    }

    [TestMethod]
    public void Cancelling_DisarmsADrop()
    {
        var fixture = BuildMap();
        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId));

        fixture.Targeting.CancelArmedOrPendingAction();

        Assert.IsNull(fixture.State.ArmedDrop);
    }

    [TestMethod]
    public void AHotbarItemSlot_AnswersItsStackAndItsItemsName()
    {
        var fixture = BuildMap();
        fixture.Map.ComponentManager.GetMultiPool<ItemHotkeyBindingComponent>().Add(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot2, fixture.StackInstanceId));

        Assert.IsTrue(fixture.Targeting.TryGetSlotStack(HotkeySlot.Slot2, out var stack, out var itemName));
        Assert.AreEqual((fixture.StackInstanceId, "Test Potion"), (stack.StackInstanceId, itemName));
        Assert.IsFalse(fixture.Targeting.TryGetSlotStack(HotkeySlot.Slot3, out _, out _));
    }

    private sealed record GridFixture(Window HostWindow, ContextMenuController ContextMenuController, TestPlayerItemDrops Drops, uint StackInstanceId);

    private static GridFixture BuildGrid(int gridEntityId, Guid? itemId = null, bool canTrade = true)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());

        var itemCatalog = new ItemCatalog();
        var definitionId = itemId ?? Guid.NewGuid();
        itemCatalog.Register(new ItemDefinition(definitionId, "Test Thing", null, "t", Color.White, Tags: [], Effects: [], CanTrade: canTrade));

        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var drops = new TestPlayerItemDrops();
        var services = TestInventoryServices.Over(componentManager, itemCatalog, world, playerItemDrops: drops);
        var grid = new InventoryGridContent(world, services, windowService, contextMenuController, gridEntityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, new MapViewState(), static (_, _) => { }, static _ => { });

        var hostWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.Initialize();
        grid.Initialize(hostWindow);

        var stackInstanceId = InventoryActions.AddItem(componentManager, gridEntityId, definitionId, quantity: 2);
        grid.Update(new GameTime());

        return new GridFixture(hostWindow, contextMenuController, drops, stackInstanceId);
    }

    private static List<Button> OpenMenu(GridFixture fixture)
    {
        fixture.HostWindow.ChildElements.OfType<InventoryItemStackCell>().Single().OnRightClicked!.Invoke(Point.Zero);
        return fixture.ContextMenuController.Menu.ChildElements.OfType<Button>().ToList();
    }

    private static void ClickButton(Button button) => button.HandleClick(button.Rectangle.Center);

    [TestMethod]
    public void ThePlayersOwnCell_OffersDrop_OpeningHowMuch_AndAllArmsTheWholeStack()
    {
        var fixture = BuildGrid(PlayerEntityId);
        var buttons = OpenMenu(fixture);
        ClickButton(buttons.Single(button => MenuRows.LabelOf(button) == "Drop"));
        ClickButton(fixture.ContextMenuController.Dropdowns.OpenMenus[1].ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == "All"));

        Assert.AreEqual(ItemDrop.WholeStackOf(fixture.StackInstanceId), fixture.Drops.ArmedDrops.Single().Drop);
    }

    [TestMethod]
    public void AnotherEntitysCell_OffersNoDrop()
    {
        var fixture = BuildGrid(gridEntityId: 7);

        Assert.IsFalse(OpenMenu(fixture).Any(button => MenuRows.LabelOf(button).StartsWith("Drop")));
    }

    [TestMethod]
    public void AnItemThatNeverLeavesItsOwner_OffersNoDrop()
    {
        var fixture = BuildGrid(PlayerEntityId, canTrade: false);

        Assert.IsFalse(OpenMenu(fixture).Any(button => MenuRows.LabelOf(button).StartsWith("Drop")));
    }
}
