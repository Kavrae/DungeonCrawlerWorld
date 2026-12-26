using System.Runtime.InteropServices;
using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Actions.Activators;
using Game.Modules.Core;
using Game.Modules.Core.Components;
using Game.Modules.Death.Components;
using Game.Modules.Sight;
using Game.World;

namespace Game.Modules.Actions;

/// <summary>Turns what a caster aimed at (TargetSelection) into the tiles an activation lands on -- the one function behind activations, windups, NPCs, Presentation's preview and the windup telegraph, so what is drawn is what lands.</summary>
/// <remarks>
/// <para>
/// Select builds a selection when an activation is confirmed: the effective range and area (a
/// spell's scaled by the caster's Intelligence, SpellScalingEffects), and in Target mode the entity
/// marked on the aimed tile -- a Blocking one, else a Tiny one (picked by a roll seeded from the tile
/// and frame, so the same input picks the same one), else a Phasing one. Dead entities, and ones
/// that aren't simulated, are never marked or met by a path. The player's aim marks only an entity
/// the player can see (IEntitySight: the player's PlayerSight); a path still meets what it can't, except in what the player's
/// aim is shown with (pathsMeetOnlyWhatIsSeen). With nothing to mark, a
/// Target selection resolves as Ground.
/// </para>
/// <para>
/// Resolve lands it: on the marked entity's current tile (the footprint tile that was aimed at), or
/// the aimed tile once it has been destroyed, or the caster's own for a Self shape anchored on the caster; clamped, for a
/// shape anchored where its path ends whose target has moved outside the range band, to the nearest tile in the band on the
/// line toward it. A dead marked entity is still there, so its corpse's tile is where it lands. An
/// activation whose spec is GroundOnly ignores any mark.
/// </para>
/// <para>
/// The aimed tile's map layer is where it lands. On another layer than the caster's (TargetingSpec.CrossLayers, and a sense
/// of it: LayerAimRefusalOf), the caster is treated as standing at the same X and Y there: ranges, path and shape are laid
/// out on that layer, past the walls of both (AimWalls), and the path meets only who is on it. Whoever is marked there is
/// one the caster senses (LayerSenses) rather than sees. A marked entity that has moved to a layer out of reach by the time
/// it lands is lost, as a destroyed one is.
/// </para>
/// </remarks>
/// <param name="pathsMeetOnlyWhatIsSeen">Whether a traced path passes through an entity its caster can't see or sense, so a preview never gives one away. False for anything that lands.</param>
public sealed class TargetResolution(
    IMapQuery map,
    ISightBlockers walls,
    DirectComponentPool<TransformComponent> transforms,
    EntityKeys entityKeys,
    PackedComponentPool<DeadComponent> deadEntities,
    MultiComponentPool<NonBlockingComponent> nonBlocking,
    PackedComponentPool<AbilityScoresComponent> abilityScores,
    SimulationScope simulation,
    IEntitySight sight,
    LayerSenses layerSenses,
    bool pathsMeetOnlyWhatIsSeen = false) : IPathOccupants
{
    private readonly AimWalls _aimWalls = new(walls);

    private const int MarkingCandidateBufferLength = 16;

    /// <summary>The tiles the last traced path passed through; ResolvedTargets.PathTiles hands it out until the next Resolve.</summary>
    private readonly List<Vector3Int> _pathTiles = [];

    /// <summary>The entities the last traced path met, in order; ResolvedTargets.PathHitEntityIds hands it out until the next Resolve.</summary>
    private readonly List<int> _pathHitEntityIds = [];

    private readonly List<Vector3Int> _wouldLandTiles = [];

    /// <summary>CanReachAim's reachable tiles; the second is only filled because ResolveReachable fills both.</summary>
    private readonly List<Vector3Int> _reachableAimTiles = [];

    private readonly List<Vector3Int> _reachableHitTiles = [];

    /// <summary>NearestTargetableTile's candidates.</summary>
    private readonly List<Vector3Int> _nearestTargetableCandidates = [];

    /// <summary>The caster of the path being traced, which never meets itself (IPathOccupants.EntityMetAt).</summary>
    private int _pathCasterEntityId = -1;

    /// <summary>The walls' ISightBlockers.Version -- in a game, World.SightVersion, which also counts neighborhoods loading and unloading. Besides its arguments, ResolveReachable reads only the walls and the map's edge, so its tiles can be kept until this or the arguments change.</summary>
    public int SightVersion => walls.Version;

    /// <summary>The caster's targeting for activator as it applies now: a spell's range and area scaled by the caster's Intelligence (SpellScalingEffects), anything else's as declared.</summary>
    public TargetingSpec EffectiveSpec(int casterEntityId, IActionActivator activator)
    {
        if (!SpellScalingEffects.Applies(activator))
        {
            return activator.Targeting;
        }

        return SpellScalingEffects.ScaleTargeting(activator.Targeting, SpellScalingEffects.MultiplierFor(abilityScores, casterEntityId));
    }

    /// <summary>The selection for casterEntityId activating activator at aimedTile in mode, marking whoever stands there that the caster can see (IEntitySight) if Target mode applies.</summary>
    /// <param name="now">Seeds the pick among several Tiny entities on the tile.</param>
    /// <param name="pointedAtEntityId">The entity the caster pointed at, marked before any other on the tile when it may be marked and stands on aimedTile; null when only a tile was aimed at.</param>
    /// <param name="excludesCaster">Leaves casterEntityId itself out, as TargetingSpec.NeverMarksUser does: for a tile a search for others chose.</param>
    public TargetSelection Select(int casterEntityId, IActionActivator activator, TargetingMode mode, Vector3Int aimedTile, long now, int? pointedAtEntityId = null, bool excludesCaster = false)
    {
        var spec = EffectiveSpec(casterEntityId, activator);
        if (mode == TargetingMode.Ground || spec.Modes == TargetingModes.GroundOnly)
        {
            return TargetSelection.Ground(aimedTile, spec);
        }

        if (spec.IsSelfOnly)
        {
            return Mark(spec, aimedTile, casterEntityId);
        }

        excludesCaster |= spec.NeverMarksUser;
        var pickedEntityId = pointedAtEntityId is { } pointedAt && StandsOn(pointedAt, aimedTile) && IsMarkable(casterEntityId, pointedAt, excludesCaster)
            ? pointedAt
            : PickMarked(casterEntityId, aimedTile, now, excludesCaster);
        return pickedEntityId is { } markedEntityId
            ? Mark(spec, aimedTile, markedEntityId)
            : new TargetSelection(TargetingMode.Target, aimedTile, EntityKey.None, default, TargetSelection.ClampToUShort(spec.MaximumRange), TargetSelection.ClampToUShort(spec.AreaSize));
    }

    /// <summary>A Target selection marking targetEntityId where it stands -- an NPC's choice, or a potion used on oneself. Ground at its tile when activator offers no Target mode, or never marks its user and targetEntityId is that user.</summary>
    public TargetSelection SelectEntity(int casterEntityId, IActionActivator activator, int targetEntityId)
    {
        var spec = EffectiveSpec(casterEntityId, activator);
        var position = transforms.TryGetReadonly(targetEntityId, out var transform) ? transform.Position : default;

        return spec.Modes == TargetingModes.GroundOnly || (spec.NeverMarksUser && targetEntityId == casterEntityId)
            ? TargetSelection.Ground(position, spec)
            : Mark(spec, position, targetEntityId);
    }

    /// <summary>Fills tiles with where selection lands for casterEntityId under spec's shape, metric and modes (its range and area are the selection's), and says what it centred on and reached.</summary>
    /// <remarks>tiles is cleared first. For a MarkedOnly activation it holds the one tile the marked entity was reached on, for drawing; what is affected is MarkedEntityId alone.</remarks>
    public ResolvedTargets Resolve(int casterEntityId, TargetingSpec spec, TargetSelection selection, List<Vector3Int> tiles)
    {
        tiles.Clear();
        if (!transforms.TryGetReadonly(casterEntityId, out var casterTransform))
        {
            return new ResolvedTargets(selection.AimedTile, null, false);
        }

        var centre = selection.AimedTile;
        int? markedEntityId = null;
        var reachedMarked = false;
        var casterLayer = casterTransform.Position.Z;

        if (spec.Modes != TargetingModes.GroundOnly && selection.HasMarkedEntity && TryLocateMarked(selection, out var markedId, out var markedTile) &&
            spec.ReachesLayer(casterLayer, markedTile.Z))
        {
            markedEntityId = markedId;
            centre = ClampToRangeBand(casterTransform.Position with { Z = markedTile.Z }, casterTransform.Size, markedTile, spec, RangesOf(spec, selection));
            reachedMarked = centre == markedTile;
        }

        if (spec.Anchor == TargetAnchor.Caster)
        {
            centre = centre with { Z = casterLayer };
        }

        if (spec.IsSelfOnly)
        {
            centre = casterTransform.Position;
            reachedMarked = markedEntityId is not null;
        }

        if (!spec.ReachesLayer(casterLayer, centre.Z))
        {
            return new ResolvedTargets(centre, null, MarkedOnly: false);
        }

        var origin = casterTransform.Position with { Z = centre.Z };
        var lineOfSight = LineOfSightOf(spec, casterLayer, centre.Z);

        if (markedEntityId is not null && spec.TargetModeAffects == TargetModeAffects.MarkedOnly)
        {
            tiles.Add(centre);
            return new ResolvedTargets(centre, reachedMarked ? markedEntityId : null, MarkedOnly: true);
        }

        var ranges = RangesOf(spec, selection);
        if (spec.Path == TargetPath.Placed)
        {
            TargetShapeResolver.Resolve(spec.Shape, spec.Anchor, origin, casterTransform.Size, centre, ranges, map.Bounds, tiles, lineOfSight);
            return new ResolvedTargets(centre, markedEntityId, MarkedOnly: false);
        }

        _pathCasterEntityId = casterEntityId;
        var request = new TargetPathRequest(spec.Path, spec.PathEnd, spec.ProjectileHitCount, spec.PathWalls, spec.WallBounceCount, origin, casterTransform.Size, centre, ranges, IsFromAnotherLayer: casterLayer != centre.Z);
        if (!TargetShapeResolver.TryResolveAlongPath(spec.Shape, spec.Anchor, in request, map.Bounds, this, _pathTiles, _pathHitEntityIds, tiles, out var trace, lineOfSight))
        {
            return new ResolvedTargets(centre, null, MarkedOnly: false);
        }

        var pathReachedMarked = markedEntityId is { } marked && (trace.EndTile == centre || _pathHitEntityIds.Contains(marked));
        return new ResolvedTargets(spec.Anchor == TargetAnchor.PathEnd ? trace.EndTile : centre, pathReachedMarked ? markedEntityId : null, MarkedOnly: false)
        {
            PathHitEntityIds = _pathHitEntityIds,
            PathTiles = _pathTiles,
        };
    }

    /// <summary>Whether selection would land on anything if casterEntityId used spec from where it stands now: false when Resolve reaches no tile, or misses the one entity a MarkedOnly activation affects.</summary>
    public bool WouldLand(int casterEntityId, TargetingSpec spec, TargetSelection selection)
    {
        var resolved = Resolve(casterEntityId, spec, selection, _wouldLandTiles);
        return _wouldLandTiles.Count > 0 && (!resolved.MarkedOnly || resolved.MarkedEntityId is not null);
    }

    /// <inheritdoc cref="IPathOccupants.EntityMetAt"/>
    /// <remarks>A living, simulated Blocking entity other than the caster whose path is being traced. Tiny and Phasing entities are too hard to hit with a projectile: an area is how to reach them.</remarks>
    int IPathOccupants.EntityMetAt(Vector3Int tile)
    {
        var entityId = map.GetEntityIdAt(tile);
        if (entityId == -1 || entityId == _pathCasterEntityId)
        {
            return -1;
        }

        var isMet = pathsMeetOnlyWhatIsSeen ? IsMarkable(_pathCasterEntityId, entityId, excludesViewer: false) : IsLivingAndSimulated(entityId);
        return isMet ? entityId : -1;
    }

    /// <summary>Whether entityId can be marked or met by a path: alive, and simulated, since no activation reaches across the simulated/frozen seam (ActivationEffectResolver).</summary>
    /// <remarks>Simulation is asked first: a frozen creature may be an unbuilt skeleton, whose pools the simulation never reads.</remarks>
    private bool IsLivingAndSimulated(int entityId) => simulation.IsSimulated(entityId) && !deadEntities.Has(entityId);

    /// <summary>Whether Target mode may mark entityId for viewerEntityId: living and simulated, and seen by viewerEntityId (IEntitySight) or, on another map layer, sensed (LayerSenses).</summary>
    /// <param name="excludesViewer">Leaves viewerEntityId itself out (TargetingSpec.NeverMarksUser).</param>
    private bool IsMarkable(int viewerEntityId, int entityId, bool excludesViewer) =>
        !(excludesViewer && entityId == viewerEntityId) &&
        IsLivingAndSimulated(entityId) && (AreOnOneLayer(viewerEntityId, entityId) ? sight.Sees(viewerEntityId, entityId) : layerSenses.Senses(viewerEntityId, entityId));

    private bool AreOnOneLayer(int entityId, int otherEntityId) =>
        !transforms.TryGetReadonly(entityId, out var transform) || !transforms.TryGetReadonly(otherEntityId, out var other) || transform.Position.Z == other.Position.Z;

    private bool StandsOn(int entityId, Vector3Int tile)
    {
        foreach (var occupantId in map.GetOccupantEntityIdSpanAt(tile))
        {
            if (occupantId == entityId)
            {
                return true;
            }
        }

        return map.GetEntityIdAt(tile) == entityId;
    }

    /// <summary>
    /// Fills aimableTiles with every tile of aimedLayer spec can be aimed at from a caster whose footprint is at origin, on its own layer, whatever the aim --
    /// the range band, with spec's aim rule only what the caster can see, and with a path that walls stop or turn only what
    /// its first leg reaches (TargetShapeResolver.ResolveReachable) -- and reachedTiles with those and every tile a Projectile
    /// aimed at one of them could hit on its way (PathTracer.AppendTilesPassed).
    /// </summary>
    /// <remarks>
    /// A path follows the line sight sees its aim along (PathTracer), and every tile on that line is one sight reaches too,
    /// so the two differ only for a Projectile that bounces and flies on past its aim: its later legs turn into tiles that
    /// can't be aimed at directly. One that stops on its aim never gets past it to bounce.
    /// spec is used as given: pass the effective one (EffectiveSpec) for a scaled range. Neither list holds anything for a
    /// layer spec doesn't reach; whether the caster senses it is LayerAimRefusalOf's to say.
    /// </remarks>
    public void ResolveReachable(TargetingSpec spec, Vector3Int origin, Vector2Byte originSize, int aimedLayer, List<Vector3Int> aimableTiles, List<Vector3Int> reachedTiles)
    {
        aimableTiles.Clear();
        reachedTiles.Clear();
        if (!spec.ReachesLayer(origin.Z, aimedLayer))
        {
            return;
        }

        var aimWalls = _aimWalls.Between(origin.Z, aimedLayer);
        var lineOfSight = LineOfSightOf(spec, origin.Z, aimedLayer);
        origin = origin with { Z = aimedLayer };
        TargetShapeResolver.ResolveReachable(spec.Shape, spec.Anchor, origin, originSize, spec.Ranges, map.Bounds, aimableTiles, lineOfSight, spec.Path, spec.PathWalls);

        reachedTiles.AddRange(aimableTiles);
        if (spec.Path == TargetPath.Projectile && spec.PathEnd == ProjectilePathEnd.AtMaximumRange && spec.PathWalls == PathWallRule.BouncesOffWalls && spec.WallBounceCount > 0)
        {
            var request = new TargetPathRequest(spec.Path, spec.PathEnd, spec.ProjectileHitCount, spec.PathWalls, spec.WallBounceCount, origin, originSize, origin, spec.Ranges);
            PathTracer.AppendTilesPassed(in request, CollectionsMarshal.AsSpan(aimableTiles), aimWalls, map.Bounds, reachedTiles);
        }
    }

    /// <summary>Whether casterEntityId could aim spec at tile now: a targetable tile (IsTargetableTile) on a map layer it may be aimed at (LayerAimRefusalOf), in its aim's range band (TargetingSpec.AimRanges) and, with spec's aim rule, in its sight.</summary>
    public bool IsAimable(int casterEntityId, TargetingSpec spec, Vector3Int tile) =>
        IsTargetableTile(casterEntityId, tile) &&
        transforms.TryGetReadonly(casterEntityId, out var transform) &&
        LayerAimRefusalOf(casterEntityId, spec, tile.Z) == LayerAimRefusal.None &&
        AimRule.IsAllowedFrom(spec.AimRanges, spec.AimLineOfSight, transform.Position with { Z = tile.Z }, transform.Size, tile, _aimWalls.Between(transform.Position.Z, tile.Z));

    /// <summary>Whether tile is one of those ResolveReachable says casterEntityId can aim spec at from where it stands.</summary>
    public bool CanReachAim(int casterEntityId, TargetingSpec spec, Vector3Int tile)
    {
        if (!transforms.TryGetReadonly(casterEntityId, out var transform))
        {
            return false;
        }

        ResolveReachable(spec, transform.Position, transform.Size, tile.Z, _reachableAimTiles, _reachableHitTiles);
        return _reachableAimTiles.Contains(tile);
    }

    /// <summary>Why casterEntityId can't aim spec at map layer layer from the layer it is on, or None when it can: spec reaches it and the caster senses it.</summary>
    /// <remarks>Never refused for what lands around its caster wherever it is aimed, nor for the caster's own layer. The rule every use is held to before anything is spent (Activations).</remarks>
    public LayerAimRefusal LayerAimRefusalOf(int casterEntityId, TargetingSpec spec, int layer)
    {
        if (TargetShapeResolver.IsAimIndependent(spec.Shape, spec.Anchor) || !transforms.TryGetReadonly(casterEntityId, out var transform) || transform.Position.Z == layer)
        {
            return LayerAimRefusal.None;
        }

        if (!spec.ReachesLayer(transform.Position.Z, layer))
        {
            return LayerAimRefusal.OutOfReach;
        }

        return layerSenses.CanSense(casterEntityId, layer) ? LayerAimRefusal.None : LayerAimRefusal.NotSensed;
    }

    /// <summary>Whether casterEntityId may aim anything at or place it on tile, in either mode: not a wall, on its own layer or tile's, and on the map.</summary>
    /// <remarks>The rule every resolve applies through its walls (TargetLineOfSight.PlacementWalls), named for a caller choosing a tile: an NPC, or the player's aim falling back to a tile near a wall.</remarks>
    public bool IsTargetableTile(int casterEntityId, Vector3Int tile)
    {
        var casterLayer = transforms.TryGetReadonly(casterEntityId, out var transform) ? transform.Position.Z : tile.Z;
        return !_aimWalls.Between(casterLayer, tile.Z).BlocksSight(tile.X, tile.Y, tile.Z);
    }

    /// <summary>The targetable tile (IsTargetableTile) nearest tile, no further from it than maximumDistance, that casterEntityId has a clear line to from where it stands; null when there is none.</summary>
    /// <remarks>
    /// What an aim at a wall out of reach stands for: the floor beside it. Ties go to the tile nearer the caster. The clear
    /// line is asked whatever the activation's own aim rule is, so a wall never stands for floor on its far side, in a room
    /// the caster can't see into.
    /// </remarks>
    public Vector3Int? NearestTargetableTile(int casterEntityId, Vector3Int tile, int maximumDistance)
    {
        if (!transforms.TryGetReadonly(casterEntityId, out var transform))
        {
            return null;
        }

        var aimWalls = _aimWalls.Between(transform.Position.Z, tile.Z);
        var origin = transform.Position with { Z = tile.Z };
        _nearestTargetableCandidates.Clear();
        for (var y = tile.Y - maximumDistance; y <= tile.Y + maximumDistance; y++)
        {
            for (var x = tile.X - maximumDistance; x <= tile.X + maximumDistance; x++)
            {
                var candidate = new Vector3Int(x, y, tile.Z);
                if (GridDistance.IsWithinRoundedRadius(tile, candidate, maximumDistance) &&
                    !aimWalls.BlocksSight(x, y, tile.Z) &&
                    LineOfSight.IsVisibleFromFootprint(origin, transform.Size, candidate, aimWalls))
                {
                    _nearestTargetableCandidates.Add(candidate);
                }
            }
        }

        return ClosestPointSelector.SelectClosest(tile, origin, CollectionsMarshal.AsSpan(_nearestTargetableCandidates));
    }

    /// <summary>The kind of entity Target mode would mark on tile for viewerEntityId (PickMarked), or null when it would mark nothing there.</summary>
    /// <remarks>How a search for a target near a missed aim orders tiles that are equally near it, so it prefers what Target mode prefers on one tile.</remarks>
    /// <param name="excludesViewer">Leaves viewerEntityId itself out (TargetingSpec.NeverMarksUser).</param>
    public MarkingPriority? MarkingPriorityAt(int viewerEntityId, Vector3Int tile, bool excludesViewer = false)
    {
        var blockingEntityId = map.GetEntityIdAt(tile);
        if (blockingEntityId != -1 && IsMarkable(viewerEntityId, blockingEntityId, excludesViewer))
        {
            return MarkingPriority.Blocking;
        }

        var kinds = NonBlockingKind.None;
        foreach (var occupantId in map.GetOccupantEntityIdSpanAt(tile))
        {
            if (IsMarkable(viewerEntityId, occupantId, excludesViewer))
            {
                kinds |= NonBlockingQueries.CombinedKind(nonBlocking, occupantId);
            }
        }

        if ((kinds & NonBlockingKind.Tiny) != 0)
        {
            return MarkingPriority.Tiny;
        }

        return (kinds & NonBlockingKind.Phasing) != 0 ? MarkingPriority.Phasing : null;
    }

    /// <summary>The entity Target mode marks on tile for viewerEntityId: a living Blocking one, else a Tiny one (several: picked by a roll seeded from tile and now), else a Phasing one -- each only if viewerEntityId can see it (IEntitySight). Null for none.</summary>
    /// <param name="excludesViewer">Leaves viewerEntityId itself out (TargetingSpec.NeverMarksUser).</param>
    public int? PickMarked(int viewerEntityId, Vector3Int tile, long now, bool excludesViewer = false)
    {
        var blockingEntityId = map.GetEntityIdAt(tile);
        if (blockingEntityId != -1 && IsMarkable(viewerEntityId, blockingEntityId, excludesViewer))
        {
            return blockingEntityId;
        }

        var occupantIds = map.GetOccupantEntityIdSpanAt(tile);
        Span<int> candidateBuffer = stackalloc int[MarkingCandidateBufferLength];

        foreach (var kind in (ReadOnlySpan<NonBlockingKind>)[NonBlockingKind.Tiny, NonBlockingKind.Phasing])
        {
            var candidateCount = 0;
            foreach (var occupantId in occupantIds)
            {
                if (candidateCount < candidateBuffer.Length && IsMarkable(viewerEntityId, occupantId, excludesViewer) && (NonBlockingQueries.CombinedKind(nonBlocking, occupantId) & kind) != 0)
                {
                    candidateBuffer[candidateCount++] = occupantId;
                }
            }

            if (candidateCount > 0)
            {
                return candidateBuffer[(int)(Roll(tile, now) % (ulong)candidateCount)];
            }
        }

        return null;
    }

    private TargetSelection Mark(TargetingSpec spec, Vector3Int aimedTile, int markedEntityId)
    {
        var offset = default(Vector2Byte);
        if (transforms.TryGetReadonly(markedEntityId, out var markedTransform))
        {
            offset = new Vector2Byte(
                (byte)System.Math.Clamp(aimedTile.X - markedTransform.Position.X, 0, markedTransform.Size.X - 1),
                (byte)System.Math.Clamp(aimedTile.Y - markedTransform.Position.Y, 0, markedTransform.Size.Y - 1));
        }

        return new TargetSelection(TargetingMode.Target, aimedTile, entityKeys.GetKey(markedEntityId), offset, TargetSelection.ClampToUShort(spec.MaximumRange), TargetSelection.ClampToUShort(spec.AreaSize));
    }

    /// <summary>The marked entity and the tile of it that was aimed at, if it still exists and is on the map.</summary>
    private bool TryLocateMarked(TargetSelection selection, out int markedEntityId, out Vector3Int markedTile)
    {
        markedTile = default;
        if (!entityKeys.TryGetEntityId(selection.MarkedEntity, out markedEntityId) || !transforms.TryGetReadonly(markedEntityId, out var transform) || !map.IsOnMap(transform.Position))
        {
            return false;
        }

        markedTile = FootprintTileAt(transform.Position, transform.Size, selection.MarkedFootprintOffset);
        return true;
    }

    /// <summary>The footprint tile offset from origin, or the nearest one there is when the footprint is now too small to have it.</summary>
    internal static Vector3Int FootprintTileAt(Vector3Int origin, Vector2Byte size, Vector2Byte offset) =>
        new(origin.X + System.Math.Min((int)offset.X, size.X - 1), origin.Y + System.Math.Min((int)offset.Y, size.Y - 1), origin.Z);

    /// <summary>target, or -- for a shape anchored where its path ends, whose target is outside the range band -- the tile in the band nearest it on the line from the caster (TargetShapeResolver.ClampToRangeBand). A shape anchored on the caster takes a direction, not an anchor, so it is not clamped.</summary>
    private static Vector3Int ClampToRangeBand(Vector3Int casterPosition, Vector2Byte casterSize, Vector3Int target, TargetingSpec spec, TargetRanges ranges) =>
        spec.Anchor == TargetAnchor.PathEnd ? TargetShapeResolver.ClampToRangeBand(casterPosition, casterSize, target, ranges) : target;

    /// <summary>spec's line-of-sight rules over the walls between casterLayer and aimedLayer.</summary>
    private TargetLineOfSight LineOfSightOf(TargetingSpec spec, int casterLayer, int aimedLayer) =>
        new(_aimWalls.Between(casterLayer, aimedLayer), spec.AimLineOfSight, spec.ShapeLineOfSight);

    /// <summary>The ranges a selection resolves with: its effective maximum range and area, and spec's minimum range, which is never scaled.</summary>
    private static TargetRanges RangesOf(TargetingSpec spec, TargetSelection selection) => new(selection.MaximumRange, selection.AreaSize, spec.MinimumRange);

    /// <summary>A roll that is the same for the same tile and frame.</summary>
    private static ulong Roll(Vector3Int tile, long now)
    {
        var mixed = unchecked(((ulong)(uint)tile.X * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)tile.Y * 0xC2B2AE3D27D4EB4FUL) ^ ((ulong)(uint)tile.Z * 0x165667B19E3779F9UL) ^ ((ulong)now * 0x27D4EB2F165667C5UL));
        mixed = unchecked((mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL);
        mixed = unchecked((mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL);
        return mixed ^ (mixed >> 31);
    }
}
