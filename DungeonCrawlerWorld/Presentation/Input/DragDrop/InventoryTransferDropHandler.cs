using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Inventory;
using Presentation.UI.Shops;
using Presentation.UI.Trade;
using UIEngine.Input;

namespace Presentation.Input.DragDrop;

/// <summary>An item, several, or currency dropped on another inventory: a give, a loot, a buy or sell, or staging in a trade.</summary>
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
    private readonly CurrencyMoves _currencyMoves;
    private readonly IPlayerQuery _playerQuery;
    private readonly TradeDragDropResolver _tradeDragDropResolver;
    private readonly IReadOnlyList<IDragDropResolver> _dragDropResolvers;

    private DragPayload? _stacksOfPayload;
    private ItemStackInstanceIds? _payloadStacks;

    private RefusalInputs _refusalInputs;
    private bool _isRefused;

    /// <summary>Everything whether dragged stacks are refused is worked out from; the refusal is asked again only when one of them changes.</summary>
    /// <remarks>The player's and the open shop's are here whatever the drag is between: a deal out of a trade column is paid by and moves into them.</remarks>
    private readonly record struct RefusalInputs(
        DragPayload? Drag,
        int DestinationEntityId,
        int? OpenShopEntityId,
        uint OriginVersion,
        uint DestinationVersion,
        uint PlayerVersion,
        uint ShopVersion,
        int PlayerGold,
        int ShopGold);

    public InventoryTransferDropHandler(MapViewState mapViewState, ShopView shopView, InventoryView inventoryView, StackMoves stackMoves, CurrencyMoves currencyMoves, IPlayerQuery playerQuery, IAmountPrompt amountPrompt)
    {
        _mapViewState = mapViewState;
        _shopView = shopView;
        _inventoryView = inventoryView;
        _amountPrompt = amountPrompt;
        _stackMoves = stackMoves;
        _currencyMoves = currencyMoves;
        _playerQuery = playerQuery;

        _tradeDragDropResolver = new TradeDragDropResolver(mapViewState, shopView, stackMoves, currencyMoves, playerQuery);
        _dragDropResolvers =
        [
            _tradeDragDropResolver,
            new ShopDragDropResolver(shopView, stackMoves),
            new PlainInventoryDragDropResolver(stackMoves, currencyMoves, playerQuery),
        ];
    }

    /// <summary>What is selected becomes what is carried (ItemSelection.BeginDrag).</summary>
    public void OnDragStarted(object payload)
    {
        if (payload is DragPayload { Origin: DragPayloadOrigin.InventoryCell, OriginEntityId: { } originEntityId } drag &&
            (drag.ItemStackInstanceId ?? drag.SeveralStacks?.PressedStackInstanceId) is { } pressedStackInstanceId)
        {
            _mapViewState.ItemSelection.BeginDrag(originEntityId, pressedStackInstanceId);
        }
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

    /// <summary>Refuses stacks held where releasing them would move nothing -- a trade column they may never be staged in, no room for any of them, a deal the shop or the player can't make for the amount dragged, or the player's own inventory where one can't be split or combined now -- and currency held over a trade column that may never hold it.</summary>
    public bool IsDropRefusedAt(object payload, object? dropTarget, Point position)
    {
        if (!TryBuildContext(payload, dropTarget, out var context))
        {
            return false;
        }

        var drag = (DragPayload)payload;
        if (context.OriginEntityId == context.DestinationEntityId)
        {
            return FindRearrangement(drag, dropTarget) is { MostQuantity: 0 };
        }

        return context.StackInstanceIds is null ? _tradeDragDropResolver.IsCurrencyRefused(context) : AreStacksRefused(drag, context);
    }

    /// <summary>Whether the move drag makes there, the very one the release makes, could move nothing.</summary>
    private bool AreStacksRefused(DragPayload drag, in DragDropContext context)
    {
        var inputs = RefusalInputsOf(drag, context);
        if (inputs != _refusalInputs)
        {
            _refusalInputs = inputs;
            _isRefused = FindMove(context) is not { } move || !drag.CanCarry(move);
        }

        return _isRefused;
    }

    private RefusalInputs RefusalInputsOf(DragPayload drag, in DragDropContext context)
    {
        var playerEntityId = _playerQuery.PlayerEntityId;
        var openShopEntityId = _mapViewState.OpenShopEntityId;
        return new RefusalInputs(
            drag,
            context.DestinationEntityId,
            openShopEntityId,
            _inventoryView.GetVersion(context.OriginEntityId),
            _inventoryView.GetVersion(context.DestinationEntityId),
            _inventoryView.GetVersion(playerEntityId),
            openShopEntityId is { } shopEntityId ? _inventoryView.GetVersion(shopEntityId) : 0,
            _currencyMoves.AmountHeldBy(playerEntityId, CurrencyType.Gold),
            openShopEntityId is { } payingShopEntityId ? _currencyMoves.AmountHeldBy(payingShopEntityId, CurrencyType.Gold) : 0);
    }

    public void OnDragEnded(object payload)
    {
        _refusalInputs = default;
        _stacksOfPayload = null;
        _payloadStacks = null;
    }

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
            var isClaimed = context.StackInstanceIds is { } stackInstanceIds
                ? resolver.TryResolveStacks(context, stackInstanceIds, out move)
                : context.CurrencyType is { } currencyType && resolver.TryResolveCurrency(context, currencyType, out move);
            if (isClaimed)
            {
                return move;
            }
        }

        return null;
    }

    /// <summary>context for a drop of payload on another inventory -- false for anything else.</summary>
    private bool TryBuildContext(object payload, object? dropTarget, out DragDropContext context)
    {
        if (payload is not DragPayload { OriginEntityId: { } originEntityId } drag || dropTarget is not InventoryDropTarget { EntityId: var destinationEntityId })
        {
            context = default;
            return false;
        }

        context = new DragDropContext(originEntityId, destinationEntityId, StacksOf(drag), drag.CurrencyType);
        return true;
    }

    /// <summary>The stacks drag carries, one as a list of one, made once per drag; null for currency.</summary>
    private ItemStackInstanceIds? StacksOf(DragPayload drag)
    {
        if (!ReferenceEquals(drag, _stacksOfPayload))
        {
            _stacksOfPayload = drag;
            _payloadStacks = drag.SeveralStacks?.StackInstanceIds ?? (drag.ItemStackInstanceId is { } stackInstanceId ? new ItemStackInstanceIds([stackInstanceId]) : null);
        }

        return _payloadStacks;
    }
}
