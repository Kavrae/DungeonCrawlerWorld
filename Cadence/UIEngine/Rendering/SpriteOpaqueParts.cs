using Microsoft.Xna.Framework;
using SpriteFormat;

namespace UIEngine.Rendering;

/// <summary>Which part of each sprite's cell is painted: the box around its opaque pixels, worked out from its sheet's SpritePaintMask the first time it is asked for.</summary>
internal sealed class SpriteOpaqueParts
{
    private readonly Dictionary<(SpriteSheet Sheet, Rectangle Source), Rectangle> _paintedByCell = [];

    /// <summary>The part of topLeft and size, where sprite is drawn from the sheet mask describes, that is painted; all of it for a cell with nothing opaque in it.</summary>
    public Rectangle PaintedArea(SpritePaintMask mask, SpriteView sprite, Vector2 topLeft, Vector2 size)
    {
        var key = (sprite.Sheet, sprite.SourceRectangle);
        if (!_paintedByCell.TryGetValue(key, out var painted))
        {
            painted = mask.PaintedIn(sprite.SourceRectangle);
            _paintedByCell.Add(key, painted);
        }

        return AreaOf(painted, new Point(sprite.SourceRectangle.Width, sprite.SourceRectangle.Height), sprite.Transform, topLeft, size);
    }

    public void Clear() => _paintedByCell.Clear();

    /// <summary>Where painted, a part of a cell of cellSize, lands when the cell is flipped and turned by transform and drawn over topLeft and size.</summary>
    internal static Rectangle AreaOf(Rectangle painted, Point cellSize, SpriteCellTransform transform, Vector2 topLeft, Vector2 size)
    {
        var from = Turned(new Vector2(painted.Left / (float)cellSize.X, painted.Top / (float)cellSize.Y), transform);
        var to = Turned(new Vector2(painted.Right / (float)cellSize.X, painted.Bottom / (float)cellSize.Y), transform);
        var left = topLeft.X + Math.Min(from.X, to.X) * size.X;
        var top = topLeft.Y + Math.Min(from.Y, to.Y) * size.Y;
        var right = topLeft.X + Math.Max(from.X, to.X) * size.X;
        var bottom = topLeft.Y + Math.Max(from.Y, to.Y) * size.Y;
        var (firstColumn, firstRow) = ((int)MathF.Floor(left), (int)MathF.Floor(top));
        return new Rectangle(firstColumn, firstRow, (int)MathF.Ceiling(right) - firstColumn, (int)MathF.Ceiling(bottom) - firstRow);
    }

    /// <summary>Where a point of the cell, in fractions of it, lands once the cell is flipped, then turned clockwise.</summary>
    private static Vector2 Turned(Vector2 point, SpriteCellTransform transform)
    {
        var flipped = new Vector2(transform.FlipHorizontal ? 1f - point.X : point.X, transform.FlipVertical ? 1f - point.Y : point.Y);
        return transform.Rotation switch
        {
            90 => new Vector2(1f - flipped.Y, flipped.X),
            180 => Vector2.One - flipped,
            270 => new Vector2(flipped.Y, 1f - flipped.X),
            _ => flipped,
        };
    }
}
