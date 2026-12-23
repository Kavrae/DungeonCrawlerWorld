using Microsoft.Xna.Framework;

namespace UIEngine.Rendering;

/// <summary>Which pixels of a sheet are painted, a bit each, kept from its load so nothing is ever read back from the graphics card.</summary>
internal sealed class SpritePaintMask
{
    /// <summary>The least alpha that counts as painted, so a soft shadow or glow around a figure doesn't widen its box.</summary>
    private const byte MinimumAlpha = 48;

    private readonly ulong[] _bits;
    private readonly int _width;
    private readonly int _height;

    /// <param name="pixels">The sheet's pixels, row by row from its top-left.</param>
    public SpritePaintMask(ReadOnlySpan<Color> pixels, int width, int height)
    {
        _width = width;
        _height = height;
        _bits = new ulong[(pixels.Length + 63) / 64];
        for (var index = 0; index < pixels.Length; index++)
        {
            if (pixels[index].A >= MinimumAlpha)
            {
                _bits[index >> 6] |= 1UL << (index & 63);
            }
        }
    }

    /// <summary>The box around the painted pixels of the cell at source, from that cell's top-left; the whole cell when none is painted or it reaches off the sheet.</summary>
    public Rectangle PaintedIn(Rectangle source)
    {
        var whole = new Rectangle(0, 0, source.Width, source.Height);
        if (!new Rectangle(0, 0, _width, _height).Contains(source))
        {
            return whole;
        }

        var (left, top, right, bottom) = (source.Width, source.Height, -1, -1);
        for (var row = 0; row < source.Height; row++)
        {
            var rowStart = (source.Y + row) * _width + source.X;
            for (var column = 0; column < source.Width; column++)
            {
                var index = rowStart + column;
                if ((_bits[index >> 6] >> (index & 63) & 1) == 0)
                {
                    continue;
                }

                left = Math.Min(left, column);
                right = Math.Max(right, column);
                top = Math.Min(top, row);
                bottom = row;
            }
        }

        return right < 0 ? whole : new Rectangle(left, top, right - left + 1, bottom - top + 1);
    }
}
