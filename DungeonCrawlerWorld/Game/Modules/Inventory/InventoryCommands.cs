using Engine.ECS.Components;
using Game.World;

namespace Game.Modules.Inventory;

/// <summary>A session's inventory moves, for code outside a system: InventoryActions with the session's pools, catalog and player bound.</summary>
public sealed class InventoryCommands(ComponentManager componentManager, ItemCatalog itemCatalog, IPlayerQuery playerQuery)
{
    /// <inheritdoc cref="InventoryActions.TryTransferStack"/>
    public bool TryTransferStack(int sourceEntityId, int destinationEntityId, uint stackInstanceId) =>
        InventoryActions.TryTransferStack(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceId, playerQuery);

    /// <inheritdoc cref="InventoryActions.TryLootStack"/>
    public bool TryLootStack(int sourceEntityId, int destinationEntityId, uint stackInstanceId) =>
        InventoryActions.TryLootStack(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceId, playerQuery);

    /// <inheritdoc cref="InventoryActions.LootEveryStack"/>
    public int LootEveryStack(int sourceEntityId, int destinationEntityId) =>
        InventoryActions.LootEveryStack(componentManager, itemCatalog, sourceEntityId, destinationEntityId, playerQuery);

    /// <inheritdoc cref="InventoryActions.MergeIntoEquivalentStack"/>
    public uint MergeIntoEquivalentStack(int entityId, uint stackInstanceId) =>
        InventoryActions.MergeIntoEquivalentStack(componentManager, entityId, stackInstanceId);
}
