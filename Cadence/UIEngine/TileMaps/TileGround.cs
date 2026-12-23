using Microsoft.Xna.Framework;

namespace UIEngine.TileMaps;

/// <summary>A rectangle of a tile map's ground, in tile coordinates (a whole number is a tile's corner), fractions included: what something stands on.</summary>
public readonly record struct TileGround(Vector2 TopLeft, Vector2 Size)
{
    public Vector2 BottomRight => TopLeft + Size;

    /// <summary>The ground of size tiles from position.</summary>
    public static TileGround Of(Point position, Point size) => new(new Vector2(position.X, position.Y), new Vector2(size.X, size.Y));
}
