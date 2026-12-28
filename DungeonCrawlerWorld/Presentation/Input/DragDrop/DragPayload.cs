using Game.Modules.Actions;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Presentation.UI.Inventory;
using UIEngine.Input;

namespace Presentation.Input.DragDrop;

/// <summary>Where a game drag was picked up.</summary>
public enum DragPayloadOrigin : byte
{
    InventoryCell,
    Currency,
    HotbarSlot,

    /// <summary>An Actions window cell: an action or menu command, which binds to a hotbar slot and is dropped nowhere else (ActionCellDropRefusal).</summary>
    ActionCell,
}

/// <summary>Several selected stacks dragged together.</summary>
/// <param name="StackInstanceIds">The stacks, in the order they are to be moved.</param>
/// <param name="PressedStackInstanceId">The one whose cell was pressed, whose icon stands for them all.</param>
public sealed record DraggedStacks(ItemStackInstanceIds StackInstanceIds, uint PressedStackInstanceId);

/// <summary>What a game content drag carries: an item stack, several of them, an action, a menu command or a currency, and where it was picked up.</summary>
/// <remarks>
/// Exactly one of ItemStackInstanceId, SeveralStacks, ActionId, MenuCommandId and CurrencyType is set. OriginEntityId is the inventory
/// or currency row's entity, null for a hotbar slot (always the player's). OriginSlot is the hotbar slot a bound
/// item, action or menu command was dragged off, unbound on release wherever the drag ends.
/// Amount is how much of the stack, of each stack or of the currency is dragged, except that AsksForAmount asks the player for it where the drag
/// ends; IsPickedUpWithShift is why a drop still walks with Shift held (DragDropArming).
/// </remarks>
public sealed record DragPayload(
    DragPayloadOrigin Origin,
    uint? ItemStackInstanceId = null,
    Guid? ActionId = null,
    CurrencyType? CurrencyType = null,
    int? OriginEntityId = null,
    HotkeySlot? OriginSlot = null,
    Guid? MenuCommandId = null,
    TransferAmount Amount = default,
    bool AsksForAmount = false,
    bool IsPickedUpWithShift = false,
    DraggedStacks? SeveralStacks = null)
{
    /// <summary>This payload for a stack or a currency of heldQuantity, or several stacks the largest of which holds that, picked up with modifiers held: Shift asks for an exact amount where the drag ends, Ctrl takes half (rounded down), anything else all of it. A single unit is always taken whole.</summary>
    public DragPayload WithAmountFor(KeyModifiers modifiers, int heldQuantity)
    {
        var isShiftHeld = (modifiers & KeyModifiers.Shift) != 0;
        return this with
        {
            Amount = heldQuantity > 1 && !isShiftHeld && (modifiers & KeyModifiers.Control) != 0 ? TransferAmount.Half : TransferAmount.Whole,
            AsksForAmount = heldQuantity > 1 && isShiftHeld,
            IsPickedUpWithShift = isShiftHeld,
        };
    }

    /// <summary>Whether this drags less than all of it, or an amount still to be asked for.</summary>
    public bool IsPartOfStack => AsksForAmount || Amount != TransferAmount.Whole;

    /// <summary>Makes move by the amount dragged, asking for it first when it was left to the drop.</summary>
    public void Carry(StackMove move, IAmountPrompt amountPrompt)
    {
        if (AsksForAmount)
        {
            move.Choose(amountPrompt);
            return;
        }

        move.Move(Amount);
    }

    /// <summary>Why Carry would move nothing by move now -- the amount dragged, or any amount while it is still to be asked; null when it would.</summary>
    public string? WhyNotCarry(StackMove move) => AsksForAmount ? move.WhyNothingMoves : move.WhyNot(Amount);

    /// <summary>Whether this carries an item stack, or several.</summary>
    public bool IsOfItems => ItemStackInstanceId is not null || SeveralStacks is not null;

    /// <summary>Whether this is the kind of thing playerEntityId's hotbar slots hold: not currency, not several stacks, and nothing out of another entity's inventory. Whether one slot can hold it is HotbarContent.WhySlotCannotHold's.</summary>
    public bool IsBindableBy(int playerEntityId) =>
        CurrencyType is null && SeveralStacks is null && (OriginEntityId is not { } originEntityId || originEntityId == playerEntityId);

    /// <summary>What this drag puts down on the ground: the amount dragged of the player's own stack, stacks or currency, all of it while the amount is still to be asked. False for a drag from a hotbar slot or from any other inventory.</summary>
    public bool TryGetGroundDrop(int playerEntityId, out ItemDrop drop)
    {
        drop = default;
        if (OriginSlot is not null || OriginEntityId != playerEntityId)
        {
            return false;
        }

        if (CurrencyType is { } currencyType)
        {
            drop = ItemDrop.OfCurrency(currencyType, Amount);
            return true;
        }

        if (ItemStackInstanceId is { } stackInstanceId)
        {
            drop = ItemDrop.OfStack(stackInstanceId, Amount);
            return true;
        }

        if (SeveralStacks is { } severalStacks)
        {
            drop = ItemDrop.OfStacks(severalStacks.StackInstanceIds, Amount);
            return true;
        }

        return false;
    }
}
