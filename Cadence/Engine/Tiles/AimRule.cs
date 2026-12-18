using Engine.Math;

namespace Engine.Tiles;

/// <summary>Whether a footprint may aim at a tile: the one rule a confirm asks, and a path walking into range asks of every place it could stop.</summary>
public static class AimRule
{
    /// <summary>Whether the footprint at origin may aim at tile: in aimRanges' band and, when sight is required, seen from some footprint tile.</summary>
    /// <remarks>Whether tile itself may be aimed at (not a wall) is the caller's, since it is the same from anywhere.</remarks>
    public static bool IsAllowedFrom(TargetRanges aimRanges, LineOfSightRule aimLineOfSight, Vector3Int origin, Vector2Byte originSize, Vector3Int tile, ISightBlockers walls) =>
        aimRanges.IsInRangeBand(origin, originSize, tile) &&
        (aimLineOfSight != LineOfSightRule.Required || LineOfSight.IsVisibleFromFootprint(origin, originSize, tile, walls));

    /// <summary>The least walk, in tiles, that could bring the footprint at origin within aimRanges' maximum range of tile: never more than any real walk, and changing by no more than a step's length from one tile to the next.</summary>
    /// <remarks>The straight-line distance from the footprint's nearest tile, less the farthest it can be and still be in range.</remarks>
    public static float DistanceIntoRange(TargetRanges aimRanges, Vector3Int origin, Vector2Byte originSize, Vector3Int tile)
    {
        var gapX = GapToSpan(tile.X, origin.X, originSize.X);
        var gapY = GapToSpan(tile.Y, origin.Y, originSize.Y);
        var reach = System.Math.Sqrt(((double)aimRanges.MaximumRange * aimRanges.MaximumRange) + aimRanges.MaximumRange);
        return (float)System.Math.Max(0d, System.Math.Sqrt(((double)gapX * gapX) + ((double)gapY * gapY)) - reach);
    }

    private static int GapToSpan(int value, int spanStart, int spanLength) =>
        System.Math.Max(0, System.Math.Max(spanStart - value, value - (spanStart + spanLength - 1)));
}
