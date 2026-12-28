using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Tags;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.World;

namespace Game.Views;

/// <summary>What an entity carries, read for display and for checking a gesture before it becomes a command.</summary>
public sealed class InventoryView(ComponentManager componentManager, ItemCatalog itemCatalog, IPlayerQuery playerQuery)
{
    private readonly MultiComponentPool<InventoryItemStackComponent> _stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
    private readonly PackedComponentPool<InventoryDisabledComponent> _disabled = componentManager.GetPackedPool<InventoryDisabledComponent>();
    private readonly PackedComponentPool<InventoryStackCapacityBonusComponent> _capacityBonuses = componentManager.GetPackedPool<InventoryStackCapacityBonusComponent>();

    /// <summary>entityId's stack stackInstanceId, if it holds one.</summary>
    public bool TryGetStack(int entityId, uint stackInstanceId, out InventoryItemStackComponent stack) =>
        InventoryQueries.TryFindByStackInstanceId(_stacks, entityId, stackInstanceId, out stack);

    /// <summary>Replaces destination's contents with every stack entityId holds.</summary>
    public void CopyStacks(int entityId, List<InventoryItemStackComponent> destination) =>
        InventoryQueries.CopyStacksForEntity(_stacks, entityId, destination);

    /// <summary>How many stacks entityId holds.</summary>
    public int CountStacks(int entityId) => _stacks.CountForEntity(entityId);

    /// <inheritdoc cref="InventoryCapacity.StackCapacityOf"/>
    public int StackCapacityOf(int entityId) => InventoryCapacity.StackCapacityOf(_capacityBonuses, entityId);

    /// <inheritdoc cref="InventoryActions.QuantityThatFits"/>
    public int QuantityThatFits(int sourceEntityId, int destinationEntityId, uint stackInstanceId, bool keepsJunkMark = false) =>
        InventoryActions.QuantityThatFits(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceId, playerQuery, keepsJunkMark);

    /// <inheritdoc cref="InventoryQueries.IsStackInUse"/>
    public bool IsStackInUse(int entityId, uint stackInstanceId) => InventoryQueries.IsStackInUse(componentManager, entityId, stackInstanceId);

    /// <inheritdoc cref="InventoryQueries.StacksInUseBy"/>
    public StacksInUse StacksInUseBy(int entityId) => InventoryQueries.StacksInUseBy(componentManager, entityId);

    /// <inheritdoc cref="InventoryActions.QuantityThatSplits"/>
    public int QuantityThatSplits(int entityId, uint stackInstanceId) =>
        InventoryActions.QuantityThatSplits(componentManager, entityId, stackInstanceId, playerQuery);

    /// <inheritdoc cref="InventoryActions.QuantityThatCombines"/>
    public int QuantityThatCombines(int entityId, uint sourceStackInstanceId, uint targetStackInstanceId) =>
        InventoryActions.QuantityThatCombines(componentManager, entityId, sourceStackInstanceId, targetStackInstanceId);

    /// <summary>Whether entityId holds both stacks and could combine them, room aside: different stacks of the same item, Override and cooldown.</summary>
    public bool AreInterchangeable(int entityId, uint stackInstanceId, uint otherStackInstanceId) =>
        InventoryActions.AreInterchangeable(_stacks, entityId, stackInstanceId, otherStackInstanceId);

    /// <inheritdoc cref="InventoryActions.HoldsEqualStack"/>
    public bool HoldsEqualStack(int entityId, uint stackInstanceId, out bool canCombine) =>
        InventoryActions.HoldsEqualStack(componentManager, entityId, stackInstanceId, out canCombine);

    /// <summary>Changes whenever any of entityId's stacks is added, updated or removed.</summary>
    public uint GetVersion(int entityId) => _stacks.GetEntityVersion(entityId);

    /// <inheritdoc cref="InventoryQueries.IsInventoryDisabled"/>
    public bool IsInventoryDisabled(int entityId) => InventoryQueries.IsInventoryDisabled(_disabled, entityId);

    /// <inheritdoc cref="InventoryTagQueries.GetItemCategoryCounts"/>
    public List<(GameplayTag Tag, int Count)> GetItemCategoryCounts(int entityId, GameplayTagRegistry gameplayTags) => InventoryTagQueries.GetItemCategoryCounts(componentManager, itemCatalog, gameplayTags, entityId);
}
