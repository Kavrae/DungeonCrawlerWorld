using Engine.Math;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>The tiles other creatures' windups will land on around the visible grid, as texels for the sprite effect to read (SpriteEffectArea): one per tile, how deep it is inside attacks that can be dodged and attacks that can't.</summary>
/// <remarks>
/// <para>
/// IMPLEMENTATION-NOTES "Aura look". Attacks of one kind share one outline, as auras of one meaning do. The first look is the
/// dodgeable attacks', the second, drawn hatched, the others'.
/// </para>
/// <para>
/// A telegraph shows every tile it lands on, seen or not, so its edge is the attack's own. No edge is drawn against a wall the
/// player knows of; one on a tile never explored gives an edge like any other tile, so nothing gives it away.
/// </para>
/// </remarks>
public sealed class MapTelegraphTexels(IMapViewQuery mapView)
{
    private const byte DodgeableBit = 1;
    private const byte UndodgeableBit = 2;

    /// <summary>How far past the grid a tile still counts for how deep the grid's own tiles are.</summary>
    private const int CollectMargin = SpriteEffectArea.MaximumDepth - 1;

    private readonly MapBuildStamp _built = new();
    private readonly MapCellBuffer _cells = new();
    private readonly MapAreaDepths _areas = new();
    private readonly TileRegion _measuredTiles = new();
    private readonly TileRegion _drawnTiles = new();
    private readonly List<(Point Tile, byte Bit)> _tiles = [];
    private Color[] _texels = [];
    private TileRegion _grid = new();
    private int _mapLayer;

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>The map tile of the first texel: one up and left of the grid's top-left, so every tile of the grid has its neighbours.</summary>
    public Point OriginTile { get; private set; }

    /// <summary>Whether any tile of the grid shows a telegraph.</summary>
    public bool HasAny { get; private set; }

    /// <summary>How many times the texels have been built, so whoever uploads them knows when to.</summary>
    public int BuildCount { get; private set; }

    /// <summary>The last build's texels, row by row, Width by Height; longer than that when a larger grid was built before. Meaningless while HasAny is false.</summary>
    public Color[] Texels => _texels;

    /// <summary>The grid's tiles that show anything, each row from its first to its last. Only while HasAny.</summary>
    public TileRegion DrawnTiles => _drawnTiles;

    /// <summary>Starts a frame showing mapLayer over grid, with no telegraph.</summary>
    public void Begin(TileRegion grid, int mapLayer)
    {
        _grid = grid;
        _mapLayer = mapLayer;
        _tiles.Clear();
    }

    /// <summary>Adds one tile a windup will land on; ignored on another layer than the one shown, or too far from the grid to matter.</summary>
    public void Add(Vector3Int tile, bool isDodgeable)
    {
        if (tile.Z == _mapLayer &&
            tile.X >= _grid.MinX - CollectMargin && tile.X < _grid.MaxXExclusive + CollectMargin &&
            tile.Y >= _grid.MinY - CollectMargin && tile.Y < _grid.MaxYExclusive + CollectMargin)
        {
            _tiles.Add((new Point(tile.X, tile.Y), isDodgeable ? DodgeableBit : UndodgeableBit));
        }
    }

    /// <summary>Rebuilds the texels from the tiles added since Begin when they, the grid or the sight have changed.</summary>
    /// <param name="key">What the camera shows, which the grid follows.</param>
    public void Update(MapImageKey key, IMapSight sight)
    {
        if (_tiles.Count == 0)
        {
            HasAny = false;
            _built.Invalidate();
            return;
        }

        var hash = new HashCode();
        hash.Add(sight.Version);
        foreach (var tile in _tiles)
        {
            hash.Add(tile);
        }

        var version = hash.ToHashCode();
        if (_built.IsCurrentFor(key, version))
        {
            return;
        }

        Build(sight);
        BuildCount++;
        _built.Record(key, version);
    }

    /// <summary>The texel of the map tile at (mapX, mapY), which must lie in the grid or beside it.</summary>
    public Color TexelAt(int mapX, int mapY) => _texels[(mapY - OriginTile.Y) * Width + mapX - OriginTile.X];

    private void Build(IMapSight sight)
    {
        MarkTiles();
        ReadOpenTiles(sight);
        FindDrawnTiles();
        if (!HasAny)
        {
            return;
        }

        OriginTile = new Point(_grid.MinX - 1, _grid.MinY - 1);
        Width = _grid.MaxXExclusive - _grid.MinX + 2;
        Height = _grid.RowCount + 2;
        if (_texels.Length < Width * Height)
        {
            _texels = new Color[Width * Height];
        }

        Array.Clear(_texels, 0, Width * Height);
        _areas.Measure(DodgeableBit);
        WriteDepths(isDodgeable: true);
        _areas.Measure(UndodgeableBit);
        WriteDepths(isDodgeable: false);
    }

    /// <summary>Covers the tiles added, over the rectangle around them and the tiles beside them.</summary>
    private void MarkTiles()
    {
        var (minX, minY, maxX, maxY) = (int.MaxValue, int.MaxValue, int.MinValue, int.MinValue);
        foreach (var (tile, _) in _tiles)
        {
            minX = Math.Min(minX, tile.X);
            minY = Math.Min(minY, tile.Y);
            maxX = Math.Max(maxX, tile.X);
            maxY = Math.Max(maxY, tile.Y);
        }

        _measuredTiles.SetRectangle(minX - 1, minY - 1, maxX + 2, maxY + 2);
        _areas.Begin(_measuredTiles);
        foreach (var (tile, bit) in _tiles)
        {
            _areas.Cover(tile.X, tile.Y, bit);
        }
    }

    /// <summary>Which tiles can give an edge: every one but a wall the player knows of.</summary>
    private void ReadOpenTiles(IMapSight sight)
    {
        mapView.CopyCells(_measuredTiles.MinX, _measuredTiles.MinY, _measuredTiles.MaxXExclusive - _measuredTiles.MinX, _measuredTiles.RowCount, _mapLayer, _cells);
        for (var mapY = _measuredTiles.MinY; mapY < _measuredTiles.MaxYExclusive; mapY++)
        {
            for (var mapX = _measuredTiles.MinX; mapX < _measuredTiles.MaxXExclusive; mapX++)
            {
                var isWall = _cells.IsOnMap(mapX, mapY) && _cells.StructureTypeIdAt(mapX, mapY) != TerrainRegistry.None;
                _areas.SetOpen(mapX, mapY, !isWall || sight.At(mapX, mapY, _mapLayer).State == MapTileSightState.Unexplored);
            }
        }
    }

    private void FindDrawnTiles()
    {
        HasAny = false;
        _drawnTiles.Reset(_grid.MinY, _grid.RowCount);
        for (var mapY = Math.Max(_grid.MinY, _measuredTiles.MinY); mapY < Math.Min(_grid.MaxYExclusive, _measuredTiles.MaxYExclusive); mapY++)
        {
            var first = int.MaxValue;
            var last = int.MinValue;
            for (var mapX = Math.Max(_grid.RowMinX(mapY), _measuredTiles.MinX); mapX < Math.Min(_grid.RowMaxXExclusive(mapY), _measuredTiles.MaxXExclusive); mapX++)
            {
                if (_areas.CoverageAt(mapX, mapY) != 0)
                {
                    first = Math.Min(first, mapX);
                    last = mapX;
                }
            }

            if (last >= first)
            {
                _drawnTiles.SetRow(mapY, first, last + 1);
                HasAny = true;
            }
        }
    }

    private void WriteDepths(bool isDodgeable)
    {
        for (var mapY = Math.Max(OriginTile.Y, _measuredTiles.MinY); mapY < Math.Min(OriginTile.Y + Height, _measuredTiles.MaxYExclusive); mapY++)
        {
            for (var mapX = Math.Max(OriginTile.X, _measuredTiles.MinX); mapX < Math.Min(OriginTile.X + Width, _measuredTiles.MaxXExclusive); mapX++)
            {
                var depth = _areas.DepthAt(mapX, mapY);
                var written = SpriteEffectArea.TexelOf(isDodgeable ? depth : 0, isDodgeable ? 0 : depth, 0, isDrawn: _areas.CoverageAt(mapX, mapY) != 0);
                ref var texel = ref _texels[(mapY - OriginTile.Y) * Width + mapX - OriginTile.X];
                texel = new Color(texel.R | written.R, texel.G | written.G, 0, written.A);
            }
        }
    }
}
