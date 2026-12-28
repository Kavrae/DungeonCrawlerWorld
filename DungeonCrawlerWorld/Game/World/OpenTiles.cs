using Engine.Math;
using Engine.Tiles;
using Game.Modules.Movement;

namespace Game.World;

/// <summary>Finds the nearest open place on a layer: one where something can lie (TryFindNearest), one a given entity could stand in (TryFindNearestFor), or one something not made yet could (TryFindNearestForNew).</summary>
public static class OpenTiles
{
    /// <summary>For something not blocking, which needs only no wall under any tile of its footprint -- a corpse or a pile lies under creatures and objects: position itself when it is open, else the open place nearest it in a straight line, at most maximumRadius tiles away on either axis.</summary>
    /// <param name="within">Where the whole footprint must lie; anywhere on the map when null.</param>
    public static bool TryFindNearest(IMapQuery map, Vector3Int position, Vector2Byte size, int maximumRadius, MapBounds? within, out Vector3Int nearest) =>
        TryFindNearest(position, maximumRadius, candidate => IsOpen(map, candidate, size, within), out nearest);

    /// <summary>The place nearest position, at most maximumRadius tiles away on either axis, that entityId could stand in at size (MovementCandidates.CanOccupy): for one that blocks, clear of every other that does. Never one walls hide from where it stands.</summary>
    /// <param name="currentSize">The footprint it stands on now, at position.</param>
    public static bool TryFindNearestFor(IMapQuery map, ISightBlockers walls, int entityId, Vector3Int position, Vector2Byte currentSize, Vector2Byte size, int maximumRadius, out Vector3Int nearest)
    {
        var isBlocking = map.IsBlocking(entityId);
        return TryFindNearest(
            position,
            maximumRadius,
            candidate => MovementCandidates.CanOccupy(map, candidate, size, entityId, isBlocking) && IsAnyTileVisible(walls, position, currentSize, candidate, size),
            out nearest);
    }

    /// <summary>The place nearest position, at most maximumRadius tiles away on either axis, for something that blocks and isn't on the map yet, at size: clear of walls and of everything that blocks (MovementCandidates.CanOccupy), walls hiding it or not.</summary>
    public static bool TryFindNearestForNew(IMapQuery map, Vector3Int position, Vector2Byte size, int maximumRadius, out Vector3Int nearest)
    {
        const int NoEntity = -1;
        return TryFindNearest(position, maximumRadius, candidate => MovementCandidates.CanOccupy(map, candidate, size, NoEntity, isBlocking: true), out nearest);
    }

    private static bool IsAnyTileVisible(ISightBlockers walls, Vector3Int from, Vector2Byte fromSize, Vector3Int position, Vector2Byte size)
    {
        for (var y = position.Y; y < position.Y + size.Y; y++)
        {
            for (var x = position.X; x < position.X + size.X; x++)
            {
                if (LineOfSight.IsVisibleFromFootprint(from, fromSize, new Vector3Int(x, y, position.Z), walls))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool TryFindNearest(Vector3Int position, int maximumRadius, Func<Vector3Int, bool> isOpen, out Vector3Int nearest)
    {
        nearest = position;
        var nearestDistanceSquared = int.MaxValue;
        for (var radius = 0; radius <= maximumRadius && radius * radius < nearestDistanceSquared; radius++)
        {
            for (var offsetY = -radius; offsetY <= radius; offsetY++)
            {
                var isEdgeRow = System.Math.Abs(offsetY) == radius;
                for (var offsetX = -radius; offsetX <= radius; offsetX += isEdgeRow || radius == 0 ? 1 : 2 * radius)
                {
                    var distanceSquared = offsetX * offsetX + offsetY * offsetY;
                    var candidate = new Vector3Int(position.X + offsetX, position.Y + offsetY, position.Z);
                    if (distanceSquared < nearestDistanceSquared && isOpen(candidate))
                    {
                        nearest = candidate;
                        nearestDistanceSquared = distanceSquared;
                    }
                }
            }
        }

        return nearestDistanceSquared != int.MaxValue;
    }

    private static bool IsOpen(IMapQuery map, Vector3Int position, Vector2Byte size, MapBounds? within)
    {
        if (!map.IsOnMap(position, size))
        {
            return false;
        }

        for (var y = position.Y; y < position.Y + size.Y; y++)
        {
            for (var x = position.X; x < position.X + size.X; x++)
            {
                var tile = new Vector3Int(x, y, position.Z);
                if (map.IsCellBlocked(tile) || (within is { } bounds && !bounds.Contains(x, y)))
                {
                    return false;
                }
            }
        }

        return true;
    }
}
