using Game.Modules.Actions;

namespace Presentation.UI;

/// <summary>An action or an item stack as it is armed, with the hotbar slot that armed it: what a walk into range keeps and uses on arrival, whatever is armed by then.</summary>
/// <param name="Activatable">The action or item stack, or null when nothing is armed.</param>
/// <param name="Slot">The hotbar slot it was armed from, or null for none.</param>
public readonly record struct ArmedActivation(ActivatableReference? Activatable, HotkeySlot? Slot)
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
