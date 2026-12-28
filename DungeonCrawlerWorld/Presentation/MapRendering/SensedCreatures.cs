using Engine.Math;
using Game.Blueprints;
using Game.Views;

namespace Presentation.MapRendering;

/// <summary>How big what is sensed on another layer is, which with where is all that sensing it tells.</summary>
public static class SensedCreatures
{
    /// <summary>"Something large is moving above this tile.": what the Inspection window says of something of size sensed on another layer.</summary>
    /// <param name="whatAndWhere">What it is doing and where: "is moving above this tile".</param>
    public static string Describe(EntitySizeCategory size, string whatAndWhere) => size switch
    {
        EntitySizeCategory.Large => $"Something large {whatAndWhere}.",
        EntitySizeCategory.Huge => $"Something huge {whatAndWhere}.",
        _ => $"Something {whatAndWhere}.",
    };

    /// <summary>The biggest size among the occupants of tile that isSensed picks out, given sensor; false when it picks none.</summary>
    public static bool TryGetLargestSize<TSensor>(IMapViewQuery map, TSensor sensor, Vector3Int tile, Func<TSensor, int, bool> isSensed, out EntitySizeCategory largest)
    {
        largest = EntitySizeCategory.Tiny;
        var found = false;
        foreach (var entityId in map.GetOccupants(tile))
        {
            if (!isSensed(sensor, entityId) || !map.TryGetOccupant(entityId, out var occupant))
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
