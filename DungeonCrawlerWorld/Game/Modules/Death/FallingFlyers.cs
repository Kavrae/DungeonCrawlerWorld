using Engine.ECS.Components.Stores;
using Engine.Math;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Health;
using Game.World;

namespace Game.Modules.Death;

/// <summary>Drops a creature that dies while flying to Ground, where whoever shot it down can loot it.</summary>
/// <remarks>
/// It comes down straight below, or on the nearest open ground when a wall is there, and hurts nobody. A corpse with no open
/// ground within SearchRadiusTiles stays in the air, where a flyer can still reach it. Subscribed after DeathSystem, so what
/// it moves is already a corpse that blocks nothing and gains no exposure to what it lands in.
/// </remarks>
public sealed class FallingFlyers(PackedComponentPool<DeadComponent> deadEntities, DirectComponentPool<TransformComponent> transforms, IMapQuery map, EntityTeleporter teleporter)
{
    public const int SearchRadiusTiles = 16;

    public void OnEntityDied(EntityDiedEvent died)
    {
        if (!deadEntities.Has(died.EntityId) || !transforms.TryGetReadonly(died.EntityId, out var transform) || !map.IsOnMap(transform.Position) || !Falling.HasNoFloor(transform.Position.Z))
        {
            return;
        }

        if (OpenTiles.TryFindNearest(map, Falling.TileBelow(transform.Position), transform.Size, SearchRadiusTiles, within: null, out var landing))
        {
            teleporter.TryTeleport(died.EntityId, landing);
        }
    }
}
