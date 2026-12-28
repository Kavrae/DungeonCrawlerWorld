using Engine.Math;

namespace Engine.Tiles;

/// <summary>Which tiles a footprint covers: its origin and Size tiles toward +X and +Y, on its origin's layer.</summary>
/// <remarks>Distances to a footprint are GridDistance's.</remarks>
public static class TileFootprint
{
    /// <summary>Whether tile is one of the footprint's.</summary>
    public static bool Contains(Vector3Int origin, Vector2Byte size, Vector3Int tile) =>
        tile.Z == origin.Z &&
        (uint)(tile.X - origin.X) < size.X &&
        (uint)(tile.Y - origin.Y) < size.Y;

    /// <summary>How far from origin the footprint's tile nearest tile is, whatever tile's layer: tile's own offset when the footprint covers it.</summary>
    public static Vector2Byte NearestTileOffset(Vector3Int origin, Vector2Byte size, Vector3Int tile) =>
        new(
            (byte)System.Math.Clamp(tile.X - origin.X, 0, size.X - 1),
            (byte)System.Math.Clamp(tile.Y - origin.Y, 0, size.Y - 1));
}
