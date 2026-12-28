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
public sealed class InventoryTransferDropHandler : IContentDropHandler, IDropRefusalReason
{
    private readonly MapViewState _mapViewState;
    private readonly ShopView _shopView;
    private readonly InventoryView _inventoryView;
    private readonly CurrencyView _currencyView;
    private readonly IAmountPrompt _amountPrompt;
    private readonly StackMoves _stackMoves;
    private readonly IPlayerQuery _playerQuery;
    private readonly IReadOnlyList<IDragDropResolver> _dragDropResolvers;

    private DragPayload? _stacksOfPayload;
    private ItemStackInstanceIds? _payloadStacks;

    private RefusalInputs _refusalInputs;
    private string? _refusalReason;

    /// <summary>Everything whether what is dragged is refused is worked out from; the refusal is asked again only when one of them changes.</summary>
    /// <remarks>The open shop's deal inputs are here whatever the drag is between: a deal out of a trade column is paid by and moves into the player and the shop.</remarks>
    private readonly record struct RefusalInputs(
        DragPayload? Drag,
        int DestinationEntityId,
        uint OriginVersion,
        uint DestinationVersion,
        int DraggedCurrency,
        StacksInUse OriginStacksInUse,
        ShopDealInputs ShopDeal);

    public InventoryTransferDropHandler(MapViewState mapViewState, ShopView shopView, CurrencyView currencyView, InventoryView inventoryView, StackMoves stackMoves, CurrencyMoves currencyMoves, IPlayerQuery playerQuery, IAmountPrompt amountPrompt)
    {
        _mapViewState = mapViewState;
        _shopView = shopView;
        _inventoryView = inventoryView;
        _currencyView = currencyView;
        _amountPrompt = amountPrompt;
        _stackMoves = stackMoves;
        _playerQuery = playerQuery;

        _dragDropResolvers =
        [
            new TradeDragDropResolver(mapViewState, shopView, stackMoves, currencyMoves, playerQuery),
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

    public bool IsDropRefusedAt(object payload, object? dropTarget, Point position) => DropRefusalReasonAt(payload, dropTarget, position) is not null;

    /// <summary>Refuses stacks held where releasing them would move nothing -- a trade column they may never be staged in, no room for any of them, a deal the shop or the player can't make for the amount dragged, or the player's own inventory where one can't be split or combined now, a part of one over the inventory of someone else it came from -- and currency held anywhere it can't go, such as the other side's trade column. Either is refused where nothing takes a drop at all: the HUD, a details window.</summary>
    public string? DropRefusalReasonAt(object payload, object? dropTarget, Point position)
    {
        if (dropTarget is null && payload is DragPayload { OriginEntityId: not null, OriginSlot: null })
        {
            return DropRefusalText.CantGoHere;
        }

        if (!TryBuildContext(payload, dropTarget, out var context))
        {
            return null;
        }

        var drag = (DragPayload)payload;
        if (context.OriginEntityId == context.DestinationEntityId)
        {
            return FindRearrangement(drag, dropTarget) is { } rearrangement ? rearrangement.WhyNothingMoves : WhyPartIsNotSplitOff(drag, (InventoryDropTarget)dropTarget!);
        }

        return WhyMoveIsRefused(drag, context);
    }

    /// <summary>Why the part drag carries can't become a stack of its own where it came from: only one stack at a time is split, and only the player's own. Null for a whole stack, or one held over itself, which a release just lets go of.</summary>
    private string? WhyPartIsNotSplitOff(DragPayload drag, InventoryDropTarget target)
    {
        if (!drag.IsOfItems || !drag.IsPartOfStack || (target.StackInstanceId is { } hoveredStackInstanceId && StacksOf(drag)!.Contains(hoveredStackInstanceId)))
        {
            return null;
        }

        if (target.EntityId == _playerQuery.PlayerEntityId)
        {
            return DropRefusalText.OneStackAtATime;
        }

        return ShopGoods.AreHeldBy(target.EntityId, _shopView, _mapViewState) ? DropRefusalText.BuyItFirst : DropRefusalText.TakeItFirst;
    }

    /// <summary>Why the move drag makes there, the very one the release makes, could move nothing; null when it could.</summary>
    private string? WhyMoveIsRefused(DragPayload drag, in DragDropContext context)
    {
        var inputs = RefusalInputsOf(drag, context);
        if (inputs != _refusalInputs)
        {
            _refusalInputs = inputs;
            _refusalReason = FindMove(context) is { } move ? drag.WhyNotCarry(move) : DropRefusalText.CantGoHere;
        }

        return _refusalReason;
    }

    private RefusalInputs RefusalInputsOf(DragPayload drag, in DragDropContext context) => new(
        drag,
        context.DestinationEntityId,
        _inventoryView.GetVersion(context.OriginEntityId),
        _inventoryView.GetVersion(context.DestinationEntityId),
        context.CurrencyType is { } currencyType && _currencyView.TryGetCurrency(context.OriginEntityId, out var currency) ? currency.AmountOf(currencyType) : 0,
        _inventoryView.StacksInUseBy(context.OriginEntityId),
        ShopDealInputs.Read(_mapViewState, _shopView, _inventoryView, _currencyView, _playerQuery.PlayerEntityId));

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
