using Engine.Math;
using Game.Blueprints;
using Game.Modules.Core.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>What a flyer makes out of creatures on Ground below, small and blurred: the one rule for where, read by the map and the Inspection window, and how small and how blurred.</summary>
/// <remarks>PLAN-map-layer-interaction.md, Decision 1. Only Ground is seen so, and only from Flying; which creatures are is the sight's to say (IMapSight.MakesOutBelow).</remarks>
public static class BirdsEyeView
{
    /// <summary>How large a creature is drawn, as a fraction of its size on its own layer.</summary>
    public const float Scale = 0.6f;

    /// <summary>How far each point is blurred, as a fraction of a tile's width on screen.</summary>
    private const float BlurRadiusInTiles = 0.05f;

    private const int MinimumBlurRadiusPixels = 2;
    private const int MaximumBlurRadiusPixels = 15;

    /// <summary>Whether mapLayer is one that Ground's creatures are made out from, for a viewer who makes out anything below at all.</summary>
    public static bool IsShownOn(IMapSight sight, int mapLayer) => mapLayer == (int)MapLayer.Flying && sight.MakesOutGroundFromAbove;

    /// <summary>The biggest size among the creatures sight makes out under (x, y) of mapLayer; false when there is none.</summary>
    public static bool TryGetLargestSize(IMapViewQuery map, IMapSight sight, int x, int y, int mapLayer, out EntitySizeCategory largest)
    {
        largest = EntitySizeCategory.Tiny;
        return IsShownOn(sight, mapLayer) &&
            SensedCreatures.TryGetLargestSize(map, sight, new Vector3Int(x, y, (int)MapLayer.Ground), static (sight, entityId) => sight.MakesOutBelow(entityId), out largest);
    }

    /// <summary>What the Inspection window says of a tile something of size is made out under.</summary>
    public static string DescriptionFor(EntitySizeCategory size) => size switch
    {
        EntitySizeCategory.Large => "Something large is on the ground below this tile.",
        EntitySizeCategory.Huge => "Something huge is on the ground below this tile.",
        _ => "Something is on the ground below this tile.",
    };

    /// <summary>An area drawn for footprint, shrunk toward the point it stands on, so its feet stay where they are.</summary>
    public static (Vector2 TopLeft, Vector2 Size) Shrunk(Vector2 topLeft, Vector2 size, TileFootprintScreen footprint) =>
        (footprint.GroundAnchor + (topLeft - footprint.GroundAnchor) * Scale, size * Scale);

    public static byte BlurRadiusPixels(TileFootprintScreen footprint) =>
        (byte)Math.Clamp((int)MathF.Round(footprint.TileScreenSize.X * BlurRadiusInTiles), MinimumBlurRadiusPixels, MaximumBlurRadiusPixels);
}
