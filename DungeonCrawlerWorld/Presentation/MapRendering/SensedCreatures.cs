using Engine.Math;
using Game.Blueprints;
using Game.Views;

namespace Presentation.MapRendering;

/// <summary>How big what is sensed on another layer is, which with where is all that sensing it tells.</summary>
public static class SensedCreatures
{
    /// <summary>The biggest size among the occupants of tile that isSensed says sight senses; false when it senses none.</summary>
    public static bool TryGetLargestSize(IMapViewQuery map, IMapSight sight, Vector3Int tile, Func<IMapSight, int, bool> isSensed, out EntitySizeCategory largest)
    {
        largest = EntitySizeCategory.Tiny;
        var found = false;
        foreach (var entityId in map.GetOccupants(tile))
        {
            if (!isSensed(sight, entityId) || !map.TryGetOccupant(entityId, out var occupant))
            {
                continue;
            }

            var size = EntitySizeCategories.Of(occupant.Size, occupant.Kind);
            if (!found || size > largest)
            {
                largest = size;
                found = true;
            }
        }

        return found;
    }
}
