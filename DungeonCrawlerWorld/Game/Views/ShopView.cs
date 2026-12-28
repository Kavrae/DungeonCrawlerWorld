using Engine.ECS.Components;
using Game.Modules.Inventory;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;

namespace Game.Views;

/// <summary>Which entities are shops and what their stock and margins are, for pricing a trade before it's made.</summary>
/// <remarks>The pricing arithmetic itself (ShopStockPricing's bulk and band prices) reads no pool, so callers use it directly with what this returns.</remarks>
public sealed class ShopView(ComponentManager componentManager)
{
    private readonly TradingShops _tradingShops = new(componentManager);

    /// <inheritdoc cref="TradingShops.IsTrading(int)"/>
    public bool IsTradingShop(int entityId) => _tradingShops.IsTrading(entityId);

    /// <inheritdoc cref="TradingShops.TryGetTrading(int, out ShopComponent)"/>
    public bool TryGetTradingShop(int entityId, out ShopComponent shop) => _tradingShops.TryGetTrading(entityId, out shop);

    /// <summary>Whether shopEntityId is a standing shop that trades in item (ShopActions.CanTrade), whatever anyone can afford.</summary>
    public bool TradesIn(int shopEntityId, ItemDefinition item) =>
        _tradingShops.TryGetTrading(shopEntityId, out var shop) && ShopActions.CanTrade(shop, item);

    /// <inheritdoc cref="ShopMarginPricing.ResolveEffectiveShop"/>
    public ShopComponent ResolveEffectiveShop(ShopComponent shop, int buyerOrSellerEntityId) =>
        ShopMarginPricing.ResolveEffectiveShop(componentManager, shop, buyerOrSellerEntityId);

    /// <inheritdoc cref="ShopDeals.ShopStockOf(ComponentManager, int, int?, Guid)"/>
    public int GetStock(int shopEntityId, int? shopOfferEntityId, Guid itemDefinitionId) =>
        ShopDeals.ShopStockOf(componentManager, shopEntityId, shopOfferEntityId, itemDefinitionId);

    /// <inheritdoc cref="ShopStockPricing.GetPreferredStockLevel"/>
    public byte GetPreferredStockLevel(int shopEntityId, Guid itemDefinitionId) =>
        ShopStockPricing.GetPreferredStockLevel(componentManager, shopEntityId, itemDefinitionId);
}
