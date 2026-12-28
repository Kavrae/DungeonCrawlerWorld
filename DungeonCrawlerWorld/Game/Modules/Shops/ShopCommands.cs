using Engine.ECS.Components;
using Engine.Events;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.World;

namespace Game.Modules.Shops;

/// <summary>A session's shop transactions, for code outside a system: ShopActions with the session's pools, catalog, bus and player bound.</summary>
public sealed class ShopCommands(ComponentManager componentManager, ItemCatalog itemCatalog, EventBus eventBus, IPlayerQuery playerQuery)
{
    private readonly int? _playerOfferEntityId;
    private readonly int? _shopOfferEntityId;

    private ShopCommands(ComponentManager componentManager, ItemCatalog itemCatalog, EventBus eventBus, IPlayerQuery playerQuery, int playerOfferEntityId, int shopOfferEntityId)
        : this(componentManager, itemCatalog, eventBus, playerQuery)
    {
        _playerOfferEntityId = playerOfferEntityId;
        _shopOfferEntityId = shopOfferEntityId;
    }

    /// <summary>These commands with the trade window's two columns known: a direct buy or sale can also be paid with Gold its payer has staged there, after their own.</summary>
    public ShopCommands WithTradeOffers(int playerOfferEntityId, int shopOfferEntityId) =>
        new(componentManager, itemCatalog, eventBus, playerQuery, playerOfferEntityId, shopOfferEntityId);

    /// <summary>The player buys amount of each stack, held by the shop or its trade column, for their price: one deal (ShopDeals.Purchase) completed through TryCompleteDeal.</summary>
    public bool TryBuyFromShop(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount) =>
        TryCompleteDeal(ShopDeals.Purchase(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount, playerQuery, _playerOfferEntityId)) == ShopDealRefusal.None;

    /// <summary>The player sells amount of each stack, held by them or their trade column, to the shop for their price: one deal (ShopDeals.Sale) completed through TryCompleteDeal.</summary>
    public bool TrySellToShop(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount) =>
        TryCompleteDeal(ShopDeals.Sale(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount, playerQuery, _shopOfferEntityId)) == ShopDealRefusal.None;

    /// <summary>The junk the shop would take from the player now, and for how much (ShopDeals.SaleOfJunk).</summary>
    public JunkSale GetJunkSale(int playerEntityId, int shopEntityId) =>
        ShopDeals.SaleOfJunk(componentManager, itemCatalog, playerEntityId, shopEntityId, playerQuery, _shopOfferEntityId);

    /// <summary>The player sells the shop the junk it takes now (GetJunkSale): one deal completed through TryCompleteDeal, or nothing when it takes none.</summary>
    public bool TrySellJunkToShop(int playerEntityId, int shopEntityId)
    {
        var sale = GetJunkSale(playerEntityId, shopEntityId);
        return sale.StackCount > 0 && TryCompleteDeal(sale.Deal) == ShopDealRefusal.None;
    }

    /// <summary>Why the player can't buy amount of each stack from the shop for their price now (ShopDeals.Purchase), or None.</summary>
    public ShopDealRefusal GetPurchaseRefusal(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount) =>
        ShopDeals.PurchaseRefusal(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount, playerQuery, _playerOfferEntityId);

    /// <summary>Why the player can't sell amount of each stack to the shop for their price now (ShopDeals.Sale), or None.</summary>
    public ShopDealRefusal GetSaleRefusal(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount) =>
        ShopDeals.SaleRefusal(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount, playerQuery, _shopOfferEntityId);

    /// <summary>The most of each stack the player can buy from the shop now, and why no more (ShopDeals.FindLimit).</summary>
    public ShopDealLimit GetPurchaseLimit(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds) =>
        ShopDeals.FindLimit(LargestQuantityOf(holderEntityId, stackInstanceIds), amount => GetPurchaseRefusal(playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount));

    /// <summary>The most of each stack the player can sell to the shop now, and why no more (ShopDeals.FindLimit).</summary>
    public ShopDealLimit GetSaleLimit(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds) =>
        ShopDeals.FindLimit(LargestQuantityOf(holderEntityId, stackInstanceIds), amount => GetSaleRefusal(playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount));

    /// <summary>The Gold the player would pay for amount of each stack now.</summary>
    public int GetPurchasePrice(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount) =>
        ShopDeals.Purchase(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount, playerQuery, _playerOfferEntityId).PlayerOffer.Gold;

    /// <summary>The Gold the shop would pay for amount of each stack now.</summary>
    public int GetSalePrice(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount) =>
        ShopDeals.Sale(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount, playerQuery, _shopOfferEntityId).ShopOffer.Gold;

    private int LargestQuantityOf(int holderEntityId, IReadOnlyList<uint> stackInstanceIds)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var largestQuantity = 0;
        for (var index = 0; index < stackInstanceIds.Count; index++)
        {
            if (InventoryQueries.TryFindByStackInstanceId(stacks, holderEntityId, stackInstanceIds[index], out var stack))
            {
                largestQuantity = Math.Max(largestQuantity, stack.Quantity);
            }
        }

        return largestQuantity;
    }

    /// <inheritdoc cref="ShopDeals.Evaluate"/>
    public ShopDealValuation EvaluateDeal(in ShopDeal deal) => ShopDeals.Evaluate(componentManager, itemCatalog, in deal, playerQuery);

    /// <summary>Moves Gold from whichever of the player and the shop offers less into their side of deal, so the two are worth the same, or as much as they have when that is less.</summary>
    public void StageBalancingGold(in ShopDeal deal)
    {
        var valuation = EvaluateDeal(in deal);
        var playerOwes = valuation.ShopOfferValue > valuation.PlayerOfferValue;
        var (payerEntityId, holderEntityId) = playerOwes ? (deal.PlayerEntityId, deal.PlayerOffer.HolderEntityId) : (deal.ShopEntityId, deal.ShopOffer.HolderEntityId);
        var owed = Math.Abs(valuation.ShopOfferValue - valuation.PlayerOfferValue);
        if (owed > 0)
        {
            CurrencyActions.MoveCurrency(componentManager, payerEntityId, holderEntityId, CurrencyType.Gold, TransferAmount.Exactly(owed));
        }
    }

    /// <summary>Completes deal (ShopDeals.TryComplete), announcing what each side was worth (ShopDealCompletedEvent).</summary>
    /// <returns>None when it completed; otherwise why not, with nothing changed.</returns>
    public ShopDealRefusal TryCompleteDeal(in ShopDeal deal)
    {
        var valuation = ShopDeals.TryComplete(componentManager, itemCatalog, in deal, playerQuery);
        if (valuation.Refusal != ShopDealRefusal.None)
        {
            return valuation.Refusal;
        }

        var shopOfferIsEmpty = deal.ShopOffer.Stacks.Count == 0 && deal.ShopOffer.Gold == 0;
        eventBus.Publish(new ShopDealCompletedEvent(deal.PlayerEntityId, deal.ShopEntityId, valuation.PlayerOfferValue, valuation.ShopOfferValue, deal.PlayerOffer.Gold, shopOfferIsEmpty));
        return ShopDealRefusal.None;
    }

    /// <inheritdoc cref="ShopActions.TryGiveCurrencyToShop"/>
    public bool TryGiveCurrencyToShop(int sourceEntityId, int destinationEntityId, CurrencyType currencyType, TransferAmount amount) =>
        ShopActions.TryGiveCurrencyToShop(componentManager, eventBus, sourceEntityId, destinationEntityId, currencyType, amount);
}
