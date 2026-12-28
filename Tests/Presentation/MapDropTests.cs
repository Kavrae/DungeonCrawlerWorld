using UIEngine.Input;
using Engine.ECS.Components;
using Engine.Events;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Containers.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency;
using Game.Modules.Currency.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Modules.ItemPiles.Components;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.UI.Inventory;
using Presentation.Input.DragDrop;
using Presentation.UI;
using UIEngine.UI.Content;

namespace Tests.Presentation;

/// <summary>What MapWindow reports under the pointer, and dropping an item from an inventory onto the map.</summary>
[TestClass]
[DoNotParallelize]
public sealed class MapDropTests
{
    private const int PlayerEntityId = TestMapWindows.PlayerEntityId;
    private static readonly Vector3Int PlayerPosition = new(100, 100, 0);
    private static readonly Vector3Int AdjacentTile = new(101, 100, 0);
    private static readonly Vector3Int DistantTile = new(105, 100, 0);
    private static readonly Guid PotionItemId = Guid.NewGuid();

    private sealed record Harness(TestMapWindows.MapWindowHarness Map, ItemCatalog ItemCatalog, MapDropHandler Handler, TestPlayerItemDrops Drops, TestAmountPrompt Prompt)
    {
        public ComponentManager ComponentManager => Map.ComponentManager;
    }

    private static Harness Build()
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [Game.Tags.GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10));
        var drops = new TestPlayerItemDrops();
        var map = TestMapWindows.Create(300, 300, 1, PlayerPosition, itemCatalog: itemCatalog, dropPlacement: drops);
        var componentManager = map.ComponentManager;
        var shopView = new ShopView(componentManager);
        var prompt = new TestAmountPrompt();
        var inventoryTransfer = new InventoryTransferDropHandler(map.MapViewState, shopView, new CurrencyView(componentManager), new InventoryView(componentManager, itemCatalog, map.World), new StackMoves(itemCatalog, new InventoryView(componentManager, itemCatalog, map.World), new ShopView(componentManager), new InventoryCommands(componentManager, itemCatalog, map.World), new ShopCommands(componentManager, itemCatalog, new EventBus(), map.World)), new CurrencyMoves(new CurrencyView(componentManager), new CurrencyCommands(componentManager), new ShopCommands(componentManager, itemCatalog, new EventBus(), map.World)), map.World, prompt);
        return new Harness(map, itemCatalog, new MapDropHandler(map.MapView, shopView, map.MapViewState, inventoryTransfer, drops, new StackMoves(itemCatalog, new InventoryView(componentManager, itemCatalog, map.World), new ShopView(componentManager), new InventoryCommands(componentManager, itemCatalog, map.World), new ShopCommands(componentManager, itemCatalog, new EventBus(), map.World)), new CurrencyMoves(new CurrencyView(componentManager), new CurrencyCommands(componentManager), new ShopCommands(componentManager, itemCatalog, new EventBus(), map.World)), prompt), drops, prompt);
    }

    private static void Place(Harness harness, int entityId, Vector3Int position, byte size = 1, NonBlockingKind? nonBlockingKind = null)
    {
        var componentManager = harness.ComponentManager;
        var transform = new TransformComponent(position, new Vector2Byte(size, size));
        componentManager.Merge(entityId, transform);
        harness.Map.World.PlaceEntityOnMap(entityId, position, ref transform);

        if (nonBlockingKind is { } kind)
        {
            componentManager.GetMultiPool<NonBlockingComponent>().Add(entityId, new NonBlockingComponent(kind));
            harness.Map.World.ConvertToNonBlocking(entityId, ref transform);
        }
    }

    private static void PlaceChest(Harness harness, int entityId, Vector3Int position, byte size = 1)
    {
        Place(harness, entityId, position, size);
        harness.ComponentManager.Merge(entityId, new ContainerComponent());
    }

    private static void PlaceCorpse(Harness harness, int entityId, Vector3Int position)
    {
        Place(harness, entityId, position, nonBlockingKind: NonBlockingKind.None);
        harness.ComponentManager.Merge(entityId, new DeadComponent(KilledBy: Game.World.ActionSource.Admin, DiedAtFrame: 0));
    }

    private static MapPointerHit HitAt(Harness harness, Vector3Int tile)
    {
        var mapWindow = harness.Map.MapWindow;
        for (var screenY = (int)mapWindow.ContentAbsolutePosition.Y; screenY < mapWindow.Rectangle.Bottom; screenY++)
        {
            for (var screenX = (int)mapWindow.ContentAbsolutePosition.X; screenX < mapWindow.Rectangle.Right; screenX++)
            {
                if (mapWindow.TryGetPointerHit(new Point(screenX, screenY), out var hit) && hit.Tile == tile)
                {
                    return hit;
                }
            }
        }

        Assert.Fail($"{tile} is not in the map window's view.");
        return null!;
    }

    private static uint GivePlayerAPotion(Harness harness) =>
        InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 1);

    private static DragPayload PlayerPotion(uint stackInstanceId) =>
        new(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: stackInstanceId, OriginEntityId: PlayerEntityId);

    private static bool Holds(Harness harness, int entityId, uint stackInstanceId) =>
        InventoryQueries.TryFindByStackInstanceId(harness.ComponentManager.GetMultiPool<InventoryItemStackComponent>(), entityId, stackInstanceId, out _);

    [TestMethod]
    public void TheHit_ListsATilesOccupants_TopmostFirst()
    {
        var harness = Build();
        var tile = new Vector3Int(110, 100, 0);
        PlaceCorpse(harness, 11, tile);
        Place(harness, 12, tile, nonBlockingKind: NonBlockingKind.Tiny);
        Place(harness, 13, tile, nonBlockingKind: NonBlockingKind.Phasing);
        Place(harness, 14, tile);

        var hit = HitAt(harness, tile);

        CollectionAssert.AreEqual(new[] { 13, 14, 12, 11 }, hit.OccupantEntityIds);
    }

    [TestMethod]
    public void ALargeFootprint_IsInTheHitOnEveryTileItCovers()
    {
        var harness = Build();
        PlaceChest(harness, 10, new Vector3Int(110, 100, 0), size: 2);

        var hit = HitAt(harness, new Vector3Int(111, 101, 0));

        CollectionAssert.AreEqual(new[] { 10 }, hit.OccupantEntityIds);
    }

    [TestMethod]
    public void APlayersDropOnAShopkeeper_FollowsTheDropRule()
    {
        var harness = Build();
        Place(harness, 10, AdjacentTile);
        harness.ComponentManager.Merge(10, new ContainerComponent());
        harness.ComponentManager.Merge(10, new ShopComponent(acceptedItems: null, buyMultiplier: 1.2f, sellMultiplier: 0.8f));
        var stackInstanceId = GivePlayerAPotion(harness);
        var hit = HitAt(harness, AdjacentTile);

        Assert.IsFalse(harness.Handler.IsDropRefusedAt(PlayerPotion(stackInstanceId), hit, Point.Zero));
        harness.Handler.TryDrop(PlayerPotion(stackInstanceId), hit, Point.Zero);

        Assert.AreEqual((ItemDrop.WholeStackOf(stackInstanceId), AdjacentTile), harness.Drops.PlacedDrops.Single());
    }

    [TestMethod]
    public void APlayersDragOntoAContainer_GoesThroughTheDropRule_OnEveryFootprintTile()
    {
        var footprint = new[] { AdjacentTile, AdjacentTile + new Vector3Int(1, 0, 0), AdjacentTile + new Vector3Int(0, 1, 0), AdjacentTile + new Vector3Int(1, 1, 0) };
        var harness = Build();
        PlaceChest(harness, 10, AdjacentTile, size: 2);
        var stackInstanceId = GivePlayerAPotion(harness);

        foreach (var tile in footprint)
        {
            var hit = HitAt(harness, tile);
            Assert.IsFalse(harness.Handler.IsDropRefusedAt(PlayerPotion(stackInstanceId), hit, Point.Zero), $"Refused at {tile}.");
            Assert.IsTrue(harness.Handler.TryDrop(PlayerPotion(stackInstanceId), hit, Point.Zero));
        }

        CollectionAssert.AreEqual(footprint.Select(tile => (ItemDrop.WholeStackOf(stackInstanceId), tile)).ToArray(), harness.Drops.PlacedDrops);
    }

    [TestMethod]
    public void AContainerTheDropRuleRefuses_LightsRed_AndTakesNothing()
    {
        var harness = Build();
        harness.Drops.AcceptsDrops = false;
        PlaceChest(harness, 10, AdjacentTile);
        var stackInstanceId = GivePlayerAPotion(harness);
        var hit = HitAt(harness, AdjacentTile);

        harness.Handler.OnDragOver(PlayerPotion(stackInstanceId), hit, Point.Zero);
        Assert.AreEqual((10, false), harness.Map.MapViewState.ContainerDropHighlight);
        Assert.IsTrue(harness.Handler.IsDropRefusedAt(PlayerPotion(stackInstanceId), hit, Point.Zero));
        Assert.IsTrue(harness.Handler.TryDrop(PlayerPotion(stackInstanceId), hit, Point.Zero), "The map claims the drop, so nothing behind it acts on it.");
        Assert.IsEmpty(harness.Drops.PlacedDrops);
    }

    [TestMethod]
    public void AContainerTheDropRuleAccepts_LightsGreen()
    {
        var harness = Build();
        PlaceCorpse(harness, 11, AdjacentTile);
        var stackInstanceId = GivePlayerAPotion(harness);

        harness.Handler.OnDragOver(PlayerPotion(stackInstanceId), HitAt(harness, AdjacentTile), Point.Zero);

        Assert.AreEqual((11, true), harness.Map.MapViewState.ContainerDropHighlight);
    }

    [TestMethod]
    public void EveryDropTheMapRefuses_SaysWhy()
    {
        var harness = Build();
        var potion = PlayerPotion(GivePlayerAPotion(harness));
        PlaceCorpse(harness, 10, AdjacentTile);
        var fromCorpse = new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: InventoryActions.AddItem(harness.ComponentManager, 10, PotionItemId, quantity: 1), OriginEntityId: 10);
        var emptyTile = HitAt(harness, new Vector3Int(99, 100, 0));
        var chestTile = new Vector3Int(100, 101, 0);
        PlaceChest(harness, 11, chestTile);
        string? ReasonOver(MapPointerHit hit, DragPayload drag) => harness.Handler.DropRefusalReasonAt(drag, hit, Point.Zero);

        Assert.IsNull(ReasonOver(emptyTile, potion));
        Assert.IsNull(ReasonOver(HitAt(harness, chestTile), fromCorpse));
        Assert.AreEqual(DropRefusalText.TakeItFirst, ReasonOver(emptyTile, fromCorpse));

        harness.Drops.AcceptsDrops = false;
        Assert.AreEqual(TestPlayerItemDrops.RefusalReason, ReasonOver(emptyTile, potion));
        Assert.AreEqual(TestPlayerItemDrops.RefusalReason, ReasonOver(HitAt(harness, chestTile), potion));
        harness.Drops.AcceptsDrops = true;

        FillLeavingRoomFor(harness, 11, units: 0);
        Assert.AreEqual(DropRefusalText.NoRoom, ReasonOver(HitAt(harness, chestTile), fromCorpse));

        harness.ComponentManager.Merge(11, new ShopComponent(acceptedItems: null, buyMultiplier: 1f, sellMultiplier: 1f));
        Assert.IsNull(ReasonOver(HitAt(harness, chestTile), potion));
        Assert.AreEqual(DropRefusalText.TakeItFirst, ReasonOver(HitAt(harness, chestTile), fromCorpse));
        harness.Map.MapViewState.OpenShopEntityId = 11;
        Assert.AreEqual(DropRefusalText.CloseTheShopFirst, ReasonOver(emptyTile, fromCorpse));
        Assert.AreEqual(DropRefusalText.BuyItFirst, ReasonOver(emptyTile, fromCorpse with { OriginEntityId = 11 }));
        Assert.AreEqual(DropRefusalText.NotForSale, ReasonOver(emptyTile, new DragPayload(DragPayloadOrigin.Currency, CurrencyType: Game.Modules.Currency.CurrencyType.Gold, OriginEntityId: 11)));
    }

    [TestMethod]
    public void ADropOnAnEmptyTile_PutsTheWholeStackOnTheGroundThere()
    {
        var harness = Build();
        var stackInstanceId = GivePlayerAPotion(harness);
        var hit = HitAt(harness, AdjacentTile);

        Assert.IsFalse(harness.Handler.IsDropRefusedAt(PlayerPotion(stackInstanceId), hit, Point.Zero));
        Assert.IsTrue(harness.Handler.TryDrop(PlayerPotion(stackInstanceId), hit, Point.Zero));

        CollectionAssert.AreEqual(new[] { (ItemDrop.WholeStackOf(stackInstanceId), AdjacentTile) }, harness.Drops.PlacedDrops);
    }

    [TestMethod]
    public void Currency_DropsAllOfIt()
    {
        var harness = Build();
        var goldPayload = new DragPayload(DragPayloadOrigin.Currency, CurrencyType: CurrencyType.Gold, OriginEntityId: PlayerEntityId);

        harness.Handler.TryDrop(goldPayload, HitAt(harness, PlayerPosition), Point.Zero);

        Assert.AreEqual(ItemDrop.OfCurrency(CurrencyType.Gold, TransferAmount.Whole), harness.Drops.PlacedDrops.Single().Drop);
    }

    [TestMethod]
    public void PartOfACurrency_IsPutDown_ByCtrlOrByWhatIsAnswered()
    {
        var harness = Build();
        harness.Map.ComponentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 21, credits: 0));
        var gold = new DragPayload(DragPayloadOrigin.Currency, CurrencyType: CurrencyType.Gold, OriginEntityId: PlayerEntityId);
        harness.Prompt.Answer = 7;

        harness.Handler.TryDrop(gold.WithAmountFor(KeyModifiers.Control, 21), HitAt(harness, PlayerPosition), Point.Zero);
        harness.Handler.TryDrop(gold.WithAmountFor(KeyModifiers.Shift, 21), HitAt(harness, PlayerPosition), Point.Zero);

        CollectionAssert.AreEqual(
            new[] { ItemDrop.OfCurrency(CurrencyType.Gold, TransferAmount.Half), ItemDrop.OfCurrency(CurrencyType.Gold, TransferAmount.Exactly(7)) },
            harness.Drops.PlacedDrops.Select(placed => placed.Drop).ToArray());
        Assert.AreEqual(("Gold", "Drop", 21), (harness.Prompt.Requests.Single().Title.Text, harness.Prompt.Requests.Single().AcceptLabel.Text, harness.Prompt.Requests.Single().Maximum));
    }

    [TestMethod]
    public void AGroundDropTheGameRefuses_IsRefused_AndClaimed()
    {
        var harness = Build();
        harness.Drops.AcceptsDrops = false;
        var stackInstanceId = GivePlayerAPotion(harness);
        var hit = HitAt(harness, DistantTile);

        Assert.IsTrue(harness.Handler.IsDropRefusedAt(PlayerPotion(stackInstanceId), hit, Point.Zero));
        Assert.IsTrue(harness.Handler.TryDrop(PlayerPotion(stackInstanceId), hit, Point.Zero), "The map claims the drop, so nothing behind it acts on it.");
        Assert.IsEmpty(harness.Drops.PlacedDrops);
    }

    [TestMethod]
    public void SomethingFromAnotherInventory_IsNeverPutOnTheGround()
    {
        var harness = Build();
        var fromCorpse = new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: 99, OriginEntityId: 10);
        var hit = HitAt(harness, AdjacentTile);

        Assert.IsTrue(harness.Handler.IsDropRefusedAt(fromCorpse, hit, Point.Zero));
        harness.Handler.TryDrop(fromCorpse, hit, Point.Zero);
        Assert.IsEmpty(harness.Drops.PlacedDrops);
    }

    [TestMethod]
    public void AnItemFromAShop_IsRefusedOnAChest()
    {
        var harness = Build();
        PlaceChest(harness, 10, AdjacentTile);
        harness.ComponentManager.Merge(20, new ShopComponent(acceptedItems: null, buyMultiplier: 1.2f, sellMultiplier: 0.8f));
        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, 20, PotionItemId, quantity: 1);
        var shopPotion = new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: stackInstanceId, OriginEntityId: 20);

        Assert.IsTrue(harness.Handler.IsDropRefusedAt(shopPotion, HitAt(harness, AdjacentTile), Point.Zero));
    }

    private static DragPayload FromHotbarSlot(uint stackInstanceId) =>
        new(DragPayloadOrigin.HotbarSlot, ItemStackInstanceId: stackInstanceId, OriginSlot: HotkeySlot.Slot1);

    private static void FillWithStacks(Harness harness, int entityId)
    {
        for (var stackIndex = 0; stackIndex < InventoryCapacity.MaxNonPlayerStackCount; stackIndex++)
        {
            harness.ComponentManager.GetMultiPool<InventoryItemStackComponent>().Add(entityId, new InventoryItemStackComponent(PotionItemId, 1));
        }
    }

    [TestMethod]
    public void AnItemFromAHotbarSlot_OverAnAdjacentChest_IsLeftToTheHotbar()
    {
        var harness = Build();
        PlaceChest(harness, 10, AdjacentTile);
        var stackInstanceId = GivePlayerAPotion(harness);

        var hit = HitAt(harness, AdjacentTile);

        harness.Handler.OnDragOver(FromHotbarSlot(stackInstanceId), hit, Point.Zero);

        Assert.IsNull(harness.Map.MapViewState.ContainerDropHighlight);
        Assert.IsFalse(harness.Handler.IsDropRefusedAt(FromHotbarSlot(stackInstanceId), hit, Point.Zero));
        Assert.IsFalse(harness.Handler.TryDrop(FromHotbarSlot(stackInstanceId), hit, Point.Zero));
        Assert.IsTrue(Holds(harness, PlayerEntityId, stackInstanceId));
    }

    [TestMethod]
    public void AnItemFromAHotbarSlot_OverATileWithNoContainer_IsLeftToTheHotbar()
    {
        var harness = Build();
        var stackInstanceId = GivePlayerAPotion(harness);
        var hit = HitAt(harness, AdjacentTile);

        Assert.IsFalse(harness.Handler.IsDropRefusedAt(FromHotbarSlot(stackInstanceId), hit, Point.Zero));
        Assert.IsFalse(harness.Handler.TryDrop(FromHotbarSlot(stackInstanceId), hit, Point.Zero));
        Assert.IsTrue(Holds(harness, PlayerEntityId, stackInstanceId));
    }

    [TestMethod]
    public void TheHighlight_ClearsOffAContainer_AndWhenTheDragEnds()
    {
        var harness = Build();
        PlaceChest(harness, 10, AdjacentTile);
        var payload = PlayerPotion(GivePlayerAPotion(harness));
        harness.Handler.OnDragOver(payload, HitAt(harness, AdjacentTile), Point.Zero);

        harness.Handler.OnDragOver(payload, HitAt(harness, DistantTile), Point.Zero);
        Assert.IsNull(harness.Map.MapViewState.ContainerDropHighlight);

        harness.Handler.OnDragOver(payload, HitAt(harness, AdjacentTile), Point.Zero);
        harness.Handler.OnDragEnded(payload);
        Assert.IsNull(harness.Map.MapViewState.ContainerDropHighlight);
    }

    [TestMethod]
    public void AnActionDraggedFromAHotbarSlot_IsLeftToTheHotbar()
    {
        var harness = Build();
        var fromSlot = new DragPayload(DragPayloadOrigin.HotbarSlot, ActionId: Guid.NewGuid(), OriginSlot: HotkeySlot.Slot1);
        var hit = HitAt(harness, AdjacentTile);

        Assert.IsFalse(harness.Handler.IsDropRefusedAt(fromSlot, hit, Point.Zero));
        Assert.IsFalse(harness.Handler.TryDrop(fromSlot, hit, Point.Zero));
    }

    private static DragPayload PartOf(Harness harness, uint stackInstanceId, KeyModifiers modifiers) =>
        PlayerPotion(stackInstanceId).WithAmountFor(modifiers, 20);

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACtrlDrag_PutsHalfTheStackDown_AndAShiftDragWhatIsAnswered(bool isOntoAChest)
    {
        var harness = Build();
        if (isOntoAChest)
        {
            PlaceChest(harness, 10, AdjacentTile);
        }

        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 20);
        var hit = HitAt(harness, AdjacentTile);

        Assert.IsTrue(harness.Handler.TryDrop(PartOf(harness, stackInstanceId, KeyModifiers.Control), hit, Point.Zero));
        Assert.IsTrue(harness.Handler.TryDrop(PartOf(harness, stackInstanceId, KeyModifiers.Shift), hit, Point.Zero));
        Assert.HasCount(1, harness.Drops.PlacedDrops, "Cancelled: nothing more is put down.");
        harness.Prompt.Answer = 7;
        Assert.IsTrue(harness.Handler.TryDrop(PartOf(harness, stackInstanceId, KeyModifiers.Shift), hit, Point.Zero));

        CollectionAssert.AreEqual(
            new[] { (ItemDrop.OfStack(stackInstanceId, TransferAmount.Half), AdjacentTile), (ItemDrop.OfStack(stackInstanceId, TransferAmount.Exactly(7)), AdjacentTile) },
            harness.Drops.PlacedDrops);
        Assert.AreEqual(isOntoAChest ? "Add" : "Drop", harness.Prompt.Requests[0].AcceptLabel.Text);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void SeveralStacks_ArePutDownAsOneDrop_AskedForOnce(bool isOntoAChest)
    {
        var harness = Build();
        if (isOntoAChest)
        {
            PlaceChest(harness, 10, AdjacentTile);
        }

        var stacks = new ItemStackInstanceIds(
        [
            InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 5),
            InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, Guid.NewGuid(), quantity: 2),
        ]);
        var several = new DragPayload(DragPayloadOrigin.InventoryCell, SeveralStacks: new DraggedStacks(stacks, stacks[1]), OriginEntityId: PlayerEntityId);
        var hit = HitAt(harness, AdjacentTile);
        harness.Prompt.Answer = 3;

        Assert.IsFalse(harness.Handler.IsDropRefusedAt(several, hit, Point.Zero));
        Assert.IsTrue(harness.Handler.TryDrop(several, hit, Point.Zero));
        Assert.IsTrue(harness.Handler.TryDrop(several.WithAmountFor(KeyModifiers.Shift, 5), hit, Point.Zero));

        CollectionAssert.AreEqual(
            new[] { (ItemDrop.OfStacks(stacks, TransferAmount.Whole), AdjacentTile), (ItemDrop.OfStacks(stacks, TransferAmount.Exactly(3)), AdjacentTile) },
            harness.Drops.PlacedDrops);
        Assert.AreEqual(5, harness.Prompt.Requests.Single().Maximum);
    }

    [TestMethod]
    [DataRow(true, 5)]
    [DataRow(false, 20)]
    public void AShiftDragOntoAChest_AsksUpToItsRoom_KnownOnlyInReach(bool isInReach, int expectedMaximum)
    {
        var harness = Build();
        var tile = isInReach ? AdjacentTile : DistantTile;
        PlaceChest(harness, 10, tile);
        FillLeavingRoomFor(harness, 10, units: 5);
        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, PotionItemId, quantity: 20);

        harness.Handler.TryDrop(PartOf(harness, stackInstanceId, KeyModifiers.Shift), HitAt(harness, tile), Point.Zero);

        Assert.AreEqual(expectedMaximum, harness.Prompt.Requests.Single().Maximum);
    }

    private const int PileEntityId = 10;
    private const int CorpseEntityId = 11;
    private static readonly GameTime OneFrame = new(TimeSpan.Zero, TimeSpan.FromSeconds(1 / 60.0));

    /// <summary>A pile and a corpse on AdjacentTile, both labelled, where a drop goes into the corpse.</summary>
    private static Harness BuildWithAPileUnderACorpse()
    {
        var harness = Build();
        Place(harness, PileEntityId, AdjacentTile, nonBlockingKind: NonBlockingKind.None);
        harness.ComponentManager.Merge(PileEntityId, new ContainerComponent());
        harness.ComponentManager.Merge(PileEntityId, new ItemPileComponent());
        harness.ComponentManager.Merge(PileEntityId, new CurrencyComponent(5, 0));
        PlaceCorpse(harness, CorpseEntityId, AdjacentTile);
        harness.ComponentManager.Merge(CorpseEntityId, new CurrencyComponent(7, 0));
        harness.Map.MapViewState.TargetingMode = TargetingMode.Ground;
        return harness;
    }

    private static Point HoldAltOverTheLabelOf(Harness harness, int entityId)
    {
        var mapWindow = harness.Map.MapWindow;
        harness.Map.PointerState.HeldModifiers = KeyModifiers.Alt;
        mapWindow.Update(OneFrame);
        var center = mapWindow.ItemLabels.Labels.Single(label => label.EntityId == entityId).Area.Center;
        var cursor = new Point((int)mapWindow.ContentAbsolutePosition.X + center.X, (int)mapWindow.ContentAbsolutePosition.Y + center.Y);
        harness.Map.PointerState.CursorPosition = cursor;
        mapWindow.IsPointerOver = true;
        mapWindow.Update(OneFrame);
        return cursor;
    }

    [TestMethod]
    [DataRow(KeyModifiers.Alt)]
    [DataRow(KeyModifiers.Alt | KeyModifiers.Shift)]
    public void AnArmedDropOnALabel_GoesOnlyIntoWhatItNames(KeyModifiers clickModifiers)
    {
        var harness = BuildWithAPileUnderACorpse();
        var targeting = harness.Map.ActionTargetingController;
        _ = new ArmedDropHover(harness.Map.MapView, harness.Map.MapViewState, new DropCursorText(new CursorTextContent(harness.Map.PointerState, TestFonts.Shared), targeting), targeting);
        var drop = ItemDrop.OneUnitOf(GivePlayerAPotion(harness));
        targeting.ArmDrop(drop, HotkeySlot.Slot5);

        var onPile = HoldAltOverTheLabelOf(harness, PileEntityId);
        Assert.IsTrue(harness.Map.MapWindow.IsArmedConfirmRefused);
        Assert.AreEqual((PileEntityId, false), harness.Map.MapViewState.ContainerDropHighlight);
        harness.Map.MapWindow.HandleClick(onPile, clickModifiers);
        targeting.HandleHotkeySlotPress(HotkeySlot.Slot5);
        Assert.IsEmpty(harness.Drops.PlacedDrops);
        Assert.AreEqual(drop, harness.Map.MapViewState.ArmedDrop, "A refused drop stays armed.");

        var onCorpse = HoldAltOverTheLabelOf(harness, CorpseEntityId);
        Assert.IsFalse(harness.Map.MapWindow.IsArmedConfirmRefused);
        Assert.AreEqual((CorpseEntityId, true), harness.Map.MapViewState.ContainerDropHighlight);
        harness.Map.MapWindow.HandleClick(onCorpse, clickModifiers);
        Assert.AreEqual((drop, AdjacentTile), harness.Drops.PlacedDrops.Single());
    }

    [TestMethod]
    public void ADraggedDropOnALabel_GoesOnlyIntoWhatItNames()
    {
        var harness = BuildWithAPileUnderACorpse();
        var stackInstanceId = GivePlayerAPotion(harness);
        var payload = PlayerPotion(stackInstanceId);

        var onPile = HoldAltOverTheLabelOf(harness, PileEntityId);
        var pileTarget = harness.Map.MapWindow.DropTargetFor(payload, onPile);
        harness.Handler.OnDragOver(payload, pileTarget, onPile);
        Assert.IsTrue(harness.Handler.IsDropRefusedAt(payload, pileTarget, onPile));
        Assert.AreEqual((PileEntityId, false), harness.Map.MapViewState.ContainerDropHighlight);
        harness.Handler.TryDrop(payload, pileTarget, onPile);
        Assert.IsEmpty(harness.Drops.PlacedDrops);

        var onCorpse = HoldAltOverTheLabelOf(harness, CorpseEntityId);
        var corpseTarget = harness.Map.MapWindow.DropTargetFor(payload, onCorpse);
        harness.Handler.OnDragOver(payload, corpseTarget, onCorpse);
        Assert.IsFalse(harness.Handler.IsDropRefusedAt(payload, corpseTarget, onCorpse));
        Assert.AreEqual((CorpseEntityId, true), harness.Map.MapViewState.ContainerDropHighlight);
        harness.Handler.TryDrop(payload, corpseTarget, onCorpse);
        Assert.AreEqual((ItemDrop.WholeStackOf(stackInstanceId), AdjacentTile), harness.Drops.PlacedDrops.Single());
    }

    [TestMethod]
    public void AToggleRePressedOverALabelThatRefusesIt_StaysArmed_NeverPutDownAtThePlayersFeet()
    {
        var harness = BuildWithAPileUnderACorpse();
        harness.ComponentManager.Merge(PlayerEntityId, new ActionLockComponent());
        var toggleItemId = Guid.NewGuid();
        harness.ItemCatalog.Register(new ItemDefinition(
            toggleItemId, "Test Idol", null, "i", Color.White, Tags: [Game.Tags.GameTags.TargetingSelf], Effects: [],
            Activator: new ToggleItemActivator(new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 1)), Toggle: new ToggleSpec(null)));
        var stackInstanceId = InventoryActions.AddItem(harness.ComponentManager, PlayerEntityId, toggleItemId, quantity: 1);
        harness.ComponentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(HotkeySlot.Slot5, stackInstanceId));
        var targeting = harness.Map.ActionTargetingController;
        targeting.HandleHotkeySlotPress(HotkeySlot.Slot5);
        Assert.IsNotNull(targeting.AimedDrop);

        HoldAltOverTheLabelOf(harness, PileEntityId);
        PressAgainAfterADoubleTap(targeting);
        Assert.IsNotNull(targeting.AimedDrop);

        harness.Map.MapWindow.IsPointerOver = false;
        harness.Map.MapWindow.Update(OneFrame);
        PressAgainAfterADoubleTap(targeting);
        Assert.IsNull(targeting.AimedDrop, "Off the map a re-press uses it on the player.");
    }

    private static void PressAgainAfterADoubleTap(ActionTargetingController targeting)
    {
        for (var frame = 0; frame <= UiInputController.DoubleClickWindowFrames; frame++)
        {
            targeting.AdvanceInputFrame();
        }

        targeting.HandleHotkeySlotPress(HotkeySlot.Slot5);
    }

    private static void FillLeavingRoomFor(Harness harness, int entityId, int units)
    {
        InventoryActions.AddItem(harness.ComponentManager, entityId, PotionItemId, quantity: (ushort)(InventoryActions.DefaultMaxStackSize - units));
        for (var added = 1; added < InventoryCapacity.MaxNonPlayerStackCount; added++)
        {
            InventoryActions.AddItem(harness.ComponentManager, entityId, Guid.NewGuid(), quantity: 1);
        }
    }
}
