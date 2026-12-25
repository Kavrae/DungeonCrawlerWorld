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
    /// <summary>The player buys amount of one stack, held by the shop or its trade column, for its price: a one-stack deal (ShopDeals.Purchase) completed through TryCompleteDeal.</summary>
    public bool TryBuyFromShop(int playerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId, TransferAmount amount) =>
        TryCompleteDeal(ShopDeals.Purchase(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount, playerQuery)) == ShopDealRefusal.None;

    /// <summary>The player sells amount of one stack, held by them or their trade column, to the shop for its price: a one-stack deal (ShopDeals.Sale) completed through TryCompleteDeal.</summary>
    public bool TrySellToShop(int playerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId, TransferAmount amount) =>
        TryCompleteDeal(ShopDeals.Sale(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount, playerQuery)) == ShopDealRefusal.None;

    /// <summary>Why the player can't buy amount of stackInstanceId from the shop for its price now (ShopDeals.Purchase), or None.</summary>
    public ShopDealRefusal GetPurchaseRefusal(int playerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId, TransferAmount amount) =>
        EvaluateDeal(ShopDeals.Purchase(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount, playerQuery)).Refusal;

    /// <summary>Why the player can't sell amount of stackInstanceId to the shop for its price now (ShopDeals.Sale), or None.</summary>
    public ShopDealRefusal GetSaleRefusal(int playerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId, TransferAmount amount) =>
        EvaluateDeal(ShopDeals.Sale(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount, playerQuery)).Refusal;

    /// <summary>The most of a stack the player can buy from the shop now, and why no more (ShopDeals.FindLimit).</summary>
    public ShopDealLimit GetPurchaseLimit(int playerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId) =>
        ShopDeals.FindLimit(QuantityOf(holderEntityId, stackInstanceId), amount => GetPurchaseRefusal(playerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount));

    /// <summary>The most of a stack the player can sell to the shop now, and why no more (ShopDeals.FindLimit).</summary>
    public ShopDealLimit GetSaleLimit(int playerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId) =>
        ShopDeals.FindLimit(QuantityOf(holderEntityId, stackInstanceId), amount => GetSaleRefusal(playerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount));

    /// <summary>The Gold the player would pay for amount of a stack now.</summary>
    public int GetPurchasePrice(int playerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId, TransferAmount amount) =>
        ShopDeals.Purchase(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount, playerQuery).PlayerOffer.Gold;

    /// <summary>The Gold the shop would pay for amount of a stack now.</summary>
    public int GetSalePrice(int playerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId, TransferAmount amount) =>
        ShopDeals.Sale(componentManager, itemCatalog, playerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount, playerQuery).ShopOffer.Gold;

    private int QuantityOf(int holderEntityId, uint stackInstanceId) =>
        InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), holderEntityId, stackInstanceId, out var stack) ? stack.Quantity : 0;

    /// <inheritdoc cref="ShopDeals.Evaluate"/>
    public ShopDealValuation EvaluateDeal(in ShopDeal deal) => ShopDeals.Evaluate(componentManager, itemCatalog, in deal, playerQuery);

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
