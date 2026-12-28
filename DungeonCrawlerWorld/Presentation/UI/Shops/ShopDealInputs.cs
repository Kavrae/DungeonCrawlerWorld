using Engine.Tags;
using Game.Modules.Inventory;
using Game.Modules.Shops.Components;
using Game.Views;

namespace Presentation.UI.Shops;

/// <summary>Everything in the open shop, the player and their trade that decides what the shop deal rule (ShopDeals) allows and at what price.</summary>
/// <remarks>
/// Valuing a deal is too slow for every frame, so whoever shows its answer keeps the inputs it came from and asks again only when they
/// differ. A new thing a deal depends on belongs here. The shop's multipliers are the ones this player trades at, Charisma included, and
/// each side's Gold counts what it has staged in the trade.
/// </remarks>
public readonly record struct ShopDealInputs(
    int? OpenShopEntityId,
    bool IsTrading,
    GameplayTagQuery? AcceptedItems,
    float BuyMultiplier,
    float SellMultiplier,
    uint PlayerVersion,
    uint ShopVersion,
    uint PlayerOfferVersion,
    uint ShopOfferVersion,
    int PlayerGold,
    int ShopGold,
    StacksInUse PlayerStacksInUse)
{
    /// <summary>The open shop as this player trades with it; meaningful only while IsTrading.</summary>
    public ShopComponent Shop => new(AcceptedItems, BuyMultiplier, SellMultiplier);

    /// <summary>The inputs now. With no shop open they are all empty, so they don't change.</summary>
    public static ShopDealInputs Read(MapViewState mapViewState, ShopView shopView, InventoryView inventoryView, CurrencyView currencyView, int playerEntityId)
    {
        if (mapViewState.OpenShopEntityId is not { } shopEntityId)
        {
            return default;
        }

        var isTrading = shopView.TryGetTradingShop(shopEntityId, out var shop);
        if (isTrading)
        {
            shop = shopView.ResolveEffectiveShop(shop, playerEntityId);
        }

        var playerOfferEntityId = mapViewState.ReservedEntityIds?.TradeOfferPlayerEntityId;
        var shopOfferEntityId = mapViewState.ReservedEntityIds?.TradeOfferShopEntityId;
        return new ShopDealInputs(
            shopEntityId,
            isTrading,
            shop.AcceptedItems,
            shop.BuyMultiplier,
            shop.SellMultiplier,
            inventoryView.GetVersion(playerEntityId),
            inventoryView.GetVersion(shopEntityId),
            playerOfferEntityId is { } playerOffer ? inventoryView.GetVersion(playerOffer) : 0,
            shopOfferEntityId is { } shopOffer ? inventoryView.GetVersion(shopOffer) : 0,
            GoldOf(currencyView, playerEntityId) + GoldOf(currencyView, playerOfferEntityId),
            GoldOf(currencyView, shopEntityId) + GoldOf(currencyView, shopOfferEntityId),
            inventoryView.StacksInUseBy(playerEntityId));
    }

    private static int GoldOf(CurrencyView currencyView, int? entityId) =>
        entityId is { } holderEntityId && currencyView.TryGetCurrency(holderEntityId, out var currency) ? currency.Gold : 0;
}
