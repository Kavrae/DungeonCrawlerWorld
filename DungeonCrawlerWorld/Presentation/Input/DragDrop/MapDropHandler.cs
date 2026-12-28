using Engine.Math;
using Game.Modules.Containers;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Inventory;
using UIEngine.Input;

namespace Presentation.Input.DragDrop;

/// <summary>An item or currency dropped on the map goes into the container or corpse on that tile, or else is put down on the ground there.</summary>
/// <remarks>
/// What the player drags out of their own inventory or currency row (a stack, several or one currency, or the part of it
/// dragged) is put down together by IPlayerItemDrops.PutDown, the rule a menu Drop follows too: into a corpse or a container on
/// any of its footprint tiles, or onto the ground, walking there first when it is out of reach. Anything else -- dragged from a
/// corpse's or a container's window -- goes into a container on the tile (IMapViewQuery.FindDropReceiverAt, Game's decision) through the same transfer a drop
/// on its window makes (InventoryTransferDropHandler), and onto the ground never. While held over a container, it is lit green
/// when it would take the drop and red when it wouldn't (MapViewState.ContainerDropHighlight): no room, out of reach, its loot
/// reserved for someone else, or what is held came from a shop or a trade column. A standing shop opens instead,
/// with what the player dropped in their trade column (IShopDrops); it refuses anything that isn't the player's. A refused drop leaves the item where it was. One dragged from a hotbar slot is only unbound
/// there (HotbarBindingDropHandler).
/// </remarks>
public sealed class MapDropHandler(IMapViewQuery mapView, ShopView shopView, MapViewState mapViewState, InventoryTransferDropHandler inventoryTransferDropHandler, IPlayerItemDrops playerItemDrops, StackMoves stackMoves, CurrencyMoves currencyMoves, IAmountPrompt amountPrompt) : IContentDropHandler, IDropRefusalReason
{
    public void OnDragOver(object payload, object? dropTarget, Point position) =>
        mapViewState.ContainerDropHighlight = TryFindContainer(payload, dropTarget, out var containerEntityId, out var refusal, position)
            ? (containerEntityId, refusal is null)
            : null;

    public void OnDragEnded(object payload) => mapViewState.ContainerDropHighlight = null;

    public bool IsDropRefusedAt(object payload, object? dropTarget, Point position) => DropRefusalReasonAt(payload, dropTarget, position) is not null;

    public string? DropRefusalReasonAt(object payload, object? dropTarget, Point position)
    {
        if (TryFindContainer(payload, dropTarget, out _, out var refusal, position))
        {
            return refusal;
        }

        if (!IsGroundDropAttempt(payload, dropTarget, out var hit))
        {
            return null;
        }

        return TryGetGroundDrop(payload, out var drop) ? playerItemDrops.WhyNotPutDown(drop, hit.Tile) : WhyNotThePlayers((DragPayload)payload);
    }

    public bool TryDrop(object payload, object? dropTarget, Point position)
    {
        if (TryFindContainer(payload, dropTarget, out var containerEntityId, out var refusal, position))
        {
            if (refusal is not null)
            {
                return true;
            }

            if (TryGetGroundDrop(payload, out var playerDrop) && dropTarget is MapPointerHit containerHit)
            {
                PutDown(payload, playerDrop, containerHit.Tile, containerEntityId);
            }
            else
            {
                inventoryTransferDropHandler.TryDrop(payload, new InventoryDropTarget(containerEntityId), position);
            }

            return true;
        }

        if (!IsGroundDropAttempt(payload, dropTarget, out var hit))
        {
            return false;
        }

        if (TryGetGroundDrop(payload, out var drop))
        {
            PutDown(payload, drop, hit.Tile, containerEntityId: null);
        }

        return true;
    }

    /// <summary>Puts drop, what payload carries, down on tile, by the amount dragged (DragPayload.Carry).</summary>
    private void PutDown(object payload, ItemDrop drop, Vector3Int tile, int? containerEntityId)
    {
        var drag = (DragPayload)payload;
        var isOnShop = mapView.FindDropReceiverAt(tile, out _) == DropReceiverKind.Shop;
        var verb = isOnShop ? DropCursorText.TradeText : containerEntityId is null ? DropCursorText.DropText : DropCursorText.AddText;
        if (isOnShop)
        {
            containerEntityId = null;
        }

        if (drop.Kind == ItemDropKind.Currency)
        {
            drag.Carry(currencyMoves.PutDown(playerItemDrops, mapView.PlayerEntityId, drop.CurrencyType, tile, verb), amountPrompt);
            return;
        }

        var isContainerInReach = containerEntityId is { } entityId && mapView.GetInteraction(entityId).AccessRefusal == ContainerAccessRefusal.None;
        var stackInstanceIds = drop.StackInstanceIds ?? new ItemStackInstanceIds([drop.StackInstanceId]);
        drag.Carry(stackMoves.PutDown(playerItemDrops, mapView.PlayerEntityId, stackInstanceIds, tile, verb, containerEntityId, isContainerInReach), amountPrompt);
    }

    /// <summary>A drag from an inventory or a currency row, not a hotbar slot, released over a map tile with no container that takes it -- one this handler answers for, putting it down or refusing it.</summary>
    private static bool IsGroundDropAttempt(object payload, object? dropTarget, out MapPointerHit hit)
    {
        hit = null!;
        if (dropTarget is not MapPointerHit mapHit || payload is not DragPayload { OriginEntityId: not null, OriginSlot: null })
        {
            return false;
        }

        hit = mapHit;
        return true;
    }

    /// <summary>What a drag of payload puts down on the ground: the amount dragged of the player's own stack or stacks, or their currency. False for anything from another inventory.</summary>
    private bool TryGetGroundDrop(object payload, out ItemDrop drop)
    {
        drop = default;
        return payload is DragPayload drag && drag.TryGetGroundDrop(mapView.PlayerEntityId, out drop);
    }

    /// <summary>The container or corpse on the tile dropTarget names that a drop of payload from an inventory would go into, and why it wouldn't take it, if it wouldn't -- false off the map, for a drag from no inventory, or a tile with none.</summary>
    /// <remarks>A standing shop on the tile is found whether or not it takes the drop, which must not land on the ground under it instead. Found and never taking it is what an item label names when the drop would go into something else on its tile (MapPointerHit.RefusesDrop).</remarks>
    private bool TryFindContainer(object payload, object? dropTarget, out int containerEntityId, out string? refusal, Point position)
    {
        containerEntityId = -1;
        refusal = null;
        if (dropTarget is not MapPointerHit hit || payload is not DragPayload { OriginEntityId: { } originEntityId } drag)
        {
            return false;
        }

        if (hit is { RefusesDrop: true, PickedEntityId: { } labelledEntityId })
        {
            containerEntityId = labelledEntityId;
            refusal = DropRefusalText.CantGoHere;
            return true;
        }

        var receiver = mapView.FindDropReceiverAt(hit.Tile, out containerEntityId);
        if (receiver == DropReceiverKind.Ground)
        {
            return false;
        }

        if (TryGetGroundDrop(payload, out var playerDrop))
        {
            refusal = playerItemDrops.WhyNotPutDown(playerDrop, hit.Tile);
            return true;
        }

        if (receiver == DropReceiverKind.Shop || shopView.IsTradingShop(originEntityId) || mapViewState.ReservedEntityIds?.IsTradeOffer(originEntityId) == true)
        {
            refusal = WhyNotThePlayers(drag);
            return true;
        }

        var accessRefusal = mapView.GetInteraction(containerEntityId).AccessRefusal;
        refusal = MapWindow.AllowsAccess(accessRefusal)
            ? inventoryTransferDropHandler.DropRefusalReasonAt(payload, new InventoryDropTarget(containerEntityId), position)
            : DropRefusalText.Of(accessRefusal);
        return true;
    }

    /// <summary>Why something in no inventory of the player's own can't be put down: it is the shop's, it isn't theirs yet, or a trade decides where it goes.</summary>
    private string WhyNotThePlayers(DragPayload drag)
    {
        if (ShopGoods.AreHeldBy(drag.OriginEntityId!.Value, shopView, mapViewState))
        {
            return drag.IsOfItems ? DropRefusalText.BuyItFirst : DropRefusalText.NotForSale;
        }

        return mapViewState.OpenShopEntityId is null ? DropRefusalText.TakeItFirst : DropRefusalText.CloseTheShopFirst;
    }
}
