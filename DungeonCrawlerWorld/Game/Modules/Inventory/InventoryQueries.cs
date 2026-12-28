using System.Diagnostics.CodeAnalysis;
using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory.Components;
using Game.Modules.Movement.Components;

namespace Game.Modules.Inventory;

/// <summary>Provides static query operations for inventory-related data.</summary>
/// <cleanupVersion>1</cleanupVersion>
public static class InventoryQueries
{
    /// <summary>Clears destination, then appends every stack entityId currently owns.</summary>
    public static void CopyStacksForEntity(MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, List<InventoryItemStackComponent> destination) =>
        stacks.CopyAll(entityId, destination);

    /// <summary>Determines whether the specified entity's inventory is disabled.</summary>
    /// <remarks>This is different from an entity not containing an inventory.</remarks>
    /// <param name="disabledPool">The pool of disabled inventory components.</param>
    /// <param name="entityId">The ID of the entity to check.</param>
    /// <returns><c>true</c> if the inventory is disabled; otherwise, <c>false</c>.</returns>
    public static bool IsInventoryDisabled(PackedComponentPool<InventoryDisabledComponent> disabledPool, int entityId) =>
        disabledPool.TryGetReadonly(entityId, out var component) && component.IsDisabled;

    /// <summary>Tries to get the stack of items from their inventory for a given entity and item definition.</summary>
    /// <param name="stacks">The pool of inventory item stack components.</param>
    /// <param name="entityId">The ID of the entity to check.</param>
    /// <param name="itemDefinitionId">The ID of the item definition to look for.</param>
    /// <param name="stack">When this method returns, contains the stack if found; otherwise, the default value.</param>
    /// <returns><c>true</c> if the stack was found; otherwise, <c>false</c>.</returns>
    public static bool TryGetStack(MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, Guid itemDefinitionId, out InventoryItemStackComponent stack) =>
        stacks.TryGetFirst(entityId, new ItemDefinitionMatcher(itemDefinitionId), out stack);

    /// <summary>Frames until entityId could use item, the effective item of its stack, at frame now: the later of the stack's own cooldown and its timing's timers (ActivationQueries.FramesUntilReady). 0 when ready, and for an item with no activator.</summary>
    public static int FramesUntilReady(int entityId, in InventoryItemStackComponent stack, ItemDefinition item, PackedComponentPool<ActionLockComponent> actionLocks, PackedComponentPool<MovementComponent> movements, long now) =>
        item.Activator is { } activator
            ? ActivationQueries.FramesUntilReady(entityId, activator.Timing, stack.CooldownFramesRemaining(now), actionLocks, movements, now)
            : 0;

    /// <summary>
    /// Resolves the effective ItemDefinition for a stack -- its own Override if it has one, else the
    /// plain catalog lookup by ItemDefinitionId. The chokepoint any consumer that already has a
    /// specific stack in hand should use instead of a raw itemCatalog.TryGet, so a stack's
    /// own current data (e.g. a wand's remaining charges) is what actually gets read.
    /// </summary>
    public static bool TryResolveEffectiveItem(ItemCatalog itemCatalog, in InventoryItemStackComponent stack, [MaybeNullWhen(false)] out ItemDefinition definition)
    {
        if (stack.Override is { } overrideDefinition)
        {
            definition = overrideDefinition;
            return true;
        }

        return itemCatalog.TryGet(stack.ItemDefinitionId, out definition);
    }

    /// <summary>
    /// Finds one specific stack by its stable StackInstanceId -- a manual dense-index walk over
    /// entityId's own chain (MultiComponentPool has no id-indexed direct lookup), the same pattern
    /// AbilityScoreEffects.SetBaseValue already uses to find one matching instance among several.
    /// What a hotkey binding or an in-flight activation resolves through.
    /// </summary>
    public static bool TryFindByStackInstanceId(MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, uint stackInstanceId, out InventoryItemStackComponent stack)
    {
        for (var denseIndex = stacks.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = stacks.GetNextDenseIndex(denseIndex))
        {
            ref readonly var candidate = ref stacks.GetReadonlyByDenseIndex(denseIndex);
            if (candidate.StackInstanceId == stackInstanceId)
            {
                stack = candidate;
                return true;
            }
        }

        stack = default;
        return false;
    }

    /// <summary>Whether entityId is winding up a use of its stack stackInstanceId, or has one queued: its units may not leave it until then.</summary>
    public static bool IsStackInUse(ComponentManager componentManager, int entityId, uint stackInstanceId) =>
        StacksInUseBy(componentManager, entityId).Contains(stackInstanceId);

    /// <summary>The stacks entityId is using now (IsStackInUse); none once it is dead, though a windup it died in stays until its deadline.</summary>
    public static StacksInUse StacksInUseBy(ComponentManager componentManager, int entityId) => componentManager.GetPackedPool<DeadComponent>().Has(entityId) ? default : new(
        componentManager.GetPackedPool<PendingWindupComponent>().TryGetReadonly(entityId, out var windup) ? windup.Activatable.StackInstanceId : 0,
        componentManager.GetPackedPool<PendingItemActivationComponent>().TryGetReadonly(entityId, out var activation) ? activation.StackInstanceId : 0);

    internal readonly struct ItemDefinitionMatcher(Guid itemDefinitionId) : IComponentMatcher<InventoryItemStackComponent>
    {
        private readonly ushort _itemId = ItemIds.IdFor(itemDefinitionId);

        public bool Matches(in InventoryItemStackComponent stack) => stack.ItemId == _itemId;
    }
}
