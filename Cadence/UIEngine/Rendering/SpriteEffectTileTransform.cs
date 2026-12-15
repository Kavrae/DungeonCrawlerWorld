using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace UIEngine.Rendering;

/// <summary>An affine map from a draw position to tile coordinates, as the sprite effect reads its glow and tile overlay: a tile's coordinate is RowX and RowY dotted with (x, y, 1).</summary>
/// <remarks>The inverse of a TileScreenTransform, shifted so the texture's first tile is 0; any projection's grid is one of these, so the shader never knows which view it draws.</remarks>
public readonly record struct SpriteEffectTileTransform(Vector3 RowX, Vector3 RowY)
{
    /// <summary>Draw position to the tile coordinates of a texture whose first tile is firstTile, for a grid tileToDraw lays out.</summary>
    public static SpriteEffectTileTransform Inverting(TileScreenTransform tileToDraw, Point firstTile)
    {
        var xAxis = tileToDraw.XAxis;
        var yAxis = tileToDraw.YAxis;
        var origin = tileToDraw.Origin;
        if (xAxis.Y == 0f && yAxis.X == 0f)
        {
            return new SpriteEffectTileTransform(
                new Vector3(1f / xAxis.X, 0f, -firstTile.X - origin.X / xAxis.X),
                new Vector3(0f, 1f / yAxis.Y, -firstTile.Y - origin.Y / yAxis.Y));
        }

        var determinant = xAxis.X * yAxis.Y - yAxis.X * xAxis.Y;
        var rowX = new Vector2(yAxis.Y / determinant, -yAxis.X / determinant);
        var rowY = new Vector2(-xAxis.Y / determinant, xAxis.X / determinant);
        return new SpriteEffectTileTransform(
            new Vector3(rowX, -firstTile.X - Vector2.Dot(rowX, origin)),
            new Vector3(rowY, -firstTile.Y - Vector2.Dot(rowY, origin)));
    }

    /// <summary>The tile coordinates drawPosition maps to: tile k spans [k, k + 1).</summary>
    public Vector2 PositionOf(Vector2 drawPosition) =>
        new(RowX.X * drawPosition.X + RowX.Y * drawPosition.Y + RowX.Z, RowY.X * drawPosition.X + RowY.Y * drawPosition.Y + RowY.Z);

    /// <summary>This transform for positions moved by drawOffset (SpriteEffectBatch.DrawOffset): a moved position maps where its unmoved one did.</summary>
    public SpriteEffectTileTransform AfterOffset(Vector2 drawOffset) => new(
        RowX with { Z = RowX.Z - RowX.X * drawOffset.X - RowX.Y * drawOffset.Y },
        RowY with { Z = RowY.Z - RowY.X * drawOffset.X - RowY.Y * drawOffset.Y });
}
