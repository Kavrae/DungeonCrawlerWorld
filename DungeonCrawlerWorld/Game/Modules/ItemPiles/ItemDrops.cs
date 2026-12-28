using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
using Engine.ECS.Systems;
using Engine.Math;
using Game.Blueprints;
using Game.Blueprints.Objects;
using Game.Modules.Actions;
using Game.Modules.Containers;
using Game.Modules.Core.Components;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles.Components;
using Game.Modules.Sight;
using Game.Spawning;
using Game.World;

namespace Game.Modules.ItemPiles;

/// <summary>Puts items and currency down on a tile: into the container there, or onto the ground in the item pile there or a new one.</summary>
/// <remarks>
/// The one rule for every drop, whether it is dragged or chosen from a menu, so the two gestures always do the same thing. Several stacks are one drop: one pile, and from the air one hit and one lock; a container takes as many as it has room for.
/// A tile holding a corpse or a container takes the drop into it (a corpse first, then a container, then an item pile),
/// whichever of its footprint tiles was aimed at -- among those the dropper can see (DropReceivers) -- as long as the dropper can reach its items (ContainerAccess: footprints
/// touching, and a corpse's loot not reserved for someone else). A standing shop on the tile refuses: items reach a shop only through its
/// window. Any other tile takes it onto the ground -- the dropper's own footprint or a tile next to it (Targeting), never a
/// wall -- in a new pile. Units move through InventoryActions, keeping everything that is the unit's (its Override, its lit
/// state), so ToggleItemHolderSync follows. A drop takes no action lock and needs none clear (ItemDropCommands).
/// From the air (Falling) it is aimed the same way, on the dropper's own layer, and lands on Ground straight below: always
/// on the floor, in the pile there or a new one, never into a container, a corpse or a shop, and never where a wall is. It
/// hits whoever is there and takes the dropper's action lock (FallingDrops).
/// </remarks>
public sealed class ItemDrops(
    ComponentManager componentManager,
    EntityManager entityManager,
    ItemCatalog itemCatalog,
    IPlayerQuery playerQuery,
    IMapQuery mapQuery,
    TargetResolution targetResolution,
    EntityFactory entityFactory,
    BlueprintRegistry blueprints,
    SimulationClock simulationClock,
    IEntitySight sight,
    FallingDrops fallingDrops)
{
    /// <summary>Where a drop onto the ground can land: one tile, the dropper's own or one touching its footprint, diagonals included.</summary>
    public static TargetingSpec Targeting => TargetingSpec.FootprintOrAdjacent;

    private readonly PackedComponentPool<ItemPileComponent> _piles = componentManager.GetPackedPool<ItemPileComponent>();
    private readonly ItemDropRefusals _refusals = new(componentManager, itemCatalog);
    private readonly DropReceivers _receivers = new(componentManager, sight);
    private readonly ContainerAccess _containerAccess = new(componentManager, componentManager.Keys, simulationClock);

    /// <summary>The item pile on tile, on its layer.</summary>
    public bool TryFindPileAt(Vector3Int tile, out int pileEntityId)
    {
        foreach (var occupantEntityId in mapQuery.GetOccupantEntityIdSpanAt(tile))
        {
            if (_piles.Has(occupantEntityId))
            {
                pileEntityId = occupantEntityId;
                return true;
            }
        }

        pileEntityId = -1;
        return false;
    }

    /// <summary>Why dropperEntityId can't drop drop anywhere now, or None.</summary>
    public ItemDropRefusal GetRefusal(int dropperEntityId, in ItemDrop drop) => _refusals.GetRefusal(dropperEntityId, in drop);

    /// <summary>Why dropperEntityId can't drop drop on tile now, or None.</summary>
    /// <param name="isPartOfUse">Whether the drop is part of a use that has already met and taken the action lock itself, so a drop from the air doesn't ask for it again.</param>
    public ItemDropRefusal GetRefusal(int dropperEntityId, in ItemDrop drop, Vector3Int tile, bool isPartOfUse = false)
    {
        var refusal = GetRefusal(dropperEntityId, in drop);
        if (refusal != ItemDropRefusal.None)
        {
            return refusal;
        }

        return FindReceiver(dropperEntityId, tile, out var containerEntityId) switch
        {
            DropReceiverKind.Shop => ItemDropRefusal.IntoShop,
            DropReceiverKind.Container => ContainerRefusal(dropperEntityId, containerEntityId, in drop, isPartOfUse),
            _ => GroundRefusal(dropperEntityId, tile, isPartOfUse),
        };
    }

    private ItemDropRefusal GroundRefusal(int dropperEntityId, Vector3Int tile, bool isPartOfUse)
    {
        if (!targetResolution.IsAimable(dropperEntityId, Targeting, tile))
        {
            return ItemDropRefusal.OutOfReach;
        }

        if (!Falling.HasNoFloor(tile.Z))
        {
            return ItemDropRefusal.None;
        }

        if (mapQuery.IsCellBlocked(Falling.TileBelow(tile)))
        {
            return ItemDropRefusal.NothingToLandOn;
        }

        return !isPartOfUse && fallingDrops.IsLocked(dropperEntityId) ? ItemDropRefusal.ActionLocked : ItemDropRefusal.None;
    }

    /// <summary>Drops drop from dropperEntityId onto tile: into the container there, or onto the ground in a new pile.</summary>
    /// <param name="isPartOfUse">See GetRefusal.</param>
    /// <returns>None when it was dropped; otherwise why not, with nothing changed.</returns>
    public ItemDropRefusal TryDrop(int dropperEntityId, in ItemDrop drop, Vector3Int tile, bool isPartOfUse = false)
    {
        var refusal = GetRefusal(dropperEntityId, in drop, tile, isPartOfUse);
        if (refusal != ItemDropRefusal.None)
        {
            return refusal;
        }

        if (FindReceiver(dropperEntityId, tile, out var containerEntityId) == DropReceiverKind.Container)
        {
            return Move(dropperEntityId, containerEntityId, in drop) ? ItemDropRefusal.None : ItemDropRefusal.NoRoom;
        }

        if (Falling.HasNoFloor(tile.Z))
        {
            return DropThroughTheAir(dropperEntityId, in drop, Falling.TileBelow(tile), isPartOfUse);
        }

        if (!TrySpawnPileAt(tile, out var pileEntityId))
        {
            return ItemDropRefusal.OutOfReach;
        }

        if (Move(dropperEntityId, pileEntityId, in drop))
        {
            return ItemDropRefusal.None;
        }

        entityManager.DestroyEntity(pileEntityId);
        return ItemDropRefusal.NothingToDrop;
    }

    private ItemDropRefusal DropThroughTheAir(int dropperEntityId, in ItemDrop drop, Vector3Int landingTile, bool isPartOfUse)
    {
        var joinsPile = TryFindPileAt(landingTile, out var pileEntityId);
        if (!joinsPile && !TrySpawnPileAt(landingTile, out pileEntityId))
        {
            return ItemDropRefusal.OutOfReach;
        }

        if (!Move(dropperEntityId, pileEntityId, in drop))
        {
            if (!joinsPile)
            {
                entityManager.DestroyEntity(pileEntityId);
            }

            return ItemDropRefusal.NothingToDrop;
        }

        if (!isPartOfUse)
        {
            fallingDrops.Lock(dropperEntityId);
        }

        fallingDrops.HitCreaturesOn(landingTile, dropperEntityId);
        return ItemDropRefusal.None;
    }

    /// <summary>Spawns an empty item pile on tile; false off the map.</summary>
    /// <remarks>An empty pile lasts until something leaves it (ItemPileEndings), so the caller fills it at once.</remarks>
    public bool TrySpawnPileAt(Vector3Int tile, out int pileEntityId)
    {
        pileEntityId = entityFactory.Spawn(new SpawnRequest(blueprints.GetId(ItemPile.Id), tile.X, tile.Y) { Layer = (MapLayer)tile.Z });
        return pileEntityId != EntityFactory.NoEntity;
    }

    /// <summary>What on tile a drop from dropperEntityId goes into (DropReceivers).</summary>
    private DropReceiverKind FindReceiver(int dropperEntityId, Vector3Int tile, out int containerEntityId) =>
        _receivers.FindAt(dropperEntityId, mapQuery, tile, out containerEntityId);

    /// <summary>Why containerEntityId can't take a drop from dropperEntityId: the dropper can't reach its items (ContainerAccess), or it has no room for any of them.</summary>
    /// <remarks>Room isn't asked for a drop that is part of a use: the unit is lit on the way, and may join a stack there that the unlit one held now can't.</remarks>
    private ItemDropRefusal ContainerRefusal(int dropperEntityId, int containerEntityId, in ItemDrop drop, bool isPartOfUse) => _containerAccess.GetRefusal(dropperEntityId, containerEntityId) switch
    {
        ContainerAccessRefusal.OutOfReach => ItemDropRefusal.OutOfReach,
        ContainerAccessRefusal.LootReserved => ItemDropRefusal.LootReserved,
        _ => isPartOfUse || HasRoomForAny(dropperEntityId, containerEntityId, in drop) ? ItemDropRefusal.None : ItemDropRefusal.NoRoom,
    };

    private bool HasRoomForAny(int dropperEntityId, int containerEntityId, in ItemDrop drop)
    {
        if (drop.Kind == ItemDropKind.Currency)
        {
            return true;
        }

        if (drop.Kind == ItemDropKind.Stack)
        {
            return HasRoomFor(dropperEntityId, containerEntityId, drop.StackInstanceId);
        }

        foreach (var stackInstanceId in drop.StackInstanceIds!)
        {
            if (HasRoomFor(dropperEntityId, containerEntityId, stackInstanceId))
            {
                return true;
            }
        }

        return false;
    }

    private bool HasRoomFor(int dropperEntityId, int containerEntityId, uint stackInstanceId) =>
        InventoryActions.QuantityThatFits(componentManager, itemCatalog, dropperEntityId, containerEntityId, stackInstanceId, playerQuery) > 0;

    private bool Move(int dropperEntityId, int receiverEntityId, in ItemDrop drop) => drop.Kind switch
    {
        ItemDropKind.Stack => InventoryActions.MoveUnits(componentManager, itemCatalog, dropperEntityId, receiverEntityId, drop.StackInstanceId, drop.Amount, playerQuery) > 0,
        ItemDropKind.Stacks => InventoryActions.MoveStacks(componentManager, itemCatalog, dropperEntityId, receiverEntityId, drop.StackInstanceIds!, drop.Amount, playerQuery) > 0,
        ItemDropKind.Currency => CurrencyActions.MoveCurrency(componentManager, dropperEntityId, receiverEntityId, drop.CurrencyType, drop.Amount) > 0,
        _ => throw new ArgumentOutOfRangeException(nameof(drop), drop.Kind, null),
    };
}
