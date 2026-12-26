using Engine.Math;
using Engine.Tiles;

namespace Game.Modules.Movement.Pathing;

/// <summary>Where a walk ends, as the set of footprint origins that reach it: covering a tile, touching an entity, or able to aim at a tile.</summary>
/// <remarks>
/// A path's nodes are the walker's footprint origins (IMPLEMENTATION-NOTES "Pathfinding and click-to-move"), so each goal
/// is every origin from which the footprint does what was asked. Covering and touching are a rectangle of origins; aiming
/// is every origin AimRule allows, which a search finds only by reaching it.
/// </remarks>
public readonly struct PathGoal
{
    private readonly bool _isAim;
    private readonly int _minimumX;
    private readonly int _minimumY;
    private readonly int _maximumX;
    private readonly int _maximumY;
    private readonly int _layer;
    private readonly Vector2Byte _walkerSize;
    private readonly Vector3Int _aimedTile;
    private readonly TargetRanges _aimRanges;
    private readonly LineOfSightRule _aimLineOfSight;
    private readonly ISightBlockers? _walls;

    private PathGoal(int minimumX, int minimumY, int maximumX, int maximumY, int layer)
    {
        _minimumX = minimumX;
        _minimumY = minimumY;
        _maximumX = maximumX;
        _maximumY = maximumY;
        _layer = layer;
    }

    private PathGoal(Vector3Int aimedTile, int walkerLayer, Vector2Byte walkerSize, TargetRanges aimRanges, LineOfSightRule aimLineOfSight, ISightBlockers walls)
    {
        _isAim = true;
        _aimedTile = aimedTile;
        _layer = walkerLayer;
        _walkerSize = walkerSize;
        _aimRanges = aimRanges;
        _aimLineOfSight = aimLineOfSight;
        _walls = walls;
    }

    /// <summary>Every origin whose footprint of walkerSize covers tile.</summary>
    public static PathGoal Covering(Vector3Int tile, Vector2Byte walkerSize) =>
        new(tile.X - walkerSize.X + 1, tile.Y - walkerSize.Y + 1, tile.X, tile.Y, tile.Z);

    /// <summary>Every origin whose footprint of walkerSize touches the target's, diagonals and overlap included: the reach ContainerAccess holds a container to.</summary>
    public static PathGoal Touching(Vector3Int targetOrigin, Vector2Byte targetSize, Vector2Byte walkerSize) =>
        new(targetOrigin.X - walkerSize.X, targetOrigin.Y - walkerSize.Y, targetOrigin.X + targetSize.X, targetOrigin.Y + targetSize.Y, targetOrigin.Z);

    /// <summary>Every origin from which a footprint of walkerSize may aim at aimedTile by aimRanges and aimLineOfSight (AimRule): in range, outside any minimum, and seen when sight is required.</summary>
    /// <remarks>The walker stays on walkerLayer whichever layer aimedTile is on; walls are those between the two (AimWalls).</remarks>
    public static PathGoal AimingAt(Vector3Int aimedTile, int walkerLayer, Vector2Byte walkerSize, TargetRanges aimRanges, LineOfSightRule aimLineOfSight, ISightBlockers walls) =>
        new(aimedTile, walkerLayer, walkerSize, aimRanges, aimLineOfSight, walls);

    /// <summary>A tile the goal is around -- the aimed tile, else the goal's lowest corner -- that a search's area is laid out to include.</summary>
    public Vector3Int AnchorTile => _isAim ? _aimedTile : new Vector3Int(_minimumX, _minimumY, _layer);

    /// <summary>Whether a walker at origin has reached the goal.</summary>
    public bool IsReachedFrom(Vector3Int origin)
    {
        if (origin.Z != _layer)
        {
            return false;
        }

        return _isAim
            ? AimRule.IsAllowedFrom(_aimRanges, _aimLineOfSight, origin with { Z = _aimedTile.Z }, _walkerSize, _aimedTile, _walls!)
            : origin.X >= _minimumX && origin.X <= _maximumX && origin.Y >= _minimumY && origin.Y <= _maximumY;
    }

    /// <summary>The least walk from origin that could reach the goal: never more than the real one, and changing by no more than a step's length from one origin to the next.</summary>
    public float DistanceFrom(Vector3Int origin)
    {
        if (_isAim)
        {
            return AimRule.DistanceIntoRange(_aimRanges, origin, _walkerSize, _aimedTile);
        }

        var nearest = new Vector3Int(System.Math.Clamp(origin.X, _minimumX, _maximumX), System.Math.Clamp(origin.Y, _minimumY, _maximumY), origin.Z);
        return GridDistance.OctileDistance(origin, nearest);
    }
}
