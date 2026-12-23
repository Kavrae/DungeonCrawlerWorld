using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
using Engine.Math;
using Game.Floors;
using Game.Modules.Containers.Components;
using Game.Modules.Core.Components;
using Game.Modules.Currency.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Spawning;
using Game.World;

namespace Game.Modules.Containers;

/// <summary>Keeps a neighborhood's opened containers in its record while it is unloaded, and opens them again when it loads.</summary>
/// <remarks>
/// A neighborhood's population is generated afresh on every visit, so a chest comes back closed and full. One that had been
/// opened (LootedComponent) doesn't: as its neighborhood's unload destroys it, what it held is kept in the record as an
/// OpenedContainerSnapshot, and once the neighborhood is populated again (NeighborhoodPopulatedEvent) the container of the
/// same blueprint standing on the same tile is marked opened and given exactly that in place of its fresh contents. A
/// container the population doesn't bring back is not made again, and a destroyed one is not kept.
/// </remarks>
public sealed class OpenedContainerKeeping
{
    private readonly ComponentManager _componentManager;
    private readonly IMapQuery _mapQuery;
    private readonly PackedComponentPool<ContainerComponent> _containers;
    private readonly PackedComponentPool<LootedComponent> _looted;
    private readonly PackedComponentPool<DeadComponent> _dead;
    private readonly DirectComponentPool<TransformComponent> _transforms;
    private readonly DirectComponentPool<SpawnRecordComponent> _spawnRecords;
    private readonly MultiComponentPool<InventoryItemStackComponent> _inventoryStacks;
    private readonly PackedComponentPool<CurrencyComponent> _currencies;
    private readonly Dictionary<(int CellX, int CellY), NeighborhoodRecord> _unloadingRecords = [];

    public OpenedContainerKeeping(ComponentManager componentManager, EntityManager entityManager, IMapQuery mapQuery)
    {
        _componentManager = componentManager;
        _mapQuery = mapQuery;
        _containers = componentManager.GetPackedPool<ContainerComponent>();
        _looted = componentManager.GetPackedPool<LootedComponent>();
        _dead = componentManager.GetPackedPool<DeadComponent>();
        _transforms = componentManager.GetDirectPool<TransformComponent>();
        _spawnRecords = componentManager.GetDirectPool<SpawnRecordComponent>();
        _inventoryStacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        _currencies = componentManager.GetPackedPool<CurrencyComponent>();

        entityManager.EntityDestroying += OnEntityDestroying;
    }

    /// <summary>Starts keeping, in its record, each opened container the unloading neighborhood's unload destroys.</summary>
    public void BeginKeeping(NeighborhoodUnloadingEvent unloading) =>
        _unloadingRecords[(unloading.CellX, unloading.CellY)] = unloading.Record;

    /// <summary>Stops keeping containers for the neighborhood whose unload is done.</summary>
    public void EndKeeping(NeighborhoodUnloadedEvent unloaded) => _unloadingRecords.Remove((unloaded.CellX, unloaded.CellY));

    private void OnEntityDestroying(int entityId)
    {
        if (_unloadingRecords.Count == 0 || !_containers.Has(entityId) || !_looted.Has(entityId) || _dead.Has(entityId) ||
            !_transforms.TryGetReadonly(entityId, out var transform) || !_spawnRecords.TryGetReadonly(entityId, out var spawnRecord) ||
            !_unloadingRecords.TryGetValue((Neighborhoods.CellOf(transform.Position.X), Neighborhoods.CellOf(transform.Position.Y)), out var record))
        {
            return;
        }

        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(_inventoryStacks, entityId, stacks);
        _currencies.TryGetReadonly(entityId, out var currency);
        record.KeptOpenedContainers.Add(new OpenedContainerSnapshot(transform.Position, spawnRecord.BlueprintId, stacks, currency));
    }

    /// <summary>Opens again every container the loaded neighborhood's record kept, and forgets them there.</summary>
    public void Restore(NeighborhoodPopulatedEvent populated)
    {
        foreach (var snapshot in populated.Record.KeptOpenedContainers)
        {
            if (TryFindContainer(snapshot, out var containerEntityId))
            {
                Reopen(containerEntityId, snapshot);
            }
        }

        populated.Record.KeptOpenedContainers.Clear();
    }

    /// <remarks>The spawn record is compared first: every entity holds one, while a creature on the tile may be a skeleton, whose other pools must not be read.</remarks>
    private bool TryFindContainer(OpenedContainerSnapshot snapshot, out int containerEntityId)
    {
        foreach (var occupantEntityId in _mapQuery.GetOccupantEntityIdSpanAt(snapshot.Position))
        {
            if (_spawnRecords.TryGetReadonly(occupantEntityId, out var spawnRecord) && spawnRecord.BlueprintId == snapshot.BlueprintId &&
                _containers.Has(occupantEntityId) &&
                _transforms.TryGetReadonly(occupantEntityId, out var transform) && transform.Position == snapshot.Position)
            {
                containerEntityId = occupantEntityId;
                return true;
            }
        }

        containerEntityId = default;
        return false;
    }

    private void Reopen(int containerEntityId, OpenedContainerSnapshot snapshot)
    {
        _componentManager.Merge(containerEntityId, new LootedComponent());
        _componentManager.Merge(containerEntityId, snapshot.Currency);

        _inventoryStacks.Remove(containerEntityId);
        InventoryGrant.EnsureInventoryComponentExists(_componentManager, containerEntityId);
        foreach (var stack in snapshot.Stacks)
        {
            _inventoryStacks.Add(containerEntityId, stack);
        }
    }
}
