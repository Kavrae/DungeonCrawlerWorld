using UIEngine.TileMaps;
using Engine.ECS.Systems;
using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Modules.Sight;
using Game.Tags;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.MapRendering;
using Presentation.UI.Inventory;
using Presentation.UI.Shops;
using Presentation.UI.Menus;
using System.Runtime.InteropServices;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.UI;

/// <summary>  Player's moment-to-moment action input </summary>
/// <remarks>
/// Arming/disarming/confirming/auto-targeting actions and usable items via their hotbar hotkeys.
/// Player movement is a separate concern handled by the sibling PlayerMovementController.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
/// <param name="simulationClock">"CurrentFrame" for clearing the shared action lock on cancellation -- the lock is a deadline (see ActionLockGate).</param>
public sealed class ActionTargetingController(
    World world,
    MapViewState mapViewState,
    TileMapCamera camera,
    UiLayerStack uiLayers,
    ItemCatalog itemCatalog,
    TransformView transformView,
    HotkeyBindingView hotkeyBindingView,
    InventoryView inventoryView,
    ActionStateView actionStateView,
    TargetingView targetingView,
    PlayerCommands playerCommands,
    SimulationClock simulationClock,
    IItemDropPlacement dropPlacement,
    MenuCommandCatalog menuCommands)
{

    /// <summary>What TargetingView resolves into, copied out at once into _targetableTiles or _hoveredFootprint; reused so a resolve allocates nothing.</summary>
    private readonly List<Vector3Int> _resolvedTilesBuffer = [];

    private readonly List<Vector3Int> _targetCandidateTilesBuffer = [];

    /// <summary>What TargetingView.ResolveReachable fills with the tiles the armed thing can reach, copied out at once into _targetableTiles.</summary>
    private readonly List<Vector3Int> _reachedTilesBuffer = [];

    /// <summary>Backs MapViewState.TargetableTiles, every tile the armed thing could hit: refilled in place by RefreshTargetableTiles, never replaced, so arming or moving allocates nothing.</summary>
    private readonly TileSet _targetableTiles = new();

    /// <summary>The tiles the cursor can aim the armed thing at, and NearestTargetTile picks from: TargetableTiles less what only a Projectile's path passes on its way. Refilled with it.</summary>
    private readonly TileSet _aimableTiles = new();

    /// <summary>What TargetableTiles was last resolved from; RefreshTargetableTiles, called every frame something is armed, resolves again only when it changes.</summary>
    private ReachableAreaKey? _targetableTilesKey;

    /// <summary>The armed action/item's actual hit-footprint at the current hover position, brought up to date every Update (see UpdateHoveredTile).</summary>
    private readonly TileSet _hoveredFootprint = new();

    /// <summary>What HoveredFootprint was last resolved from, when everything it depends on is in the key; null resolves it again next Update.</summary>
    private HoveredFootprintKey? _hoveredFootprintKey;

    /// <summary>Whether Shift was held at the last UpdateHoveredTile.</summary>
    private bool _isShiftHeld;

    /// <summary>Whether the Shift held now was spent on something else (SpendShift), so it keeps nobody standing.</summary>
    private bool _isShiftSpent;

    /// <summary>Whether what is armed, or dropped, out of range walks the player into range first: the player's Walk Into Range setting. Walking to attack or open something with nothing armed doesn't ask it.</summary>
    public bool WalksIntoRange { get; set; } = true;

    /// <summary>Whether a use now is made from where the player stands, never walking: Shift is held, or the player never walks into range.</summary>
    /// <remarks>What a click, a drop, a trade and the hover preview all read.</remarks>
    internal bool StandsInPlace => (_isShiftHeld && !_isShiftSpent) || !WalksIntoRange;

    /// <summary>The entity whose sprite the cursor was on when MapViewState.HoveredTile was found, null for bare ground: what a hotkey's re-press marks first.</summary>
    private int? _hoveredEntityId;

    /// <summary>What the item label under the cursor names when it refuses the drop being aimed (MapEntityPick.RefusesDrop); null otherwise.</summary>
    internal int? RefusedDropEntityId { get; private set; }

    /// <summary>What _nearestTargetableTile was last found for; the search runs again only when it changes.</summary>
    private NearestTargetableTileKey? _nearestTargetableTileKey;

    private Vector3Int? _nearestTargetableTile;

    /// <summary>Everything TargetingView.NearestTargetableTile depends on: its arguments, the caster's footprint, and the walls and map edge (TargetingView.SightVersion).</summary>
    private readonly record struct NearestTargetableTileKey(Vector3Int Tile, Vector3Int Position, Vector2Byte Size, int MaximumDistance, int SightVersion);

    /// <summary>The tile a click at the cursor would aim at if it walked into range (WalkAimTileFor), null while nothing is armed or hovered, while the player stands in place (StandsInPlace), over a wall no walk would be made for, and, with something being put down armed, wherever it wouldn't walk to put it (TryGetWalkToPutDown).</summary>
    /// <remarks>Brought up to date every Update; MapGameOverlay washes it, so a wall out of reach shows the floor beside it that would be hit.</remarks>
    internal Vector3Int? HoveredWalkAimTile { get; private set; }

    /// <summary>The hovered footprint, in order -- for MapGameOverlay's second pass and for tests.</summary>
    internal TileSet HoveredFootprint => _hoveredFootprint;

    /// <summary>Constant time -- MapGameOverlay calls this once per targetable tile, every frame something is armed.</summary>
    internal bool HoveredFootprintContains(Vector3Int tile) => _hoveredFootprint.Contains(tile);

    /// <summary>Everything TargetingView.ResolveReachable's tiles depend on: its arguments, and the walls and map edge (TargetingView.SightVersion).</summary>
    private readonly record struct ReachableAreaKey(TargetingSpec Targeting, Vector3Int Position, Vector2Byte Size, int AimedLayer, int SightVersion);

    /// <summary>Everything a Placed Ground-mode resolve's tiles depend on: the targeting, the selection, the caster's footprint, and the walls and map edge (TargetingView.SightVersion).</summary>
    /// <remarks>A path meets whoever stands on it and a marked entity moves, so neither is ever keyed: they resolve every Update.</remarks>
    private readonly record struct HoveredFootprintKey(TargetingSpec Targeting, TargetSelection Selection, Vector3Int Position, Vector2Byte Size, int SightVersion);

    private readonly List<Vector3Int> _playerWindupTilesBuffer = [];

    /// <summary>Where the player's own windup would land if it ended now, or null if there is none.</summary>
    /// <remarks>
    /// Resolved every read through TargetingView -- the resolution the windup itself ends with -- so a
    /// Target-mode windup's highlight follows its target. See MapWindow.DrawTargetingHighlights' own
    /// doc comment for why this is the fallback highlight once TargetableTiles/HoveredFootprint
    /// themselves are cleared: once a Delayed ability is actually queued, Disarm already clears both
    /// (there's nothing left to aim), but the player benefits from still seeing exactly which tiles
    /// are about to be hit once the windup ends.
    /// </remarks>
    internal IReadOnlyList<Vector3Int>? PendingWindupTargetTiles =>
        actionStateView.TryGetPendingWindup(world.PlayerEntityId, out var pending) && targetingView.TryResolveWindup(world.PlayerEntityId, in pending, _playerWindupTilesBuffer)
            ? _playerWindupTilesBuffer
            : null;

    private readonly List<(int EntityId, PendingWindupComponent Pending)> _localPendingWindupsScratch = [];

    private readonly List<(int EntityId, IReadOnlyList<Vector3Int> TargetTiles, bool IsDodgeable)> _pendingWindupTargetsBuffer = [];

    /// <summary>One reused tile list per windup drawn, grown to the most windups seen in a frame.</summary>
    private readonly List<List<Vector3Int>> _windupTileListPool = [];

    /// <summary>
    /// Every entity but the player mid-windup within the Local tier, with where its windup would land if it ended
    /// now and whether that action is Dodgeable -- so MapGameOverlay can telegraph an enemy's incoming attack
    /// (orange or hatched magenta, see AreaPalette), following a Target-mode target. The player's own is PendingWindupTargetTiles.
    /// </summary>
    /// <remarks>
    /// Which windups count as Local is ActionStateView.CopyLocalPendingWindups'. One too far away for the player to see
    /// anything of (CouldBeSeen) is left out without being resolved.
    /// </remarks>
    public IReadOnlyList<(int EntityId, IReadOnlyList<Vector3Int> TargetTiles, bool IsDodgeable)> AllPendingWindupTargets()
    {
        actionStateView.CopyLocalPendingWindups(world.PlayerEntityId, _localPendingWindupsScratch);

        _pendingWindupTargetsBuffer.Clear();
        foreach (var (entityId, pending) in _localPendingWindupsScratch)
        {
            if (entityId == world.PlayerEntityId || !CouldBeSeen(entityId, pending.Selection))
            {
                continue;
            }

            if (_windupTileListPool.Count <= _pendingWindupTargetsBuffer.Count)
            {
                _windupTileListPool.Add([]);
            }

            var tiles = _windupTileListPool[_pendingWindupTargetsBuffer.Count];
            if (!targetingView.TryResolveWindup(entityId, in pending, tiles))
            {
                continue;
            }

            var isDodgeable = targetingView.IsWindupDodgeable(in pending);
            _pendingWindupTargetsBuffer.Add((entityId, tiles, isDodgeable));
        }

        return _pendingWindupTargetsBuffer;
    }

    /// <summary>False only when the player can see neither casterEntityId nor any tile selection could land on, going by distance alone: farther than sight and the attack together reach.</summary>
    private bool CouldBeSeen(int casterEntityId, TargetSelection selection)
    {
        if (mapViewState.Sight.CanSee(casterEntityId) ||
            !transformView.TryGetTransform(world.PlayerEntityId, out var playerTransform) || !transformView.TryGetTransform(casterEntityId, out var casterTransform))
        {
            return true;
        }

        var aimDistance = GridDistance.ChebyshevDistance(casterTransform.Position, casterTransform.Size, selection.AimedTile, new Vector2Byte(1, 1));
        var attackReach = Math.Max(selection.MaximumRange, aimDistance) + selection.AreaSize + ResolvedBlueprint.MaximumFootprintTiles;
        return GridDistance.ChebyshevDistance(playerTransform.Position, playerTransform.Size, casterTransform.Position, casterTransform.Size) <= PlayerSight.RadiusTiles + attackReach;
    }

    /// <summary>Disarms whatever is armed once the player can no longer use it -- called once per MapWindow.Update, before anything else this class does that frame.</summary>
    /// <remarks>An armed action whose arms are destroyed mid-aim, or whose mana a hit drains, would otherwise stay armed with nothing a confirm could do.</remarks>
    public void Tick()
    {
        if (IsArmedBlocked())
        {
            Disarm();
        }
    }

    /// <summary>The action, item or drop armed now, with its slot; its Activatable null while nothing, or only a drop, is armed.</summary>
    public ArmedActivation CurrentArmed => ArmedActivation.Of(mapViewState.ArmedActionId, mapViewState.ArmedItemStackInstanceId, mapViewState.ArmedSlot) with { Drop = mapViewState.ArmedDrop };

    private bool IsArmedBlocked() => IsBlocked(CurrentArmed);

    private bool IsBlocked(ArmedActivation activation) => activation.Drop is { } drop
        ? actionStateView.GetDropRefusal(world.PlayerEntityId, in drop) != ItemDropRefusal.None
        : BlockerOf(activation) != ActivationBlocker.None;

    private ActivationBlocker BlockerOf(ArmedActivation activation)
    {
        if (activation.ActionId is { } actionId)
        {
            return actionStateView.GetActionBlocker(world.PlayerEntityId, actionId);
        }

        return activation.ItemStackInstanceId is { } stackInstanceId
            ? actionStateView.GetItemBlocker(world.PlayerEntityId, stackInstanceId)
            : ActivationBlocker.None;
    }

    /// <summary>Something is armed and a confirm of it would be refused right now (see CanConfirmArmed) -- what UiInputController shows the disabled cursor over the map for.</summary>
    /// <remarks>An armed drop is refused over a tile that wouldn't take it from here or from closer (CanPutDown), as a drag of it would be: a click there does nothing. So is a toggle item or toggle action being put down, over a tile it can't be put on.</remarks>
    internal bool IsArmedConfirmRefused => ArmedLayerRefusal(isMapClick: true) != LayerAimRefusal.None || (mapViewState.ArmedDrop is { } drop
        ? IsArmedBlocked() || mapViewState.HoveredTile is not { } hoveredTile || !CanPutDown(drop, hoveredTile)
        : TryGetArmedToggleDrop(out var toggleDrop)
            ? !CanConfirmArmed() || mapViewState.HoveredTile is not { } toggleTile || !(dropPlacement.CanLandAt(toggleDrop, toggleTile) || WalksToPutDown(CurrentArmed, toggleTile))
            : mapViewState.IsAnythingArmed && (!CanConfirmArmed() ||
                (IsArmedToggleActionPlacement() && (mapViewState.HoveredTile is not { } placementTile || !(_aimableTiles.Contains(placementTile) || WalksToPutDown(CurrentArmed, placementTile))))));

    /// <summary>The armed item is an unlit toggle and the mode is Ground, so confirming it lights one unit and drops it (ToggleItemGroundPlacement): it is aimed, highlighted and refused as that drop is.</summary>
    private bool TryGetArmedToggleDrop(out ItemDrop drop) => TryGetToggleDrop(CurrentArmed, out drop);

    /// <summary>Whether activation is an unlit toggle item and the mode is Ground, so using it lights one unit and drops it: the drop it is aimed as.</summary>
    private bool TryGetToggleDrop(ArmedActivation activation, out ItemDrop drop)
    {
        drop = default;
        if (mapViewState.TargetingMode != TargetingMode.Ground ||
            activation.ItemStackInstanceId is not { } stackInstanceId ||
            !inventoryView.TryGetStack(world.PlayerEntityId, stackInstanceId, out var stack) ||
            !InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item) ||
            item.Toggle is null ||
            ToggleText.IsLit(item))
        {
            return false;
        }

        drop = ItemDrop.OneUnitOf(stackInstanceId);
        return true;
    }

    /// <summary>Whether a confirm of whatever is armed would be accepted now: it isn't blocked, and PlayerCommands would queue it (ready before the input buffer expires).</summary>
    /// <remarks>A refused confirm leaves the action armed, so the player can confirm again once it's ready.</remarks>
    private bool CanConfirmArmed() => !IsArmedBlocked() && CanQueue(CurrentArmed);

    /// <summary>Whether PlayerCommands would queue a use of activation now (ready before the input buffer expires).</summary>
    private bool CanQueue(ArmedActivation activation)
    {
        if (activation.ActionId is { } actionId)
        {
            return playerCommands.CanQueueAction(actionId);
        }

        return activation.ItemStackInstanceId is not { } stackInstanceId || playerCommands.CanQueueItemActivation(stackInstanceId);
    }

    /// <summary>
    /// While an action or item is armed, tracks which map tile the mouse is currently over (on
    /// the layer shown, and none while what is armed can't be aimed there: ArmedLayerRefusal)
    /// and, if so, recomputes the armed thing's actual hit-footprint for a click there -- the same
    /// selection a click makes (TrySelectActivationTarget), so the highlight is what lands, moving
    /// with the cursor or onto the target Target mode would pick. Also refreshes TargetableTiles (see
    /// RefreshTargetableTiles) every call, independent of whether the mouse currently resolves
    /// to a map tile at all, so the reachable-area highlight keeps following the caster if it
    /// moves while armed even with the cursor off the map. mousePosition is null when the cursor
    /// isn't over the map window (it is over another window, such as the hotbar). Takes the mouse
    /// position and the host window's content-area origin explicitly rather than reading either
    /// itself, so tests can simulate a mouse position without a real OS cursor or a real Window subclass.
    /// While a drop is armed, then tells ArmedDropHovered where the cursor is.
    /// </summary>
    public void UpdateHoveredTile(Point? mousePosition, Vector2 contentAbsolutePosition, bool isShiftHeld = false)
    {
        _pointerTile = mousePosition is { } pointer && camera.TryGetHoveredTile(pointer, contentAbsolutePosition, out var pointerColumnRow) && transformView.TryGetTransform(world.PlayerEntityId, out var pointerPlayerTransform)
            ? new Vector3Int(pointerColumnRow.X, pointerColumnRow.Y, pointerPlayerTransform.Position.Z)
            : null;
        _pointerTilePosition = _pointerTile is not null && mousePosition is { } pointerOverMap ? camera.TilePositionAt(pointerOverMap, contentAbsolutePosition) : null;
        _isShiftHeld = isShiftHeld;
        _isShiftSpent &= isShiftHeld;
        RefreshHoveredTile(mousePosition, contentAbsolutePosition);
        RaiseIfAimedDropChanged();
        if (AimedDrop is not null)
        {
            ArmedDropHovered?.Invoke(mapViewState.HoveredTile);
        }
    }

    /// <summary>The drop being aimed on the map: an armed drop, or the one unit a toggle item armed in Ground mode will drop (TryGetArmedToggleDrop) -- null otherwise.</summary>
    /// <remarks>What the cursor text, the container wash and the ghost at the cursor show (DropCursorText, ArmedDropHover, DragGhostContent), so lighting a toggle on the ground looks exactly like dropping it.</remarks>
    public ItemDrop? AimedDrop => mapViewState.ArmedDrop ?? (TryGetArmedToggleDrop(out var toggleDrop) ? toggleDrop : null);

    /// <summary>AimedDrop as ArmedDropChanged last announced it.</summary>
    private ItemDrop? _announcedAimedDrop;

    /// <summary>Raises ArmedDropChanged when AimedDrop differs from what was last announced -- after any arm or disarm, and every update, which catches a targeting mode switch while a toggle is armed.</summary>
    private void RaiseIfAimedDropChanged()
    {
        var aimedDrop = AimedDrop;
        if (aimedDrop == _announcedAimedDrop)
        {
            return;
        }

        _announcedAimedDrop = aimedDrop;
        ArmedDropChanged?.Invoke();
    }

    private void RefreshHoveredTile(Point? mousePosition, Vector2 contentAbsolutePosition)
    {
        RefusedDropEntityId = null;
        if (!TryGetArmedActivator(out var activator) || !transformView.TryGetTransform(world.PlayerEntityId, out var playerTransform))
        {
            ClearHoveredFootprint();
            mapViewState.HoveredTile = null;
            HoveredWalkAimTile = null;
            return;
        }

        var spec = ArmedSpec(activator);
        RefreshTargetableTiles(spec, playerTransform.Position, playerTransform.Size, mapViewState.CurrentMapLayer);

        var refusesDrop = false;
        if (mousePosition is not { } mouse || ArmedLayerRefusal(isMapClick: true) != LayerAimRefusal.None || !TryGetAimedTile(mouse, contentAbsolutePosition, out var hoveredTile, out _hoveredEntityId, out refusesDrop))
        {
            RefusedDropEntityId = refusesDrop ? _hoveredEntityId : null;
            ClearHoveredFootprint();
            mapViewState.HoveredTile = null;
            HoveredWalkAimTile = null;
            return;
        }

        mapViewState.HoveredTile = hoveredTile;
        HoveredWalkAimTile = StandsInPlace ? null
            : !IsPutDown(CurrentArmed) ? WalkAimTileFor(CurrentArmed, spec, hoveredTile)
            : WalksToPutDown(CurrentArmed, hoveredTile) || WalksToTradeAt(hoveredTile) ? hoveredTile : null;

        if (TrySelectActivationTarget(CurrentArmed, activator, hoveredTile, isMapClick: true, fallsBackFromUntargetableTile: true, out _, out var selection, StandsInPlace, _hoveredEntityId))
        {
            RefreshHoveredFootprint(activator, selection, playerTransform.Position, playerTransform.Size);
            return;
        }

        ClearHoveredFootprint();
    }

    /// <summary>The tile the cursor aims at: with something armed to be put down, the container whose sprite or item label is under the cursor; in Target mode, the entity whose sprite or label is (MapViewState.EntityPicker), so what the cursor is on is what is marked -- never the player's for what never marks its user; otherwise the tile of ground under the cursor. False off the map, and on an item label that refuses the drop.</summary>
    /// <param name="pointedAtEntityId">The entity picked, or null when the ground was.</param>
    /// <param name="refusesDrop">Whether the item label picked refuses the drop being aimed (MapEntityPick.RefusesDrop).</param>
    private bool TryGetAimedTile(Point mousePosition, Vector2 contentAbsolutePosition, out Vector3Int tile, out int? pointedAtEntityId, out bool refusesDrop)
    {
        refusesDrop = false;
        var mapLayer = mapViewState.CurrentMapLayer;
        pointedAtEntityId = null;
        var isGroundOnMap = camera.TryGetHoveredTile(mousePosition, contentAbsolutePosition, out var groundTile);
        tile = new Vector3Int(groundTile.X, groundTile.Y, mapLayer);
        MapPickTarget? target = mapViewState.ArmedDrop is not null || TryGetArmedToggleDrop(out _)
            ? MapPickTarget.DropReceiver
            : mapViewState.TargetingMode != TargetingMode.Target ? null
            : TryGetArmedTargeting(out var targeting) && targeting.NeverMarksUser ? MapPickTarget.AnythingButPlayer : MapPickTarget.Anything;
        if (target is { } pickTarget &&
            mapViewState.EntityPicker.TryPick(mousePosition, contentAbsolutePosition, mapLayer, pickTarget, out var pick))
        {
            tile = pick.Tile;
            pointedAtEntityId = pick.EntityId;
            refusesDrop = pick.RefusesDrop;
            return !refusesDrop;
        }

        return isGroundOnMap;
    }

    private void ClearHoveredFootprint()
    {
        _hoveredFootprint.Clear();
        _hoveredFootprintKey = null;
    }

    /// <summary>Brings HoveredFootprint up to date for selection, resolving again only when something a keyed resolve depends on changed (HoveredFootprintKey).</summary>
    private void RefreshHoveredFootprint(IActionActivator activator, TargetSelection selection, Vector3Int casterPosition, Vector2Byte casterSize)
    {
        if (IsArmedToggleActionPlacement())
        {
            _hoveredFootprintKey = null;
            _hoveredFootprint.SetTo([selection.AimedTile]);
            return;
        }

        HoveredFootprintKey? key = activator.Targeting.Path == TargetPath.Placed && !selection.HasMarkedEntity
            ? new HoveredFootprintKey(activator.Targeting, selection, casterPosition, casterSize, targetingView.SightVersion)
            : null;
        if (key is not null && _hoveredFootprintKey == key)
        {
            return;
        }

        _hoveredFootprintKey = key;
        _resolvedTilesBuffer.Clear();
        var resolved = targetingView.Resolve(world.PlayerEntityId, activator, selection, _resolvedTilesBuffer);
        if (resolved.MarkedEntityId is { } markedEntityId && transformView.TryGetTransform(markedEntityId, out var marked) && marked.Position.Z == selection.AimedTile.Z)
        {
            AddFootprintTiles(_resolvedTilesBuffer, marked.Position, marked.Size);
        }

        _hoveredFootprint.SetTo(CollectionsMarshal.AsSpan(_resolvedTilesBuffer));
    }

    /// <summary>Adds every tile of the footprint of size at position: an entity Target mode marked is shown whole, whichever of its tiles was aimed at.</summary>
    private static void AddFootprintTiles(List<Vector3Int> tiles, Vector3Int position, Vector2Byte size)
    {
        for (var offsetY = 0; offsetY < size.Y; offsetY++)
        {
            for (var offsetX = 0; offsetX < size.X; offsetX++)
            {
                tiles.Add(new Vector3Int(position.X + offsetX, position.Y + offsetY, position.Z));
            }
        }
    }

    /// <summary>
    /// A left-click activates the armed action or item against whichever tile was clicked -- see
    /// TryConfirmActivationAtTile -- walking into range first, unless the player stands in place (StandsInPlace, or Shift
    /// pressed since the last update).
    /// </summary>
    /// <param name="isForceMove">Alt held: a walk into range is a Force Move.</param>
    public void TryConfirmActivation(Point mousePosition, Vector2 contentAbsolutePosition, bool isForceMove = false, bool isShiftHeld = false)
    {
        if (!TryGetAimedTile(mousePosition, contentAbsolutePosition, out var clickedTile, out var clickedEntityId, out _))
        {
            return;
        }

        if (isShiftHeld || StandsInPlace)
        {
            ActivateArmedInPlace(clickedTile, clickedEntityId);
            return;
        }

        TryConfirmActivationAtTile(clickedTile, clickedEntityId, isForceMove);
    }

    /// <summary>Uses what is armed from where the player stands, never walking -- on tile when it is in reach, else as far as reach goes toward it (a spell cast at its maximum range toward the target, a swing at the air).</summary>
    private void ActivateArmedInPlace(Vector3Int tile, int? pointedAtEntityId) =>
        TryActivateArmed(tile, isMapClick: true, fallsBackFromUntargetableTile: true, standsInPlace: true, pointedAtEntityId);

    /// <summary>The walk into range a use of what is armed on cursorTile asks for: something is armed that can't be used on that tile from where the player stands, but could be from somewhere (IMPLEMENTATION-NOTES "Pathfinding and click-to-move").</summary>
    /// <remarks>
    /// False -- the click confirms or is refused as before -- when the click lands from here (TrySelectActivationTarget),
    /// when the armed thing is blocked, lands the same wherever it is aimed, and on a wall that stands for no walk (WalkAimTileFor).
    /// A drop or a toggle put down follows the drop rule instead (TryGetWalkToPutDown). A shape laid around the player whatever
    /// is aimed (a melee swing) walks until the clicked tile is within its reach (its AimRanges), unless it covers only the
    /// player. In Ground mode a wall stands for the floor beside it (WalkAimTileFor). The selection is the one a click in range would make; what the walk follows -- the entity it marks, or the
    /// creature standing on a melee swing's tile -- is Game's (PlayerCommands.MoveToUse). An aim at another layer the armed
    /// thing reaches walks too, on the player's own.
    /// </remarks>
    /// <param name="pointedAtEntityId">The entity on cursorTile whose sprite the cursor is on, marked before any other there.</param>
    private bool TryGetWalkIntoRange(Vector3Int cursorTile, int? pointedAtEntityId, out ArmedWalk armedWalk)
    {
        armedWalk = default;
        if (ArmedLayerRefusal(isMapClick: true) != LayerAimRefusal.None)
        {
            return false;
        }

        var armed = CurrentArmed;
        if (IsPutDown(armed))
        {
            return TryGetWalkToPutDown(armed, cursorTile, out armedWalk);
        }

        if (IsArmedBlocked() || !TryGetActivatorAndName(armed, out var activator, out var name))
        {
            return false;
        }

        var spec = ArmedSpec(activator);
        if (WalkAimTileFor(armed, spec, cursorTile) is not { } aimTile)
        {
            return false;
        }

        var isAimIndependent = TargetShapeResolver.IsAimIndependent(spec.Shape, spec.Anchor);
        if (isAimIndependent
            ? (spec.Shape & ~TargetShape.Self) == 0 || targetingView.IsAimable(world.PlayerEntityId, spec, aimTile)
            : TrySelectActivationTarget(armed, activator, aimTile, isMapClick: true, fallsBackFromUntargetableTile: true, out _, out _))
        {
            return false;
        }

        armedWalk = new ArmedWalk(armed, spec, targetingView.Select(world.PlayerEntityId, activator, ModeOf(spec), aimTile, simulationClock.CurrentFrame, pointedAtEntityId), name);
        return true;
    }

    /// <summary>The walk that puts activation (a drop, or a toggle put down) on tile, when only distance stops it from here: until tile is the player's own or one beside it (ItemDrops.Targeting), as in reach means for a drop.</summary>
    /// <remarks>False on a tile it could go on now, on a wall the player knows, on another layer, and wherever the drop rule refuses it for something else (a standing shop). What only shows from close by -- a corpse's loot reserved, no room -- is said on arrival (TryActivateAtTile).</remarks>
    private bool TryGetWalkToPutDown(ArmedActivation activation, Vector3Int tile, out ArmedWalk armedWalk)
    {
        armedWalk = default;
        if (IsBlocked(activation) ||
            !transformView.TryGetTransform(world.PlayerEntityId, out var playerTransform) || playerTransform.Position.Z != tile.Z ||
            !targetingView.IsTargetableTile(world.PlayerEntityId, tile))
        {
            return false;
        }

        ItemDrop? drop = activation.Drop ?? (TryGetToggleDrop(activation, out var toggleDrop) ? toggleDrop : null);
        if (drop is { } itemDrop
            ? dropPlacement.RefusalAt(itemDrop, tile) != ItemDropRefusal.OutOfReach
            : targetingView.IsAimable(world.PlayerEntityId, ItemDrops.Targeting, tile))
        {
            return false;
        }

        var label = TryGetActivatorAndName(activation, out _, out var name) ? name : DropCursorText.DropText;
        armedWalk = new ArmedWalk(activation, ItemDrops.Targeting, TargetSelection.Ground(tile, ItemDrops.Targeting), label);
        return true;
    }

    /// <summary>Whether a click on tile now would walk there to put activation down: only distance stops it (TryGetWalkToPutDown), the game isn't paused, and the player doesn't stand in place.</summary>
    private bool WalksToPutDown(ArmedActivation activation, Vector3Int tile) =>
        !StandsInPlace && !mapViewState.IsGamePaused && TryGetWalkToPutDown(activation, tile, out _);

    /// <summary>Shift is held for something other than standing still -- a drag picked up with it, to choose an amount -- so a drop walks as it would without it, until Shift is let go.</summary>
    internal void SpendShift() => _isShiftSpent = true;

    /// <summary>Whether drop, armed or not, would be put down on tile by PutDown: at once, or by walking there first.</summary>
    internal bool CanPutDown(ItemDrop drop, Vector3Int tile) =>
        TryFindShopAt(tile, out var shopEntityId)
            ? WhyNotTradedWith(shopEntityId, drop, tile, StandsInPlace) is null
            : dropPlacement.CanDropAt(drop, tile) || WalksToPutDown(new ArmedActivation(null, null, drop), tile);

    /// <summary>Why drop, armed or not, wouldn't be put down on tile by PutDown (DropRefusalText); null when it would.</summary>
    internal string? WhyNotPutDown(ItemDrop drop, Vector3Int tile)
    {
        if (TryFindShopAt(tile, out var shopEntityId))
        {
            return WhyNotTradedWith(shopEntityId, drop, tile, StandsInPlace);
        }

        return CanPutDown(drop, tile) ? null : PutDownRefusalText(tile, dropPlacement.RefusalAt(drop, tile));
    }

    /// <summary>What putting something down on a shop does; null leaves shops refusing it.</summary>
    /// <remarks>Settable once built, since it opens windows through the map window, which is built on this.</remarks>
    public IShopDrops? ShopDrops { get; set; }

    private bool TryFindShopAt(Vector3Int tile, out int shopEntityId)
    {
        shopEntityId = -1;
        return ShopDrops?.TryFindShopAt(tile, out shopEntityId) == true;
    }

    /// <summary>Why drop, put down on the shop at tile, wouldn't open a trade with it: what stops it being put down anywhere, what the shop won't take, or a distance the player won't walk now -- paused or standing in place, as for any drop.</summary>
    private string? WhyNotTradedWith(int shopEntityId, ItemDrop drop, Vector3Int tile, bool standsInPlace)
    {
        if (DropRefusalText.Of(actionStateView.GetDropRefusal(world.PlayerEntityId, in drop)) is { } dropRefusal)
        {
            return dropRefusal;
        }

        if (ShopDrops!.WhyNotTaken(drop, shopEntityId) is { } tradeRefusal)
        {
            return tradeRefusal;
        }

        if (ShopDrops.IsInReach(shopEntityId))
        {
            return null;
        }

        if (transformView.TryGetTransform(world.PlayerEntityId, out var playerTransform) && playerTransform.Position.Z != tile.Z)
        {
            return DropRefusalText.WrongLayer;
        }

        return standsInPlace || mapViewState.IsGamePaused ? DropRefusalText.TooFarAway : null;
    }

    /// <summary>Whether putting down what is armed on tile now would walk to the shop there first.</summary>
    private bool WalksToTradeAt(Vector3Int tile) =>
        mapViewState.ArmedDrop is { } drop && TryFindShopAt(tile, out var shopEntityId) && !ShopDrops!.IsInReach(shopEntityId) && WhyNotTradedWith(shopEntityId, drop, tile, StandsInPlace) is null;


    /// <summary>Why what is aimed as a drop (AimedDrop), a toggle being put down included, wouldn't go on tile, or can't be lit now; null when it would, or nothing is.</summary>
    internal string? WhyNotPutAimedDropDown(Vector3Int tile)
    {
        if (mapViewState.ArmedDrop is { } drop)
        {
            return WhyNotPutDown(drop, tile);
        }

        if (!TryGetArmedToggleDrop(out var toggleDrop))
        {
            return null;
        }

        if (!dropPlacement.CanLandAt(toggleDrop, tile) && !WalksToPutDown(CurrentArmed, tile))
        {
            return PutDownRefusalText(tile, dropPlacement.RefusalAt(toggleDrop, tile));
        }

        if (BlockerOf(CurrentArmed) is var blocker && blocker != ActivationBlocker.None)
        {
            return ActivationBlockerText.Describe(blocker);
        }

        return CanQueue(CurrentArmed) ? null : NotReadyText;
    }

    /// <summary>Puts drop down on tile at once, or walks there and then does, as a click there with it armed does -- what a drag released on the map does, its drop armed or not.</summary>
    internal void PutDown(ItemDrop drop, Vector3Int tile)
    {
        if (TryFindShopAt(tile, out var shopEntityId))
        {
            if (WhyNotTradedWith(shopEntityId, drop, tile, StandsInPlace) is null)
            {
                ShopDrops!.Trade(drop, shopEntityId, tile);
            }

            return;
        }

        var activation = new ArmedActivation(null, null, drop);
        if (WalksToPutDown(activation, tile) && TryGetWalkToPutDown(activation, tile, out var armedWalk))
        {
            WalkToUseRequested?.Invoke(armedWalk, IsForceMoveHeld);
            return;
        }

        dropPlacement.TryDropAt(drop, tile);
    }

    /// <summary>What the cursor says where something can't be put down, held over it or on arriving there.</summary>
    private string PutDownRefusalText(Vector3Int tile, ItemDropRefusal refusal)
    {
        if (mapViewState.OpenShopEntityId is not null && refusal is (ItemDropRefusal.IntoShop or ItemDropRefusal.OutOfReach))
        {
            return DropRefusalText.CloseTheShopFirst;
        }

        if (refusal == ItemDropRefusal.OutOfReach)
        {
            if (transformView.TryGetTransform(world.PlayerEntityId, out var playerTransform) && playerTransform.Position.Z != tile.Z)
            {
                return DropRefusalText.WrongLayer;
            }

            if (!targetingView.IsTargetableTile(world.PlayerEntityId, tile))
            {
                return DropRefusalText.CantGoHere;
            }
        }

        return DropRefusalText.Of(refusal) ?? DropRefusalText.CantGoHere;
    }

    /// <summary>The tile a walk into range to use activation on cursorTile would aim at: cursorTile itself, or, when nothing may be aimed at it (a wall), the floor beside it in Ground mode. Null when a wall stands for nothing to walk to.</summary>
    /// <remarks>
    /// A wall stands for no walk in Target mode, for something being put down, for a shape covering only the player, with a
    /// tile in reach near it (the click lands there from here), and with no floor near it the player has a clear line to
    /// (NearestTargetableTile).
    /// </remarks>
    private Vector3Int? WalkAimTileFor(ArmedActivation activation, TargetingSpec spec, Vector3Int cursorTile)
    {
        if (targetingView.IsTargetableTile(world.PlayerEntityId, cursorTile))
        {
            return cursorTile;
        }

        if (!WallStandsForFloorBeside(activation, spec) || spec.Shape == TargetShape.Self ||
            !transformView.TryGetTransform(world.PlayerEntityId, out var playerTransform))
        {
            return null;
        }

        RefreshTargetableTiles(spec, playerTransform.Position, playerTransform.Size, cursorTile.Z);
        return NearestAimableTile(nearestTo: cursorTile, tiebreakTile: playerTransform.Position) is null
            ? NearestTargetableTile(cursorTile, playerTransform)
            : null;
    }

    /// <summary>Whether an aim of activation at a wall means the floor beside it: in Ground mode, unless it is being put down, which follows the drop rule and is refused there.</summary>
    private bool WallStandsForFloorBeside(ArmedActivation activation, TargetingSpec spec) =>
        ModeOf(spec) == TargetingMode.Ground && !IsPutDown(activation);

    /// <summary>The floor nearest wallTile the player has a clear line to, within MapViewState.TargetSearchDistanceTiles of it (TargetingView.NearestTargetableTile), kept until something it depends on changes.</summary>
    private Vector3Int? NearestTargetableTile(Vector3Int wallTile, in TransformComponent playerTransform)
    {
        var key = new NearestTargetableTileKey(wallTile, playerTransform.Position, playerTransform.Size, mapViewState.TargetSearchDistanceTiles, targetingView.SightVersion);
        if (_nearestTargetableTileKey != key)
        {
            _nearestTargetableTileKey = key;
            _nearestTargetableTile = targetingView.NearestTargetableTile(world.PlayerEntityId, wallTile, mapViewState.TargetSearchDistanceTiles);
        }

        return _nearestTargetableTile;
    }

    /// <summary>The mode spec is aimed in now: the player's, unless it offers only Ground.</summary>
    private TargetingMode ModeOf(TargetingSpec spec) => spec.Modes == TargetingModes.GroundOnly ? TargetingMode.Ground : mapViewState.TargetingMode;

    /// <summary>What the cursor says when a wall is aimed at with no floor beside it to aim at instead, or a wall the player hasn't seen stops the aim (TargetingView.IsStoppedByUnseenWall).</summary>
    public const string CantAimThereText = "Can't aim there";

    /// <summary>What the cursor says when a walk into range arrives to use something no longer there (an item used up or dropped on the way).</summary>
    public const string NothingToUseText = "Nothing left to use";

    /// <summary>What the cursor says when a walk into range arrives before what it was to use is ready.</summary>
    public const string NotReadyText = "Not ready yet";

    /// <summary>What the cursor says when a walk into range arrives to find nothing to land on (Target mode's target out of reach or gone).</summary>
    public const string NoTargetInReachText = "No target in reach";

    /// <summary>Uses activation on targetTile as a map click there would with it armed, whatever is armed now -- what a walk into range does on arrival (MapWindow). What is armed stays armed, unless it is activation itself, which a use disarms as a confirm does.</summary>
    /// <returns>Null when it was used, or while paused (the cursor already says so); otherwise what the cursor should say about why it wasn't. Nothing is armed again either way.</returns>
    /// <param name="targetEntityId">The entity the walk followed, marked before any other on the tile; null for a walk to a tile.</param>
    internal string? TryActivateAtTile(ArmedActivation activation, Vector3Int targetTile, int? targetEntityId = null)
    {
        if (activation.Drop is { } drop)
        {
            var refusal = dropPlacement.TryDropAt(drop, targetTile);
            if (refusal != ItemDropRefusal.None)
            {
                return PutDownRefusalText(targetTile, refusal);
            }

            DisarmIfArmed(activation);
            return null;
        }

        if (RefusesActivationWhilePaused())
        {
            return null;
        }

        if (!TryGetActivator(activation, out var activator))
        {
            return NothingToUseText;
        }

        if (BlockerOf(activation) is var blocker && blocker != ActivationBlocker.None)
        {
            return ActivationBlockerText.Describe(blocker);
        }

        if (!CanQueue(activation))
        {
            return NotReadyText;
        }

        if (LayerRefusalText(targetingView.LayerAimRefusalOf(world.PlayerEntityId, SpecOf(activation, activator), targetTile.Z), activation) is { } layerRefusal)
        {
            return layerRefusal;
        }

        var isSelected = TrySelectActivationTarget(activation, activator, targetTile, isMapClick: true, fallsBackFromUntargetableTile: true, out var aimedTile, out var selection, pointedAtEntityId: targetEntityId);
        RefreshArmedTargetableTiles();
        if (TryGetToggleDrop(activation, out var toggleDrop) && !dropPlacement.CanLandAt(toggleDrop, targetTile))
        {
            return PutDownRefusalText(targetTile, dropPlacement.RefusalAt(toggleDrop, targetTile));
        }

        if (!isSelected)
        {
            return IsPutDown(activation) ? PutDownRefusalText(targetTile, ItemDropRefusal.OutOfReach) : NoTargetInReachText;
        }

        if (targetingView.IsStoppedByUnseenWall(world.PlayerEntityId, SpecOf(activation, activator), aimedTile))
        {
            return CantAimThereText;
        }

        QueueActivation(activation, world.PlayerEntityId, aimedTile, selection);
        DisarmIfArmed(activation);
        return null;
    }

    /// <summary>Disarms activation if it is what is armed now, leaving anything else armed: a walk into range has taken it over.</summary>
    internal void DisarmIfArmed(ArmedActivation activation)
    {
        if (CurrentArmed == activation)
        {
            Disarm();
        }
    }

    /// <summary>Puts TargetableTiles back to what is armed now, after a use of something else resolved its own tiles into them; none while nothing is armed.</summary>
    private void RefreshArmedTargetableTiles()
    {
        _targetableTilesKey = null;
        if (TryGetArmedTargeting(out var targeting) && transformView.TryGetTransform(world.PlayerEntityId, out var transform))
        {
            RefreshTargetableTiles(targeting, transform.Position, transform.Size, mapViewState.CurrentMapLayer);
            return;
        }

        mapViewState.TargetableTiles = null;
    }

    /// <summary>The activator and name of activation's action or item; false for a drop or nothing armed.</summary>
    private bool TryGetActivatorAndName(ArmedActivation activation, out IActionActivator activator, out string name)
    {
        if (activation.ActionId is { } actionId && actionStateView.TryGetEffectiveAction(world.PlayerEntityId, actionId, out var action))
        {
            activator = action.Activator;
            name = action.Name;
            return true;
        }

        if (activation.ItemStackInstanceId is { } stackInstanceId &&
            inventoryView.TryGetStack(world.PlayerEntityId, stackInstanceId, out var stack) &&
            InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item) &&
            item.Activator is { } itemActivator)
        {
            activator = itemActivator;
            name = item.Name;
            return true;
        }

        activator = null!;
        name = "";
        return false;
    }

    /// <summary>Raised when what is armed is used out of its reach, with the walk into range that will use it and whether the walk is a Force Move: the map window starts it.</summary>
    public event Action<ArmedWalk, bool>? WalkToUseRequested;

    /// <summary>Uses the armed action or item on targetTile, as a map click and a single re-press of its hotbar slot with the cursor there both do: from here (see TrySelectActivationTarget), else by walking into range (WalkToUseRequested); with nothing to land on it stays armed.</summary>
    internal void TryConfirmActivationAtTile(Vector3Int targetTile, int? pointedAtEntityId = null, bool isForceMove = false)
    {
        if (!mapViewState.IsGamePaused && TryGetWalkIntoRange(targetTile, pointedAtEntityId, out var armedWalk))
        {
            WalkToUseRequested?.Invoke(armedWalk, isForceMove);
            return;
        }

        TryActivateArmed(targetTile, isMapClick: true, fallsBackFromUntargetableTile: true, pointedAtEntityId: pointedAtEntityId);
    }

    /// <summary>
    /// Cancels an armed action/item (right-click tap or Escape), or, if nothing is armed, drops
    /// the command PlayerCommands is holding, or, if there is none, cancels a Delayed action's
    /// in-progress windup instead (WindupCancel, releasing the shared ActionLock) so cancelling
    /// frees the entity immediately rather than still waiting out the full wind-up with no
    /// effect at the end -- see PendingWindupComponent's own doc comment. Returns whether
    /// there was actually anything to cancel -- MapWindow's own right-click-tap handler uses this
    /// to decide whether a corpse context menu should open instead (a no-op cancel means the
    /// right-click wasn't "cancel," so it falls through to whatever else is under the cursor).
    /// </summary>
    public bool CancelArmedOrPendingAction()
    {
        if (mapViewState.IsAnythingArmed)
        {
            Disarm();
            return true;
        }

        if (playerCommands.Clear())
        {
            return true;
        }

        return playerCommands.TryCancelWindup(simulationClock.CurrentFrame);
    }

    /// <summary>Claims the movement keys a dodge stepped along this frame (TryDodgeAtOnce), so PlayerMovementController doesn't also take a fresh press of one as a move that replaces the dodge.</summary>
    /// <remarks>Called by MapWindow.OnKeysHeldAction before PlayerMovementController.HandleInput, every frame -- a no-op unless a dodge went toward held keys this frame.</remarks>
    public void ClaimKeysOfThisFramesDodge(KeyboardState keyboardState, HashSet<Keys> claimedKeys)
    {
        if (_keysDodgedAtFrame != simulationClock.CurrentFrame)
        {
            return;
        }

        foreach (var (key, _) in MovementKeys.All)
        {
            if (keyboardState.IsKeyDown(key))
            {
                claimedKeys.Add(key);
            }
        }
    }

    /// <summary>
    /// Presses the slot of every HotkeySlotLayout.Entries key pressed this frame, the bar's and the menu sidebar's alike --
    /// an unbound slot's press is silently a no-op (see HandleHotkeySlotPress), so no separate "is this slot enabled"
    /// check is needed here. A Shift-page Expansion slot (RequiresShift) only fires while Shift is actually held -- e.g.
    /// plain "1" and Shift+"1" are two different slots (Slot1 and Slot11) sharing the same physical key. HotbarKeyInputHandler
    /// calls this every frame, wherever focus is.
    /// </summary>
    public void HandleHotbarHotkeys(FrameKeys keys)
    {
        _heldKeys = keys.State;
        _usedMovementKeys.Clear();
        MovementKeys.AddUsed(keys, _usedMovementKeys);
        var shiftHeld = (keys.Modifiers & KeyModifiers.Shift) != 0;

        foreach (var entry in HotkeySlotLayout.Entries)
        {
            if (entry.Key is { } key && entry.RequiresShift == shiftHeld && keys.TryTake(key))
            {
                HandleHotkeySlotPress(entry.Slot);
            }
        }
    }

    /// <summary>
    /// Looks up which of {action, item, menu command} (if any) is bound to the pressed slot and dispatches
    /// to its own handler -- the three are mutually exclusive per slot (see IHotkeySlotBinding's
    /// own doc comment), so checking them in turn is safe; a menu command runs at once (MenuCommandCatalog.TryRun). Internal
    /// (not private): HandleHotbarHotkeys below is the keyboard entry point, but
    /// HotbarController.OnSlotTapped calls this exact same method for a mouse click on a hotbar
    /// slot, so a click behaves identically to pressing that slot's key.
    /// </summary>
    /// <remarks>What a press does while the game is paused is what the slot holds, never which bar it sits on: a menu command runs, an action or item arms, and anything that would activate is refused (RefusesActivationWhilePaused).</remarks>
    internal void HandleHotkeySlotPress(HotkeySlot slot)
    {
        if (IsSlotLocked(slot))
        {
            return;
        }

        var isDoubleTap = _lastPressedSlot == slot && _inputFrame - _lastPressFrame <= UiInputController.DoubleClickWindowFrames;
        _lastPressedSlot = slot;
        _lastPressFrame = _inputFrame;

        if (hotkeyBindingView.TryGetBoundMenuCommand(world.PlayerEntityId, slot, out var menuCommandId))
        {
            menuCommands.TryRun(menuCommandId);
            return;
        }

        if (mapViewState.ArmedDrop is not null && mapViewState.ArmedSlot == slot)
        {
            TryActivateArmedFromHotkey(isDoubleTap);
            return;
        }

        if (hotkeyBindingView.TryGetBoundAction(world.PlayerEntityId, slot, out var actionId))
        {
            HandleActionSlotPress(slot, actionId, isDoubleTap);
            return;
        }

        if (hotkeyBindingView.TryGetBoundItem(world.PlayerEntityId, slot, out var stackInstanceId))
        {
            HandleItemSlotPress(slot, stackInstanceId, isDoubleTap);
        }
    }

    /// <summary>The slot pressed last and the input frame it was: another press of it within UiInputController.DoubleClickWindowFrames is a double-tap.</summary>
    private HotkeySlot? _lastPressedSlot;

    private long _lastPressFrame;

    /// <summary>Counts input updates, paused or not, as UiInputController times a double-click.</summary>
    private long _inputFrame;

    /// <summary>Marks a new input update, which a double-tap is timed by: HotbarKeyInputHandler calls it once every update, before any press.</summary>
    public void AdvanceInputFrame() => _inputFrame++;

    /// <summary>Writes an activation a press buffered (one made while its action or item was not ready yet) once it is ready -- every frame, whatever has focus, so a press made with the map unfocused is never stranded in the buffer. Nothing while the game is paused.</summary>
    /// <remarks>The map's own movement keys flush the same buffer with the direction held (PlayerMovementController); a second flush in a frame finds nothing to do.</remarks>
    public void FlushBufferedActivation()
    {
        if (!mapViewState.IsGamePaused)
        {
            playerCommands.Flush(default);
        }
    }

    /// <summary>What the cursor says when something armed is confirmed, or a toggle switched, while the game is paused.</summary>
    public const string DeniedWhilePausedText = "Denied while Paused";

    /// <summary>Raised when an activation is refused because the game is paused -- what ActivationRefusalCursorText shows at the cursor.</summary>
    public event Action? ActivationDeniedWhilePaused;

    /// <summary>Whether an activation must be refused because the game is paused, saying so at the cursor when it is.</summary>
    /// <remarks>Arming is allowed while paused, so the player can line up what to do next; only what would queue an activation is refused. Dropping items isn't an activation: an armed drop and a drag onto the map both land while paused.</remarks>
    private bool RefusesActivationWhilePaused()
    {
        if (!mapViewState.IsGamePaused)
        {
            return false;
        }

        ActivationDeniedWhilePaused?.Invoke();
        return true;
    }

    /// <summary>
    /// Mirrors HotbarContent's own lock check (HotkeySlotLayout.IsLocked) -- a locked slot must
    /// refuse to activate even if something bound it anyway (e.g. a blueprint grant that writes
    /// an ItemHotkeyBindingComponent directly, bypassing HotbarContent.BindItem's own lock
    /// refusal), not just render dim.
    /// </summary>
    private bool IsSlotLocked(HotkeySlot slot) =>
        HotkeySlotLayout.IsLocked(slot, HotkeySlotLayout.UnlockedExpansionSlotsOf(hotkeyBindingView, world.PlayerEntityId));

    /// <summary>
    /// Arms the pressed slot's action, or -- if it's already armed -- activates it (see
    /// TryActivateArmedFromHotkey): as a click at the cursor, or in place on a double-tap.
    /// Cancelling an armed slot is right-click/Escape's job (see CancelArmedOrPendingAction) --
    /// re-pressing the same key always means "go," not "nevermind."
    /// An action the player can't use right now (ActionStateView.GetActionBlocker -- not enough
    /// mana, melee disabled) is inert, the same no-op an unbound slot already is -- HotbarContent
    /// greys it out through the same query, so "can't be armed" and "looks unusable" stay in sync,
    /// mirroring HandleItemSlotPress's identical treatment of an unusable item slot.
    /// A dodge never arms: its press dodges at once (TryDodgeAtOnce).
    /// </summary>
    private void HandleActionSlotPress(HotkeySlot slot, Guid actionId, bool isDoubleTap)
    {
        if (IsActionPressBlocked(actionId) || TryDodgeAtOnce(actionId) || TryQueueToggleActionAtOnce(actionId))
        {
            return;
        }

        if (mapViewState.ArmedSlot == slot)
        {
            TryActivateArmedFromHotkey(isDoubleTap);
            return;
        }

        ArmAction(slot, actionId);
    }

    /// <summary>Whether the player can't use actionId now; a move to another map layer says why at the cursor, since what is in the way there isn't on the layer shown.</summary>
    private bool IsActionPressBlocked(Guid actionId)
    {
        var blocker = actionStateView.GetActionBlocker(world.PlayerEntityId, actionId);
        if (blocker is ActivationBlocker.NoLayerThere or ActivationBlocker.NoRoomThere)
        {
            AimRefused?.Invoke(ActivationBlockerText.Describe(blocker));
        }

        return blocker != ActivationBlocker.None;
    }

    /// <summary>Raised with what the cursor should say when a move to another map layer is refused, or something armed is confirmed on a layer or a wall it can't be aimed at -- what ActivationRefusalCursorText shows.</summary>
    public event Action<string>? AimRefused;

    /// <summary>Why what is armed can't be aimed at the layer shown (Page Up and Page Down): it doesn't reach there from the player's, or the player can't sense it (TargetingView.LayerAimRefusalOf). None when it can, and on the player's own.</summary>
    /// <remarks>Never refused for what covers only the player. Double-tapped, or used from its hotbar slot with the cursor off the map, neither is what lands on or around the player wherever it is aimed.</remarks>
    private LayerAimRefusal ArmedLayerRefusal(bool isMapClick)
    {
        if (!mapViewState.IsAnythingArmed ||
            !transformView.TryGetTransform(world.PlayerEntityId, out var playerTransform) || playerTransform.Position.Z == mapViewState.CurrentMapLayer ||
            !TryGetArmedActivator(out var activator))
        {
            return LayerAimRefusal.None;
        }

        if (mapViewState.ArmedDrop is not null || TryGetArmedToggleDrop(out _) || IsArmedToggleActionPlacement())
        {
            return LayerAimRefusal.OutOfReach;
        }

        var spec = ArmedSpec(activator);
        if (spec.Shape == TargetShape.Self)
        {
            return LayerAimRefusal.None;
        }

        if (TargetShapeResolver.IsAimIndependent(spec.Shape, spec.Anchor))
        {
            return isMapClick ? LayerAimRefusal.OutOfReach : LayerAimRefusal.None;
        }

        return !isMapClick && IsSelfTargeting(CurrentArmed)
            ? LayerAimRefusal.None
            : targetingView.LayerAimRefusalOf(world.PlayerEntityId, spec, mapViewState.CurrentMapLayer);
    }

    /// <summary>Why a map click can't land what is armed on the layer shown ("Fireball can't reach that layer"); null when that isn't what stops it, or for a drop, whose own cursor text stays.</summary>
    internal string? ArmedLayerRefusalText => AimedDrop is null ? LayerRefusalText(ArmedLayerRefusal(isMapClick: true), CurrentArmed) : null;

    /// <summary>Why what is aimed as a drop can't go where the cursor is on the map because of the layer shown; null when that doesn't stop it, or the cursor is off the map.</summary>
    internal string? AimedDropLayerRefusalText => AimedDrop is not null && _pointerTile is not null && ArmedLayerRefusal(isMapClick: true) != LayerAimRefusal.None ? DropOnOtherLayerText : null;

    /// <summary>What the cursor says when activation is refused a layer; null when it isn't.</summary>
    private string? LayerRefusalText(LayerAimRefusal refusal, ArmedActivation activation) => refusal switch
    {
        LayerAimRefusal.None => null,
        LayerAimRefusal.NotSensed => MapWindow.LayerNotSensedText,
        _ => TryGetActivatorAndName(activation, out _, out var name) ? $"{name} can't reach that layer" : null,
    };

    /// <summary>What the cursor says when a drop is confirmed while another layer than the player's is shown.</summary>
    public const string DropOnOtherLayerText = DropRefusalText.WrongLayer;

    /// <summary>
    /// A bound item the player can't use right now (ActionStateView.GetItemBlocker -- e.g. an
    /// Equipment/Tool item with no activated action yet), or with no remaining stock (the player's stack was fully consumed -- see
    /// InventoryItemStackComponent's "no instance means empty" convention, the same one
    /// InventoryActions.RemoveOneUnit relies on), is inert, the same no-op an unbound slot already
    /// is -- HotbarContent greys it out the same way, so "can't be armed" and "looks unusable"
    /// stay in sync. Otherwise the same rhythm as HandleActionSlotPress: the first press arms, a
    /// re-press of the armed slot activates (see TryActivateArmedFromHotkey). A toggle item is
    /// queued at once (see QueueToggleItem), except turning it on in Ground mode, which puts it down
    /// and so is armed first (ToggleArming).
    /// </summary>
    private void HandleItemSlotPress(HotkeySlot slot, uint stackInstanceId, bool isDoubleTap)
    {
        if (IsItemPressBlockedOrToggled(stackInstanceId, slot))
        {
            return;
        }

        if (mapViewState.ArmedSlot == slot)
        {
            TryActivateArmedFromHotkey(isDoubleTap);
            return;
        }

        ArmItem(slot, stackInstanceId);
    }

    /// <summary>Whether using the player's stack stackInstanceId ends before anything is armed: it is gone or can't be used now, or it is a toggle queued at once. The one rule for a hotbar press and for the inventory's Activate.</summary>
    /// <param name="slot">The hotbar slot it was used from, if any.</param>
    private bool IsItemPressBlockedOrToggled(uint stackInstanceId, HotkeySlot? slot)
    {
        if (!inventoryView.TryGetStack(world.PlayerEntityId, stackInstanceId, out var stack) ||
            !InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item) ||
            actionStateView.GetItemBlocker(world.PlayerEntityId, stackInstanceId) != ActivationBlocker.None)
        {
            return true;
        }

        if (item.Toggle is null || item.Activator is not { } toggleActivator || ToggleArming.ArmsFirst(ToggleText.IsLit(item), mapViewState.TargetingMode))
        {
            return false;
        }

        QueueToggleItem(stackInstanceId, toggleActivator, slot, ToggleText.IsLit(item));
        return true;
    }

    /// <summary>What the cursor says when a dodge finds no way to go and dodges in place: no movement key held and the cursor over the player, or that way and the ones either side of it blocked.</summary>
    public const string DodgeRefusedText = "Can't dodge that way";

    /// <summary>Raised when a dodge finds no way to go and dodges in place -- what ActivationRefusalCursorText shows at the cursor.</summary>
    public event Action? DodgeRefused;

    /// <summary>The map tile under the pointer whatever is armed, on the player's layer -- null while the pointer isn't over the map. A dodge steps toward it.</summary>
    private Vector3Int? _pointerTile;

    /// <summary>Where the pointer is within _pointerTile, in tiles -- null whenever that is. Which side a blocked dodge turns to first.</summary>
    private Vector2? _pointerTilePosition;

    /// <summary>The keys held when this update's hotbar keys were read: a dodge steps the way the held movement keys point.</summary>
    private KeyboardState _heldKeys;

    /// <summary>The movement keys among _heldKeys that something else used, such as one typed into an open menu: a dodge doesn't step along them, as walking doesn't.</summary>
    private readonly HashSet<Keys> _usedMovementKeys = [];

    /// <summary>Whether Alt is held: a walk started now is a Force Move.</summary>
    private bool IsForceMoveHeld => (_heldKeys.HeldModifiers() & KeyModifiers.Alt) != 0;

    /// <summary>The frame a dodge last stepped along the held movement keys: those keys are the dodge's that frame, never a move (ClaimKeysOfThisFramesDodge).</summary>
    private long? _keysDodgedAtFrame;

    /// <summary>Dodges at once if actionId is a dodge (Dodges.IsDodge, so an enhanced dodge too) -- true when it is, whether or not it went (IMPLEMENTATION-NOTES "Pathfinding and click-to-move").</summary>
    /// <remarks>
    /// A dodge never arms. It steps the whole footprint one tile toward the held movement keys (combined, so W and D is a
    /// diagonal), else toward the tile under the pointer (DodgeFootprint.StepDirection). With neither -- the pointer over a
    /// window, as when the Dodge slot itself is clicked -- it dodges where the player stands, as it does held in place (Game's
    /// Dodges.StepTiles). A blocked way turns one direction to either side, the pointer's side first
    /// unless only the other is clear of hazardous terrain (PlayerCommands.TryGetDodgeStep). Over the player's own footprint, or with all three ways blocked, it dodges in place
    /// too, and the cursor says the way was blocked. Whatever was armed is disarmed, as using anything does.
    /// </remarks>
    private bool TryDodgeAtOnce(Guid actionId)
    {
        var playerEntityId = world.PlayerEntityId;
        if (!actionStateView.TryGetEffectiveAction(playerEntityId, actionId, out var action) || !Dodges.IsDodge(action))
        {
            return false;
        }

        if (RefusesActivationWhilePaused() || !transformView.TryGetTransform(playerEntityId, out var transform))
        {
            return true;
        }

        var now = simulationClock.CurrentFrame;
        var aimedTile = transform.Position;
        var keysDirection = HeldMovementKeysDirection();
        if (!actionStateView.IsHeldInPlace(playerEntityId, now) && (keysDirection is not null || _pointerTile is not null))
        {
            var direction = keysDirection ?? (_pointerTile is { } pointerTile ? DodgeFootprint.StepDirection(pointerTile, transform.Position, transform.Size) : null);
            if (direction is { } aimedDirection && playerCommands.TryGetDodgeStep(aimedDirection, TurnsClockwiseFirst(aimedDirection, in transform), out var step))
            {
                aimedTile = DodgeFootprint.SideTile(step, transform.Position, transform.Size);
            }
            else
            {
                DodgeRefused?.Invoke();
            }

            if (keysDirection is not null)
            {
                _keysDodgedAtFrame = now;
            }
        }

        Disarm();
        QueueActionActivation(playerEntityId, actionId, aimedTile, targetingView.Select(playerEntityId, action.Activator, TargetingMode.Ground, aimedTile, now));
        return true;
    }

    /// <summary>Which side a dodge aimed in direction turns to first when that way is blocked: the pointer's (DodgeFootprint.LeansClockwise), or clockwise with the pointer off the map.</summary>
    private bool TurnsClockwiseFirst(Vector3Int direction, in TransformComponent transform) =>
        _pointerTilePosition is not { } pointerTilePosition || DodgeFootprint.LeansClockwise(pointerTilePosition, direction, transform.Position, transform.Size);

    /// <summary>The one-tile step the held movement keys point, as walking reads them (MovementKeys.HeldStep); null with none held or opposite keys cancelling.</summary>
    private Vector3Int? HeldMovementKeysDirection()
    {
        var step = MovementKeys.HeldStep(camera.Projection, _heldKeys, _usedMovementKeys);
        return step == new Vector3Int() ? null : step;
    }

    /// <summary>Queues a toggle action at once on the player's own tile, in the player's mode, closing every closable window when it turns on -- true when actionId is such a toggle, whether or not the pause refused it.</summary>
    /// <remarks>A toggle applies to the player, so there is no target to pick; turning one on in Ground mode anchors what it places on the tile, and so is armed first like any other action (ToggleArming), which this leaves to its caller. Turned off behind an open menu, it goes off now (TurnsOffBehindMenu).</remarks>
    private bool TryQueueToggleActionAtOnce(Guid actionId)
    {
        if (!actionStateView.TryGetEffectiveAction(world.PlayerEntityId, actionId, out var action) || action.Toggle is null)
        {
            return false;
        }

        var isToggledOn = actionStateView.IsActionToggledOn(world.PlayerEntityId, actionId);
        if (ToggleArming.ArmsFirst(action, isToggledOn, mapViewState.TargetingMode))
        {
            return false;
        }

        if (RefusesActivationWhilePaused())
        {
            return true;
        }

        if (TurnsOffBehindMenu(isToggledOn))
        {
            playerCommands.TryTurnOffAtOnce(ActivatableReference.Action(action.Id));
        }
        else if (transformView.TryGetTransform(world.PlayerEntityId, out var playerTransform))
        {
            CloseWindowsIfTurningOn(isToggledOn);
            playerCommands.QueueAction(actionId, targetingView.Select(world.PlayerEntityId, action.Activator, mapViewState.TargetingMode, playerTransform.Position, simulationClock.CurrentFrame));
        }

        return true;
    }

    /// <summary>Arms an action with no hotkey slot -- the Actions window's double-click and its menu's activation option. Exactly the first press of an unarmed hotbar slot holding it: inert while blocked, a dodge dodging at once (TryDodgeAtOnce), a toggle queued at once unless it arms first (TryQueueToggleActionAtOnce), anything else armed and confirmed only by a map click.</summary>
    public void ArmActionFromWindow(Guid actionId)
    {
        if (IsActionPressBlocked(actionId) || TryDodgeAtOnce(actionId) || TryQueueToggleActionAtOnce(actionId))
        {
            return;
        }

        ArmAction(null, actionId);
    }

    /// <summary>Closes every closable window before arming -- the player is committing to targeting on the map, which a window left open (Inventory, Ability Scores, a future Magic Menu, ...) would otherwise block. See UiLayerStack.CloseAllClosableWindows's own doc comment for why this is a separate sweep from Escape-hold's.</summary>
    private void ArmAction(HotkeySlot? slot, Guid actionId)
    {
        uiLayers.CloseAllClosableWindows(ClosableWindowSweep.ForInput);

        SetArmedAction(actionId);
        mapViewState.ArmedItemStackInstanceId = null;
        SetArmedDrop(null);
        mapViewState.ArmedSlot = slot;
        _targetableTilesKey = null;

        if (TryGetArmedTargeting(out var targeting) && transformView.TryGetTransform(world.PlayerEntityId, out var transform))
        {
            RefreshTargetableTiles(targeting, transform.Position, transform.Size, mapViewState.CurrentMapLayer);
        }

        RaiseIfAimedDropChanged();
    }

    /// <summary>Resolves targeting via TryGetArmedTargeting (not a parameter of its own) -- called after ArmedItemStackInstanceId is already set above, so it reads back the correctly (Scroll-)scaled spec instead of a stale unscaled one, the same single-chokepoint reasoning as ArmAction re-fetching Activator.Targeting itself rather than taking it as a parameter. Also, critically, what makes a diverged stack's own Override targeting (e.g. a wand with non-default Targeting) actually apply -- TryGetArmedTargeting resolves through the bound stack itself, not a bare catalog lookup by item id. slot is null for a menu-driven arm with no originating HotkeySlot (see ArmItemFromStack) -- every ArmedSlot consumer already treats null as "no slot to highlight/reuse for a same-slot re-press confirm," which is exactly correct there: a menu-armed item can only ever be confirmed via a map-tile click.</summary>
    private void ArmItem(HotkeySlot? slot, uint stackInstanceId)
    {
        uiLayers.CloseAllClosableWindows(ClosableWindowSweep.ForInput); // See ArmAction's own doc comment -- same reasoning, covers ArmItemFromStack (Inventory's Activate/double-click) too, since it delegates here.

        mapViewState.ArmedItemStackInstanceId = stackInstanceId;
        SetArmedAction(null);
        SetArmedDrop(null);
        mapViewState.ArmedSlot = slot;
        _targetableTilesKey = null;

        if (TryGetArmedTargeting(out var targeting) && transformView.TryGetTransform(world.PlayerEntityId, out var transform))
        {
            RefreshTargetableTiles(targeting, transform.Position, transform.Size, mapViewState.CurrentMapLayer);
        }

        RaiseIfAimedDropChanged();
    }

    /// <summary>
    /// Arms an item directly by StackInstanceId, with no originating HotkeySlot -- the entry point
    /// for InventoryGridContent's "Activate" context-menu option and double-click gesture (see their
    /// own doc comments). Reuses the exact eligibility guard HandleItemSlotPress applies before
    /// arming from a hotbar press, and ArmItem's own targeting-refresh logic unchanged -- no separate
    /// activation path -- arming here matches the first press of an unarmed hotbar slot exactly.
    /// That includes a toggle item, which a hotbar press queues at once rather than arming (see
    /// QueueToggleItem) unless it turns on in Ground mode (ToggleArming). With no slot, the armed
    /// item is confirmed only by a map-tile click.
    /// </summary>
    public void ArmItemFromStack(uint stackInstanceId)
    {
        if (!IsItemPressBlockedOrToggled(stackInstanceId, slot: null))
        {
            ArmItem(null, stackInstanceId);
        }
    }

    /// <summary>Queues a toggle item's activation on the player's own tile, in the player's targeting mode, with nothing armed -- exactly as a toggle action is queued (TryQueueToggleActionAtOnce), closing every closable window when it turns on.</summary>
    /// <remarks>A toggle applies to its holder, so there is no target to pick. Whatever was armed stays armed. Turned off behind an open menu, it goes out now (TurnsOffBehindMenu).</remarks>
    private void QueueToggleItem(uint stackInstanceId, IActionActivator activator, HotkeySlot? activatedFromSlot, bool isToggledOn)
    {
        if (RefusesActivationWhilePaused())
        {
            return;
        }

        if (TurnsOffBehindMenu(isToggledOn))
        {
            playerCommands.TryTurnOffAtOnce(ActivatableReference.ItemStack(stackInstanceId), activatedFromSlot);
        }
        else if (transformView.TryGetTransform(world.PlayerEntityId, out var transform))
        {
            CloseWindowsIfTurningOn(isToggledOn);
            playerCommands.QueueItemActivation(stackInstanceId, targetingView.Select(world.PlayerEntityId, activator, mapViewState.TargetingMode, transform.Position, simulationClock.CurrentFrame), activatedFromSlot);
        }
    }

    /// <summary>Whether a toggle is being turned off while an open menu window holds the simulation: a queued use would wait for the menu to close, leaving the window showing it on.</summary>
    private bool TurnsOffBehindMenu(bool isToggledOn) => isToggledOn && uiLayers.IsMenuModeActive;

    /// <summary>Closes every closable window when a toggle is turning on: switching one on is committing to play, as arming is (ArmAction). Turning one off leaves the windows open.</summary>
    private void CloseWindowsIfTurningOn(bool isToggledOn)
    {
        if (!isToggledOn)
        {
            uiLayers.CloseAllClosableWindows(ClosableWindowSweep.ForInput);
        }
    }

    /// <summary>Arms a drop of drop, awaiting the tile it lands on: the player's own or one beside it (ItemDrops.Targeting), or one farther that they walk to first, confirmed by a map click or, from a hotbar slot, a re-press of it.</summary>
    /// <remarks>A drop that would be refused now (ActionStateView.GetDropRefusal) arms nothing. Closes every closable window, as arming anything does.</remarks>
    /// <param name="slot">The hotbar slot the drop came from, if any.</param>
    public void ArmDrop(ItemDrop drop, HotkeySlot? slot = null)
    {
        if (!CanArmDrop(drop))
        {
            return;
        }

        uiLayers.CloseAllClosableWindows(ClosableWindowSweep.ForInput);

        SetArmedDrop(drop);
        SetArmedAction(null);
        mapViewState.ArmedItemStackInstanceId = null;
        mapViewState.ArmedSlot = slot;
        _targetableTilesKey = null;

        if (transformView.TryGetTransform(world.PlayerEntityId, out var transform))
        {
            RefreshTargetableTiles(ItemDrops.Targeting, transform.Position, transform.Size, mapViewState.CurrentMapLayer);
        }
    }

    /// <summary>Whether drop can be armed now: Game wouldn't refuse it (ActionStateView.GetDropRefusal), and no shop is open, since a trade decides where items go until it closes.</summary>
    public bool CanArmDrop(ItemDrop drop) =>
        mapViewState.OpenShopEntityId is null &&
        actionStateView.GetDropRefusal(world.PlayerEntityId, in drop) == ItemDropRefusal.None;

    /// <summary>Raised every update while a drop is aimed (AimedDrop), with the tile the cursor is over on the map, or null off it.</summary>
    /// <remarks>For what the hovered tile does to the drop -- a container it would go into (ArmedDropHover).</remarks>
    public event Action<Vector3Int?>? ArmedDropHovered;

    /// <summary>Raised whenever AimedDrop changes: a drop, or a toggle item in Ground mode, armed, replaced or disarmed by any path.</summary>
    public event Action? ArmedDropChanged;

    /// <summary>Disarms an armed drop; does nothing while anything else, or nothing, is armed.</summary>
    /// <remarks>For a drag that armed one (DragDropArming), when it ends.</remarks>
    public void DisarmDrop()
    {
        if (mapViewState.ArmedDrop is not null)
        {
            Disarm();
        }
    }

    private void SetArmedDrop(ItemDrop? drop)
    {
        if (mapViewState.ArmedDrop == drop)
        {
            return;
        }

        mapViewState.ArmedDrop = drop;
        RaiseIfAimedDropChanged();
    }

    /// <summary>The player's stack bound to slot and what its item is called, or false for a slot with no item.</summary>
    public bool TryGetSlotStack(HotkeySlot slot, out InventoryItemStackComponent stack, out string itemName)
    {
        if (hotkeyBindingView.TryGetBoundItem(world.PlayerEntityId, slot, out var stackInstanceId) &&
            inventoryView.TryGetStack(world.PlayerEntityId, stackInstanceId, out stack) &&
            InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item))
        {
            itemName = item.Name;
            return true;
        }

        stack = default;
        itemName = string.Empty;
        return false;
    }

    /// <summary>Arms actionId (null: no action).</summary>
    private void SetArmedAction(Guid? actionId) => mapViewState.ArmedActionId = actionId;

    /// <summary>Whether entityId's actionId, as that entity has it (its override included), is a dodge (Dodges.IsDodge) -- what it does, never its Guid, so an enhanced dodge counts.</summary>
    private bool IsDodge(int entityId, Guid actionId) =>
        actionStateView.TryGetEffectiveAction(entityId, actionId, out var action) && Dodges.IsDodge(action);

    /// <summary>Clears whatever is armed, and shows the player's own layer again if it was being aimed on another.</summary>
    private void Disarm()
    {
        if (mapViewState.IsAnythingArmed && transformView.TryGetTransform(world.PlayerEntityId, out var playerTransform) && playerTransform.Position.Z >= 0)
        {
            mapViewState.CurrentMapLayer = playerTransform.Position.Z;
        }

        SetArmedAction(null);
        mapViewState.ArmedItemStackInstanceId = null;
        SetArmedDrop(null);
        mapViewState.ArmedSlot = null;
        mapViewState.TargetableTiles = null;
        _targetableTilesKey = null;
        _targetableTiles.Clear();
        _aimableTiles.Clear();
        RaiseIfAimedDropChanged();
    }

    /// <summary>
    /// The activator of whichever of {action, item, drop} is currently armed -- the one piece every kind
    /// needs for every targeting computation below, so callers stop caring which kind they're
    /// dealing with past this point. Resolves the armed item through its bound *stack*
    /// (InventoryQueries.TryResolveEffectiveItem), not a bare catalog lookup by item id -- a
    /// stack's own Override (e.g. a wand carrying non-default Targeting) is what actually
    /// gets read, not always the catalog original. A drop's is DropTargeting.
    /// </summary>
    private bool TryGetArmedActivator(out IActionActivator activator)
    {
        if (mapViewState.ArmedDrop is not null)
        {
            activator = DropTargeting.Instance;
            return true;
        }

        return TryGetActivator(CurrentArmed, out activator);
    }

    /// <summary>activation's activator, as TryGetArmedActivator gives the armed one's: DropTargeting for a toggle item put down in Ground mode.</summary>
    private bool TryGetActivator(ArmedActivation activation, out IActionActivator activator)
    {
        if (TryGetToggleDrop(activation, out _))
        {
            activator = DropTargeting.Instance;
            return true;
        }

        return TryGetActivatorAndName(activation, out activator, out _);
    }

    /// <summary>The armed activator's targeting as aimed now: the player's effective spec (TargetingView.EffectiveSpec), except that a toggle action being turned on in Ground mode is aimed as a drop is (TargetingSpec.FootprintOrAdjacent) -- the tile it places what it places on.</summary>
    private TargetingSpec ArmedSpec(IActionActivator activator) => SpecOf(CurrentArmed, activator);

    /// <summary>activation's targeting as aimed now, by ArmedSpec's rule.</summary>
    private TargetingSpec SpecOf(ArmedActivation activation, IActionActivator activator) =>
        IsToggleActionPlacement(activation) ? TargetingSpec.FootprintOrAdjacent : targetingView.EffectiveSpec(world.PlayerEntityId, activator);

    /// <summary>Whether the armed thing is a toggle action being turned on in Ground mode: it puts what it places (an aura anchored) on a tile the player picks, the player's own or one beside it, as a toggle item turned on in Ground mode is dropped (TryGetArmedToggleDrop).</summary>
    private bool IsArmedToggleActionPlacement() => IsToggleActionPlacement(CurrentArmed);

    /// <summary>Whether using activation now puts something down on a tile the player picks: a drop, or a toggle item (TryGetToggleDrop) or a toggle action (IsToggleActionPlacement) turned on in Ground mode.</summary>
    private bool IsPutDown(ArmedActivation activation) => activation.Drop is not null || TryGetToggleDrop(activation, out _) || IsToggleActionPlacement(activation);

    private bool IsToggleActionPlacement(ArmedActivation activation) =>
        activation.ActionId is { } actionId && mapViewState.TargetingMode == TargetingMode.Ground &&
        actionStateView.TryGetEffectiveAction(world.PlayerEntityId, actionId, out var action) && action.Toggle is not null && ToggleArming.PlacesOnTile(action) &&
        !actionStateView.IsActionToggledOn(world.PlayerEntityId, actionId);

    /// <summary>
    /// The armed activator's targeting as it applies to the player now (ArmedSpec: TargetingView.EffectiveSpec,
    /// a scroll's Range/AreaSize scaled by the player's Intelligence in Game, the same scaling the
    /// activation is resolved with). The single chokepoint every arm-highlight path reads through
    /// (ArmItem calls this too, after setting ArmedItemStackInstanceId, rather than taking a
    /// targeting parameter of its own).
    /// </summary>
    private bool TryGetArmedTargeting(out TargetingSpec targeting)
    {
        if (TryGetArmedActivator(out var activator))
        {
            targeting = ArmedSpec(activator);
            return true;
        }

        targeting = null!;
        return false;
    }

    /// <summary>
    /// Brings TargetableTiles and the aimable tiles up to date from one resolve (TargetingView.ResolveReachable), whatever
    /// the cursor: the highlight is every tile targeting could hit from the caster, and the aimable tiles -- what the cursor
    /// and NearestTargetTile pick from -- are those it can be aimed at. They differ only by what a Projectile's path passes
    /// on its way.
    /// </summary>
    /// <remarks>
    /// Called on arming and every UpdateHoveredTile after, so the area follows a caster that moves while armed. It resolves
    /// again only when something the tiles depend on changed (ReachableAreaKey): the caster's position or size, the
    /// effective targeting (a range modifier or scroll scaling that starts or ends mid-arm), the layer aimed at, or the walls
    /// and map edge. There are none on a layer targeting doesn't reach.
    /// </remarks>
    private void RefreshTargetableTiles(TargetingSpec targeting, Vector3Int currentPosition, Vector2Byte currentSize, int aimedLayer)
    {
        var key = new ReachableAreaKey(targeting, currentPosition, currentSize, aimedLayer, targetingView.SightVersion);
        if (_targetableTilesKey == key)
        {
            return;
        }

        _targetableTilesKey = key;
        targetingView.ResolveReachable(targeting, currentPosition, currentSize, aimedLayer, _resolvedTilesBuffer, _reachedTilesBuffer);
        _aimableTiles.SetTo(CollectionsMarshal.AsSpan(_resolvedTilesBuffer));
        _targetableTiles.SetTo(CollectionsMarshal.AsSpan(_reachedTilesBuffer));
        mapViewState.TargetableTiles = _targetableTiles;
    }

    /// <summary>Activates whatever is armed on a re-press of its hotbar slot, by key or by clicking the slot: exactly as a map click at the cursor without Shift, or, on a double-tap, in place.</summary>
    /// <remarks>
    /// In place never walks: a melee swing swings where the player stands, a GameTags.TargetingSelf action or item is used on
    /// the player (a potion is drunk), and anything else lands as far as reach goes toward the cursor, as a Shift-click does.
    /// With the cursor off the map there is no tile to click, so a single re-press swings, drinks or marks a target near the
    /// player too.
    /// </remarks>
    private void TryActivateArmedFromHotkey(bool isDoubleTap)
    {
        if (!isDoubleTap && mapViewState.HoveredTile is { } hoveredTile)
        {
            // Never StandsInPlace: Shift may be part of the slot's own key.
            if (WalksIntoRange)
            {
                TryConfirmActivationAtTile(hoveredTile, _hoveredEntityId, IsForceMoveHeld);
            }
            else
            {
                ActivateArmedInPlace(hoveredTile, _hoveredEntityId);
            }

            return;
        }

        if (!isDoubleTap && RefusedDropEntityId is not null)
        {
            return;
        }

        // The pointer is over the map with no hovered tile when what is armed can't be aimed at the layer shown.
        var isClickRefusedByLayer = !isDoubleTap && _pointerTile is not null && ArmedLayerRefusal(isMapClick: true) != LayerAimRefusal.None;
        TryActivateArmed(mapViewState.HoveredTile, isMapClick: isClickRefusedByLayer, fallsBackFromUntargetableTile: true, standsInPlace: isDoubleTap, pointedAtEntityId: _hoveredEntityId);
    }

    /// <summary>Queues and disarms whatever is armed, aimed by TrySelectActivationTarget; nothing to land on, or a confirm that would be refused, leaves it armed with nothing paid.</summary>
    /// <remarks>An armed drop in reach is put down on cursorTile itself (IItemDropPlacement.TryDropAt), by the same rule a drag onto that tile follows -- into a container there, or onto the ground -- and stays armed if it can't go there. On a shop it opens the trade instead (IShopDrops). A drop lands while the game is paused, as a drag does; an activation doesn't.</remarks>
    private void TryActivateArmed(Vector3Int? cursorTile, bool isMapClick, bool fallsBackFromUntargetableTile, bool standsInPlace = false, int? pointedAtEntityId = null)
    {
        if (ArmedLayerRefusal(isMapClick) is var layerRefusal && layerRefusal != LayerAimRefusal.None)
        {
            AimRefused?.Invoke((AimedDrop is null ? LayerRefusalText(layerRefusal, CurrentArmed) : null) ?? DropOnOtherLayerText);
            return;
        }

        if (mapViewState.ArmedDrop is { } drop)
        {
            if (cursorTile is { } shopTile && TryFindShopAt(shopTile, out var shopEntityId))
            {
                if (!IsArmedBlocked() && WhyNotTradedWith(shopEntityId, drop, shopTile, standsInPlace) is null && ShopDrops!.Trade(drop, shopEntityId, shopTile))
                {
                    DisarmDrop();
                }

                return;
            }

            if (!IsArmedBlocked() && cursorTile is { } dropTile && dropPlacement.TryDropAt(drop, dropTile) == ItemDropRefusal.None)
            {
                Disarm();
            }

            return;
        }

        if (RefusesActivationWhilePaused())
        {
            return;
        }

        if (!TryGetArmedActivator(out var activator) || !CanConfirmArmed())
        {
            return;
        }

        if (!TrySelectActivationTarget(CurrentArmed, activator, cursorTile, isMapClick, fallsBackFromUntargetableTile, out var aimedTile, out var selection, standsInPlace, pointedAtEntityId))
        {
            var spec = ArmedSpec(activator);
            if (cursorTile is { } refusedTile && WallStandsForFloorBeside(CurrentArmed, spec) && WalkAimTileFor(CurrentArmed, spec, refusedTile) is null)
            {
                AimRefused?.Invoke(CantAimThereText);
            }

            return;
        }

        if (targetingView.IsStoppedByUnseenWall(world.PlayerEntityId, ArmedSpec(activator), aimedTile))
        {
            AimRefused?.Invoke(CantAimThereText);
            return;
        }

        // A toggle item lit in Ground mode is dropped there: a tile the drop rule refuses leaves it armed, as an armed drop.
        if (TryGetArmedToggleDrop(out var toggleDrop) && !dropPlacement.CanLandAt(toggleDrop, aimedTile))
        {
            return;
        }

        QueueActivation(CurrentArmed, world.PlayerEntityId, aimedTile, selection);
        Disarm();
    }

    /// <summary>Where a use of activation (what is armed, or what a walk into range kept) with activator lands, with the cursor on cursorTile (null when it isn't on the map) -- one rule for every way to activate, and for the hover preview.</summary>
    /// <remarks>
    /// In order: a shape that is the same wherever it is aimed (TargetShapeResolver.IsAimIndependent) lands around the caster, whatever the mode. A GameTags.TargetingSelf
    /// action or item double-tapped, or used from the hotbar with the cursor off the map, lands on the player (a potion is
    /// drunk); a map click, or a single re-press over the map, follows the mode instead. Ground mode (the player's, or an activator that
    /// offers no other) lands on cursorTile when it is in reach -- a potion splashes there -- or, with
    /// fallsBackFromUntargetableTile, when cursorTile is one nothing may target (TargetingView.IsTargetableTile: a wall),
    /// on the tile in reach nearest it within MapViewState.TargetSearchDistanceTiles, ties going to the one nearer the
    /// player. Something being put down (IsPutDown) lands on cursorTile or nowhere, as a drop does. Target mode marks the target on cursorTile when it is in reach, the player included unless the targeting never marks its user; else, for a TargetingSelf map click, the
    /// player; else the target in reach nearest cursorTile, or nearest the player with the cursor off
    /// the map, within MapViewState.TargetSearchDistanceTiles of it, never the player -- among equally near ones a Blocking target, then a
    /// Tiny one, then a Phasing one (NearestTargetTile). False when there is nothing to land on.
    /// </remarks>
    /// <param name="fallsBackFromUntargetableTile">False for a tile that is a direction rather than the cursor (Dodge's WASD step), which lands there or nowhere.</param>
    /// <param name="aimedTile">The tile aimed at -- for Dodge, the tile it steps to.</param>
    /// <param name="isMapClick">A map click, or a single re-press of the slot with the cursor over the map, which is the same; false for a double-tap and for a re-press with the cursor off the map.</param>
    /// <param name="standsInPlace">A Shift-click or a double-tap (stand and use): a cursorTile out of reach is aimed at as far as reach goes toward it, the nearest tile in reach however far, rather than walked into range of or refused -- in Target mode, a target in reach near it first (NearestTargetTile), as a click there would mark.</param>
    /// <param name="pointedAtEntityId">The entity on cursorTile whose sprite the cursor is on, which Target mode marks before any other there.</param>
    private bool TrySelectActivationTarget(ArmedActivation activation, IActionActivator activator, Vector3Int? cursorTile, bool isMapClick, bool fallsBackFromUntargetableTile, out Vector3Int aimedTile, out TargetSelection selection, bool standsInPlace = false, int? pointedAtEntityId = null)
    {
        aimedTile = default;
        selection = default;

        var playerEntityId = world.PlayerEntityId;
        if (!transformView.TryGetTransform(playerEntityId, out var playerTransform))
        {
            return false;
        }

        var playerPosition = playerTransform.Position;
        var now = simulationClock.CurrentFrame;
        var targeting = SpecOf(activation, activator);

        // The mode is the player's as it is now, whenever it was armed -- a switch while armed changes what the confirm does,
        // as it changes the highlight -- unless the targeting offers only Ground.
        var mode = ModeOf(targeting);

        if (TargetShapeResolver.IsAimIndependent(targeting.Shape, targeting.Anchor))
        {
            aimedTile = playerPosition;
            selection = targetingView.Select(playerEntityId, activator, mode, playerPosition, now);
            return true;
        }

        var isSelfTargeting = IsSelfTargeting(activation) && !IsToggleActionPlacement(activation);
        if (isSelfTargeting && !isMapClick)
        {
            aimedTile = playerPosition;
            selection = targetingView.SelectEntity(playerEntityId, activator, playerEntityId);
            return true;
        }

        RefreshTargetableTiles(targeting, playerPosition, playerTransform.Size, cursorTile?.Z ?? mapViewState.CurrentMapLayer);
        var cursorTileInReach = cursorTile is { } tile && _aimableTiles.Contains(tile) ? cursorTile : null;
        var landsNearCursorTile = cursorTileInReach is null && !IsPutDown(activation);

        if (standsInPlace && landsNearCursorTile && cursorTile is { } outOfReachTile &&
            ((mode == TargetingMode.Target ? NearestTargetTile(nearestTo: outOfReachTile, tiebreakTile: playerPosition) : null) ??
             NearestAimableTileAtAnyDistance(nearestTo: outOfReachTile, tiebreakTile: playerPosition)) is { } tileInReachTowardCursor)
        {
            aimedTile = tileInReachTowardCursor;
            selection = targetingView.Select(playerEntityId, activator, mode, tileInReachTowardCursor, now, excludesCaster: true);
            return true;
        }

        if (mode == TargetingMode.Ground)
        {
            var groundTileInReach = cursorTileInReach;
            if (landsNearCursorTile && fallsBackFromUntargetableTile && cursorTile is { } untargetableTile && !targetingView.IsTargetableTile(playerEntityId, untargetableTile))
            {
                groundTileInReach = NearestAimableTile(nearestTo: untargetableTile, tiebreakTile: playerPosition);
            }

            if (groundTileInReach is not { } groundTile)
            {
                return false;
            }

            aimedTile = groundTile;
            selection = targetingView.Select(playerEntityId, activator, mode, groundTile, now);
            return true;
        }

        if (cursorTileInReach is { } hoveredTile && targetingView.MarkingPriorityAt(playerEntityId, hoveredTile, targeting.NeverMarksUser) is not null)
        {
            aimedTile = hoveredTile;
            selection = targetingView.Select(playerEntityId, activator, mode, hoveredTile, now, pointedAtEntityId);
            return true;
        }

        if (isSelfTargeting)
        {
            aimedTile = playerPosition;
            selection = targetingView.SelectEntity(playerEntityId, activator, playerEntityId);
            return true;
        }

        if (NearestTargetTile(nearestTo: cursorTile ?? playerPosition, tiebreakTile: playerPosition) is not { } nearestTargetTile)
        {
            return false;
        }

        aimedTile = nearestTargetTile;
        selection = targetingView.Select(playerEntityId, activator, mode, nearestTargetTile, now, excludesCaster: true);
        return true;
    }

    /// <summary>The tile the armed thing can be aimed at holding a target nearest nearestTo, no further from it than MapViewState.TargetSearchDistanceTiles; null when there is none.</summary>
    /// <remarks>
    /// Equally near tiles go to the one whose target Target mode prefers on a single tile (MarkingPriority: Blocking, then
    /// Tiny, then Phasing), then to the one nearer tiebreakTile. Reads _aimableTiles, which RefreshTargetableTiles has just
    /// brought up to date.
    /// </remarks>
    private Vector3Int? NearestTargetTile(Vector3Int nearestTo, Vector3Int tiebreakTile)
    {
        Vector3Int? nearestTile = null;
        var nearestRank = (NearestToDistance: int.MaxValue, Priority: int.MaxValue, TiebreakDistance: int.MaxValue);
        foreach (var tile in _aimableTiles)
        {
            if (!GridDistance.IsWithinRoundedRadius(nearestTo, tile, mapViewState.TargetSearchDistanceTiles) || TargetPriorityAt(tile) is not { } priority)
            {
                continue;
            }

            var rank = (GridDistance.ManhattanDistance(nearestTo, tile), (int)priority, GridDistance.ManhattanDistance(tiebreakTile, tile));
            if (rank.CompareTo(nearestRank) < 0)
            {
                nearestTile = tile;
                nearestRank = rank;
            }
        }

        return nearestTile;
    }

    /// <summary>The tile the armed thing can be aimed at nearest nearestTo, no further from it than MapViewState.TargetSearchDistanceTiles, ties going to the one nearer tiebreakTile; null when there is none.</summary>
    /// <remarks>Reads _aimableTiles, which RefreshTargetableTiles has just brought up to date.</remarks>
    private Vector3Int? NearestAimableTile(Vector3Int nearestTo, Vector3Int tiebreakTile)
    {
        _targetCandidateTilesBuffer.Clear();
        foreach (var tile in _aimableTiles)
        {
            if (GridDistance.IsWithinRoundedRadius(nearestTo, tile, mapViewState.TargetSearchDistanceTiles))
            {
                _targetCandidateTilesBuffer.Add(tile);
            }
        }

        return ClosestPointSelector.SelectClosest(nearestTo, tiebreakTile, CollectionsMarshal.AsSpan(_targetCandidateTilesBuffer));
    }

    /// <summary>The tile the armed thing can be aimed at nearest nearestTo however far that is, ties going to the one nearer tiebreakTile; null when nothing can be aimed at: where a Shift-click out of reach lands, as far as it reaches toward the cursor.</summary>
    /// <remarks>Reads _aimableTiles, which RefreshTargetableTiles has just brought up to date.</remarks>
    private Vector3Int? NearestAimableTileAtAnyDistance(Vector3Int nearestTo, Vector3Int tiebreakTile)
    {
        _targetCandidateTilesBuffer.Clear();
        _targetCandidateTilesBuffer.AddRange(_aimableTiles);
        return ClosestPointSelector.SelectClosest(nearestTo, tiebreakTile, CollectionsMarshal.AsSpan(_targetCandidateTilesBuffer));
    }

    /// <summary>The kind of target other than the player Target mode would mark on tile (TargetingView.MarkingPriorityAt), or null when there is none.</summary>
    private MarkingPriority? TargetPriorityAt(Vector3Int tile) =>
        targetingView.MarkingPriorityAt(world.PlayerEntityId, tile, excludesViewer: true);

    private bool IsSelfTargeting(ArmedActivation activation)
    {
        if (activation.ActionId is { } actionId)
        {
            return actionStateView.TryGetEffectiveAction(world.PlayerEntityId, actionId, out var action) && action.Tags.Has(GameTags.TargetingSelf);
        }

        return activation.ItemStackInstanceId is { } stackInstanceId &&
            inventoryView.TryGetStack(world.PlayerEntityId, stackInstanceId, out var stack) &&
            InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item) &&
            item.Tags.Has(GameTags.TargetingSelf);
    }

    /// <summary>Presentation only ever queues an activation request -- ActionActivationSystem is the only thing that applies gameplay effects. Mirrors PlayerCommands's own queue-and-let-a-system-consume pattern for movement. Closes every closable window here too (not just in ArmAction), so every path to an activation closes them.</summary>
    /// <param name="aimedTile">The tile confirmed -- for Dodge, the tile it steps to.</param>
    private void QueueActionActivation(int entityId, Guid actionId, Vector3Int aimedTile, TargetSelection selection)
    {
        Vector3Int? stepDirectionOnActivation = null;

        if (IsDodge(entityId, actionId) && transformView.TryGetTransform(entityId, out var casterTransform))
        {
            // DodgeActivation's own effect (DodgingComponent) always applies to the caster, not to
            // "whoever occupies the resolved target tile" -- for a directional dodge that tile is the
            // destination, where nobody stands yet when ActivationEffectResolver.Apply looks for
            // occupants, so the effect would never run. Aiming the effect at the caster's own
            // current tile guarantees an occupant is found there -- see DodgeActivation's own doc
            // comment for why it also reads SourceEntityId rather than TargetEntityId, in case
            // something else shares that tile. Dodge is Ground only, so this is all its selection is.
            selection = TargetSelection.Ground(casterTransform.Position) with { MaximumRange = selection.MaximumRange };
            stepDirectionOnActivation = DodgeFootprint.StepDirection(aimedTile, casterTransform.Position, casterTransform.Size);
        }

        uiLayers.CloseAllClosableWindows(ClosableWindowSweep.ForInput);

        playerCommands.QueueAction(actionId, selection, stepDirectionOnActivation);
    }

    /// <summary>Item counterpart to QueueActionActivation -- ItemActivationSystem is the only thing that applies its gameplay effects. See QueueActionActivation's own doc comment for why it also closes every closable window here.</summary>
    private void QueueItemActivation(uint stackInstanceId, TargetSelection selection, HotkeySlot? activatedFromSlot)
    {
        uiLayers.CloseAllClosableWindows(ClosableWindowSweep.ForInput);

        playerCommands.QueueItemActivation(stackInstanceId, selection, activatedFromSlot);
    }

    /// <summary>Dispatches a confirmed activation to activation's action or item -- what is armed, for a click (TryConfirmActivationAtTile) or a hotkey re-press (TryActivateArmedFromHotkey), or what a walk into range kept (TryActivateAtTile).</summary>
    private void QueueActivation(ArmedActivation activation, int entityId, Vector3Int aimedTile, TargetSelection selection)
    {
        if (activation.ActionId is { } actionId)
        {
            QueueActionActivation(entityId, actionId, aimedTile, selection);
        }
        else if (activation.ItemStackInstanceId is { } stackInstanceId)
        {
            QueueItemActivation(stackInstanceId, selection, activation.Slot);
        }
    }

    /// <summary>A drop's targeting as an activator, so an armed drop is previewed by the same rules as an action or item.</summary>
    /// <remarks>It lives here, not in Game: it is only a way to aim, and Game's activators are content, each with its codec.</remarks>
    private sealed class DropTargeting : IActionActivator
    {
        public static DropTargeting Instance { get; } = new();

        public TargetingSpec Targeting => ItemDrops.Targeting;

        public ActionTiming Timing { get; } = new(ActionTimingCategory.Immediate);
    }
}
