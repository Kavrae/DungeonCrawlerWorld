using Engine.Math;
using Engine.Tiles;

namespace Game.World;

/// <summary>Finds the nearest place on a layer that something not blocking can lie: no wall under any tile of its footprint.</summary>
/// <remarks>Creatures and objects there don't count: a corpse or a pile lies under them.</remarks>
public static class OpenTiles
{
    /// <summary>position itself when it is open, else the open place nearest it in a straight line, at most maximumRadius tiles away on either axis.</summary>
    /// <param name="within">Where the whole footprint must lie; anywhere on the map when null.</param>
    public static bool TryFindNearest(IMapQuery map, Vector3Int position, Vector2Byte size, int maximumRadius, MapBounds? within, out Vector3Int nearest)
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
                    if (distanceSquared < nearestDistanceSquared && IsOpen(map, candidate, size, within))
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
