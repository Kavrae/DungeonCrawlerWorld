using Game.Terrain;

namespace Game.Effects.Entries;

/// <summary>Turns the floor at context.TargetLocation into the terrain TerrainId names.</summary>
/// <remarks>
/// Placed on each tile an activation resolves to (EffectPlacement.OnEachTile), whoever stands there. Goes through
/// World.SetTerrain, the announced path, so terrain contact and the aura field follow the change. A tile holding a
/// structure (a wall) is left alone -- only floor changes -- and so is one with no floor (a Flying layer), one off the
/// map, and an application with no TargetLocation (an aura's tick, a terrain contact). A disabled terrain lays its
/// replacement (TerrainRegistry follows redirects). The build fails content naming a terrain no layer holds
/// (TerrainReferenceValidation).
/// </remarks>
/// <param name="TerrainId">The Guid of a record of the Terrain table, e.g. BuiltInTerrainIds.Lava.</param>
public sealed record TerrainChange(Guid TerrainId) : IEffectEntry
{
    public EffectBearing Bearing => EffectBearing.Neutral;

    public IEnumerable<Guid> ReferencedTerrain => [TerrainId];

    /// <summary>Where every TerrainChange lands, known before one is decoded.</summary>
    public const EffectPlacement PlacedAs = EffectPlacement.OnEachTile;

    public EffectPlacement Placement => PlacedAs;

    public EffectOutcome Apply(in EffectContext context)
    {
        var world = context.Services.World;
        if (context.TargetLocation is not { } location ||
            !world.IsOnMap(location) ||
            !world.Map.GetStructure(location).IsEmpty ||
            World.Map.TerrainLayerFor(location.Z) is not { } terrainLayer ||
            !world.Terrain.TryGetId(TerrainId, out var terrainTypeId))
        {
            return EffectOutcome.NoEffect;
        }

        var terrain = new TerrainCell(terrainTypeId);
        if (world.Map.GetTerrain(location.X, location.Y, terrainLayer) == terrain)
        {
            return EffectOutcome.NoEffect;
        }

        world.SetTerrain(location.X, location.Y, terrainLayer, terrain);
        return EffectOutcome.Applied;
    }
}
