using Game.Views;

namespace Presentation.Input.DragDrop;

/// <summary>What dropping a stack back on the player's own inventory does with it.</summary>
public enum StackRearrangement : byte
{
    None,

    /// <summary>The part dragged becomes a stack of its own.</summary>
    Split,

    /// <summary>The units dragged join the equal stack dropped on.</summary>
    Combine,
}

public static class StackRearrangements
{
    /// <summary>What releasing drag on dropTarget would do, whether or not it is refused there.</summary>
    /// <remarks>
    /// Only between the player's own cells: moves into any other inventory join equal stacks anyway, and a drag off a hotbar
    /// slot only unbinds. Dropped on an equal stack it combines, whatever the amount; anywhere else but its own cell, a part
    /// splits off and a whole stack does nothing.
    /// </remarks>
    public static StackRearrangement Of(DragPayload drag, object? dropTarget, int playerEntityId, InventoryView inventoryView)
    {
        if (drag.OriginSlot is not null ||
            drag.OriginEntityId != playerEntityId ||
            drag.ItemStackInstanceId is not { } stackInstanceId ||
            dropTarget is not InventoryDropTarget target ||
            target.EntityId != playerEntityId ||
            target.StackInstanceId == stackInstanceId)
        {
            return StackRearrangement.None;
        }

        if (target.StackInstanceId is { } targetStackInstanceId && inventoryView.AreInterchangeable(playerEntityId, stackInstanceId, targetStackInstanceId))
        {
            return StackRearrangement.Combine;
        }

        return drag.IsPartOfStack ? StackRearrangement.Split : StackRearrangement.None;
    }
}
