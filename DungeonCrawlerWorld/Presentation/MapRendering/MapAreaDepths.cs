using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>How many tiles deep each tile of a region is inside areas marked on it, the areas told apart by bit: what an area's edge is drawn from (SpriteEffectArea).</summary>
/// <remarks>Begin a region, mark what is covered and which tiles are open, then Measure one bit at a time. A tile that isn't open gives no edge: it counts as covered by everything.</remarks>
internal sealed class MapAreaDepths
{
    private byte[] _coverage = [];
    private bool[] _isOpen = [];
    private byte[] _depths = [];
    private TileRegion _region = new();
    private int _minX;
    private int _minY;
    private int _width;
    private int _height;

    /// <summary>Starts over region, with nothing covered and nothing open.</summary>
    public void Begin(TileRegion region)
    {
        _region = region;
        _minX = region.MinX;
        _minY = region.MinY;
        _width = region.MaxXExclusive - region.MinX;
        _height = region.RowCount;
        var cellCount = _width * _height;
        if (_coverage.Length < cellCount)
        {
            _coverage = new byte[cellCount];
            _isOpen = new bool[cellCount];
            _depths = new byte[cellCount];
        }

        Array.Clear(_coverage, 0, cellCount);
        Array.Clear(_isOpen, 0, cellCount);
    }

    public void Cover(int mapX, int mapY, byte bits) => _coverage[IndexOf(mapX, mapY)] |= bits;

    public byte CoverageAt(int mapX, int mapY) => _coverage[IndexOf(mapX, mapY)];

    public void SetOpen(int mapX, int mapY, bool isOpen) => _isOpen[IndexOf(mapX, mapY)] = isOpen;

    public bool IsOpen(int mapX, int mapY) => _isOpen[IndexOf(mapX, mapY)];

    /// <summary>What Measure last found for the tile: 0 on an open tile outside the areas, else one more than its shallowest open neighbour, MaximumDepth at most and wherever no edge can be known.</summary>
    public byte DepthAt(int mapX, int mapY) => _depths[IndexOf(mapX, mapY)];

    /// <summary>Finds every tile's depth inside the areas marked with bit.</summary>
    public void Measure(byte bit)
    {
        for (var index = 0; index < _width * _height; index++)
        {
            _depths[index] = _isOpen[index] && (_coverage[index] & bit) == 0 ? (byte)0 : (byte)SpriteEffectArea.MaximumDepth;
        }

        for (var depth = 1; depth < SpriteEffectArea.MaximumDepth; depth++)
        {
            for (var mapY = _region.MinY; mapY < _region.MaxYExclusive; mapY++)
            {
                for (var mapX = _region.RowMinX(mapY); mapX < _region.RowMaxXExclusive(mapY); mapX++)
                {
                    var index = IndexOf(mapX, mapY);
                    if (_isOpen[index] && _depths[index] == SpriteEffectArea.MaximumDepth && HasNeighbourAtDepth(mapX - _minX, mapY - _minY, depth - 1))
                    {
                        _depths[index] = (byte)depth;
                    }
                }
            }
        }
    }

    private bool HasNeighbourAtDepth(int column, int row, int depth)
    {
        for (var neighbourRow = Math.Max(0, row - 1); neighbourRow <= Math.Min(_height - 1, row + 1); neighbourRow++)
        {
            for (var neighbourColumn = Math.Max(0, column - 1); neighbourColumn <= Math.Min(_width - 1, column + 1); neighbourColumn++)
            {
                if (_depths[neighbourRow * _width + neighbourColumn] == depth)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private int IndexOf(int mapX, int mapY) => (mapY - _minY) * _width + mapX - _minX;
}
