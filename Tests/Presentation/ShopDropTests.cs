using Engine.Events;
using Engine.Math;
using Engine.Tags;
using Game.Floors;
using Game.Modules.Actions.Components;
using Game.Modules.Containers.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Game.Tags;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Presentation.UI;
using Presentation.UI.Inventory;
using Presentation.UI.Shops;

namespace Tests.Presentation;

/// <summary>What the player puts down on a shop opens it, with that in their trade column.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ShopDropTests
{
    private const int PlayerEntityId = TestMapWindows.PlayerEntityId;
    private const int ShopEntityId = 10;
    private const int TradePlayerEntityId = 20;
    private const int TradeShopEntityId = 21;
    private static readonly Vector3Int PlayerPosition = new(20, 20, 0);
    private static readonly Vector3Int AdjacentTile = new(21, 20, 0);
    private static readonly Vector3Int FarTile = new(22, 20, 0);
    private static readonly Guid TradedItemId = Guid.NewGuid();
    private static readonly Guid UntradedItemId = Guid.NewGuid();
    private static readonly Guid PlayerLockedItemId = Guid.NewGuid();

    private sealed record Fixture(TestMapWindows.MapWindowHarness Map, List<int> OpenedShops)
    {
        public ActionTargetingController Targeting => Map.ActionTargetingController;

        public MapViewState State => Map.MapViewState;

        public uint Give(Guid itemId, ushort quantity = 1) => InventoryActions.AddItem(Map.ComponentManager, PlayerEntityId, itemId, quantity);

        public int QuantityHeldBy(int entityId)
        {
            var stacks = new List<InventoryItemStackComponent>();
            InventoryQueries.CopyStacksForEntity(Map.ComponentManager.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
            return stacks.Sum(stack => stack.Quantity);
        }
    }

    private static Fixture Build(Vector3Int shopTile)
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(TradedItemId, "Traded", null, "t", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10));
        itemCatalog.Register(new ItemDefinition(UntradedItemId, "Untraded", null, "u", Color.White, Tags: [], Effects: [], GoldValue: 10));
        itemCatalog.Register(new ItemDefinition(PlayerLockedItemId, "Locked", null, "l", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10, CanTrade: false));
        var map = TestMapWindows.Create(60, 60, 1, PlayerPosition, itemCatalog: itemCatalog);
        var components = map.ComponentManager;
        map.MapViewState.ReservedEntityIds = new ReservedEntityIds(TradePlayerEntityId, TradeShopEntityId);

        var transform = new TransformComponent(shopTile, new Vector2Byte(1, 1));
        components.Merge(ShopEntityId, transform);
        map.World.PlaceEntityOnMap(ShopEntityId, shopTile, ref transform);
        map.World.EntityKeys.Issue(ShopEntityId);
        components.Merge(ShopEntityId, new ContainerComponent());
        components.Merge(ShopEntityId, new ShopComponent(acceptedItems: GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1f, sellMultiplier: 1f));

        var inventoryView = new InventoryView(components, itemCatalog, map.World);
        var shopCommands = new ShopCommands(components, itemCatalog, new EventBus(), map.World);
        map.ActionTargetingController.ShopDrops = new ShopDrops(
            map.MapView, map.MapViewState, TestActionStateViews.Over(components, itemCatalog: itemCatalog),
            new StackMoves(itemCatalog, inventoryView, new ShopView(components), new InventoryCommands(components, itemCatalog, map.World), shopCommands),
            new CurrencyMoves(new CurrencyView(components), new CurrencyCommands(components), shopCommands),
            map.MapWindow, map.PlayerMovement);
        var openedShops = new List<int>();
        map.MapWindow.OnOpenContainerRequested = (entityId, _) =>
        {
            openedShops.Add(entityId);
            map.MapViewState.OpenShopEntityId = entityId;
        };
        return new Fixture(map, openedShops);
    }

    [TestMethod]
    public void AStackPutDownOnAShopBesideThePlayer_OpensItWithTheAmountInTheTrade()
    {
        var fixture = Build(AdjacentTile);
        var drop = ItemDrop.OfStack(fixture.Give(TradedItemId, quantity: 5), TransferAmount.Exactly(2));
        Assert.IsNull(fixture.Targeting.WhyNotPutDown(drop, AdjacentTile));

        fixture.Targeting.PutDown(drop, AdjacentTile);

        CollectionAssert.AreEqual(new[] { ShopEntityId }, fixture.OpenedShops);
        Assert.AreEqual(2, fixture.QuantityHeldBy(TradePlayerEntityId));
        Assert.AreEqual(3, fixture.QuantityHeldBy(PlayerEntityId));
        Assert.AreEqual(0, fixture.QuantityHeldBy(ShopEntityId), "Nothing is sold yet.");
    }

    [TestMethod]
    public void GoldAndSeveralStacks_JoinTheTradeOfTheShopAlreadyOpen_WhichStaysOpen()
    {
        var fixture = Build(AdjacentTile);
        fixture.Map.ComponentManager.Merge(PlayerEntityId, new CurrencyComponent(gold: 50, credits: 0));
        fixture.State.OpenShopEntityId = ShopEntityId;

        fixture.Targeting.PutDown(ItemDrop.OfCurrency(CurrencyType.Gold, TransferAmount.Exactly(20)), AdjacentTile);
        fixture.Targeting.PutDown(ItemDrop.OfStacks(new ItemStackInstanceIds([fixture.Give(TradedItemId, quantity: 3)]), TransferAmount.Whole), AdjacentTile);

        Assert.IsEmpty(fixture.OpenedShops);
        Assert.AreEqual(20, fixture.Map.ComponentManager.GetPackedPool<CurrencyComponent>().GetReadonly(TradePlayerEntityId).Gold);
        Assert.AreEqual(3, fixture.QuantityHeldBy(TradePlayerEntityId));
    }

    [TestMethod]
    public void WhatTheTradeWouldRefuse_OpensNothing_AndSaysWhy()
    {
        var fixture = Build(AdjacentTile);
        var untraded = ItemDrop.WholeStackOf(fixture.Give(UntradedItemId));
        Assert.AreEqual(DropRefusalText.ShopWontTakeThis, fixture.Targeting.WhyNotPutDown(untraded, AdjacentTile));
        Assert.AreEqual(DropRefusalText.PlayerLocked, fixture.Targeting.WhyNotPutDown(ItemDrop.WholeStackOf(fixture.Give(PlayerLockedItemId)), AdjacentTile));

        fixture.Targeting.PutDown(untraded, AdjacentTile);
        Assert.IsEmpty(fixture.OpenedShops);
        Assert.AreEqual(2, fixture.QuantityHeldBy(PlayerEntityId));

        fixture.State.OpenShopEntityId = ShopEntityId + 1;
        Assert.AreEqual(DropRefusalText.CloseTheShopFirst, fixture.Targeting.WhyNotPutDown(ItemDrop.WholeStackOf(fixture.Give(TradedItemId)), AdjacentTile));
    }

    private static void StepPlayerTo(Fixture fixture, Vector3Int tile)
    {
        var map = fixture.Map;
        var transform = map.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId);
        map.World.MoveEntity(PlayerEntityId, tile, transform);
        TestTransforms.Set(map.ComponentManager, PlayerEntityId, transform with { Position = tile });
        map.Steps.Advance(TestEntitySteps.Move(PlayerEntityId, transform.Position.X, transform.Position.Y, tile.X, tile.Y));
        map.ActionTargetingController.FlushBufferedActivation();
        for (var frame = 0; frame <= MapEntityMotion.MaximumDodgeStepFrames; frame++)
        {
            map.MapWindow.Update(new GameTime());
            map.Steps.Advance();
        }
    }

    [TestMethod]
    public void AShopOutOfReach_IsWalkedTo_AndOpensOnArrival_ButNotWhilePaused()
    {
        var fixture = Build(FarTile);
        var drop = ItemDrop.WholeStackOf(fixture.Give(TradedItemId));
        fixture.State.IsPausedByPlayer = true;
        Assert.AreEqual(DropRefusalText.TooFarAway, fixture.Targeting.WhyNotPutDown(drop, FarTile));
        fixture.Targeting.PutDown(drop, FarTile);
        Assert.IsNull(fixture.Map.PlayerMovement.ArrivalLabel);
        fixture.State.IsPausedByPlayer = false;

        Assert.IsNull(fixture.Targeting.WhyNotPutDown(drop, FarTile));
        fixture.Targeting.PutDown(drop, FarTile);

        Assert.IsEmpty(fixture.OpenedShops);
        Assert.AreEqual(1, fixture.QuantityHeldBy(PlayerEntityId), "Kept until the player gets there.");
        Assert.AreEqual("Trade", fixture.Map.PlayerMovement.ArrivalLabel);

        StepPlayerTo(fixture, AdjacentTile);
        CollectionAssert.AreEqual(new[] { ShopEntityId }, fixture.OpenedShops);
        Assert.AreEqual(1, fixture.QuantityHeldBy(TradePlayerEntityId));
    }

    [TestMethod]
    public void WithWalkIntoRangeOff_AShopOutOfReach_IsRefused()
    {
        var fixture = Build(FarTile);
        fixture.Targeting.WalksIntoRange = false;
        var drop = ItemDrop.WholeStackOf(fixture.Give(TradedItemId));

        Assert.AreEqual(DropRefusalText.TooFarAway, fixture.Targeting.WhyNotPutDown(drop, FarTile));
        fixture.Targeting.PutDown(drop, FarTile);

        Assert.IsNull(fixture.Map.PlayerMovement.ArrivalLabel);
        Assert.IsEmpty(fixture.OpenedShops);
    }

    [TestMethod]
    public void WhatIsGoneOrInUseOnArrival_IsNotStaged_AndTheCursorSaysWhy()
    {
        foreach (var isInUse in new[] { false, true })
        {
            var fixture = Build(FarTile);
            var stackInstanceId = fixture.Give(TradedItemId);
            var refusals = new List<string>();
            fixture.Map.PlayerMovement.WalkRefused += refusals.Add;
            fixture.Targeting.PutDown(ItemDrop.WholeStackOf(stackInstanceId), FarTile);
            if (isInUse)
            {
                fixture.Map.ComponentManager.Merge(PlayerEntityId, new PendingItemActivationComponent(stackInstanceId, default));
            }
            else
            {
                fixture.Map.ComponentManager.GetMultiPool<InventoryItemStackComponent>().Remove(PlayerEntityId);
            }

            StepPlayerTo(fixture, AdjacentTile);

            Assert.HasCount(1, fixture.OpenedShops);
            Assert.AreEqual(0, fixture.QuantityHeldBy(TradePlayerEntityId));
            CollectionAssert.AreEqual(new[] { isInUse ? DropRefusalText.InUse : DropRefusalText.NothingToMove }, refusals);
        }
    }

    [TestMethod]
    public void AnArmedDropOnADistantShop_StaysArmedWhenTheWalkIsRefused_AndDisarmsWhenItBegins()
    {
        var fixture = Build(FarTile);
        var refusals = new List<string>();
        fixture.Map.PlayerMovement.WalkRefused += refusals.Add;
        fixture.Targeting.ArmDrop(ItemDrop.WholeStackOf(fixture.Give(TradedItemId)));
        var otherItem = new ItemDefinition(Guid.NewGuid(), "Other", null, "o", Color.White, Tags: [], Effects: []);
        fixture.Map.ComponentManager.Merge(PlayerEntityId, PendingWindupComponent.ForItem(uint.MaxValue, otherItem, null, default, readyAtFrame: 1000));
        fixture.Targeting.TryConfirmActivationAtTile(FarTile);
        Assert.HasCount(1, refusals);
        Assert.IsTrue(fixture.State.IsAnythingArmed);

        fixture.Map.ComponentManager.GetPackedPool<PendingWindupComponent>().Remove(PlayerEntityId);
        fixture.Targeting.TryConfirmActivationAtTile(FarTile);
        Assert.IsFalse(fixture.State.IsAnythingArmed);
        Assert.AreEqual("Trade", fixture.Map.PlayerMovement.ArrivalLabel);
    }

    [TestMethod]
    public void AnArmedDropConfirmedOnAShop_DoesWhatADragThereDoes_AndDisarms()
    {
        var fixture = Build(AdjacentTile);
        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(fixture.Give(TradedItemId, quantity: 2)));

        fixture.Targeting.TryConfirmActivationAtTile(AdjacentTile);

        Assert.IsFalse(fixture.State.IsAnythingArmed);
        CollectionAssert.AreEqual(new[] { ShopEntityId }, fixture.OpenedShops);
        Assert.AreEqual(1, fixture.QuantityHeldBy(TradePlayerEntityId));

        fixture.State.OpenShopEntityId = null;
        fixture.Targeting.ArmDrop(ItemDrop.OneUnitOf(fixture.Give(UntradedItemId)));
        fixture.Targeting.TryConfirmActivationAtTile(AdjacentTile);
        Assert.IsTrue(fixture.State.IsAnythingArmed, "A refused drop stays armed.");
        Assert.HasCount(1, fixture.OpenedShops);
    }
}
