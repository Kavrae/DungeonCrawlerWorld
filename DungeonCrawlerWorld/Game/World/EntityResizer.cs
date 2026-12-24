using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Math;
using Game.Modules.Core.Components;
using Game.Modules.Movement;
using Game.Spawning;

namespace Game.World;

/// <summary>Changes the footprint of an entity that is already in the world.</summary>
/// <remarks>
/// <para>
/// Shrinking always fits, from the same origin tile. Growing takes the position nearest its origin tile that still covers
/// where it stands and that it could occupy, else the nearest open place within SearchRadiusTiles that no wall hides from
/// it, else the entity keeps the size it had.
/// </para>
/// <para>
/// The change is recorded as a move through SpawnMoves, so tiers, auras, light and terrain contact follow it whenever it
/// happens in the frame. An entity that isn't on the map only takes the size.
/// </para>
/// </remarks>
public sealed class EntityResizer(World world, DirectComponentPool<TransformComponent> transforms, SpawnMoves moves)
{
    /// <summary>How far a growing entity with no room where it stands may be put.</summary>
    public const int SearchRadiusTiles = 3;

    /// <summary>Gives entityId size, and returns whether it has it now: false only when there was no room to grow.</summary>
    public bool TryResize(int entityId, Vector2Byte size)
    {
        if (!transforms.TryGetReadonly(entityId, out var before))
        {
            return false;
        }

        if (before.Size == size)
        {
            return true;
        }

        if (!world.IsOnMap(before.Position))
        {
            using var unplaced = transforms.Write(entityId);
            unplaced.Value.Size = size;
            return true;
        }

        if (!TryFindRoom(entityId, before, size, out var position))
        {
            return false;
        }

        using (var transform = transforms.Write(entityId))
        {
            world.ResizeEntity(entityId, position, size, ref transform.Value);
        }

        var resized = new EntityMovedEvent(entityId, before.Position, position, size) { OldSize = before.Size };
        moves.Record(resized);
        if (entityId == world.PlayerEntityId && position != before.Position)
        {
            world.EventBus.Publish(resized);
        }

        return true;
    }

    /// <summary>Makes entityId Tiny where it stands, so it shares its tile from now on, unless something forces it to block.</summary>
    public void MakeTiny(int entityId)
    {
        var wasBlocking = world.IsBlocking(entityId);
        world.NonBlockingComponents.Add(entityId, new NonBlockingComponent(NonBlockingKind.Tiny));
        if (wasBlocking && !world.IsBlocking(entityId) && transforms.Has(entityId))
        {
            using var transform = transforms.Write(entityId);
            world.ConvertToNonBlocking(entityId, ref transform.Value);
        }
    }

    /// <summary>Takes back one source of entityId's being Tiny, as MakeTiny adds, or everySource; false, leaving it Tiny, when it would block and has no open place within SearchRadiusTiles.</summary>
    public bool TryEndTiny(int entityId, bool everySource)
    {
        var wasBlocking = world.IsBlocking(entityId);
        while (world.NonBlockingComponents.TryGetFirst(entityId, new TinyMatcher(), out var source))
        {
            world.NonBlockingComponents.RemoveFirst(entityId, new TinyMatcher());
            var otherKinds = source.Kind & ~NonBlockingKind.Tiny;
            if (otherKinds != NonBlockingKind.None)
            {
                world.NonBlockingComponents.Add(entityId, new NonBlockingComponent(otherKinds));
            }

            if (!everySource)
            {
                break;
            }
        }

        if (wasBlocking || !world.IsBlocking(entityId) || !transforms.TryGetReadonly(entityId, out var before) || !world.IsOnMap(before.Position))
        {
            return true;
        }

        if (!OpenTiles.TryFindNearestFor(world, world, entityId, before.Position, before.Size, before.Size, SearchRadiusTiles, out var position))
        {
            world.NonBlockingComponents.Add(entityId, new NonBlockingComponent(NonBlockingKind.Tiny));
            return false;
        }

        using (var transform = transforms.Write(entityId))
        {
            world.ResizeEntity(entityId, position, before.Size, ref transform.Value);
        }

        if (position != before.Position)
        {
            var moved = new EntityMovedEvent(entityId, before.Position, position, before.Size);
            moves.Record(moved);
            if (entityId == world.PlayerEntityId)
            {
                world.EventBus.Publish(moved);
            }
        }

        return true;
    }

    private readonly struct TinyMatcher : IComponentMatcher<NonBlockingComponent>
    {
        public bool Matches(in NonBlockingComponent component) => (component.Kind & NonBlockingKind.Tiny) != 0;
    }

    private bool TryFindRoom(int entityId, in TransformComponent before, Vector2Byte size, out Vector3Int position)
    {
        position = before.Position;
        var addedColumns = System.Math.Max(0, size.X - before.Size.X);
        var addedRows = System.Math.Max(0, size.Y - before.Size.Y);
        if (addedColumns == 0 && addedRows == 0)
        {
            return true;
        }

        var isBlocking = world.IsBlocking(entityId);
        for (var shift = 0; shift <= addedColumns + addedRows; shift++)
        {
            for (var shiftX = System.Math.Max(0, shift - addedRows); shiftX <= System.Math.Min(shift, addedColumns); shiftX++)
            {
                position = before.Position - new Vector3Int(shiftX, shift - shiftX, 0);
                if (MovementCandidates.CanOccupy(world, position, size, entityId, isBlocking))
                {
                    return true;
                }
            }
        }

        return OpenTiles.TryFindNearestFor(world, world, entityId, before.Position, before.Size, size, SearchRadiusTiles, out position);
    }
}
