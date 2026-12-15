using Engine.Math;
using Game.Views;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>The auras' glow around the visible grid as texels for the sprite effect to read (SpriteEffectGlow): one per tile, premultiplied, transparent where no aura reaches or the tile is off the map.</summary>
/// <remarks>
/// Covers the grid plus MarginTilesFor the reach box on every side: the overscan the row walk draws sprites from (a sprite anchored just
/// outside the grid reads the tile it stands on), and one more so filtering at the overscan's edge reads a real neighbour.
/// A tile's texel is its blended glow colour (AuraGlowBlend) times its opacity -- its power's share of FullGlowPower times the
/// auras' blended glow opacity multiplier (AuraDefinition.GlowOpacityMultiplier), at most fully opaque.
/// </remarks>
public sealed class MapGlowTexels(IMapViewQuery mapView, AuraGlowBlend glowBlend)
{
    /// <summary>How many tiles past the grid the texels reach on every side for a view whose sprites stay inside reach.</summary>
    public static int MarginTilesFor(SpriteReachBox reach) => Math.Max(Math.Max(reach.ColumnsBeside, reach.RowsAbove), reach.RowsBelow) + 1;

    /// <summary>The grid widened by MarginTilesFor on every side: the area Build is given.</summary>
    public static TileOverscan OverscanFor(SpriteReachBox reach)
    {
        var margin = MarginTilesFor(reach);
        return new TileOverscan(margin, margin, margin, margin);
    }

    /// <summary>The aura power at a tile that glows at full strength; anything more glows no brighter.</summary>
    public const int FullGlowPower = 8;

    private Color[] _texels = [];

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>The map tile of the first texel: the area's top-left.</summary>
    public Point OriginTile { get; private set; }

    /// <summary>The last Build's texels, row by row, Width by Height; longer than that when a larger grid was built before.</summary>
    public Color[] Texels => _texels;

    /// <summary>Fills the texels over the rectangle around area, transparent at a tile outside it.</summary>
    /// <param name="area">The grid widened by OverscanFor.</param>
    /// <param name="pulseSources">The pulse sources reaching area (AuraView.CopyPulseSourcesReaching).</param>
    public void Build(TileRegion area, int mapLayer, IReadOnlyList<PulseSourceReach> pulseSources)
    {
        OriginTile = new Point(area.MinX, area.MinY);
        Width = area.MaxXExclusive - area.MinX;
        Height = area.RowCount;
        if (_texels.Length < Width * Height)
        {
            _texels = new Color[Width * Height];
        }

        glowBlend.BeginPass(OriginTile.X, OriginTile.Y, Width, Height, pulseSources);
        for (var row = 0; row < Height; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                var mapX = OriginTile.X + column;
                var mapY = OriginTile.Y + row;
                _texels[row * Width + column] = area.Contains(mapX, mapY) ? GlowAt(mapX, mapY, mapLayer) : Color.Transparent;
            }
        }
    }

    /// <summary>The texel of the map tile at (mapX, mapY), which must lie in the last Build's area.</summary>
    public Color TexelAt(int mapX, int mapY) => _texels[(mapY - OriginTile.Y) * Width + mapX - OriginTile.X];

    private Color GlowAt(int mapX, int mapY, int mapLayer)
    {
        if (!mapView.IsOnMap(new Vector3Int(mapX, mapY, 0)) || !glowBlend.TryGetGlow(mapX, mapY, mapLayer, out var glowColor, out var totalPower, out var glowOpacityMultiplier))
        {
            return Color.Transparent;
        }

        var opacity = Math.Min(Math.Min(totalPower, FullGlowPower) / (float)FullGlowPower * glowOpacityMultiplier, 1f);
        return glowColor * opacity;
    }
}
