using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Math;
using Game.Modules.Containers.Components;
using Game.Modules.Death.Components;
using Game.Modules.ItemPiles.Components;
using Game.Modules.Shops;
using Game.Modules.Sight;
using Game.World;

namespace Game.Modules.ItemPiles;

/// <summary>What among a tile's occupants takes something put down there.</summary>
public enum DropReceiverKind : byte
{
    /// <summary>Nothing there takes it: it goes onto the ground.</summary>
    Ground,

    /// <summary>A corpse, a container or an item pile takes it.</summary>
    Container,

    /// <summary>A standing shop is there, which takes nothing itself: what the player puts down on it opens its window (Presentation's ShopDrops).</summary>
    Shop,
}

/// <summary>The one rule for which of a tile's occupants a drop goes into: among those the dropper can see, a standing shop anywhere refuses, else a corpse, else a container, else an item pile.</summary>
/// <remarks>
/// Shared by ItemDrops, which drops into it, and MapViewQuery.FindDropReceiverAt, which Presentation lights and labels, so what
/// is shown is what is dropped into. Only an occupant the dropper can see (IEntitySight: the player's sight) takes a drop: one the
/// player can't see is neither shown nor dropped into (IMPLEMENTATION-NOTES "Field of view and darkness").
/// </remarks>
public sealed class DropReceivers(ComponentManager componentManager, IEntitySight sight)
{
    private readonly PackedComponentPool<ItemPileComponent> _piles = componentManager.GetPackedPool<ItemPileComponent>();
    private readonly PackedComponentPool<ContainerComponent> _containers = componentManager.GetPackedPool<ContainerComponent>();
    private readonly TradingShops _tradingShops = new(componentManager);
    private readonly PackedComponentPool<DeadComponent> _deadEntities = componentManager.GetPackedPool<DeadComponent>();

    /// <summary>What a drop from dropperEntityId let go of on tile goes into: Find among its occupants, but never anything in the air, where a drop falls past whatever flies there.</summary>
    public DropReceiverKind FindAt(int dropperEntityId, IMapQuery map, Vector3Int tile, out int receiverEntityId)
    {
        if (Falling.HasNoFloor(tile.Z))
        {
            receiverEntityId = -1;
            return DropReceiverKind.Ground;
        }

        return Find(dropperEntityId, map.GetOccupantEntityIdSpanAt(tile), out receiverEntityId);
    }

    /// <summary>What among occupants, other than dropperEntityId and any it can't see, a drop goes into; receiverEntityId is the shop or container, -1 for the ground.</summary>
    public DropReceiverKind Find(int dropperEntityId, ReadOnlySpan<int> occupants, out int receiverEntityId)
    {
        var corpseEntityId = -1;
        var containerEntityId = -1;
        var pileEntityId = -1;
        foreach (var occupantEntityId in occupants)
        {
            if (occupantEntityId == dropperEntityId || !sight.Sees(dropperEntityId, occupantEntityId))
            {
                continue;
            }

            if (_deadEntities.Has(occupantEntityId))
            {
                if (corpseEntityId == -1)
                {
                    corpseEntityId = occupantEntityId;
                }

                continue;
            }

            if (_tradingShops.IsTrading(occupantEntityId))
            {
                receiverEntityId = occupantEntityId;
                return DropReceiverKind.Shop;
            }

            if (_piles.Has(occupantEntityId))
            {
                if (pileEntityId == -1)
                {
                    pileEntityId = occupantEntityId;
                }
            }
            else if (_containers.Has(occupantEntityId) && containerEntityId == -1)
            {
                containerEntityId = occupantEntityId;
            }
        }

        receiverEntityId = corpseEntityId != -1 ? corpseEntityId : containerEntityId != -1 ? containerEntityId : pileEntityId;
        return receiverEntityId == -1 ? DropReceiverKind.Ground : DropReceiverKind.Container;
    }
}
