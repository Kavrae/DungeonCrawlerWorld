using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Modules.Inventory.Components;
using Game.World;

namespace Game.Modules.Inventory;

/// <summary>
/// The "how many distinct stacks can this entity hold" rule -- unlimited for the player and anything marked
/// UnlimitedStackCountComponent (a shop), capped for everyone else (a temporary flat cap until item weight/carry capacity scaling with Strength
/// lands, see TODO.md), raised by the entity's InventoryStackCapacityBonusComponent. Counts distinct InventoryItemStackComponent instances, not summed
/// Quantity -- MultiComponentPool.CountForEntity is already exactly that count. Every transfer that gives an entity
/// a new distinct stack asks this helper rather than duplicating the check.
/// </summary>
public static class InventoryCapacity
{
    public const int MaxNonPlayerStackCount = 20;

    public static bool HasRoomForNewStack(ComponentManager componentManager, int entityId, IPlayerQuery playerQuery) =>
        HasRoomForNewStacks(componentManager, entityId, playerQuery, 1);

    public static bool HasRoomForNewStacks(ComponentManager componentManager, int entityId, IPlayerQuery playerQuery, int additionalStackCount) =>
        IsUnlimited(componentManager, entityId, playerQuery) ||
        NonPlayerHasRoomForNewStacks(componentManager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(entityId), additionalStackCount, StackCapacityOf(componentManager.GetPackedPool<InventoryStackCapacityBonusComponent>(), entityId));

    /// <summary>Whether a non-player entity already holding currentStackCount stacks, of stackCapacity, can take additionalStackCount more.</summary>
    private static bool NonPlayerHasRoomForNewStacks(int currentStackCount, int additionalStackCount, int stackCapacity) =>
        currentStackCount + additionalStackCount <= stackCapacity;

    /// <summary>How many stacks a non-player, limited entity holds at most: MaxNonPlayerStackCount plus its bonus.</summary>
    public static int StackCapacityOf(PackedComponentPool<InventoryStackCapacityBonusComponent> capacityBonuses, int entityId) =>
        MaxNonPlayerStackCount + (capacityBonuses.TryGetReadonly(entityId, out var bonus) ? bonus.ExtraStackCount : 0);

    /// <summary>Lets entityId hold extraStackCount more stacks; false, changing nothing, for an entity with no inventory (InventoryComponent), an unlimited one (the player, a shop) or a count that isn't positive.</summary>
    public static bool AddStackCapacity(ComponentManager componentManager, int entityId, IPlayerQuery playerQuery, int extraStackCount)
    {
        if (extraStackCount <= 0 || !componentManager.GetPackedPool<InventoryComponent>().Has(entityId) || IsUnlimited(componentManager, entityId, playerQuery))
        {
            return false;
        }

        componentManager.GetPackedPool<InventoryStackCapacityBonusComponent>().Merge(entityId, new InventoryStackCapacityBonusComponent(extraStackCount));
        return true;
    }

    private static bool IsUnlimited(ComponentManager componentManager, int entityId, IPlayerQuery playerQuery) =>
        entityId == playerQuery.PlayerEntityId || componentManager.GetPackedPool<UnlimitedStackCountComponent>().Has(entityId);
}
