using Engine.ECS.Components;
using Game.World;

namespace Game.Modules.Inventory;

/// <summary>A session's inventory moves, for code outside a system: InventoryActions with the session's pools, catalog and player bound.</summary>
public sealed class InventoryCommands(ComponentManager componentManager, ItemCatalog itemCatalog, IPlayerQuery playerQuery)
{
    /// <inheritdoc cref="InventoryActions.MoveUnits(ComponentManager, ItemCatalog, int, int, uint, TransferAmount, IPlayerQuery)"/>
    public int MoveUnits(int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount) =>
        InventoryActions.MoveUnits(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceId, amount, playerQuery);

    /// <inheritdoc cref="InventoryActions.MoveUnits(ComponentManager, ItemCatalog, int, int, uint, TransferAmount, IPlayerQuery, out uint?)"/>
    public int MoveUnits(int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount, out uint? landedStackInstanceId) =>
        InventoryActions.MoveUnits(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceId, amount, playerQuery, out landedStackInstanceId);

    /// <inheritdoc cref="InventoryActions.MoveTradeOfferUnits"/>
    public int MoveTradeOfferUnits(int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount) =>
        InventoryActions.MoveTradeOfferUnits(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceId, amount, playerQuery);

    /// <inheritdoc cref="InventoryActions.MoveStacks"/>
    public int MoveStacks(int sourceEntityId, int destinationEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount) =>
        InventoryActions.MoveStacks(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceIds, amount, playerQuery);

    /// <inheritdoc cref="InventoryActions.MoveTradeOfferStacks"/>
    public int MoveTradeOfferStacks(int sourceEntityId, int destinationEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount) =>
        InventoryActions.MoveTradeOfferStacks(componentManager, itemCatalog, sourceEntityId, destinationEntityId, stackInstanceIds, amount, playerQuery);

    /// <inheritdoc cref="InventoryActions.SplitStack"/>
    public uint SplitStack(int entityId, uint stackInstanceId, TransferAmount amount) =>
        InventoryActions.SplitStack(componentManager, entityId, stackInstanceId, amount, playerQuery);

    /// <inheritdoc cref="InventoryActions.CombineStacks"/>
    public int CombineStacks(int entityId, uint sourceStackInstanceId, uint targetStackInstanceId, TransferAmount amount) =>
        InventoryActions.CombineStacks(componentManager, entityId, sourceStackInstanceId, targetStackInstanceId, amount);

    /// <inheritdoc cref="InventoryActions.CombineEveryEqualStack"/>
    public int CombineEveryEqualStack(int entityId, uint targetStackInstanceId) =>
        InventoryActions.CombineEveryEqualStack(componentManager, entityId, targetStackInstanceId);

    /// <inheritdoc cref="InventoryActions.SetJunk"/>
    public int SetJunk(int entityId, IReadOnlyList<uint> stackInstanceIds, bool isJunk) =>
        InventoryActions.SetJunk(componentManager, itemCatalog, entityId, stackInstanceIds, isJunk, playerQuery);

    /// <inheritdoc cref="InventoryActions.LootEveryStack"/>
    public int LootEveryStack(int sourceEntityId, int destinationEntityId) =>
        InventoryActions.LootEveryStack(componentManager, itemCatalog, sourceEntityId, destinationEntityId, playerQuery);
}
