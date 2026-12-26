using System.Runtime.InteropServices;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Tags;

namespace Game.Views;

/// <summary>Targeting for anything outside Game: the selection a confirm queues, the tiles it would land on, and where a windup in progress lands now.</summary>
/// <remarks>
/// Every answer comes from TargetResolution, the function activations and windups resolve through. What the player's aim is
/// shown with before a confirm is worked out over the walls they know of and the entities they see (playerAimResolution), so
/// nothing drawn gives away one they haven't; a confirm asks IsStoppedByUnseenWall. A windup's telegraph draws exactly what
/// lands.
/// </remarks>
/// <param name="targetResolution">Over the map's walls: what lands.</param>
/// <param name="playerAimResolution">Over the walls the player knows of and the entities they see (GameModuleContext.PlayerAimResolution).</param>
public sealed class TargetingView(TargetResolution targetResolution, TargetResolution playerAimResolution)
{
    /// <summary>A resolve's shape and path tiles, each once in order: AddPathTiles' scratch.</summary>
    private readonly TileSet _drawnTiles = new();

    /// <inheritdoc cref="TargetResolution.SightVersion"/>
    public int SightVersion => playerAimResolution.SightVersion;

    /// <inheritdoc cref="TargetResolution.EffectiveSpec"/>
    public TargetingSpec EffectiveSpec(int casterEntityId, IActionActivator activator) => targetResolution.EffectiveSpec(casterEntityId, activator);

    /// <inheritdoc cref="TargetResolution.Select"/>
    public TargetSelection Select(int casterEntityId, IActionActivator activator, TargetingMode mode, Vector3Int aimedTile, long now, int? pointedAtEntityId = null, bool excludesCaster = false) =>
        targetResolution.Select(casterEntityId, activator, mode, aimedTile, now, pointedAtEntityId, excludesCaster);

    /// <inheritdoc cref="TargetResolution.SelectEntity"/>
    public TargetSelection SelectEntity(int casterEntityId, IActionActivator activator, int targetEntityId) =>
        targetResolution.SelectEntity(casterEntityId, activator, targetEntityId);

    /// <inheritdoc cref="TargetResolution.MarkingPriorityAt"/>
    public MarkingPriority? MarkingPriorityAt(int viewerEntityId, Vector3Int tile, bool excludesViewer = false) =>
        targetResolution.MarkingPriorityAt(viewerEntityId, tile, excludesViewer);

    /// <inheritdoc cref="TargetResolution.IsTargetableTile"/>
    public bool IsTargetableTile(int casterEntityId, Vector3Int tile) => playerAimResolution.IsTargetableTile(casterEntityId, tile);

    /// <inheritdoc cref="TargetResolution.NearestTargetableTile"/>
    public Vector3Int? NearestTargetableTile(int casterEntityId, Vector3Int tile, int maximumDistance) => playerAimResolution.NearestTargetableTile(casterEntityId, tile, maximumDistance);

    /// <inheritdoc cref="TargetResolution.LayerAimRefusalOf"/>
    public LayerAimRefusal LayerAimRefusalOf(int casterEntityId, TargetingSpec spec, int layer) => targetResolution.LayerAimRefusalOf(casterEntityId, spec, layer);

    /// <summary>Whether casterEntityId, where it stands, may aim spec at tile: its aim ranges and line of sight (TargetResolution.IsAimable).</summary>
    public bool IsAimable(int casterEntityId, TargetingSpec spec, Vector3Int tile) => playerAimResolution.IsAimable(casterEntityId, spec, tile);

    /// <summary>Whether a wall the player hasn't seen stops casterEntityId aiming spec at aimedTile, which looks in reach: the confirm that finds out is refused (IMPLEMENTATION-NOTES "In Ground mode a wall stands for the floor beside it").</summary>
    /// <remarks>Never for what lands around its caster wherever it is aimed.</remarks>
    public bool IsStoppedByUnseenWall(int casterEntityId, TargetingSpec spec, Vector3Int aimedTile) =>
        !TargetShapeResolver.IsAimIndependent(spec.Shape, spec.Anchor) &&
        playerAimResolution.CanReachAim(casterEntityId, spec, aimedTile) &&
        !targetResolution.CanReachAim(casterEntityId, spec, aimedTile);

    /// <inheritdoc cref="TargetResolution.ResolveReachable"/>
    public void ResolveReachable(TargetingSpec spec, Vector3Int origin, Vector2Byte originSize, int aimedLayer, List<Vector3Int> aimableTiles, List<Vector3Int> reachedTiles) =>
        playerAimResolution.ResolveReachable(spec, origin, originSize, aimedLayer, aimableTiles, reachedTiles);

    /// <summary>Fills tiles with where selection would land for casterEntityId activating activator, now, and the tiles its path crosses on the way, for drawing, as far as the player knows: past walls and creatures they haven't seen.</summary>
    public ResolvedTargets Resolve(int casterEntityId, IActionActivator activator, TargetSelection selection, List<Vector3Int> tiles)
    {
        var resolved = playerAimResolution.Resolve(casterEntityId, activator.Targeting, selection, tiles);
        AddPathTiles(resolved, tiles);
        return resolved;
    }

    /// <summary>Fills tiles with where entityId's windup would land if it ended now -- following its target in Target mode, its path included -- from the definition the windup captured. False, with tiles empty, when that definition has no activator.</summary>
    public bool TryResolveWindup(int entityId, in PendingWindupComponent pending, List<Vector3Int> tiles)
    {
        if (pending.Definition.ActivatorOrNone is not { } activator)
        {
            tiles.Clear();
            return false;
        }

        AddPathTiles(targetResolution.Resolve(entityId, activator.Targeting, pending.Selection, tiles), tiles);
        return true;
    }

    /// <summary>Adds the tiles resolved's path crossed that tiles doesn't hold yet, so a path is drawn up to where it stopped.</summary>
    private void AddPathTiles(ResolvedTargets resolved, List<Vector3Int> tiles)
    {
        if (resolved.PathTiles.Count == 0)
        {
            return;
        }

        tiles.AddRange(resolved.PathTiles);
        _drawnTiles.SetTo(CollectionsMarshal.AsSpan(tiles));
        tiles.Clear();
        tiles.AddRange(_drawnTiles.AsSpan());
    }

    /// <summary>Whether a windup can be dodged: GameTags.TraitDodgeable on the definition it captured.</summary>
    public bool IsWindupDodgeable(in PendingWindupComponent pending) =>
        pending.Definition.Tags.Has(GameTags.TraitDodgeable);
}
