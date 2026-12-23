using Microsoft.Xna.Framework;

namespace UIEngine.TileMaps;

/// <summary>An affine map from tile coordinates to screen pixels, and back.</summary>
/// <remarks>A whole number is a tile's corner: tile (x, y) covers [x, x + 1) by [y, y + 1). XAxis and YAxis are the screen steps one tile along each grid axis makes; Origin is where tile corner (0, 0) lands.</remarks>
public readonly record struct TileScreenTransform(Vector2 XAxis, Vector2 YAxis, Vector2 Origin)
{
    public Vector2 ToScreen(Vector2 tilePosition) => Origin + XAxis * tilePosition.X + YAxis * tilePosition.Y;

    public Vector2 ToScreen(Point tile) => ToScreen(new Vector2(tile.X, tile.Y));

    /// <summary>The tile coordinates screenPosition lands on, fractions included.</summary>
    public Vector2 ToTile(Vector2 screenPosition)
    {
        var offset = screenPosition - Origin;
        var determinant = XAxis.X * YAxis.Y - YAxis.X * XAxis.Y;
        return new Vector2(
            (YAxis.Y * offset.X - YAxis.X * offset.Y) / determinant,
            (XAxis.X * offset.Y - XAxis.Y * offset.X) / determinant);
    }

    /// <summary>The tile screenPosition is over.</summary>
    public Point TileAt(Vector2 screenPosition)
    {
        var tile = ToTile(screenPosition);
        return new Point((int)MathF.Floor(tile.X), (int)MathF.Floor(tile.Y));
    }

    /// <summary>The screen box around ground.</summary>
    public (Vector2 TopLeft, Vector2 BottomRight) BoundsOf(TileGround ground)
    {
        var topLeft = ToScreen(ground.TopLeft);
        var alongX = XAxis * ground.Size.X;
        var alongY = YAxis * ground.Size.Y;
        return (
            topLeft + Vector2.Min(Vector2.Zero, alongX) + Vector2.Min(Vector2.Zero, alongY),
            topLeft + Vector2.Max(Vector2.Zero, alongX) + Vector2.Max(Vector2.Zero, alongY));
    }

    /// <summary>This transform with everything it places moved by offset on the screen.</summary>
    public TileScreenTransform Translated(Vector2 offset) => this with { Origin = Origin + offset };
}
