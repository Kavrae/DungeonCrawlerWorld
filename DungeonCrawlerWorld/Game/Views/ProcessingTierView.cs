using Engine.Math;
using Engine.Tiles;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.World;

namespace Game.Views;

/// <summary>How a neighborhood is processed outside the Local square.</summary>
/// <param name="Tier">Null before there is a reference position.</param>
/// <param name="IsChangingTier">Whether some of its entities may still hold the tier it had before.</param>
public readonly record struct NeighborhoodTierState(ProcessingTierLevel? Tier, bool IsSimulated, bool IsLoaded, bool IsChangingTier);

/// <summary>Where the processing tiers start and end on the map, for everything outside Game.</summary>
/// <remarks>Tiers are measured to an entity's top-left tile, so a larger creature can overlap an area and still be outside it.</remarks>
public sealed class ProcessingTierView(ProcessingTierResolver processingTierResolver, IMapQuery mapQuery)
{
    /// <summary>The tile tiers are measured from: the player's, or their last one while they are off the map; null before there is one.</summary>
    public Vector3Int? ReferencePosition => processingTierResolver.ReferencePosition;

    /// <summary>The tiles an entity becomes Local on.</summary>
    public MapBounds? LocalArea => SquareAroundReference(ProcessingTierResolver.LocalRadiusTiles);

    /// <summary>The tiles an entity that is already Local stays Local on.</summary>
    public MapBounds? LocalExitArea => SquareAroundReference(ProcessingTierResolver.LocalExitRadiusTiles);

    public NeighborhoodTierState NeighborhoodStateOf(int cellX, int cellY)
    {
        var tier = processingTierResolver.NeighborhoodTierOf(cellX, cellY);
        return new NeighborhoodTierState(
            tier,
            IsSimulated: tier is { } knownTier && ProcessingTierQuery.IsSimulatedTier(knownTier),
            IsLoaded: mapQuery.IsNeighborhoodLoaded(cellX, cellY),
            IsChangingTier: processingTierResolver.Transitions.IsWaiting(cellX, cellY));
    }

    private MapBounds? SquareAroundReference(int radiusTiles) =>
        processingTierResolver.ReferencePosition is { } reference
            ? new MapBounds(reference.X - radiusTiles, reference.Y - radiusTiles, reference.X + radiusTiles + 1, reference.Y + radiusTiles + 1, mapQuery.Bounds.Depth)
            : null;
}
