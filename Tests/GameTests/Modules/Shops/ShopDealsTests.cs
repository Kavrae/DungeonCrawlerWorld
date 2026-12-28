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
    public void BalancingATrade_StagesWhatThePlayerOwes()
    {
        var fixture = Build();
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 500, credits: 0));
        var bought = InventoryActions.AddItem(fixture.Manager, ShopOfferEntityId, PotionItemId, quantity: 2);
        var price = fixture.Commands.EvaluateDeal(TradeOf(fixture, [], [Whole(bought)])).ShopOfferValue;

        fixture.Commands.StageBalancingGold(TradeOf(fixture, [], [Whole(bought)]));
        Assert.AreEqual((500 - price, price), (GoldOf(fixture.Manager, PlayerEntityId), GoldOf(fixture.Manager, PlayerOfferEntityId)));

        fixture.Commands.StageBalancingGold(TradeOf(fixture, [], [Whole(bought)]));
        Assert.AreEqual((500 - price, price), (GoldOf(fixture.Manager, PlayerEntityId), GoldOf(fixture.Manager, PlayerOfferEntityId)), "An even trade needs no more Gold.");
    }

    [TestMethod]
    public void BalancingATrade_StagesWhatTheShopOwes()
    {
        var fixture = Build();
        var sold = InventoryActions.AddItem(fixture.Manager, PlayerOfferEntityId, PotionItemId, quantity: 2);
        var deal = TradeOf(fixture, [Whole(sold)], []);
        var worth = fixture.Commands.EvaluateDeal(deal).PlayerOfferValue;

        fixture.Commands.StageBalancingGold(deal);

        Assert.AreEqual((1000 - worth, worth), (GoldOf(fixture.Manager, ShopEntityId), GoldOf(fixture.Manager, ShopOfferEntityId)));
    }

    [TestMethod]
    public void BalancingATradeThePlayerCantAfford_StagesAllTheyHave()
    {
        var fixture = Build();
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 1, credits: 0));
        var bought = InventoryActions.AddItem(fixture.Manager, ShopOfferEntityId, PotionItemId, quantity: 2);

        fixture.Commands.StageBalancingGold(TradeOf(fixture, [], [Whole(bought)]));

        Assert.AreEqual((0, 1), (GoldOf(fixture.Manager, PlayerEntityId), GoldOf(fixture.Manager, PlayerOfferEntityId)));
    }

    [TestMethod]
    public void MarkingAStackAsJunk_DoesNotChangeWhatAShopGivesForIt()
    {
        var fixture = Build();
        var sold = InventoryActions.AddItem(fixture.Manager, PlayerEntityId, PotionItemId, quantity: 2);
        var before = fixture.Commands.EvaluateDeal(DealOf());

        Assert.AreEqual(1, InventoryActions.SetJunk(fixture.Manager, new ItemCatalog(), PlayerEntityId, [sold], isJunk: true, new TestPlayerQuery(PlayerEntityId)));

        Assert.AreEqual(before, fixture.Commands.EvaluateDeal(DealOf()));

        ShopDeal DealOf() => new(PlayerEntityId, ShopEntityId, new ShopDealSide(PlayerEntityId, [Whole(sold)], 0), new ShopDealSide(ShopOfferEntityId, [], 0));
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

        Assert.IsTrue(fixture.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, [bought], TransferAmount.Whole));

        Assert.HasCount(1, fixture.Completed);
        Assert.AreEqual(fixture.Completed[0].PlayerOfferValue, fixture.Completed[0].ShopOfferValue);
        Assert.IsFalse(fixture.Completed[0].ShopOfferIsEmpty);
        Assert.IsLessThan(100, GoldOf(fixture.Manager, PlayerEntityId));
    }

    [TestMethod]
    public void ADirectPurchase_IsPaidFromTheInventoryFirst_ThenFromTheTradeColumn()
    {
        var fixture = Build();
        var commands = fixture.Commands.WithTradeOffers(PlayerOfferEntityId, ShopOfferEntityId);
        var bought = InventoryActions.AddItem(fixture.Manager, ShopEntityId, PotionItemId, quantity: 1);
        var price = commands.GetPurchasePrice(PlayerEntityId, ShopEntityId, ShopEntityId, [bought], TransferAmount.Whole);
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 3, credits: 0));
        fixture.Manager.Merge(PlayerOfferEntityId, new CurrencyComponent(gold: 100, credits: 7));

        Assert.IsTrue(commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, [bought], TransferAmount.Whole));

        Assert.AreEqual(0, GoldOf(fixture.Manager, PlayerEntityId));
        Assert.AreEqual(103 - price, GoldOf(fixture.Manager, PlayerOfferEntityId));
        Assert.AreEqual(7, fixture.Manager.GetPackedPool<CurrencyComponent>().GetReadonly(PlayerOfferEntityId).Credits);
        Assert.AreEqual(1000 + price, GoldOf(fixture.Manager, ShopEntityId));
    }

    [TestMethod]
    public void ADirectPurchase_TheInventoryCanPay_LeavesTheTradeColumnsGold()
    {
        var fixture = Build();
        var commands = fixture.Commands.WithTradeOffers(PlayerOfferEntityId, ShopOfferEntityId);
        var bought = InventoryActions.AddItem(fixture.Manager, ShopEntityId, PotionItemId, quantity: 1);
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 100, credits: 0));
        fixture.Manager.Merge(PlayerOfferEntityId, new CurrencyComponent(gold: 100, credits: 0));

        Assert.IsTrue(commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, [bought], TransferAmount.Whole));

        Assert.AreEqual(100, GoldOf(fixture.Manager, PlayerOfferEntityId));
    }

    [TestMethod]
    public void ADirectPurchase_CostingOneMoreThanBothTogether_IsRefused_AndNothingMoves()
    {
        var fixture = Build();
        var commands = fixture.Commands.WithTradeOffers(PlayerOfferEntityId, ShopOfferEntityId);
        var bought = InventoryActions.AddItem(fixture.Manager, ShopEntityId, PotionItemId, quantity: 1);
        var price = commands.GetPurchasePrice(PlayerEntityId, ShopEntityId, ShopEntityId, [bought], TransferAmount.Whole);
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 3, credits: 0));
        fixture.Manager.Merge(PlayerOfferEntityId, new CurrencyComponent(gold: price - 4, credits: 0));

        Assert.AreEqual(ShopDealRefusal.GoldMissing, commands.GetPurchaseRefusal(PlayerEntityId, ShopEntityId, ShopEntityId, [bought], TransferAmount.Whole));
        Assert.IsFalse(commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, [bought], TransferAmount.Whole));

        Assert.AreEqual(3, GoldOf(fixture.Manager, PlayerEntityId));
        Assert.AreEqual(price - 4, GoldOf(fixture.Manager, PlayerOfferEntityId));
    }

    [TestMethod]
    public void ADirectSale_CanBePaidWithGoldTheShopHasStaged()
    {
        var fixture = Build();
        var commands = fixture.Commands.WithTradeOffers(PlayerOfferEntityId, ShopOfferEntityId);
        var sold = InventoryActions.AddItem(fixture.Manager, PlayerEntityId, PotionItemId, quantity: 1);
        var price = commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, [sold], TransferAmount.Whole);
        fixture.Manager.Merge(ShopEntityId, new CurrencyComponent(gold: 1, credits: 0));
        fixture.Manager.Merge(ShopOfferEntityId, new CurrencyComponent(gold: 100, credits: 0));

        Assert.IsTrue(commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, [sold], TransferAmount.Whole));

        Assert.AreEqual(price, GoldOf(fixture.Manager, PlayerEntityId));
        Assert.AreEqual(101 - price, GoldOf(fixture.Manager, ShopOfferEntityId));
    }

    [TestMethod]
    public void TheShopsStock_CountsWhatItHasStaged_OnceEachWhereverItIs()
    {
        var fixture = Build();
        InventoryActions.AddItem(fixture.Manager, ShopEntityId, PotionItemId, quantity: 3);
        InventoryActions.AddItem(fixture.Manager, ShopOfferEntityId, PotionItemId, quantity: 2);

        Assert.AreEqual(5, ShopDeals.ShopStockOf(fixture.Manager, ShopEntityId, ShopOfferEntityId, PotionItemId));
        Assert.AreEqual(3, ShopDeals.ShopStockOf(fixture.Manager, ShopEntityId, shopOfferEntityId: null, PotionItemId));
        Assert.AreEqual(3, ShopDeals.ShopStockOf(fixture.Manager, ShopEntityId, ShopEntityId, PotionItemId));
    }

    [TestMethod]
    public void ATradeSellingIntoAFullShop_IsRefusedAsADirectSaleIs_AndNothingMoves()
    {
        var fixture = Build();
        InventoryActions.AddItem(fixture.Manager, ShopEntityId, CappedItemId, quantity: 5);
        var offered = InventoryActions.AddItem(fixture.Manager, PlayerOfferEntityId, CappedItemId, quantity: 1);
        var sold = InventoryActions.AddItem(fixture.Manager, PlayerEntityId, CappedItemId, quantity: 1);

        Assert.AreEqual(ShopDealRefusal.ShopStockFull, fixture.Commands.TryCompleteDeal(TradeOf(fixture, [Whole(offered)], [])));
        Assert.AreEqual(ShopDealRefusal.ShopStockFull, fixture.Commands.GetSaleRefusal(PlayerEntityId, ShopEntityId, PlayerEntityId, [sold], TransferAmount.Whole));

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

        Assert.IsTrue(whole.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, [wholeStack], TransferAmount.Whole));
        Assert.IsTrue(halves.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, [halvedStack], TransferAmount.Exactly(5)));
        Assert.IsTrue(halves.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, [halvedStack], TransferAmount.Exactly(5)));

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

        Assert.IsTrue(fixture.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, [stackInstanceId], TransferAmount.Exactly(3)));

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

        Assert.IsTrue(fixture.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerOfferEntityId, [staged], TransferAmount.Whole));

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

        Assert.IsTrue(fromGrid.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, [onSale], TransferAmount.Whole));
        Assert.IsTrue(fromColumn.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopOfferEntityId, [staged], TransferAmount.Whole));

        Assert.AreEqual(GoldOf(fromGrid.Manager, PlayerEntityId), GoldOf(fromColumn.Manager, PlayerEntityId));
        Assert.AreEqual(2000, GoldOf(fromColumn.Manager, PlayerEntityId) + GoldOf(fromColumn.Manager, ShopEntityId));
    }

    [TestMethod]
    public void ARefusedPurchaseFromTheTradeColumn_LeavesTheStackStaged()
    {
        var fixture = Build();
        var staged = InventoryActions.AddItem(fixture.Manager, ShopOfferEntityId, PotionItemId, quantity: 4);

        Assert.IsFalse(fixture.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopOfferEntityId, [staged], TransferAmount.Whole));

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

        var limit = fixture.Commands.GetPurchaseLimit(PlayerEntityId, ShopEntityId, ShopEntityId, [stackInstanceId]);

        for (var quantity = 1; quantity <= 20; quantity++)
        {
            var refusal = fixture.Commands.GetPurchaseRefusal(PlayerEntityId, ShopEntityId, ShopEntityId, [stackInstanceId], TransferAmount.Exactly(quantity));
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

        var limit = fixture.Commands.GetSaleLimit(PlayerEntityId, ShopEntityId, PlayerEntityId, [potions]);

        Assert.IsTrue(limit.Quantity is > 0 and < 20, $"The shop has {shopGold}G and takes {limit.Quantity}.");
        Assert.AreEqual(ShopDealRefusal.GoldMissing, limit.Refusal);
        Assert.IsLessThanOrEqualTo(shopGold, fixture.Commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, [potions], TransferAmount.Exactly(limit.Quantity)));
        Assert.AreEqual(new ShopDealLimit(0, ShopDealRefusal.ShopStockFull), fixture.Commands.GetSaleLimit(PlayerEntityId, ShopEntityId, PlayerEntityId, [capped]));
    }

    /// <summary>A stack of 5 and a stack of 2 of one item, and 3 of another, held by holderEntityId.</summary>
    private static uint[] GiveThreeStacks(Fixture fixture, int holderEntityId)
    {
        fixture.Manager.Merge(holderEntityId, new MaxStackSizeComponent(5));
        InventoryActions.AddItem(fixture.Manager, holderEntityId, PotionItemId, quantity: 7);
        InventoryActions.AddItem(fixture.Manager, holderEntityId, CappedItemId, quantity: 3);
        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(fixture.Manager.GetMultiPool<InventoryItemStackComponent>(), holderEntityId, stacks);
        return [.. stacks.OrderBy(stack => stack.StackInstanceId).Select(stack => stack.StackInstanceId)];
    }

    private static int UnitsOf(Fixture fixture, int entityId) => ShopStockPricing.GetTotalStock(fixture.Manager, entityId, PotionItemId) + ShopStockPricing.GetTotalStock(fixture.Manager, entityId, CappedItemId);

    [TestMethod]
    public void SellingSeveralStacks_IsOneDeal_PricingEqualItemsTogether()
    {
        var several = Build();
        var stackInstanceIds = GiveThreeStacks(several, PlayerEntityId);
        var joined = Build();
        var potions = InventoryActions.AddItem(joined.Manager, PlayerEntityId, PotionItemId, quantity: 7);
        var capped = InventoryActions.AddItem(joined.Manager, PlayerEntityId, CappedItemId, quantity: 3);
        var expectedPrice =
            joined.Commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, [potions], TransferAmount.Whole) +
            joined.Commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, [capped], TransferAmount.Whole);

        Assert.AreEqual(expectedPrice, several.Commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, stackInstanceIds, TransferAmount.Whole));
        Assert.IsTrue(several.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, stackInstanceIds, TransferAmount.Whole));

        Assert.HasCount(1, several.Completed);
        Assert.AreEqual(expectedPrice, GoldOf(several.Manager, PlayerEntityId));
        Assert.AreEqual(0, UnitsOf(several, PlayerEntityId));
        Assert.AreEqual(10, UnitsOf(several, ShopEntityId));
    }

    [TestMethod]
    public void BuyingAChosenNumber_TakesUpToWhatEachStackHolds()
    {
        var fixture = Build();
        var stackInstanceIds = GiveThreeStacks(fixture, ShopEntityId);
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: 1000, credits: 0));
        var price = fixture.Commands.GetPurchasePrice(PlayerEntityId, ShopEntityId, ShopEntityId, stackInstanceIds, TransferAmount.Exactly(3));

        Assert.IsTrue(fixture.Commands.TryBuyFromShop(PlayerEntityId, ShopEntityId, ShopEntityId, stackInstanceIds, TransferAmount.Exactly(3)));

        Assert.AreEqual(5, ShopStockPricing.GetTotalStock(fixture.Manager, PlayerEntityId, PotionItemId));
        Assert.AreEqual(3, ShopStockPricing.GetTotalStock(fixture.Manager, PlayerEntityId, CappedItemId));
        Assert.AreEqual(1000 - price, GoldOf(fixture.Manager, PlayerEntityId));
    }

    [TestMethod]
    public void ADealRefusedForOneStack_MovesNone()
    {
        var fixture = Build();
        InventoryActions.AddItem(fixture.Manager, ShopEntityId, CappedItemId, quantity: 5);
        var stackInstanceIds = GiveThreeStacks(fixture, PlayerEntityId);

        Assert.AreEqual(ShopDealRefusal.ShopStockFull, fixture.Commands.GetSaleRefusal(PlayerEntityId, ShopEntityId, PlayerEntityId, stackInstanceIds, TransferAmount.Whole));
        Assert.IsFalse(fixture.Commands.TrySellToShop(PlayerEntityId, ShopEntityId, PlayerEntityId, stackInstanceIds, TransferAmount.Whole));

        Assert.AreEqual(10, UnitsOf(fixture, PlayerEntityId));
        Assert.AreEqual(0, GoldOf(fixture.Manager, PlayerEntityId));
        Assert.IsEmpty(fixture.Completed);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(30)]
    [DataRow(80)]
    [DataRow(1000)]
    public void TheLimitForSeveralStacks_IsTheMostTheDealRuleTakesFromEach(int gold)
    {
        var fixture = Build();
        var stackInstanceIds = GiveThreeStacks(fixture, ShopEntityId);
        fixture.Manager.Merge(PlayerEntityId, new CurrencyComponent(gold: gold, credits: 0));

        var limit = fixture.Commands.GetPurchaseLimit(PlayerEntityId, ShopEntityId, ShopEntityId, stackInstanceIds);

        for (var quantity = 1; quantity <= 5; quantity++)
        {
            var refusal = fixture.Commands.GetPurchaseRefusal(PlayerEntityId, ShopEntityId, ShopEntityId, stackInstanceIds, TransferAmount.Exactly(quantity));
            Assert.AreEqual(quantity <= limit.Quantity, refusal == ShopDealRefusal.None, $"{quantity} of at most {limit.Quantity}");
        }
    }

    [TestMethod]
    public void MoreUnitsThanAStackCanCount_AreAllPriced()
    {
        var fixture = Build();
        fixture.Manager.Merge(PlayerEntityId, new MaxStackSizeComponent(ushort.MaxValue));
        uint[] stackInstanceIds =
        [
            InventoryActions.AddItem(fixture.Manager, PlayerEntityId, PotionItemId, ushort.MaxValue),
            InventoryActions.AddItem(fixture.Manager, PlayerEntityId, PotionItemId, ushort.MaxValue),
        ];

        var priceOfOne = fixture.Commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, [stackInstanceIds[0]], TransferAmount.Whole);

        Assert.IsGreaterThan(priceOfOne, fixture.Commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, stackInstanceIds, TransferAmount.Whole));
    }

    [TestMethod]
    [DoNotParallelize]
    [TestCategory("Performance")]
    public void ValuingTwoHundredStacks_TakesASmallPartOfAFrame()
    {
        const int StackCount = 200;
        const int Repeats = 200;
        var fixture = Build();
        fixture.Manager.Merge(PlayerEntityId, new MaxStackSizeComponent(1));
        InventoryActions.AddItem(fixture.Manager, PlayerEntityId, PotionItemId, quantity: StackCount);
        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(fixture.Manager.GetMultiPool<InventoryItemStackComponent>(), PlayerEntityId, stacks);
        uint[] stackInstanceIds = [.. stacks.Select(stack => stack.StackInstanceId)];
        for (var repeat = 0; repeat < Repeats; repeat++)
        {
            fixture.Commands.GetSaleRefusal(PlayerEntityId, ShopEntityId, PlayerEntityId, stackInstanceIds, TransferAmount.Whole);
        }

        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        for (var repeat = 0; repeat < Repeats; repeat++)
        {
            fixture.Commands.GetSaleRefusal(PlayerEntityId, ShopEntityId, PlayerEntityId, stackInstanceIds, TransferAmount.Whole);
        }

        var milliseconds = System.Diagnostics.Stopwatch.GetElapsedTime(started).TotalMilliseconds / Repeats;
        Console.WriteLine($"One refusal check of {StackCount} stacks: {milliseconds:0.000} ms");
        Assert.IsLessThan(2.0, milliseconds);
    }
}
