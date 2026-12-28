using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Views;
using Presentation.Input.DragDrop;
using Presentation.UI.Inventory;

namespace Presentation.UI.Shops;

/// <summary>
/// The Shop feature's own drag-drop resolution -- claims a drag whenever either endpoint is a
/// shop-registered entity, so UiInputController never needs to know ShopActions or shop pricing
/// eligibility itself. Registered before PlainInventoryDragDropResolver (a shop-touching drag must
/// never fall through to a plain transfer) and after TradeDragDropResolver (a trade-offer entity is
/// never itself shop-registered, but a trade column's real shop-side counterpart is -- Trade gets
/// first refusal on anything touching its own reserved entities).
/// </summary>
internal sealed class ShopDragDropResolver(ShopView shopView, StackMoves stackMoves) : IDragDropResolver
{
    public bool TryResolveStacks(in DragDropContext context, ItemStackInstanceIds stackInstanceIds, out StackMove? move)
    {
        if (shopView.IsTradingShop(context.OriginEntityId))
        {
            move = stackMoves.Purchase(context.DestinationEntityId, context.OriginEntityId, holderEntityId: context.OriginEntityId, stackInstanceIds);
            return true;
        }

        if (shopView.IsTradingShop(context.DestinationEntityId))
        {
            move = stackMoves.Sale(context.OriginEntityId, context.DestinationEntityId, holderEntityId: context.OriginEntityId, stackInstanceIds);
            return true;
        }

        move = null;
        return false;
    }

    /// <remarks>
    /// A shop's own currency can never be directly dragged out -- claimed, and nothing moves. Any other currency drag
    /// (including one landing on a shop, an ordinary Give) is left to PlainInventoryDragDropResolver.
    /// </remarks>
    public bool TryResolveCurrency(in DragDropContext context, CurrencyType currencyType, out StackMove? move)
    {
        var isOutOfAShop = shopView.IsTradingShop(context.OriginEntityId);
        move = isOutOfAShop ? StackMove.Refused(DropRefusalText.NotForSale) : null;
        return isOutOfAShop;
    }
}
