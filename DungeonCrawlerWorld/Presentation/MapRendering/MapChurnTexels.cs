using Engine.Math;
using Game.Modules.Core.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>How churned each Ground tile around the visible grid is as texels for the sprite effect to read (SpriteEffectChurn): one per tile, opaque over a creature felt underneath.</summary>
/// <remarks>
/// A creature mid-step (MapEntityMotion) is shared between the tiles it is over, so its patch slides with it. A share counts
/// for SlideStrength times itself, up to whole, so a patch half way between two tiles, whose texels the effect filters
/// between and cuts at half, doesn't vanish there.
/// </remarks>
public sealed class MapChurnTexels(IMapViewQuery mapView, MapEntityMotion motion)
{
    private const float SlideStrength = 1.5f;

    /// <summary>What the effect cuts at: a filtered read of less shows nothing.</summary>
    private const float VisibleStrength = 0.5f;

    private float[] _coverage = [];
    private Color[] _texels = [];
    private Color[] _previousTexels = [];

    public int Width { get; private set; }

    public int Height { get; private set; }

    /// <summary>The map tile of the first texel: the area's top-left.</summary>
    public Point OriginTile { get; private set; }

    /// <summary>Whether the last Build found anything.</summary>
    public bool HasAny { get; private set; }

    /// <summary>Whether the last Build's texels or size differ from the one before.</summary>
    public bool HasChanged { get; private set; }

    /// <summary>The last Build's texels, row by row, Width by Height; longer than that when a larger grid was built before.</summary>
    public Color[] Texels => _texels;

    /// <summary>Fills the texels over the rectangle around area for a view of mapLayer through sight.</summary>
    /// <param name="area">The grid widened by MapGlowTexels.OverscanFor, whose transform the effect reads both by.</param>
    public void Build(TileRegion area, int mapLayer, IMapSight sight)
    {
        HasAny = false;
        if (!ChurnedGround.IsShownOn(sight, mapLayer))
        {
            return;
        }

        var width = area.MaxXExclusive - area.MinX;
        var isResized = width != Width || area.RowCount != Height;
        OriginTile = new Point(area.MinX, area.MinY);
        Width = width;
        Height = area.RowCount;
        var texelCount = Width * Height;
        if (_texels.Length < texelCount)
        {
            _coverage = new float[texelCount];
            _texels = new Color[texelCount];
            _previousTexels = new Color[texelCount];
        }

        Array.Clear(_coverage, 0, texelCount);
        foreach (var cell in mapView.GetOccupiedCellsIn(area.MinX, area.MinY, area.MaxXExclusive, area.MaxYExclusive, (int)MapLayer.UnderGround))
        {
            foreach (var entityId in cell.Occupants)
            {
                if (sight.FeelsBelow(entityId) && mapView.TryGetOccupant(entityId, out var occupant))
                {
                    HasAny = true;
                    Cover(new Vector2(cell.Position.X, cell.Position.Y) + motion.OffsetOf(entityId, occupant.Position));
                }
            }
        }

        if (!HasAny)
        {
            return;
        }

        (_texels, _previousTexels) = (_previousTexels, _texels);
        for (var index = 0; index < texelCount; index++)
        {
            _texels[index] = Color.White * Math.Min(1f, _coverage[index] * SlideStrength);
        }

        HasChanged = isResized || !_texels.AsSpan(0, texelCount).SequenceEqual(_previousTexels.AsSpan(0, texelCount));
    }

    /// <summary>Whether any of the churned patches shows on the map tile at (mapX, mapY): it is churned itself, or a corner of it lies between tiles that are.</summary>
    public bool ShowsOn(int mapX, int mapY)
    {
        if (!HasAny)
        {
            return false;
        }

        if (StrengthAt(mapX, mapY) > 0f)
        {
            return true;
        }

        for (var down = -1; down <= 1; down += 2)
        {
            for (var across = -1; across <= 1; across += 2)
            {
                if ((StrengthAt(mapX + across, mapY) + StrengthAt(mapX, mapY + down) + StrengthAt(mapX + across, mapY + down)) / 4f > VisibleStrength)
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>How churned the map tile at (mapX, mapY) is, 0 to 1; 0 outside the last Build's area.</summary>
    public float StrengthAt(int mapX, int mapY)
    {
        var column = mapX - OriginTile.X;
        var row = mapY - OriginTile.Y;
        return HasAny && column >= 0 && row >= 0 && column < Width && row < Height ? _texels[row * Width + column].A / 255f : 0f;
    }

    /// <summary>Shares one tile of a creature, its top-left corner drawn at topLeft, between the tiles it is over.</summary>
    private void Cover(Vector2 topLeft)
    {
        var left = (int)MathF.Floor(topLeft.X);
        var top = (int)MathF.Floor(topLeft.Y);
        var right = topLeft.X - left;
        var bottom = topLeft.Y - top;
        AddCoverage(left, top, (1f - right) * (1f - bottom));
        AddCoverage(left + 1, top, right * (1f - bottom));
        AddCoverage(left, top + 1, (1f - right) * bottom);
        AddCoverage(left + 1, top + 1, right * bottom);
    }

    private void AddCoverage(int mapX, int mapY, float share)
    {
        var column = mapX - OriginTile.X;
        var row = mapY - OriginTile.Y;
        if (share > 0f && column >= 0 && row >= 0 && column < Width && row < Height)
        {
            _coverage[row * Width + column] += share;
        }
    }
}
