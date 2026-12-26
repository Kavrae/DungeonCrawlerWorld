using Engine.Math;
using Game.Views;
using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>The light over the glow's area as texels for the sprite effect to read (SpriteEffectGlow.LightTexture): one per tile, what the map's draws are multiplied by.</summary>
/// <remarks>
/// <para>
/// IMPLEMENTATION-NOTES "Field of view and darkness". A seen tile's texel is opaque: its brightness, from MinimumSeenBrightness
/// at the least light that lets it be seen up to full, tinted toward the light's colour by LightTintStrength, up to SaturatedLightTintStrength for a fully saturated one. A remembered
/// tile's is the fixed RememberedBrightness grey with no alpha, so the effect greys its colours too and memory never reads as
/// dim light. An unexplored tile, a tile off the map and a tile outside the area are black and clear.
/// </para>
/// <para>Built over exactly the area MapGlowTexels covers, so the two textures share one transform.</para>
/// </remarks>
public sealed class MapLightTexels(IMapViewQuery mapView)
{
    /// <summary>How bright a tile lit only just enough to be seen is drawn, so the dimmest seen tile still reads.</summary>
    public const float MinimumSeenBrightness = 0.35f;

    /// <summary>How bright a remembered tile is drawn, greyed.</summary>
    public const float RememberedBrightness = 0.22f;

    /// <summary>How far a seen tile's light leans from white toward its sources' colour when that colour is barely saturated.</summary>
    public const float LightTintStrength = 0.5f;

    /// <summary>How far it leans toward a fully saturated colour (lava's orange): the lean grows from LightTintStrength with the square of the colour's saturation, so a strongly coloured light keeps its colour and a pale one stays gentle.</summary>
    public const float SaturatedLightTintStrength = 0.9f;

    private Color[] _texels = [];

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>The map tile of the first texel: the area's top-left.</summary>
    public Point OriginTile { get; private set; }

    /// <summary>The last Build's texels, row by row, Width by Height; longer than that when a larger area was built before.</summary>
    public Color[] Texels => _texels;

    /// <summary>Fills the texels over the rectangle around area from sight.</summary>
    /// <param name="area">The glow's area (MapGlowTexels.OverscanFor around the grid).</param>
    public void Build(TileRegion area, int mapLayer, IMapSight sight)
    {
        OriginTile = new Point(area.MinX, area.MinY);
        Width = area.MaxXExclusive - area.MinX;
        Height = area.RowCount;
        if (_texels.Length < Width * Height)
        {
            _texels = new Color[Width * Height];
        }

        Array.Clear(_texels, 0, Width * Height);
        var seenLightLevel = sight.SeenLightLevel;
        for (var mapY = area.MinY; mapY < area.MaxYExclusive; mapY++)
        {
            var rowStart = (mapY - area.MinY) * Width - area.MinX;
            for (var mapX = area.RowMinX(mapY); mapX < area.RowMaxXExclusive(mapY); mapX++)
            {
                if (mapView.IsOnMap(new Vector3Int(mapX, mapY, mapLayer)))
                {
                    _texels[rowStart + mapX] = TexelOf(sight.At(mapX, mapY, mapLayer), seenLightLevel);
                }
            }
        }
    }

    /// <summary>The texel of the map tile at (mapX, mapY), which must lie in the last Build's area.</summary>
    public Color TexelAt(int mapX, int mapY) => _texels[(mapY - OriginTile.Y) * Width + mapX - OriginTile.X];

    /// <summary>How far a tile's light leans toward color: from LightTintStrength, by the square of its saturation, to SaturatedLightTintStrength.</summary>
    public static float TintStrengthOf(Color color)
    {
        var maximum = Math.Max(color.R, Math.Max(color.G, color.B));
        var saturation = maximum == 0 ? 0f : (maximum - Math.Min(color.R, Math.Min(color.G, color.B))) / (float)maximum;
        return LightTintStrength + ((SaturatedLightTintStrength - LightTintStrength) * saturation * saturation);
    }

    /// <summary>The texel a tile's sight and light give, a seen tile's brightness scaled from seenLightLevel (IMapSight.SeenLightLevel) up to full.</summary>
    public static Color TexelOf(MapTileSight sight, float seenLightLevel)
    {
        switch (sight.State)
        {
            case MapTileSightState.Seen:
                var brightness = MinimumSeenBrightness + ((1f - MinimumSeenBrightness) * Math.Clamp((sight.Level - seenLightLevel) / (1f - seenLightLevel), 0f, 1f));
                var tint = sight.LightColor == Color.Black ? Color.White : Color.Lerp(Color.White, sight.LightColor, TintStrengthOf(sight.LightColor));
                var light = tint.ToVector3() * brightness;
                return new Color(light.X, light.Y, light.Z, 1f);
            case MapTileSightState.Remembered:
                return new Color(RememberedBrightness, RememberedBrightness, RememberedBrightness, 0f);
            default:
                return Color.Transparent;
        }
    }
}
