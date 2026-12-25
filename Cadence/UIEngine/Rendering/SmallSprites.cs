using Microsoft.Xna.Framework;

namespace UIEngine.Rendering;

/// <summary>Makes a small copy of a sprite at exactly the size it is drawn at, so an icon the height of a line of text is as crisp as the text.</summary>
/// <remarks>Shrinking a sheet's texture as it is drawn blends two mip levels, neither of them the size wanted, which blurs a figure a few pixels wide. Here each pixel is the average of exactly the part of the art it covers, worked out once.</remarks>
internal static class SmallSprites
{
    /// <summary>The size that fits painted, a figure without its margins, into a square of squareSize with its proportions kept; null when it is no larger than the square, so there is nothing to shrink.</summary>
    public static Point? SizeOf(Point painted, int squareSize)
    {
        var longestEdge = Math.Max(painted.X, painted.Y);
        return squareSize < 1 || longestEdge <= squareSize
            ? null
            : new Point(Shrunk(painted.X), Shrunk(painted.Y));

        int Shrunk(int edge) => Math.Max(1, (int)MathF.Round(edge * squareSize / (float)longestEdge));
    }

    /// <summary>The pixels of part, cut from a sheet sheetWidth wide, shrunk to size and premultiplied by their alpha.</summary>
    /// <param name="sheetPixels">The sheet's pixels as decoded, not premultiplied, row by row from its top-left.</param>
    public static Color[] Shrink(ReadOnlySpan<Color> sheetPixels, int sheetWidth, Rectangle part, Point size)
    {
        var shrunk = new Color[size.X * size.Y];
        var (columnStep, rowStep) = (part.Width / (float)size.X, part.Height / (float)size.Y);
        for (var y = 0; y < size.Y; y++)
        {
            for (var x = 0; x < size.X; x++)
            {
                shrunk[y * size.X + x] = AverageOver(sheetPixels, sheetWidth, part, x * columnStep, (x + 1) * columnStep, y * rowStep, (y + 1) * rowStep);
            }
        }

        return shrunk;
    }

    /// <summary>Where a small sprite of size stands in a square, on whole pixels: on its bottom edge, centred across, as SpriteFit.Contain stands one.</summary>
    public static Vector2 PlaceIn(Vector2 squareTopLeft, Vector2 squareSize, Point size) =>
        squareTopLeft + new Vector2(MathF.Floor((squareSize.X - size.X) / 2f), MathF.Floor(squareSize.Y - size.Y));

    private static Color AverageOver(ReadOnlySpan<Color> sheetPixels, int sheetWidth, Rectangle part, float left, float right, float top, float bottom)
    {
        Vector4 total = default;
        var totalWeight = 0f;
        var (lastRow, lastColumn) = (Math.Min(part.Height, (int)MathF.Ceiling(bottom)), Math.Min(part.Width, (int)MathF.Ceiling(right)));
        for (var row = (int)top; row < lastRow; row++)
        {
            var rowWeight = Math.Min(row + 1, bottom) - Math.Max(row, top);
            for (var column = (int)left; column < lastColumn; column++)
            {
                var weight = rowWeight * (Math.Min(column + 1, right) - Math.Max(column, left));
                var pixel = sheetPixels[(part.Y + row) * sheetWidth + part.X + column].ToVector4();
                total += new Vector4(pixel.X * pixel.W, pixel.Y * pixel.W, pixel.Z * pixel.W, pixel.W) * weight;
                totalWeight += weight;
            }
        }

        var average = total / totalWeight * 255f;
        return new Color(Nearest(average.X), Nearest(average.Y), Nearest(average.Z), Nearest(average.W));

        static int Nearest(float channel) => (int)(channel + 0.5f);
    }
}
