using Engine.Math;
using Game.Blueprints;
using Game.Modules.Core.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>What someone Underground feels of creatures moving on Ground overhead, as rings spreading from each like sound: the one rule for where, read by the map and the Inspection window, and the rings' look.</summary>
/// <remarks>PLAN-map-layer-interaction.md, Decision 1. Only Ground is felt, and only from Underground; which creatures are is the sight's to say (IMapSight.FeelsAbove).</remarks>
public static class Tremors
{
    /// <summary>How wide the rings spread, in widths of the creature's footprint.</summary>
    private const float SpreadInFootprints = 2f;

    /// <summary>The rings' height as a fraction of their width: a circle on the ground seen from above at an angle, as MapGroundRing's.</summary>
    private const float HeightToWidth = 0.5f;

    public static Color RingColor { get; } = new Color(190, 225, 255) * 0.8f;

    /// <summary>Whether mapLayer is one that what moves over it is felt from, for a viewer who feels anything above at all.</summary>
    public static bool AreShownOn(IMapSight sight, int mapLayer) => mapLayer == (int)MapLayer.UnderGround && sight.FeelsAboveUnderground;

    /// <summary>The biggest size among the creatures sight feels over (x, y) of mapLayer; false when there is none.</summary>
    public static bool TryGetLargestSize(IMapViewQuery map, IMapSight sight, int x, int y, int mapLayer, out EntitySizeCategory largest)
    {
        largest = EntitySizeCategory.Tiny;
        return AreShownOn(sight, mapLayer) &&
            SensedCreatures.TryGetLargestSize(map, sight, new Vector3Int(x, y, (int)MapLayer.Ground), static (sight, entityId) => sight.FeelsAbove(entityId), out largest);
    }

    /// <summary>What the Inspection window says of a tile something of size is felt over.</summary>
    public static string DescriptionFor(EntitySizeCategory size) => size switch
    {
        EntitySizeCategory.Large => "Something large is moving above this tile.",
        EntitySizeCategory.Huge => "Something huge is moving above this tile.",
        _ => "Something is moving above this tile.",
    };

    /// <summary>The box the rings of a creature drawn on footprint fill, flat on the ground around its middle.</summary>
    public static Rectangle RingsAround(TileFootprintScreen footprint)
    {
        var width = footprint.Size.X * SpreadInFootprints;
        var size = new Vector2(width, width * HeightToWidth);
        var topLeft = footprint.TopLeft + (footprint.Size - size) / 2f;
        return new Rectangle((int)MathF.Round(topLeft.X), (int)MathF.Round(topLeft.Y), (int)size.X, (int)size.Y);
    }

    /// <summary>Where in the cycle entityId's rings are against the others', 0 to 1, so a crowd doesn't pulse as one.</summary>
    public static float PhaseOffsetOf(int entityId) => (float)(unchecked((uint)entityId * 2654435769u) / 4294967296.0);
}
