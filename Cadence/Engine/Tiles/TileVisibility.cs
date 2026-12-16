using System.Numerics;
using Engine.Math;

namespace Engine.Tiles;

/// <summary>Which tiles of one rectangle on one map layer are visible: a bit per tile, refilled in place by LineOfSight.ComputeVisibleFromFootprint.</summary>
/// <remarks>
/// Reset forgets everything and covers a new rectangle, keeping its storage once it is large enough, so a set refilled every
/// time its viewer moves allocates only when the rectangle grows. A tile outside the rectangle, or on another layer, is never
/// visible.
/// </remarks>
public sealed class TileVisibility
{
    private ulong[] _bits = [];

    /// <summary>The rectangle's left column.</summary>
    public int MinX { get; private set; }

    /// <summary>The rectangle's top row.</summary>
    public int MinY { get; private set; }

    /// <summary>How many columns the rectangle covers.</summary>
    public int Width { get; private set; }

    /// <summary>How many rows the rectangle covers.</summary>
    public int Height { get; private set; }

    /// <summary>The map layer the rectangle lies on.</summary>
    public int Layer { get; private set; }

    /// <summary>How many tiles are visible.</summary>
    public int Count
    {
        get
        {
            var count = 0;
            var words = WordCount(Width * Height);
            for (var word = 0; word < words; word++)
            {
                count += BitOperations.PopCount(_bits[word]);
            }

            return count;
        }
    }

    /// <summary>Forgets every visible tile and covers width x height tiles from (minX, minY) on layer.</summary>
    public void Reset(int minX, int minY, int width, int height, int layer)
    {
        MinX = minX;
        MinY = minY;
        Width = System.Math.Max(width, 0);
        Height = System.Math.Max(height, 0);
        Layer = layer;
        var words = WordCount(Width * Height);
        if (_bits.Length < words)
        {
            _bits = new ulong[words];
        }
        else
        {
            Array.Clear(_bits, 0, words);
        }
    }

    /// <summary>Whether the tile at (x, y) on layer is visible.</summary>
    public bool IsVisible(int x, int y, int layer)
    {
        var column = x - MinX;
        var row = y - MinY;
        if ((uint)column >= (uint)Width || (uint)row >= (uint)Height || layer != Layer)
        {
            return false;
        }

        var index = (row * Width) + column;
        return (_bits[index >> 6] & (1UL << (index & 63))) != 0;
    }

    /// <summary>Whether tile is visible.</summary>
    public bool IsVisible(Vector3Int tile) => IsVisible(tile.X, tile.Y, tile.Z);

    /// <summary>Marks the tile at (x, y) visible; one outside the rectangle is ignored.</summary>
    internal void Add(int x, int y)
    {
        var column = x - MinX;
        var row = y - MinY;
        if ((uint)column >= (uint)Width || (uint)row >= (uint)Height)
        {
            return;
        }

        var index = (row * Width) + column;
        _bits[index >> 6] |= 1UL << (index & 63);
    }

    private static int WordCount(int tiles) => (tiles + 63) >> 6;
}
