using Engine.Math;
using Game.Blueprints;
using Game.Modules.Core.Components;
using Game.Views;

namespace Presentation.MapRendering;

/// <summary>The one rule for which Ground tiles are broken up by something moving under them, read by the map and the Inspection window.</summary>
/// <remarks>PLAN-map-layer-interaction.md, Decision 1. Only Underground churns, and only Ground over it; which creatures the viewer can feel there is the sight's to say (IMapSight.FeelsBelow).</remarks>
public static class ChurnedGround
{
    /// <summary>Whether mapLayer is one whose floor what is under it breaks up, for a viewer who feels anything below at all.</summary>
    public static bool IsShownOn(IMapSight sight, int mapLayer) => mapLayer == (int)MapLayer.Ground && sight.FeelsBelowGround;

    /// <summary>The biggest size among the creatures sight feels under (x, y) of mapLayer; false when there is none.</summary>
    public static bool TryGetLargestSize(IMapViewQuery map, IMapSight sight, int x, int y, int mapLayer, out EntitySizeCategory largest)
    {
        largest = EntitySizeCategory.Tiny;
        return IsShownOn(sight, mapLayer) &&
            SensedCreatures.TryGetLargestSize(map, sight, new Vector3Int(x, y, (int)MapLayer.UnderGround), static (sight, entityId) => sight.FeelsBelow(entityId), out largest);
    }

    /// <summary>What the Inspection window says of ground churned by something of size.</summary>
    public static string DescriptionFor(EntitySizeCategory size) => size switch
    {
        EntitySizeCategory.Large => "Something large is moving under this tile.",
        EntitySizeCategory.Huge => "Something huge is moving under this tile.",
        _ => "Something is moving under this tile.",
    };
}
