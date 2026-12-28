namespace Game.Floors;

/// <summary>
/// Entity ids FloorBuilder mints up front (before PopulateFloor) for placeholders that outlive
/// any single trade -- reused for the life of the game, never destroyed/recreated -- rather than
/// scoped to the player's own identity (see FloorBuilder.ReservePlayerEntity, which stays a bare
/// int on World since Game-layer systems -- movement, targeting, IPlayerQuery -- read it
/// constantly). They exist so Presentation
/// (MapViewState, InventoryGridContent, TradeWindowController) has a stable id to move stacks/
/// currency into and back out of for a trade in progress. The shell tells ShopCommands.WithTradeOffers
/// both, since Gold staged in one still pays for its owner; nothing else in the Game layer reads them. See FloorBuilder.ReserveTradeOfferEntities.
/// </summary>
public sealed record ReservedEntityIds(int TradeOfferPlayerEntityId, int TradeOfferShopEntityId)
{
    /// <summary>Whether entityId is either column of the trade window.</summary>
    public bool IsTradeOffer(int entityId) => entityId == TradeOfferPlayerEntityId || entityId == TradeOfferShopEntityId;
}
