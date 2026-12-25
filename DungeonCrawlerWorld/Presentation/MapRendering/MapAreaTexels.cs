using Engine.Tiles;
using Game.Effects;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>The areas auras cover around the visible grid as texels for the sprite effect to read (SpriteEffectArea): one per tile, how many tiles deep it is inside harmful, beneficial and not-for-the-player areas.</summary>
/// <remarks>
/// <para>
/// PLAN-aura-look.md, Decisions 2, 4 and 6. Coverage is per meaning (AuraView.BearingOnPlayer), so overlapping auras that mean
/// the same share one outline. A light aura counts by its effects like any other; an aura with none marks no area, but its
/// glow is still filled in where it has one.
/// </para>
/// <para>
/// A wall, a tile off the map and a tile the player doesn't see now are never drawn on, and count as covered: no edge is drawn
/// against them, since there is no stepping out there, or no knowing.
/// </para>
/// <para>
/// Built over exactly the area MapGlowTexels covers, so the two textures share one transform, from coverage read ReadMargin tiles
/// further out, so a tile at the grid's edge knows how deep it is. Kept until the grid, the sight, the auras in view or what
/// one of them means to the player changes; a change none of those show is told (Invalidate).
/// </para>
/// </remarks>
public sealed class MapAreaTexels(IMapViewQuery mapView, AuraView auraView)
{
    private const byte HarmfulBit = 1;
    private const byte BeneficialBit = 2;
    private const byte NotForYouBit = 4;
    private const byte GlowBit = 8;
    private const int LookCount = 3;

    /// <summary>How far past the glow's area coverage is read.</summary>
    public static readonly TileOverscan ReadMargin = new(SpriteEffectArea.MaximumDepth - 1, SpriteEffectArea.MaximumDepth - 1, SpriteEffectArea.MaximumDepth - 1, SpriteEffectArea.MaximumDepth - 1);

    private readonly MapBuildStamp _built = new();
    private readonly MapCellBuffer _cells = new();
    private readonly TileVisibility _sourceSight = new();
    private readonly TileRegion _drawnTiles = new();
    private readonly List<(byte AuraId, byte Bits)> _fieldAuras = [];

    /// <summary>The bits of every aura reaching each tile of the read area, and how deep each tile is.</summary>
    private readonly MapAreaDepths _areas = new();
    private Color[] _texels = [];
    private int _readMinX;
    private int _readMinY;
    private int _readWidth;
    private int _readHeight;

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>The map tile of the first texel: the area's top-left.</summary>
    public Point OriginTile { get; private set; }

    /// <summary>Whether any tile of the grid shows an area or a glow.</summary>
    public bool HasAny { get; private set; }

    /// <summary>How many times the texels have been built, so whoever uploads them knows when to.</summary>
    public int BuildCount { get; private set; }

    /// <summary>The last build's texels, row by row, Width by Height; longer than that when a larger area was built before. Meaningless while HasAny is false.</summary>
    public Color[] Texels => _texels;

    /// <summary>The grid's tiles that show anything, each row from its first to its last. Only while HasAny.</summary>
    public TileRegion DrawnTiles => _drawnTiles;

    /// <summary>Marks the texels stale for a change nothing else shows -- the terrain itself, or a different sight.</summary>
    public void Invalidate() => _built.Invalidate();

    /// <summary>Rebuilds the texels when they are stale.</summary>
    /// <param name="key">What the camera shows, which grid, glowArea and readArea follow.</param>
    /// <param name="grid">The tiles in view.</param>
    /// <param name="glowArea">The glow's area (MapGlowTexels.OverscanFor around the grid).</param>
    /// <param name="readArea">glowArea widened by ReadMargin.</param>
    /// <param name="pulseSources">The pulse sources reaching readArea (AuraView.CopyPulseSourcesReaching).</param>
    public void Update(MapImageKey key, TileRegion grid, TileRegion glowArea, TileRegion readArea, IMapSight sight, IReadOnlyList<PulseSourceReach> pulseSources)
    {
        var version = ReadAuras(sight, pulseSources);
        if (_built.IsCurrentFor(key, version))
        {
            return;
        }

        Build(key.MapLayer, grid, glowArea, readArea, sight, pulseSources);
        BuildCount++;
        _built.Record(key, version);
    }

    /// <summary>The texel of the map tile at (mapX, mapY), which must lie in the last build's area.</summary>
    public Color TexelAt(int mapX, int mapY) => _texels[(mapY - OriginTile.Y) * Width + mapX - OriginTile.X];

    /// <summary>Which of the bits an aura meaning bearing to the player covers its tiles with; none for a light with no effects.</summary>
    private byte BitsOf(byte auraId, EffectBearing? bearing)
    {
        var bits = bearing switch
        {
            EffectBearing.Harmful => HarmfulBit,
            EffectBearing.Beneficial => BeneficialBit,
            EffectBearing.Neutral => NotForYouBit,
            _ => (byte)0,
        };
        return auraView.EmitsLightOf(auraId) ? bits : (byte)(bits | GlowBit);
    }

    /// <summary>Reads what each aura in the field means now and returns what the texels are as of: that, the field, the sight and the pulse sources that show.</summary>
    private int ReadAuras(IMapSight sight, IReadOnlyList<PulseSourceReach> pulseSources)
    {
        var hash = new HashCode();
        hash.Add(auraView.Version);
        hash.Add(sight.Version);
        _fieldAuras.Clear();
        foreach (var auraId in auraView.AuraIdsInField)
        {
            var bits = BitsOf(auraId, auraView.BearingOnPlayer(auraId));
            hash.Add(bits);
            if (bits != 0)
            {
                _fieldAuras.Add((auraId, bits));
            }
        }

        for (var sourceIndex = 0; sourceIndex < pulseSources.Count; sourceIndex++)
        {
            var source = pulseSources[sourceIndex];
            var bits = BitsOf(source.AuraId, auraView.BearingOnPlayer(source));
            if (bits != 0)
            {
                hash.Add(source);
                hash.Add(bits);
            }
        }

        return hash.ToHashCode();
    }

    private void Build(int mapLayer, TileRegion grid, TileRegion glowArea, TileRegion readArea, IMapSight sight, IReadOnlyList<PulseSourceReach> pulseSources)
    {
        _readMinX = readArea.MinX;
        _readMinY = readArea.MinY;
        _readWidth = readArea.MaxXExclusive - readArea.MinX;
        _readHeight = readArea.RowCount;
        _areas.Begin(readArea);
        var covered = CoverFromField(mapLayer, readArea);
        for (var sourceIndex = 0; sourceIndex < pulseSources.Count; sourceIndex++)
        {
            covered |= CoverFromPulse(pulseSources[sourceIndex]);
        }

        HasAny = false;
        if (covered == 0)
        {
            return;
        }

        ReadOpenTiles(mapLayer, readArea, sight);
        FindDrawnTiles(grid);
        if (!HasAny)
        {
            return;
        }

        OriginTile = new Point(glowArea.MinX, glowArea.MinY);
        Width = glowArea.MaxXExclusive - glowArea.MinX;
        Height = glowArea.RowCount;
        if (_texels.Length < Width * Height)
        {
            _texels = new Color[Width * Height];
        }

        Array.Clear(_texels, 0, Width * Height);
        for (var look = 0; look < LookCount; look++)
        {
            var bit = (byte)(1 << look);
            if ((covered & bit) != 0)
            {
                _areas.Measure(bit);
                WriteDepths(look);
            }
        }

        WriteOpenTiles();
    }

    /// <summary>Marks what the field's auras reach; returns every bit marked.</summary>
    private byte CoverFromField(int mapLayer, TileRegion readArea)
    {
        byte covered = 0;
        if (_fieldAuras.Count == 0)
        {
            return covered;
        }

        for (var mapY = readArea.MinY; mapY < readArea.MaxYExclusive; mapY++)
        {
            for (var mapX = readArea.RowMinX(mapY); mapX < readArea.RowMaxXExclusive(mapY); mapX++)
            {
                if (!auraView.AnyFieldAuraReaches(mapX, mapY, mapLayer))
                {
                    continue;
                }

                byte bits = 0;
                foreach (var (auraId, auraBits) in _fieldAuras)
                {
                    if ((bits & auraBits) != auraBits && auraView.FieldPowerAt(mapX, mapY, mapLayer, auraId) > 0)
                    {
                        bits |= auraBits;
                    }
                }

                _areas.Cover(mapX, mapY, bits);
                covered |= bits;
            }
        }

        return covered;
    }

    /// <summary>Marks what a pulse source reaches: the tiles of its diamond it can see; returns the bits marked.</summary>
    private byte CoverFromPulse(PulseSourceReach source)
    {
        var bits = BitsOf(source.AuraId, auraView.BearingOnPlayer(source));
        if (bits == 0)
        {
            return 0;
        }

        byte covered = 0;
        auraView.FillPulseSourceSight(source, _sourceSight);
        var center = source.Center;
        for (var mapY = Math.Max(_readMinY, center.Y - source.Size); mapY <= Math.Min(_readMinY + _readHeight - 1, center.Y + source.Size); mapY++)
        {
            var reach = source.Size - Math.Abs(mapY - center.Y);
            for (var mapX = Math.Max(_readMinX, center.X - reach); mapX <= Math.Min(_readMinX + _readWidth - 1, center.X + reach); mapX++)
            {
                if (_sourceSight.IsVisible(mapX, mapY, center.Z) && source.ValueAt(mapX, mapY) > 0)
                {
                    _areas.Cover(mapX, mapY, bits);
                    covered = bits;
                }
            }
        }

        return covered;
    }

    /// <summary>Which tiles may be drawn on: on the map, seen now, with no structure.</summary>
    private void ReadOpenTiles(int mapLayer, TileRegion readArea, IMapSight sight)
    {
        mapView.CopyCells(_readMinX, _readMinY, _readWidth, _readHeight, mapLayer, _cells);
        for (var mapY = readArea.MinY; mapY < readArea.MaxYExclusive; mapY++)
        {
            for (var mapX = readArea.RowMinX(mapY); mapX < readArea.RowMaxXExclusive(mapY); mapX++)
            {
                _areas.SetOpen(mapX, mapY, _cells.IsOnMap(mapX, mapY) && _cells.StructureTypeIdAt(mapX, mapY) == TerrainRegistry.None && sight.IsSeen(mapX, mapY, mapLayer));
            }
        }
    }

    private void FindDrawnTiles(TileRegion grid)
    {
        _drawnTiles.Reset(grid.MinY, grid.RowCount);
        for (var mapY = grid.MinY; mapY < grid.MaxYExclusive; mapY++)
        {
            var first = int.MaxValue;
            var last = int.MinValue;
            for (var mapX = grid.RowMinX(mapY); mapX < grid.RowMaxXExclusive(mapY); mapX++)
            {
                if (_areas.IsOpen(mapX, mapY) && _areas.CoverageAt(mapX, mapY) != 0)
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

    private void WriteDepths(int look)
    {
        for (var row = 0; row < Height; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                var depth = _areas.DepthAt(OriginTile.X + column, OriginTile.Y + row);
                ref var texel = ref _texels[row * Width + column];
                var written = SpriteEffectArea.TexelOf(look == 0 ? depth : 0, look == 1 ? depth : 0, look == 2 ? depth : 0, isDrawn: false);
                texel = new Color(texel.R | written.R, texel.G | written.G, texel.B | written.B, 0);
            }
        }
    }

    private void WriteOpenTiles()
    {
        for (var row = 0; row < Height; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                if (_areas.IsOpen(OriginTile.X + column, OriginTile.Y + row))
                {
                    _texels[row * Width + column].A = byte.MaxValue;
                }
            }
        }
    }
}
