using Engine.ECS.Components;
using Engine.Events;
using Engine.Tags;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Game.Tags;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Shops;

/// <summary>Selling a shop all the junk it takes: which stacks, how much of them when its Gold runs out, and as one deal.</summary>
[TestClass]
public sealed class JunkSaleTests
{
    private const int PlayerEntityId = 0;
    private const int ShopEntityId = 1;
    private const int PlayerOfferEntityId = 2;
    private const int ShopOfferEntityId = 3;

    private readonly ComponentManager _components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 8));
    private readonly ItemCatalog _catalog = new();
    private readonly List<ShopDealCompletedEvent> _completed = [];
    private readonly TestPlayerQuery _playerQuery = new(PlayerEntityId);
    private readonly ShopCommands _commands;

    public JunkSaleTests()
    {
        var eventBus = new EventBus();
        eventBus.Subscribe<ShopDealCompletedEvent>(_completed.Add);
        _commands = new ShopCommands(_components, _catalog, eventBus, _playerQuery).WithTradeOffers(PlayerOfferEntityId, ShopOfferEntityId);
    }

    private void OpenShop(int gold, GameplayTag? accepted = null)
    {
        _components.Merge(ShopEntityId, new ShopComponent(accepted is { } tag ? GameplayTagQuery.Any([tag]) : null, buyMultiplier: 1f, sellMultiplier: 1f));
        _components.Merge(ShopEntityId, new CurrencyComponent(gold, credits: 0));
    }

    private uint Give(int quantity, int goldValue = 10, GameplayTag? tag = null, bool isJunk = true, int? maximumShopStock = null)
    {
        var item = new ItemDefinition(Guid.NewGuid(), "Test Item", null, "p", Color.White, Tags: [tag ?? GameTags.ItemConsumablePotion], Effects: [], GoldValue: goldValue, MaximumShopStock: maximumShopStock);
        _catalog.Register(item);
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, item.Id, (ushort)quantity);
        InventoryActions.SetJunk(_components, _catalog, PlayerEntityId, [stackInstanceId], isJunk, _playerQuery);
        return stackInstanceId;
    }

    private int GoldOf(int entityId) => _components.GetPackedPool<CurrencyComponent>().TryGetReadonly(entityId, out var currency) ? currency.Gold : 0;

    private InventoryItemStackComponent? Held(uint stackInstanceId, int entityId = PlayerEntityId) =>
        InventoryQueries.TryFindByStackInstanceId(_components.GetMultiPool<InventoryItemStackComponent>(), entityId, stackInstanceId, out var stack) ? stack : null;

    [TestMethod]
    public void AStackInUse_IsNotSold_AloneOrAsJunk()
    {
        OpenShop(gold: 1000);
        var inUse = Give(quantity: 3);
        var other = Give(quantity: 2);
        _components.Merge(PlayerEntityId, new PendingItemActivationComponent(inUse, default));

        Assert.AreEqual(ShopDealRefusal.StackInUse, _commands.GetSaleRefusal(PlayerEntityId, ShopEntityId, PlayerEntityId, [inUse], TransferAmount.Exactly(1)));
        Assert.AreEqual(ShopDealRefusal.StackInUse, _commands.GetSaleRefusal(PlayerEntityId, ShopEntityId, PlayerEntityId, [other, inUse], TransferAmount.Whole));
        SellAll();

        Assert.IsNotNull(Held(inUse));
        Assert.IsNull(Held(other));
    }

    private JunkSale SellAll()
    {
        var sale = _commands.GetJunkSale(PlayerEntityId, ShopEntityId);
        var shopGold = GoldOf(ShopEntityId);

        Assert.AreEqual(sale.StackCount > 0, _commands.TrySellJunkToShop(PlayerEntityId, ShopEntityId));

        Assert.AreEqual((sale.Gold, shopGold - sale.Gold), (GoldOf(PlayerEntityId), GoldOf(ShopEntityId)));
        Assert.HasCount(sale.StackCount > 0 ? 1 : 0, _completed);
        return sale;
    }

    [TestMethod]
    public void EveryJunkStack_IsSoldInOneDeal_AndNothingElseIs()
    {
        OpenShop(gold: 10_000);
        var first = Give(3);
        var kept = Give(4, isJunk: false);
        var second = Give(2, tag: GameTags.ItemConsumableScroll);

        var sale = SellAll();

        Assert.AreEqual(2, sale.StackCount);
        Assert.IsGreaterThan(0, sale.Gold);
        Assert.IsNull(Held(first));
        Assert.IsNull(Held(second));
        Assert.AreEqual((ushort)4, Held(kept)!.Value.Quantity);
        Assert.IsFalse(Held(first, ShopEntityId)!.Value.IsJunk);
    }

    [TestMethod]
    public void JunkTheShopDoesNotTradeIn_OrHoldsItsLimitOf_StaysMarked()
    {
        OpenShop(gold: 10_000, accepted: GameTags.ItemConsumablePotion);
        var potion = Give(1);
        var scroll = Give(1, tag: GameTags.ItemConsumableScroll);
        var capped = Give(1, maximumShopStock: 5);
        InventoryActions.AddItem(_components, ShopEntityId, Held(capped)!.Value.ItemDefinitionId, quantity: 5);

        Assert.AreEqual(1, SellAll().StackCount);

        Assert.IsNull(Held(potion));
        Assert.IsTrue(Held(scroll)!.Value.IsJunk);
        Assert.IsTrue(Held(capped)!.Value.IsJunk);
    }

    [TestMethod]
    public void WhenTheShopTakesNoneOfIt_NothingIsSold()
    {
        OpenShop(gold: 10_000, accepted: GameTags.ItemConsumablePotion);
        Give(1, tag: GameTags.ItemConsumableScroll);
        Give(1, isJunk: false);

        Assert.AreEqual(new JunkSale(default).StackCount, SellAll().StackCount);
    }

    [TestMethod]
    public void SomethingThatIsNotAShop_TakesNone()
    {
        Give(1);

        Assert.AreEqual(0, _commands.GetJunkSale(PlayerEntityId, ShopEntityId).StackCount);
        Assert.IsFalse(_commands.TrySellJunkToShop(PlayerEntityId, ShopEntityId));
    }

    [TestMethod]
    public void WhenTheShopsGoldRunsOut_TheLongestHeldSellFirst_TheLastInPart_AndTheRestStaysMarked()
    {
        OpenShop(gold: 10_000);
        var first = Give(5);
        var second = Give(5);
        var third = Give(5);
        var priceOfFirst = _commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, [first], TransferAmount.Whole);
        var priceOfTwoMore = _commands.GetSalePrice(PlayerEntityId, ShopEntityId, PlayerEntityId, [second], TransferAmount.Exactly(2));
        SetGold(ShopEntityId, priceOfFirst + priceOfTwoMore);

        Assert.AreEqual(2, SellAll().StackCount);

        Assert.IsNull(Held(first));
        Assert.AreEqual((3, true), (Held(second)!.Value.Quantity, Held(second)!.Value.IsJunk));
        Assert.AreEqual((5, true), (Held(third)!.Value.Quantity, Held(third)!.Value.IsJunk));
    }

    [TestMethod]
    public void AStackTheShopCannotAffordOneOf_IsPassedOver()
    {
        OpenShop(gold: 100);
        var expensive = Give(2, goldValue: 5_000);
        var cheap = Give(1);

        Assert.AreEqual(1, SellAll().StackCount);

        Assert.AreEqual((ushort)2, Held(expensive)!.Value.Quantity);
        Assert.IsNull(Held(cheap));
    }

    [TestMethod]
    public void WorthlessJunk_SellsForNothing_AndTakesNothingOffTheRest()
    {
        OpenShop(gold: 10_000);
        var valuable = Give(1);
        var priceOfValuable = _commands.GetJunkSale(PlayerEntityId, ShopEntityId).Gold;
        var worthless = Give(50, goldValue: 0);

        var sale = SellAll();

        Assert.IsGreaterThan(0, priceOfValuable);
        Assert.AreEqual((2, priceOfValuable), (sale.StackCount, sale.Gold));
        Assert.IsNull(Held(valuable));
        Assert.IsNull(Held(worthless));
    }

    [TestMethod]
    public void AtEveryAmountOfGold_ItIsWhatTheDealRuleTakes_AndNoMore()
    {
        OpenShop(gold: 100_000);
        _components.Merge(PlayerEntityId, new MaxStackSizeComponent(4));
        var shared = Give(4, goldValue: 7);
        InventoryActions.AddItem(_components, PlayerEntityId, Held(shared)!.Value.ItemDefinitionId, quantity: 7);
        Give(3, goldValue: 90);
        InventoryActions.AddItemWithOverride(_components, PlayerEntityId, _catalog.Get(Held(shared)!.Value.ItemDefinitionId) with { GoldValue = 31 }, quantity: 3);
        Give(4, goldValue: 3);
        InventoryActions.SetJunk(_components, _catalog, PlayerEntityId, [.. Junk(isJunk: false).Select(static stack => stack.StackInstanceId)], isJunk: true, _playerQuery);
        var junk = Junk(isJunk: true);
        var priceOfAll = _commands.GetJunkSale(PlayerEntityId, ShopEntityId).Gold;
        Assert.HasCount(6, junk);

        for (var gold = 0; gold <= priceOfAll + 1; gold++)
        {
            SetGold(ShopEntityId, gold);

            var expected = new List<ShopDealStack>();
            foreach (var stack in junk)
            {
                var most = 0;
                for (var units = 1; units <= stack.Quantity && RefusalOf([.. expected, new ShopDealStack(stack.StackInstanceId, TransferAmount.Exactly(units))]) == ShopDealRefusal.None; units++)
                {
                    most = units;
                }

                if (most > 0)
                {
                    expected.Add(new ShopDealStack(stack.StackInstanceId, TransferAmount.Exactly(most)));
                }

                if (most > 0 && most < stack.Quantity)
                {
                    break;
                }
            }

            var sale = _commands.GetJunkSale(PlayerEntityId, ShopEntityId);
            CollectionAssert.AreEqual(expected.ConvertAll(UnitsOf), sale.Deal.PlayerOffer.Stacks.Select(UnitsOf).ToList(), $"With {gold} Gold.");
            Assert.AreEqual(ShopDealRefusal.None, _commands.EvaluateDeal(sale.Deal).Refusal, $"With {gold} Gold.");
        }

        (uint, int) UnitsOf(ShopDealStack sold) => (sold.StackInstanceId, sold.Amount.UnitsOf(Held(sold.StackInstanceId)!.Value.Quantity));

        ShopDealRefusal RefusalOf(ShopDealStack[] stacks)
        {
            var unpaid = new ShopDeal(PlayerEntityId, ShopEntityId, new ShopDealSide(PlayerEntityId, stacks, 0), new ShopDealSide(ShopEntityId, [], 0));
            return _commands.EvaluateDeal(unpaid with { ShopOffer = unpaid.ShopOffer with { Gold = _commands.EvaluateDeal(unpaid).PlayerOfferValue } }).Refusal;
        }
    }

    private List<InventoryItemStackComponent> Junk(bool isJunk)
    {
        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(_components.GetMultiPool<InventoryItemStackComponent>(), PlayerEntityId, stacks);
        return [.. stacks.Where(stack => stack.IsJunk == isJunk).OrderBy(static stack => stack.AcquiredSequence).ThenBy(static stack => stack.StackInstanceId)];
    }

    [TestMethod]
    public void StagedJunk_IsLeftInTheTrade()
    {
        OpenShop(gold: 10_000);
        var staged = Give(2);
        InventoryActions.MoveTradeOfferUnits(_components, _catalog, PlayerEntityId, PlayerOfferEntityId, staged, TransferAmount.Whole, _playerQuery);

        Assert.AreEqual(0, SellAll().StackCount);

        Assert.IsTrue(Held(staged, PlayerOfferEntityId)!.Value.IsJunk);
    }

    private void SetGold(int entityId, int gold)
    {
        using var write = _components.GetPackedPool<CurrencyComponent>().Write(entityId);
        write.Value.Gold = gold;
    }
}
