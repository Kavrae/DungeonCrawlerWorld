using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Events;
using Game.Modules.Actions.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.World;

namespace Game.Modules.Actions;

/// <summary>Binds and unbinds an entity's hotkey slots, publishing the bound events a player action raises.</summary>
/// <remarks>
/// A slot binds to at most one of {action, item, menu command} at a time (see IHotkeySlotBinding), so binding any kind clears
/// them all first. Binding an item is a reference, not a transfer. Whether a slot is unlocked is the caller's rule, not
/// this one's: the hotbar refuses a locked slot as a drop target before it gets here. The DefaultAttack slot holds only an
/// action that can be a default attack (DefaultAttacks.CanBe); every other slot holds anything. Spawn-time setup (PlayerKit's
/// starting binds) writes the pools directly and publishes nothing, since it isn't a player action.
/// </remarks>
public sealed class HotkeyBindingCommands(ComponentManager componentManager, ItemCatalog itemCatalog, EventBus eventBus, EntityActions actions)
{
    private readonly MultiComponentPool<ActionHotkeyBindingComponent> _actionHotkeyBindings = componentManager.GetMultiPool<ActionHotkeyBindingComponent>();
    private readonly MultiComponentPool<ItemHotkeyBindingComponent> _itemHotkeyBindings = componentManager.GetMultiPool<ItemHotkeyBindingComponent>();
    private readonly MultiComponentPool<MenuCommandHotkeyBindingComponent> _menuCommandHotkeyBindings = componentManager.GetMultiPool<MenuCommandHotkeyBindingComponent>();
    private readonly MultiComponentPool<InventoryItemStackComponent> _inventoryStacks = componentManager.GetMultiPool<InventoryItemStackComponent>();

    /// <summary>Whether slot can hold entityId's action actionId.</summary>
    public bool CanBindAction(int entityId, HotkeySlot slot, Guid actionId) =>
        !HoldsOnlyActions(slot) || (actions.TryGetEffectiveAction(entityId, actionId, out var action) && DefaultAttacks.CanBe(action));

    /// <summary>Whether slot holds actions and nothing else, so refuses every item and menu command.</summary>
    public static bool HoldsOnlyActions(HotkeySlot slot) => slot == HotkeySlot.DefaultAttack;

    /// <summary>Whether slot can hold entityId's stack stackInstanceId: not when slot holds only actions, or the item can never be bound (ItemRestrictions.CanBindToHotbar).</summary>
    /// <remarks>A stack entityId no longer holds, or of an item the catalog doesn't know, carries no restriction.</remarks>
    public bool CanBindItem(int entityId, HotkeySlot slot, uint stackInstanceId) =>
        !HoldsOnlyActions(slot) &&
        (!InventoryQueries.TryFindByStackInstanceId(_inventoryStacks, entityId, stackInstanceId, out var stack) ||
         !InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item) ||
         ItemRestrictions.CanBindToHotbar(item));

    /// <summary>Whether slot can hold a menu command: every slot but one that holds only actions.</summary>
    public static bool CanBindMenuCommand(HotkeySlot slot) => !HoldsOnlyActions(slot);

    /// <summary>Binds slot to entityId's stack stackInstanceId and publishes ItemHotkeyBoundEvent; false, changing nothing, when slot can't hold it (CanBindItem).</summary>
    public bool TryBindItem(int entityId, HotkeySlot slot, uint stackInstanceId)
    {
        if (!CanBindItem(entityId, slot, stackInstanceId))
        {
            return false;
        }

        ClearSlot(entityId, slot);
        _itemHotkeyBindings.Add(entityId, new ItemHotkeyBindingComponent(slot, stackInstanceId));

        if (InventoryQueries.TryFindByStackInstanceId(_inventoryStacks, entityId, stackInstanceId, out var stack))
        {
            eventBus.Publish(new ItemHotkeyBoundEvent(entityId, slot, stack.ItemDefinitionId));
        }

        return true;
    }

    /// <summary>Binds slot to actionId and publishes ActionHotkeyBoundEvent; false, changing nothing, when slot can't hold it (CanBindAction).</summary>
    public bool TryBindAction(int entityId, HotkeySlot slot, Guid actionId)
    {
        if (!CanBindAction(entityId, slot, actionId))
        {
            return false;
        }

        ClearSlot(entityId, slot);
        _actionHotkeyBindings.Add(entityId, new ActionHotkeyBindingComponent(slot, actionId));
        eventBus.Publish(new ActionHotkeyBoundEvent(entityId, slot, actionId));
        return true;
    }

    /// <summary>Binds slot to menu command menuCommandId and publishes MenuCommandHotkeyBoundEvent; false, changing nothing, when slot can't hold it (CanBindMenuCommand).</summary>
    public bool TryBindMenuCommand(int entityId, HotkeySlot slot, Guid menuCommandId)
    {
        if (!CanBindMenuCommand(slot))
        {
            return false;
        }

        ClearSlot(entityId, slot);
        _menuCommandHotkeyBindings.Add(entityId, new MenuCommandHotkeyBindingComponent(slot, menuCommandId));
        eventBus.Publish(new MenuCommandHotkeyBoundEvent(entityId, slot, menuCommandId));
        return true;
    }

    /// <summary>Removes slot's menu command binding, if any.</summary>
    public void UnbindMenuCommand(int entityId, HotkeySlot slot) =>
        HotkeySlotBindingQueries.Unbind<MenuCommandHotkeyBindingComponent, Guid>(_menuCommandHotkeyBindings, entityId, slot);

    /// <summary>Removes slot's item binding, if any.</summary>
    public void UnbindItem(int entityId, HotkeySlot slot) => ItemHotkeyBindingQueries.Unbind(_itemHotkeyBindings, entityId, slot);

    /// <summary>Removes slot's action binding, if any.</summary>
    public void UnbindAction(int entityId, HotkeySlot slot) => ActionHotkeyBindingQueries.Unbind(_actionHotkeyBindings, entityId, slot);

    /// <summary>Removes slot's binding of any kind.</summary>
    public void ClearSlot(int entityId, HotkeySlot slot)
    {
        UnbindAction(entityId, slot);
        UnbindItem(entityId, slot);
        UnbindMenuCommand(entityId, slot);
    }
}
