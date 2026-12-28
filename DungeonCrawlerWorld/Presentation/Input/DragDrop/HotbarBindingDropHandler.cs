using Game.Modules.Actions;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using UIEngine.Input;

namespace Presentation.Input.DragDrop;

/// <summary>An item or action dropped on a hotbar slot binds there, taken into the player's inventory first if it was in a pile, a chest or a corpse; one dragged off a bound slot is unbound wherever it lands.</summary>
/// <remarks>
/// The unbind-then-bind sequencing is HotbarContent.ResolveDroppedBinding's, on the one hotbar this handler is registered
/// for -- a drag that left one of its bound slots unbinds it wherever it lands. A slot holds one of the player's own stacks, so
/// one from a loot window is taken by the amount dragged (StackMoves.TakeAndBind) and the stack it lands in is bound; it is
/// refused whole, and nothing is taken, when the slot couldn't hold it. Never bindable:
/// currency (no hotbar concept), several stacks (a slot holds one), and an item of a shop's or in a trade, which is not the
/// player's for the taking; hovering a slot with one shows the refusal cursor
/// the whole time, as does hovering a slot that can't hold what is dragged (HotbarContent.WhySlotCannotHold: a locked slot, the default attack's, or any slot for an item that is never bound). The hotbar's accepting glow starts with the drag ghost, not on press, so tapping a slot to arm it never
/// flashes every slot.
/// </remarks>
public sealed class HotbarBindingDropHandler(HotbarContent hotbarContent, IPlayerQuery playerQuery, ShopView shopView, MapViewState mapViewState, StackMoves stackMoves, IAmountPrompt amountPrompt) : IContentDropHandler, IDropRefusalReason
{
    public void OnDragGhostShown(object payload)
    {
        if (payload is DragPayload drag && (drag.IsBindableBy(playerQuery.PlayerEntityId) || WhyNotTaken(drag) is null))
        {
            hotbarContent.BeginAcceptingDrag(drag);
        }
    }

    public void OnDragEnded(object payload) => hotbarContent.EndAcceptingDrag();

    public bool IsDropRefusedAt(object payload, object? dropTarget, Point position) => DropRefusalReasonAt(payload, dropTarget, position) is not null;

    public string? DropRefusalReasonAt(object payload, object? dropTarget, Point position)
    {
        if (payload is not DragPayload drag || !IsSlotOfThisHotbar(dropTarget, out var slot))
        {
            return null;
        }

        return drag.IsBindableBy(playerQuery.PlayerEntityId)
            ? hotbarContent.WhySlotCannotHold(slot, drag)
            : WhyNeverTakenOntoSlot(drag) ?? hotbarContent.WhySlotCannotHold(slot, drag) ?? WhyNotTaken(drag);
    }

    /// <summary>Claims a drop on one of this hotbar's slots, binding it; a drag from a slot that lands anywhere else unbinds that slot and does nothing else: it names no inventory, so no later handler moves the item.</summary>
    public bool TryDrop(object payload, object? dropTarget, Point position)
    {
        if (payload is not DragPayload drag)
        {
            return false;
        }

        var isOverSlot = IsSlotOfThisHotbar(dropTarget, out var destinationSlot);
        if (!drag.IsBindableBy(playerQuery.PlayerEntityId))
        {
            if (!isOverSlot || DropRefusalReasonAt(payload, dropTarget, position) is not null)
            {
                return false;
            }

            drag.Carry(TakeOnto(drag, destinationSlot), amountPrompt);
            return true;
        }

        if (isOverSlot)
        {
            hotbarContent.ResolveDroppedBinding(drag.OriginSlot, destinationSlot, drag.ActionId, drag.ItemStackInstanceId, drag.MenuCommandId);
            return true;
        }

        if (drag.OriginSlot is { } originSlot)
        {
            hotbarContent.ResolveDroppedBinding(originSlot, destinationSlot: null, drag.ActionId, drag.ItemStackInstanceId, drag.MenuCommandId);
        }

        return false;
    }

    /// <summary>Why drag, of something in another inventory, is never taken onto any slot; null for one stack in a pile, a chest or a corpse.</summary>
    private string? WhyNeverTakenOntoSlot(DragPayload drag)
    {
        if (!drag.IsOfItems || drag.OriginEntityId is not { } holderEntityId)
        {
            return DropRefusalText.CantBeBound;
        }

        if (ShopGoods.AreHeldBy(holderEntityId, shopView, mapViewState))
        {
            return DropRefusalText.BuyItFirst;
        }

        if (drag.SeveralStacks is not null)
        {
            return DropRefusalText.OneStackAtATime;
        }

        return mapViewState.ReservedEntityIds?.TradeOfferPlayerEntityId == holderEntityId ? DropRefusalText.TakeItFirst : null;
    }

    /// <summary>Why the player can't take what drag carries out of another inventory now, whichever slot it is for; null when they can.</summary>
    private string? WhyNotTaken(DragPayload drag) => WhyNeverTakenOntoSlot(drag) ?? drag.WhyNotCarry(TakeOnto(drag, default));

    private StackMove TakeOnto(DragPayload drag, HotkeySlot slot) => stackMoves.TakeAndBind(
        drag.OriginEntityId!.Value,
        playerQuery.PlayerEntityId,
        drag.ItemStackInstanceId!.Value,
        stackInstanceId => hotbarContent.ResolveDroppedBinding(originSlot: null, slot, actionId: null, stackInstanceId, menuCommandId: null));

    private bool IsSlotOfThisHotbar(object? dropTarget, out HotkeySlot slot)
    {
        if (dropTarget is HotbarSlotDropTarget target && ReferenceEquals(target.Hotbar, hotbarContent))
        {
            slot = target.Slot;
            return true;
        }

        slot = default;
        return false;
    }
}
