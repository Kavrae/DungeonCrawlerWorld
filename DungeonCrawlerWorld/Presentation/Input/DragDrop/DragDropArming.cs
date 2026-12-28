using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Inventory;
using UIEngine.Input;

namespace Presentation.Input.DragDrop;

/// <summary>A drag out of the player's inventory held over the map arms the drop it would make, and the cursor says what a held drag would do.</summary>
/// <remarks>
/// Once a drag of the player's own stack, stacks or currency has been over the map for as long as Item Details waits for
/// the pointer to come back (ItemDetailsWindowController.PointerAwayGraceFrames), it arms that drop (IPlayerItemDrops.ArmDrop),
/// which closes the inventory -- the drag goes on -- and shows the tiles it can land on, with the hovered one under the cursor.
/// The release is still MapDropHandler's. When the drag ends, however it ends, the drop it armed is disarmed.
/// While armed, the cursor reads what the armed drop does (DropCursorText, ArmedDropHover): "Drop", or "Add" over a container.
/// Over a hotbar slot, anything a slot can hold reads "Bind", from the inventory, the Actions window or another slot; an item in a pile, a chest or a corpse reads "Take and bind", as it is taken first (HotbarBindingDropHandler); a drag off a hotbar slot reads
/// "Unbind" anywhere else: it only ever unbinds, never drops.
/// Over the player's own inventory it reads "Split" or "Combine" where a release would do that (StackRearrangements).
/// Wherever a release would be refused it reads why instead, in the words of whatever refuses (IDropRefusalReason).
/// A drag picked up with Shift asks for an amount, so the Shift held no longer means standing still: its drop walks there.
/// Claims no drop itself.
/// </remarks>
public sealed class DragDropArming(IMapViewQuery mapView, MapViewState mapViewState, IPlayerItemDrops playerItemDrops, ActionTargetingController actionTargeting, DropCursorText dropCursorText, InventoryView inventoryView, IReadOnlyList<IDropRefusalReason> refusalReasons) : IContentDropHandler
{
    private int _framesOverMap;
    private bool _armedThisDrag;

    public void OnDragStarted(object payload)
    {
        if (payload is DragPayload { IsPickedUpWithShift: true })
        {
            actionTargeting.SpendShift();
        }
    }

    public void OnDragOver(object payload, object? dropTarget, Point position)
    {
        if (payload is not DragPayload drag)
        {
            return;
        }

        dropCursorText.SetDragRefusal(FindRefusalReason(payload, dropTarget, position));

        if (dropTarget is HotbarSlotDropTarget && drag.IsBindableBy(mapView.PlayerEntityId))
        {
            if (!_armedThisDrag)
            {
                _framesOverMap = 0;
            }

            dropCursorText.SetDragText(DropCursorText.BindText);
            return;
        }

        if (dropTarget is HotbarSlotDropTarget && drag.ItemStackInstanceId is not null)
        {
            dropCursorText.SetDragText(DropCursorText.TakeAndBindText);
            return;
        }

        if (drag.OriginSlot is not null)
        {
            dropCursorText.SetDragText(DropCursorText.UnbindText);
            return;
        }

        if (!drag.TryGetGroundDrop(mapView.PlayerEntityId, out var drop))
        {
            dropCursorText.SetDragText(null);
            return;
        }

        if (dropTarget is not MapPointerHit)
        {
            if (!_armedThisDrag)
            {
                _framesOverMap = 0;
            }

            dropCursorText.SetDragText(StackRearrangements.Of(drag, dropTarget, mapView.PlayerEntityId, inventoryView) switch
            {
                StackRearrangement.Split => DropCursorText.SplitText,
                StackRearrangement.Combine => DropCursorText.CombineText,
                _ => null,
            });
            return;
        }

        if (!_armedThisDrag && ++_framesOverMap > ItemDetailsWindowController.PointerAwayGraceFrames && playerItemDrops.CanArmDrop(drop))
        {
            playerItemDrops.ArmDrop(drop);
            _armedThisDrag = mapViewState.ArmedDrop == drop;
        }

        dropCursorText.SetDragText(null);
    }

    public void OnDragEnded(object payload)
    {
        if (_armedThisDrag)
        {
            actionTargeting.DisarmDrop();
        }

        _armedThisDrag = false;
        _framesOverMap = 0;
        dropCursorText.SetDragText(null);
        dropCursorText.SetDragRefusal(null);
    }

    /// <summary>What the first handler to refuse the drop says, in the order they are asked for the refusal cursor.</summary>
    private string? FindRefusalReason(object payload, object? dropTarget, Point position)
    {
        foreach (var refusalReason in refusalReasons)
        {
            if (refusalReason.DropRefusalReasonAt(payload, dropTarget, position) is { } reason)
            {
                return reason;
            }
        }

        return null;
    }

    public bool TryDrop(object payload, object? dropTarget, Point position) => false;
}
