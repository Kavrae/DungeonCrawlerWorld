using Game.Modules.Inventory;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI;
using UIEngine.Input;

namespace Presentation.Input.DragDrop;

/// <summary>Why a stack can't leave the inventory it is in now.</summary>
public enum MoveAwayRefusal : byte
{
    None,

    /// <summary>The item never leaves its owner (ItemRestrictions.CanLeaveOwner), or the stack is no longer there.</summary>
    CannotLeaveOwner,

    /// <summary>A shop is open that doesn't trade in the item.</summary>
    ShopDoesNotTrade,
}

/// <summary>What can be picked up to drag at all: anything with somewhere it could go. The only rule on starting a game drag.</summary>
/// <remarks>
/// Where a drag may land is never decided here: each target asks the very move or command its release makes. So one of the player's own stacks
/// the open shop doesn't trade in is picked up to be bound to the hotbar, and the shop and the trade columns refuse it.
/// </remarks>
public sealed class ItemPickupRule(MapViewState mapViewState, ItemCatalog itemCatalog, InventoryView inventoryView, ShopView shopView, IPlayerQuery playerQuery) : IContentDropHandler
{
    public bool AllowsDragStart(object payload) => WhyNotPickedUp(payload) is null;

    /// <summary>Why payload isn't picked up (DropRefusalText); null when it is.</summary>
    public string? WhyNotPickedUp(object payload) => payload switch
    {
        DragPayload { Origin: DragPayloadOrigin.InventoryCell, OriginEntityId: { } holderEntityId, ItemStackInstanceId: { } stackInstanceId } =>
            IsPlayersBindable(holderEntityId, stackInstanceId) ? null : DropRefusalText.Of(MoveAwayRefusalOf(holderEntityId, stackInstanceId)),
        DragPayload { Origin: DragPayloadOrigin.InventoryCell, OriginEntityId: { } holderEntityId, SeveralStacks: { } several } =>
            several.StackInstanceIds.Select(stackInstanceId => DropRefusalText.Of(MoveAwayRefusalOf(holderEntityId, stackInstanceId))).FirstOrDefault(reason => reason is not null),
        DragPayload { Origin: DragPayloadOrigin.Currency, OriginEntityId: { } holderEntityId } =>
            shopView.IsTradingShop(holderEntityId) && holderEntityId != mapViewState.OpenShopEntityId ? DropRefusalText.NotForSale : null,
        _ => null,
    };

    /// <summary>Claims nothing: what a drop does is the other handlers'.</summary>
    public bool TryDrop(object payload, object? dropTarget, Point position) => false;

    /// <summary>Why holderEntityId's stack can't be moved to another inventory or put down now, or None.</summary>
    /// <remarks>A stack in a trade column can always be taken back. An item the catalog doesn't know carries no restriction, but no shop trades in it.</remarks>
    public MoveAwayRefusal MoveAwayRefusalOf(int holderEntityId, uint stackInstanceId)
    {
        if (!inventoryView.TryGetStack(holderEntityId, stackInstanceId, out var stack))
        {
            return MoveAwayRefusal.CannotLeaveOwner;
        }

        if (mapViewState.ReservedEntityIds?.IsTradeOffer(holderEntityId) == true)
        {
            return MoveAwayRefusal.None;
        }

        var isKnown = InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item);
        if (isKnown && !ItemRestrictions.CanLeaveOwner(item!))
        {
            return MoveAwayRefusal.CannotLeaveOwner;
        }

        return mapViewState.OpenShopEntityId is { } shopEntityId && !(isKnown && shopView.TradesIn(shopEntityId, item!))
            ? MoveAwayRefusal.ShopDoesNotTrade
            : MoveAwayRefusal.None;
    }

    private bool IsPlayersBindable(int holderEntityId, uint stackInstanceId) =>
        holderEntityId == playerQuery.PlayerEntityId &&
        inventoryView.TryGetStack(holderEntityId, stackInstanceId, out var stack) &&
        InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item) &&
        ItemRestrictions.CanBindToHotbar(item);
}
