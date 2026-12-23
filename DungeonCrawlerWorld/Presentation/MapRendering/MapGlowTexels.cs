using Engine.Math;
using Game.Views;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>The auras' glow around the visible grid as texels for the sprite effect to read (SpriteEffectGlow): one per tile, premultiplied, transparent where no aura reaches or the tile is off the map.</summary>
/// <remarks>
/// Covers the grid widened by OverscanFor: the overscan the row walk draws sprites from (a sprite anchored just
/// outside the grid reads the tile it stands on), and one more so filtering at the overscan's edge reads a real neighbour.
/// A tile's texel is its blended glow colour (AuraGlowBlend) times its opacity -- its power's share of FullGlowPower times the
/// auras' blended glow opacity multiplier (AuraDefinition.GlowOpacityMultiplier), at most fully opaque.
/// </remarks>
public sealed class MapGlowTexels(IMapViewQuery mapView, AuraGlowBlend glowBlend)
{
    /// <summary>The grid widened by the reach box -- the tiles anything drawn may stand on -- and one tile more all round: the area Build is given.</summary>
    public static TileOverscan OverscanFor(SpriteReachBox reach) => TileOverscan.Reaching(reach).Plus(new TileOverscan(1, 1, 1, 1));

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
        Array.Clear(_texels, 0, Width * Height);
        for (var mapY = area.MinY; mapY < area.MaxYExclusive; mapY++)
        {
            var rowStart = (mapY - area.MinY) * Width - area.MinX;
            for (var mapX = area.RowMinX(mapY); mapX < area.RowMaxXExclusive(mapY); mapX++)
            {
                _texels[rowStart + mapX] = GlowAt(mapX, mapY, mapLayer);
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
