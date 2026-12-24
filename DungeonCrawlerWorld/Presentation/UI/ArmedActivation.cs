using Game.Modules.Actions;
using Game.Modules.ItemPiles;

namespace Presentation.UI;

/// <summary>An action, an item stack or a drop as it is armed, with the hotbar slot that armed it: what a walk into range keeps and uses on arrival, whatever is armed by then.</summary>
/// <param name="Activatable">The action or item stack, or null when nothing, or a drop, is armed.</param>
/// <param name="Slot">The hotbar slot it was armed from, or null for none.</param>
/// <param name="Drop">What is being dropped, or null when it isn't a drop.</param>
public readonly record struct ArmedActivation(ActivatableReference? Activatable, HotkeySlot? Slot, ItemDrop? Drop = null)
{
    /// <summary>The armed action, or null for an item or nothing.</summary>
    public Guid? ActionId => Activatable is { Kind: ActivatableKind.Action } action ? action.ActionId : null;

    /// <summary>The armed item stack, or null for an action or nothing.</summary>
    public uint? ItemStackInstanceId => Activatable is { Kind: ActivatableKind.Item } item ? item.StackInstanceId : null;

    /// <summary>What MapViewState holds armed -- an action, else an item stack, else nothing -- as one value.</summary>
    public static ArmedActivation Of(Guid? actionId, uint? itemStackInstanceId, HotkeySlot? slot) =>
        new(
            actionId is { } armedActionId ? ActivatableReference.Action(armedActionId)
                : itemStackInstanceId is { } armedStackInstanceId ? ActivatableReference.ItemStack(armedStackInstanceId)
                : null,
            slot);
}
