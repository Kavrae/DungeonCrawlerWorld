using Engine.Math;

namespace Engine.Tiles;

/// <summary>The rectangle of one map layer a path search may walk: a tile outside it is never entered.</summary>
/// <param name="MinX">The rectangle's left column.</param>
/// <param name="MinY">The rectangle's top row.</param>
/// <param name="Width">How many columns it covers.</param>
/// <param name="Height">How many rows it covers.</param>
/// <param name="Layer">The map layer it lies on.</param>
public readonly record struct GridPathArea(int MinX, int MinY, int Width, int Height, int Layer)
{
    /// <summary>The tiles it covers.</summary>
    public int TileCount => Width * Height;

    /// <summary>Whether tile lies inside it, on its layer.</summary>
    public bool Contains(Vector3Int tile) =>
        tile.Z == Layer && (uint)(tile.X - MinX) < (uint)Width && (uint)(tile.Y - MinY) < (uint)Height;

    /// <summary>The rectangle around both start and goal, widened by margin tiles on every side, on start's layer.</summary>
    public static GridPathArea Around(Vector3Int start, Vector3Int goal, int margin)
    {
        var minX = System.Math.Min(start.X, goal.X) - margin;
        var minY = System.Math.Min(start.Y, goal.Y) - margin;
        var maxX = System.Math.Max(start.X, goal.X) + margin;
        var maxY = System.Math.Max(start.Y, goal.Y) + margin;
        return new GridPathArea(minX, minY, maxX - minX + 1, maxY - minY + 1, start.Z);
    }
}
