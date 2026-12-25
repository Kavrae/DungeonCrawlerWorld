using Engine.Tiles;

namespace Game.Modules.Sight;

/// <summary>How many tiles block sight in each part of a rectangle, counted once so that asking whether any does in a smaller one is four reads.</summary>
/// <remarks>
/// For LightField: a light with nothing that blocks sight in its square sees all of it, so its sweep is skipped. In a
/// lake of lava that is nearly every source.
/// </remarks>
public sealed class SightBlockerCounts
{
    private int[] _countBefore = [];
    private int _minX;
    private int _minY;
    private int _width;
    private int _height;

    /// <summary>Counts the tiles of the rectangle on layer that block sight, in place of what was counted before.</summary>
    public void Count(ISightBlockers walls, int minX, int minY, int width, int height, int layer)
    {
        _minX = minX;
        _minY = minY;
        _width = width;
        _height = height;
        var stride = width + 1;
        var length = stride * (height + 1);
        if (_countBefore.Length < length)
        {
            _countBefore = new int[length];
        }

        Array.Clear(_countBefore, 0, stride);
        for (var row = 1; row <= height; row++)
        {
            var rowStart = row * stride;
            var countInRow = 0;
            _countBefore[rowStart] = 0;
            for (var column = 1; column <= width; column++)
            {
                if (walls.BlocksSight(minX + column - 1, minY + row - 1, layer))
                {
                    countInRow++;
                }

                _countBefore[rowStart + column] = _countBefore[rowStart - stride + column] + countInRow;
            }
        }
    }

    /// <summary>Whether no tile within radius of (x, y), diagonals included, blocks sight; false where that square isn't all counted.</summary>
    public bool IsClearAround(int x, int y, int radius)
    {
        var left = x - radius - _minX;
        var top = y - radius - _minY;
        var right = x + radius + 1 - _minX;
        var bottom = y + radius + 1 - _minY;
        if (left < 0 || top < 0 || right > _width || bottom > _height)
        {
            return false;
        }

        var stride = _width + 1;
        return _countBefore[(bottom * stride) + right] - _countBefore[(bottom * stride) + left] - _countBefore[(top * stride) + right] + _countBefore[(top * stride) + left] == 0;
    }
}
