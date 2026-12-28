using Engine.ECS.Components;
using Engine.Events;
using Engine.Math;
using Game.Floors;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.Shops;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.UI.Inventory;
using Presentation.Input.DragDrop;
using Presentation.UI;

namespace Tests.Presentation;

[TestClass]
public sealed class TradeDropRefusalTests
{
    private const int PlayerEntityId = 1;
    private const int ShopEntityId = 2;
    private const int TradePlayerEntityId = 3;
    private const int TradeShopEntityId = 4;
    private const int OtherEntityId = 5;

    private static InventoryTransferDropHandler BuildHandler(int goldHolderEntityId)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
        componentManager.Merge(ShopEntityId, new Game.Modules.Shops.Components.ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([Game.Tags.GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(goldHolderEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 10, credits: 0));

        var itemCatalog = new ItemCatalog();
        var playerQuery = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var mapViewState = new MapViewState { OpenShopEntityId = ShopEntityId, ReservedEntityIds = new ReservedEntityIds(TradePlayerEntityId, TradeShopEntityId) };

        return new InventoryTransferDropHandler(mapViewState, new ShopView(componentManager), new CurrencyView(componentManager), new InventoryView(componentManager, itemCatalog, playerQuery), new StackMoves(itemCatalog, new InventoryView(componentManager, itemCatalog, playerQuery), new ShopView(componentManager), new InventoryCommands(componentManager, itemCatalog, playerQuery), new ShopCommands(componentManager, itemCatalog, new EventBus(), playerQuery)), new CurrencyMoves(new CurrencyView(componentManager), new CurrencyCommands(componentManager), new ShopCommands(componentManager, itemCatalog, new EventBus(), playerQuery)), playerQuery, new TestAmountPrompt());
    }

    private static bool IsGoldFromRefusedOn(int originEntityId, int destinationEntityId) =>
        BuildHandler(goldHolderEntityId: originEntityId).IsDropRefusedAt(new DragPayload(DragPayloadOrigin.Currency, CurrencyType: CurrencyType.Gold, OriginEntityId: originEntityId), new InventoryDropTarget(destinationEntityId), Point.Zero);

    [TestMethod]
    [DataRow(PlayerEntityId)]
    [DataRow(TradePlayerEntityId)]
    [DataRow(OtherEntityId)]
    public void TheShopsCurrency_IsRefusedAnywhereButItsTradeColumn(int destinationEntityId) =>
        Assert.IsTrue(IsGoldFromRefusedOn(ShopEntityId, destinationEntityId));

    [TestMethod]
    public void TheShopsCurrency_OnItsTradeColumn_IsNotRefused() =>
        Assert.IsFalse(IsGoldFromRefusedOn(ShopEntityId, TradeShopEntityId));

    [TestMethod]
    public void TheShopsCurrency_BackOnTheShop_IsNotRefused() =>
        Assert.IsFalse(IsGoldFromRefusedOn(ShopEntityId, ShopEntityId));

    [TestMethod]
    public void ThePlayersCurrency_OnTheShopsTradeColumn_IsRefused() =>
        Assert.IsTrue(IsGoldFromRefusedOn(PlayerEntityId, TradeShopEntityId));

    [TestMethod]
    public void ThePlayersCurrency_OnTheirTradeColumn_IsNotRefused() =>
        Assert.IsFalse(IsGoldFromRefusedOn(PlayerEntityId, TradePlayerEntityId));

    [TestMethod]
    [DataRow(PlayerEntityId, OtherEntityId, false)]
    [DataRow(TradePlayerEntityId, PlayerEntityId, false)]
    [DataRow(TradePlayerEntityId, TradeShopEntityId, true)]
    [DataRow(TradeShopEntityId, OtherEntityId, true)]
    public void Currency_IsRefusedExactlyWhereItsReleaseWouldMoveNothing(int originEntityId, int destinationEntityId, bool expectedRefused) =>
        Assert.AreEqual(expectedRefused, IsGoldFromRefusedOn(originEntityId, destinationEntityId));

    [TestMethod]
    public void AStackOverAFullTradeColumn_IsRefusedUnlessItTopsUpAStackThere()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
        var itemCatalog = new ItemCatalog();
        var playerQuery = new TestPlayerQuery(PlayerEntityId);
        var stagedItemId = Guid.NewGuid();
        var otherItemId = Guid.NewGuid();
        itemCatalog.Register(new ItemDefinition(stagedItemId, "Staged", null, "s", Color.White, Tags: [], Effects: []));
        itemCatalog.Register(new ItemDefinition(otherItemId, "Other", null, "o", Color.White, Tags: [], Effects: []));
        componentManager.Merge(ShopEntityId, new Game.Modules.Shops.Components.ShopComponent(acceptedItems: null, buyMultiplier: 1f, sellMultiplier: 1f));
        var mapViewState = new MapViewState { OpenShopEntityId = ShopEntityId, ReservedEntityIds = new ReservedEntityIds(TradePlayerEntityId, TradeShopEntityId) };
        var handler = new InventoryTransferDropHandler(mapViewState, new ShopView(componentManager), new CurrencyView(componentManager), new InventoryView(componentManager, itemCatalog, playerQuery), new StackMoves(itemCatalog, new InventoryView(componentManager, itemCatalog, playerQuery), new ShopView(componentManager), new InventoryCommands(componentManager, itemCatalog, playerQuery), new ShopCommands(componentManager, itemCatalog, new EventBus(), playerQuery)), new CurrencyMoves(new CurrencyView(componentManager), new CurrencyCommands(componentManager), new ShopCommands(componentManager, itemCatalog, new EventBus(), playerQuery)), playerQuery, new TestAmountPrompt());
        InventoryActions.AddItem(componentManager, TradePlayerEntityId, stagedItemId, quantity: 1);
        for (var added = 1; added < InventoryCapacity.MaxNonPlayerStackCount; added++)
        {
            InventoryActions.AddItem(componentManager, TradePlayerEntityId, Guid.NewGuid(), quantity: 1);
        }

        bool IsRefused(Guid itemId) => handler.IsDropRefusedAt(
            new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: InventoryActions.AddItem(componentManager, PlayerEntityId, itemId, quantity: 2), OriginEntityId: PlayerEntityId),
            new InventoryDropTarget(TradePlayerEntityId),
            Point.Zero);

        Assert.IsTrue(IsRefused(otherItemId));
        Assert.IsFalse(IsRefused(stagedItemId));
    }
}
