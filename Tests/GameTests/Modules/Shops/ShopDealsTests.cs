using Engine.ECS.Components;
using Engine.Events;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Game.Tags;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Shops;

/// <summary>A trade and a direct buy or sale are the same shop deal: valued, refused and completed by one rule.</summary>
[TestClass]
public sealed class ShopDealsTests
{
    private const int PlayerEntityId = 0;
    private const int ShopEntityId = 1;
    private const int PlayerOfferEntityId = 2;
    private const int ShopOfferEntityId = 3;

    private static readonly Guid PotionItemId = Guid.NewGuid();
    private static readonly Guid CappedItemId = Guid.NewGuid();

    private static readonly ShopComponent GeneralShop = new(acceptedItems: null, buyMultiplier: 1f, sellMultiplier: 1f);

    private sealed record Fixture(ComponentManager Manager, ShopCommands Commands, List<ShopDealCompletedEvent> Completed);

    private static Fixture Build()
    {
        var manager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 8));
        var catalog = new ItemCatalog();
        catalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10));
        catalog.Register(new ItemDefinition(CappedItemId, "Test Capped Potion", null, "c", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10, MaximumShopStock: 5));
        manager.Merge(ShopEntityId, GeneralShop);
        manager.Merge(ShopEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        var eventBus = new EventBus();
        var completed = new List<ShopDealCompletedEvent>();
        eventBus.Subscribe<ShopDealCompletedEvent>(completed.Add);
        return new Fixture(manager, new ShopCommands(manager, catalog, eventBus, TestPlayerQuery.NoPlayer), completed);
    }

    private static int GoldOf(ComponentManager manager, int entityId) =>
        manager.GetPackedPool<CurrencyComponent>().TryGetReadonly(entityId, out var currency) ? currency.Gold : 0;

    private static ShopDealStack Whole(uint stackInstanceId) => new(stackInstanceId, TransferAmount.Whole);

    private static ShopDeal TradeOf(Fixture fixture, ShopDealStack[] playerStacks, ShopDealStack[] shopStacks) =>
        new(PlayerEntityId, ShopEntityId,
            new ShopDealSide(PlayerOfferEntityId, playerStacks, GoldOf(fixture.Manager, PlayerOfferEntityId)),
            new ShopDealSide(ShopOfferEntityId, shopStacks, GoldOf(fixture.Manager, ShopOfferEntityId)));

    [TestMethod]
    public void ACompletedTrade_IsAnnouncedOnceWithBothSidesValues()
    {
        var fixture = Build();
        var bought = InventoryActions.AddItem(fixture.Manager, ShopOfferEntityId, PotionItemId, quantity: 1);
        fixture.Manager.Merge(PlayerOfferEntityId, new CurrencyComponent(gold: 100, credits: 0));
        var deal = TradeOf(fixture, [], [Whole(bought)]);
        var price = fixture.Commands.EvaluateDeal(deal).ShopOfferValue;

        Assert.AreEqual(ShopDealRefusal.None, fixture.Commands.TryCompleteDeal(deal));

        CollectionAssert.AreEqual(new[] { new ShopDealCompletedEvent(PlayerEntityId, ShopEntityId, PlayerOfferValue: 100, ShopOfferValue: price, PlayerOfferGold: 100, ShopOfferIsEmpty: false) }, fixture.Completed);
        Assert.AreEqual(1000 + 100, GoldOf(fixture.Manager, ShopEntityId));
    }

    [TestMethod]
    public void ATradeGivingGoldForNothing_IsAnnouncedWithAnEmptyShopSide()
    {
        var fixture = Build();
        fixture.Manager.Merge(PlayerOfferEntityId, new CurrencyComponent(gold: 40, credits: 0));

        Assert.AreEqual(ShopDealRefusal.None, fixture.Commands.TryCompleteDeal(TradeOf(fixture, [], [])));

        CollectionAssert.AreEqual(new[] { new ShopDealCompletedEvent(PlayerEntityId, ShopEntityId, PlayerOfferValue: 40, ShopOfferValue: 0, PlayerOfferGold: 40, ShopOfferIsEmpty: true) }, fixture.Completed);
    }

    [TestMethod]
    public void ARefusedTrade_IsNotAnnounced()
    {
        var fixture = Build();
        var bought = InventoryActions.AddItem(fixture.Manager, ShopOfferEntityId, PotionItemId, quantity: 1);

        Assert.AreEqual(ShopDealRefusal.OfferTooLow, fixture.Commands.TryCompleteDeal(TradeOf(fixture, [], [Whole(bought)])));

        Assert.IsEmpty(fixture.Completed);
    }

    [TestMethod]
    public void ADirectPurchase_PaysThePrice_AndIsAnnouncedAsAnEvenDeal()
    {
        var fixture = Build();
        var bought = InventoryActions.AddItem(fixture.Manager, ShopEntityId, PotionItemId, quantity: 1);
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 100, credits: 0));

        Assert.IsTrue(fixture.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, bought, TransferAmount.Whole));

        Assert.HasCount(1, fixture.Completed);
        Assert.AreEqual(fixture.Completed[0].PlayerOfferValue, fixture.Completed[0].ShopOfferValue);
        Assert.IsFalse(fixture.Completed[0].ShopOfferIsEmpty);
        Assert.IsLessThan(100, GoldOf(fixture.Manager, PlayerEntityId));
    }

    [TestMethod]
    public void ATradeSellingIntoAFullShop_IsRefusedAsADirectSaleIs_AndNothingMoves()
    {
        var fixture = Build();
        InventoryActions.AddItem(fixture.Manager, ShopEntityId, CappedItemId, quantity: 5);
        var offered = InventoryActions.AddItem(fixture.Manager, PlayerOfferEntityId, CappedItemId, quantity: 1);
        var sold = InventoryActions.AddItem(fixture.Manager, PlayerEntityId, CappedItemId, quantity: 1);

        Assert.AreEqual(ShopDealRefusal.ShopStockFull, fixture.Commands.TryCompleteDeal(TradeOf(fixture, [Whole(offered)], [])));
        Assert.AreEqual(ShopDealRefusal.ShopStockFull, fixture.Commands.GetSaleRefusal(PlayerEntityId, ShopEntityId, PlayerEntityId, sold, TransferAmount.Whole));

        Assert.AreEqual(1, fixture.Manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(PlayerOfferEntityId));
        Assert.AreEqual(1000, GoldOf(fixture.Manager, ShopEntityId));
    }

    [TestMethod]
    public void ARefusedTrade_StillValuesBothOffers()
    {
        var fixture = Build();
        var bought = InventoryActions.AddItem(fixture.Manager, ShopOfferEntityId, PotionItemId, quantity: 2);

        var valuation = fixture.Commands.EvaluateDeal(TradeOf(fixture, [], [Whole(bought)]));

        Assert.AreEqual(ShopDealRefusal.OfferTooLow, valuation.Refusal);
        Assert.IsGreaterThan(0, valuation.ShopOfferValue);
    }

    [TestMethod]
    public void SellingAStackInTwoHalves_PaysWhatSellingItAtOncePays()
    {
        var whole = Build();
        var wholeStack = InventoryActions.AddItem(whole.Manager, PlayerEntityId, PotionItemId, quantity: 10);
        var halves = Build();
        var halvedStack = InventoryActions.AddItem(halves.Manager, PlayerEntityId, PotionItemId, quantity: 10);

        Assert.IsTrue(whole.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, wholeStack, TransferAmount.Whole));
        Assert.IsTrue(halves.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, halvedStack, TransferAmount.Exactly(5)));
        Assert.IsTrue(halves.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, halvedStack, TransferAmount.Exactly(5)));

        Assert.AreEqual(GoldOf(whole.Manager, PlayerEntityId), GoldOf(halves.Manager, PlayerEntityId), delta: 1);
        var shopStacks = halves.Manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, shopStacks.CountForEntity(ShopEntityId));
        Assert.IsTrue(InventoryQueries.TryGetStack(shopStacks, ShopEntityId, PotionItemId, out var shopStack));
        Assert.AreEqual((ushort)10, shopStack.Quantity);
    }

    [TestMethod]
    public void BuyingAPart_MovesAndChargesForThatPart()
    {
        var fixture = Build();
        var stackInstanceId = InventoryActions.AddItem(fixture.Manager, ShopEntityId, PotionItemId, quantity: 10);
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        var price = fixture.Commands.EvaluateDeal(new ShopDeal(PlayerEntityId, ShopEntityId, new ShopDealSide(PlayerEntityId, [], 0), new ShopDealSide(ShopEntityId, [new ShopDealStack(stackInstanceId, TransferAmount.Exactly(3))], 0))).ShopOfferValue;
        var priceOfAll = fixture.Commands.EvaluateDeal(new ShopDeal(PlayerEntityId, ShopEntityId, new ShopDealSide(PlayerEntityId, [], 0), new ShopDealSide(ShopEntityId, [Whole(stackInstanceId)], 0))).ShopOfferValue;

        Assert.IsTrue(fixture.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, stackInstanceId, TransferAmount.Exactly(3)));

        Assert.IsLessThan(priceOfAll, price);
        Assert.AreEqual(1000 - price, GoldOf(fixture.Manager, PlayerEntityId));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(fixture.Manager.GetMultiPool<InventoryItemStackComponent>(), ShopEntityId, stackInstanceId, out var left));
        Assert.AreEqual((ushort)7, left.Quantity);
    }

    [TestMethod]
    public void SellingFromTheTradeColumn_PaysThePlayer()
    {
        var fixture = Build();
        var staged = InventoryActions.AddItem(fixture.Manager, PlayerOfferEntityId, PotionItemId, quantity: 4);

        Assert.IsTrue(fixture.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerOfferEntityId, staged, TransferAmount.Whole));

        Assert.IsGreaterThan(0, GoldOf(fixture.Manager, PlayerEntityId));
        Assert.AreEqual(0, GoldOf(fixture.Manager, PlayerOfferEntityId));
        Assert.AreEqual(1000, GoldOf(fixture.Manager, PlayerEntityId) + GoldOf(fixture.Manager, ShopEntityId));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(fixture.Manager.GetMultiPool<InventoryItemStackComponent>(), ShopEntityId, staged, out _));
    }

    [TestMethod]
    public void BuyingFromTheTradeColumn_PaysTheShop_AndCostsWhatItWouldFromTheShopsGrid()
    {
        var fromGrid = Build();
        var onSale = InventoryActions.AddItem(fromGrid.Manager, ShopEntityId, PotionItemId, quantity: 4);
        fromGrid.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        var fromColumn = Build();
        var staged = InventoryActions.AddItem(fromColumn.Manager, ShopOfferEntityId, PotionItemId, quantity: 4);
        fromColumn.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 1000, credits: 0));

        Assert.IsTrue(fromGrid.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, onSale, TransferAmount.Whole));
        Assert.IsTrue(fromColumn.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopOfferEntityId, staged, TransferAmount.Whole));

        Assert.AreEqual(GoldOf(fromGrid.Manager, PlayerEntityId), GoldOf(fromColumn.Manager, PlayerEntityId));
        Assert.AreEqual(2000, GoldOf(fromColumn.Manager, PlayerEntityId) + GoldOf(fromColumn.Manager, ShopEntityId));
    }

    [TestMethod]
    public void ARefusedPurchaseFromTheTradeColumn_LeavesTheStackStaged()
    {
        var fixture = Build();
        var staged = InventoryActions.AddItem(fixture.Manager, ShopOfferEntityId, PotionItemId, quantity: 4);

        Assert.IsFalse(fixture.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopOfferEntityId, staged, TransferAmount.Whole));

        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(fixture.Manager.GetMultiPool<InventoryItemStackComponent>(), ShopOfferEntityId, staged, out var stack));
        Assert.AreEqual((ushort)4, stack.Quantity);
        Assert.IsEmpty(fixture.Completed);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(25)]
    [DataRow(60)]
    [DataRow(1000)]
    public void ThePurchaseLimit_IsTheMostTheDealRuleTakes(int gold)
    {
        var fixture = Build();
        var stackInstanceId = InventoryActions.AddItem(fixture.Manager, ShopEntityId, PotionItemId, quantity: 20);
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: gold, credits: 0));

        var limit = fixture.Commands.GetPurchaseLimit(PlayerEntityId, ShopEntityId, ShopEntityId, stackInstanceId);

        for (var quantity = 1; quantity <= 20; quantity++)
        {
            var refusal = fixture.Commands.GetPurchaseRefusal(PlayerEntityId, ShopEntityId, ShopEntityId, stackInstanceId, TransferAmount.Exactly(quantity));
            Assert.AreEqual(quantity <= limit.Quantity, refusal == ShopDealRefusal.None, $"{quantity} of at most {limit.Quantity}");
        }

        Assert.AreEqual(limit.Quantity == 20, limit.Refusal == ShopDealRefusal.None);
    }

    [TestMethod]
    public void TheSaleLimit_StopsAtTheShopsGold_AndIsNothingForAFullShop()
    {
        var fixture = Build();
        fixture.Manager.Merge(ShopEntityId, new CurrencyComponent(gold: 60, credits: 0));
        var shopGold = GoldOf(fixture.Manager, ShopEntityId);
        var potions = InventoryActions.AddItem(fixture.Manager, PlayerEntityId, PotionItemId, quantity: 20);
        InventoryActions.AddItem(fixture.Manager, ShopEntityId, CappedItemId, quantity: 5);
        var capped = InventoryActions.AddItem(fixture.Manager, PlayerEntityId, CappedItemId, quantity: 4);

        var limit = fixture.Commands.GetSaleLimit(PlayerEntityId, ShopEntityId, PlayerEntityId, potions);

        Assert.IsTrue(limit.Quantity is > 0 and < 20, $"The shop has {shopGold}G and takes {limit.Quantity}.");
        Assert.AreEqual(ShopDealRefusal.GoldMissing, limit.Refusal);
        Assert.IsLessThanOrEqualTo(shopGold, fixture.Commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, potions, TransferAmount.Exactly(limit.Quantity)));
        Assert.AreEqual(new ShopDealLimit(0, ShopDealRefusal.ShopStockFull), fixture.Commands.GetSaleLimit(PlayerEntityId, ShopEntityId, PlayerEntityId, capped));
    }
}
