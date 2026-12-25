using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Views;
using Game.World;
using Presentation.Input.DragDrop;
using Presentation.UI.Inventory;

namespace Presentation.UI.Trade;

/// <summary>
/// The Trade window's own drag-drop resolution -- claims a drag whenever either endpoint is one of
/// the two reserved trade-offer entities (MapViewState.ReservedEntityIds.TradeOfferPlayerEntityId/
/// TradeOfferShopEntityId), so UiInputController never needs to know about trade-offer entities or
/// the trade window's own eligibility rules itself. Registered before ShopDragDropResolver: a
/// trade-offer entity is never itself shop-registered (ShopComponent lives on the real shop only),
/// but ShopDragDropResolver names whichever entity a drag came from or went to as the buyer or seller,
/// so letting it see a trade-offer entity id at all would try to move
/// Gold through its own, always-empty CurrencyComponent instead of the real player's or shop's --
/// this resolver must get first refusal on anything touching its own reserved entities.
/// </summary>
internal sealed class TradeDragDropResolver(MapViewState mapViewState, ShopView shopView, StackMoves stackMoves, CurrencyMoves currencyMoves, IPlayerQuery playerQuery) : IDragDropResolver
{

    /// <summary>True for either of the two reserved trade-offer entities -- false (never a false positive) whenever no trade window was ever wired, or entityId is any ordinary entity.</summary>
    private bool IsTradeOfferEntity(int entityId) =>
        mapViewState.ReservedEntityIds?.TradeOfferPlayerEntityId == entityId || mapViewState.ReservedEntityIds?.TradeOfferShopEntityId == entityId;

    /// <summary>Whether context drops currency into a trade column that may never hold it -- the player's own stages only in the player column, the open shop's only in the shop column -- or takes a shop's currency anywhere but its trade column.</summary>
    /// <remarks>Never refuses a drop back onto the column it came from, nor anything but currency: a stack is refused by having no move (TryResolveStacks).</remarks>
    public bool IsCurrencyRefused(in DragDropContext context)
    {
        if (context.CurrencyType is null || context.OriginEntityId == context.DestinationEntityId)
        {
            return false;
        }

        var isDestinationTradePlayer = mapViewState.ReservedEntityIds?.TradeOfferPlayerEntityId == context.DestinationEntityId;
        var isDestinationTradeShop = mapViewState.ReservedEntityIds?.TradeOfferShopEntityId == context.DestinationEntityId;
        if (shopView.IsTradingShop(context.OriginEntityId))
        {
            return !isDestinationTradeShop;
        }

        if (!isDestinationTradePlayer && !isDestinationTradeShop)
        {
            return false;
        }

        var owningEntityId = isDestinationTradePlayer ? playerQuery.PlayerEntityId : mapViewState.OpenShopEntityId;
        return context.OriginEntityId != owningEntityId;
    }

    public bool TryResolveStacks(in DragDropContext context, ItemStackInstanceIds stackInstanceIds, out StackMove? move)
    {
        move = null;
        if (!TouchesTradeOffer(context))
        {
            return false;
        }

        move = StackMoveFor(context.OriginEntityId, context.DestinationEntityId, stackInstanceIds);
        return true;
    }

    public bool TryResolveCurrency(in DragDropContext context, CurrencyType currencyType, out StackMove? move)
    {
        move = null;
        if (!TouchesTradeOffer(context))
        {
            return false;
        }

        move = CurrencyMoveFor(context.OriginEntityId, context.DestinationEntityId, currencyType);
        return true;
    }

    private bool TouchesTradeOffer(in DragDropContext context) => IsTradeOfferEntity(context.OriginEntityId) || IsTradeOfferEntity(context.DestinationEntityId);

    /// <summary>
    /// Implements the trade window's drag-drop eligibility rules, one branch per origin/destination
    /// pairing; null where nothing may move.
    /// </summary>
    private StackMove? StackMoveFor(int originEntityId, int destinationEntityId, ItemStackInstanceIds stackInstanceIds)
    {
        var originIsShop = shopView.IsTradingShop(originEntityId);
        var destinationIsShop = shopView.IsTradingShop(destinationEntityId);
        var isOriginTradePlayer = mapViewState.ReservedEntityIds?.TradeOfferPlayerEntityId == originEntityId;
        var isOriginTradeShop = mapViewState.ReservedEntityIds?.TradeOfferShopEntityId == originEntityId;
        var isDestinationTradePlayer = mapViewState.ReservedEntityIds?.TradeOfferPlayerEntityId == destinationEntityId;
        var isDestinationTradeShop = mapViewState.ReservedEntityIds?.TradeOfferShopEntityId == destinationEntityId;

        // Trade: player column <-> Trade: shop column, either direction -- never allowed; the two
        // columns only ever gain/lose stacks via the real player/shop grids, never each other.
        if ((isOriginTradePlayer && isDestinationTradeShop) || (isOriginTradeShop && isDestinationTradePlayer))
        {
            return null;
        }

        // Shop grid -> Trade: player column: not allowed -- only the real shop's own stock may
        // populate the shop column (Shop grid -> Trade: shop column, just below), never the
        // player's.
        if (originIsShop && isDestinationTradePlayer)
        {
            return null;
        }

        // Shop grid <-> Trade: shop column, either direction -- a free offer/restock shuffle, not a
        // real transaction, so a plain move instead of TryBuyFromShop/TrySellToShop below.
        if ((originIsShop && isDestinationTradeShop) || (isOriginTradeShop && destinationIsShop))
        {
            return isDestinationTradeShop
                ? stackMoves.AddToTrade(originEntityId, destinationEntityId, stackInstanceIds)
                : stackMoves.RemoveFromTrade(originEntityId, destinationEntityId, stackInstanceIds);
        }

        // Trade: player column -> Shop grid: direct sell, the real player paid for what their column holds.
        if (isOriginTradePlayer && destinationIsShop)
        {
            return stackMoves.Sale(playerQuery.PlayerEntityId, destinationEntityId, holderEntityId: originEntityId, stackInstanceIds);
        }

        // Trade: shop column -> Player Inventory (or any other non-shop, non-trade destination):
        // direct buy, the real shop paid for what its column holds.
        // With no shop open there is no real shop to buy from, so the drag is refused.
        if (isOriginTradeShop)
        {
            return mapViewState.OpenShopEntityId is { } realShopEntityId
                ? stackMoves.Purchase(destinationEntityId, realShopEntityId, holderEntityId: originEntityId, stackInstanceIds)
                : null;
        }

        // Anything else still touching the shop column at this point (Player Inventory -> Trade:
        // shop column) is not allowed -- only the real shop's own stock may ever populate the shop
        // column.
        if (isDestinationTradeShop)
        {
            return null;
        }

        // Whatever's left is a plain stage/unstage between a trade column and an ordinary, non-shop
        // inventory (Player Inventory <-> Trade: player column) -- no transaction, just stacks
        // moving between two entities' own InventoryItemStackComponent pools.
        return isDestinationTradePlayer
            ? stackMoves.AddToTrade(originEntityId, destinationEntityId, stackInstanceIds)
            : stackMoves.RemoveFromTrade(originEntityId, destinationEntityId, stackInstanceIds);
    }

    /// <summary>
    /// Unlike an item stack, currency has no buy/sell price against itself, so there is no "direct
    /// give/take" analog to StackMoveFor's direct sell and direct buy: a trade column's own
    /// currency only ever stages/unstages against its own real owner (Player &lt;-&gt; Trade: player
    /// column, Shop &lt;-&gt; Trade: shop column), a plain move either
    /// direction. Crossing between the trade window's own two columns, or between a trade column and
    /// the *other* real entity, is refused -- the same "no direct drag between the trade window's own
    /// two columns" rule the item eligibility table already established, extended to currency for
    /// consistency even though no pricing forces it here: null.
    /// </summary>
    private StackMove? CurrencyMoveFor(int originEntityId, int destinationEntityId, CurrencyType currencyType)
    {
        var isOriginTradePlayer = mapViewState.ReservedEntityIds?.TradeOfferPlayerEntityId == originEntityId;
        var isOriginTradeShop = mapViewState.ReservedEntityIds?.TradeOfferShopEntityId == originEntityId;
        var isDestinationTradePlayer = mapViewState.ReservedEntityIds?.TradeOfferPlayerEntityId == destinationEntityId;
        var isDestinationTradeShop = mapViewState.ReservedEntityIds?.TradeOfferShopEntityId == destinationEntityId;

        var realPlayerEntityId = playerQuery.PlayerEntityId;
        var isPlayerStageUnstage = (originEntityId == realPlayerEntityId && isDestinationTradePlayer) ||
            (isOriginTradePlayer && destinationEntityId == realPlayerEntityId);

        var realShopEntityId = mapViewState.OpenShopEntityId;
        var isShopStageUnstage = (originEntityId == realShopEntityId && isDestinationTradeShop) ||
            (isOriginTradeShop && destinationEntityId == realShopEntityId);

        if (!isPlayerStageUnstage && !isShopStageUnstage)
        {
            return null;
        }

        return isDestinationTradePlayer || isDestinationTradeShop
            ? currencyMoves.AddToTrade(originEntityId, destinationEntityId, currencyType)
            : currencyMoves.RemoveFromTrade(originEntityId, destinationEntityId, currencyType);
    }
}
