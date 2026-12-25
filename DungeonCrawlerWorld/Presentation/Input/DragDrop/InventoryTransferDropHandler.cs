using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Inventory;
using Presentation.UI.Shops;
using Presentation.UI.Trade;
using UIEngine.Input;

namespace Presentation.Input.DragDrop;

/// <summary>An item or currency dropped on another inventory: a give, a loot, a buy or sell, or staging in a trade.</summary>
/// <remarks>
/// What the drop means depends on who the two entities are, and each feature owns that through its own IDragDropResolver,
/// tried in a fixed order until one claims it: Trade before Shop (a trade-offer entity must never reach ShopDragDropResolver
/// -- see TradeDragDropResolver's own doc comment), Plain last, always claiming. What it finds
/// is the same StackMove the menu makes there, carried out by the amount dragged (DragPayload.Carry). A drop back on
/// the inventory it came from splits or combines the player's own stacks (StackRearrangements), and does nothing in any other.
/// </remarks>
public sealed class InventoryTransferDropHandler : IContentDropHandler
{
    private readonly MapViewState _mapViewState;
    private readonly ShopView _shopView;
    private readonly InventoryView _inventoryView;
    private readonly IAmountPrompt _amountPrompt;
    private readonly StackMoves _stackMoves;
    private readonly IPlayerQuery _playerQuery;
    private readonly TradeDragDropResolver _tradeDragDropResolver;
    private readonly IReadOnlyList<IDragDropResolver> _dragDropResolvers;

    public InventoryTransferDropHandler(MapViewState mapViewState, ShopView shopView, InventoryView inventoryView, StackMoves stackMoves, CurrencyMoves currencyMoves, IPlayerQuery playerQuery, IAmountPrompt amountPrompt)
    {
        _mapViewState = mapViewState;
        _shopView = shopView;
        _inventoryView = inventoryView;
        _amountPrompt = amountPrompt;
        _stackMoves = stackMoves;
        _playerQuery = playerQuery;

        _tradeDragDropResolver = new TradeDragDropResolver(mapViewState, shopView, stackMoves, currencyMoves, playerQuery);
        _dragDropResolvers =
        [
            _tradeDragDropResolver,
            new ShopDragDropResolver(shopView, stackMoves),
            new PlainInventoryDragDropResolver(stackMoves, currencyMoves, playerQuery),
        ];
    }

    /// <remarks>
    /// While a shop is open, a cell InventoryGridContent marked unable to even stage in the trade window (wrong
    /// tag -- see InventoryItemStackCell.CanStageInTrade) never starts a drag, the same gate BuildItemContextMenu
    /// applies to "Add to trade". An unaffordable-but-tradeable item is let through: it can be staged, just not bought or
    /// sold directly. A shop's own currency can be picked up only while that shop is open, to stage in the trade-shop
    /// column -- a direct Take from a shop is still refused at the drop (see TradeDragDropResolver).
    /// </remarks>
    public bool AllowsDragStart(object payload)
    {
        if (payload is not DragPayload drag)
        {
            return true;
        }

        if (drag.Origin == DragPayloadOrigin.InventoryCell && !drag.CanStageInTrade && _mapViewState.OpenShopEntityId is not null)
        {
            return false;
        }

        if (drag.Origin == DragPayloadOrigin.Currency && drag.OriginEntityId is { } currencyOwnerEntityId)
        {
            return !_shopView.IsTradingShop(currencyOwnerEntityId) || currencyOwnerEntityId == _mapViewState.OpenShopEntityId;
        }

        return true;
    }

    /// <summary>Refuses an item or currency held over a trade column it may never be staged in -- the other side's column, or one from the other column -- and an item stack held over an inventory with no room for it, or over the player's own where it can't be split or combined now.</summary>
    public bool IsDropRefusedAt(object payload, object? dropTarget, Point position) =>
        TryBuildContext(payload, dropTarget, out var context) &&
        (_tradeDragDropResolver.IsRefused(context) || !HasRoomFor(context) || FindRearrangement((DragPayload)payload, dropTarget) is { MostQuantity: 0 });

    /// <summary>Whether context's destination can take any of the stack dragged to it (InventoryView.QuantityThatFits); currency always fits.</summary>
    /// <remarks>A drop back on its origin takes no new units, and a sale is refused by the shop's own rule, so neither is ever full here.</remarks>
    private bool HasRoomFor(in DragDropContext context) =>
        context.ItemStackInstanceId is not { } stackInstanceId ||
        context.DestinationEntityId == context.OriginEntityId ||
        _shopView.IsTradingShop(context.DestinationEntityId) ||
        _inventoryView.QuantityThatFits(context.OriginEntityId, context.DestinationEntityId, stackInstanceId) > 0;

    /// <summary>Claims a drop of an item or currency from an inventory onto any inventory (InventoryDropTarget) -- whichever grid, currency row or whole window named it.</summary>
    public bool TryDrop(object payload, object? dropTarget, Point position)
    {
        if (!TryBuildContext(payload, dropTarget, out var context))
        {
            return false;
        }

        var drag = (DragPayload)payload;
        if (context.DestinationEntityId == context.OriginEntityId)
        {
            if (FindRearrangement(drag, dropTarget) is { } rearrangement)
            {
                drag.Carry(rearrangement, _amountPrompt);
            }

            return true;
        }

        if (FindMove(context) is { } move)
        {
            drag.Carry(move, _amountPrompt);
        }

        return true;
    }

    /// <summary>The split or combine a drop of drag on dropTarget makes among the player's own stacks; null for none.</summary>
    private StackMove? FindRearrangement(DragPayload drag, object? dropTarget) => StackRearrangements.Of(drag, dropTarget, _playerQuery.PlayerEntityId, _inventoryView) switch
    {
        StackRearrangement.Split => _stackMoves.Split(_playerQuery.PlayerEntityId, drag.ItemStackInstanceId!.Value),
        StackRearrangement.Combine => _stackMoves.Combine(_playerQuery.PlayerEntityId, drag.ItemStackInstanceId!.Value, ((InventoryDropTarget)dropTarget!).StackInstanceId!.Value),
        _ => null,
    };

    private StackMove? FindMove(in DragDropContext context)
    {
        foreach (var resolver in _dragDropResolvers)
        {
            StackMove? move = null;
            var isClaimed = context.ItemStackInstanceId is { } stackInstanceId
                ? resolver.TryResolveStack(context, stackInstanceId, out move)
                : context.CurrencyType is { } currencyType && resolver.TryResolveCurrency(context, currencyType, out move);
            if (isClaimed)
            {
                return move;
            }
        }

        return null;
    }

    /// <summary>context for a drop of payload on another inventory -- false for anything else.</summary>
    private static bool TryBuildContext(object payload, object? dropTarget, out DragDropContext context)
    {
        if (payload is not DragPayload { OriginEntityId: { } originEntityId } drag || dropTarget is not InventoryDropTarget { EntityId: var destinationEntityId })
        {
            context = default;
            return false;
        }

        context = new DragDropContext(originEntityId, destinationEntityId, drag.ItemStackInstanceId, drag.CurrencyType);
        return true;
    }
}
