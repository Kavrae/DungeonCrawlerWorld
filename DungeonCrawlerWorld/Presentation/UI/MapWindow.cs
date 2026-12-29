using System.Runtime.InteropServices;
using UIEngine.TileMaps;
using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Actions;
using Game.Modules.Containers;
using Game.Modules.Core.Components;
using Game.Modules.ItemPiles;
using Presentation.Input;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.MapRendering;
using Presentation.UI.ColorPalettes;
using Presentation.UI.FloatingText;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.UI;

/// <summary>Displays a scrollable/zoomable viewport onto a single MapLayer of the game map at a time.</summary>
/// <remarks>
/// Hosts the map: MapRenderer draws the world, this window draws the targeting and selection
/// highlights and floating text over it, and routes its own input hooks (hotkeys, both mouse buttons)
/// to whichever collaborator actually owns that concern -- TileMapCamera (pan), ActionTargetingController
/// (arm/target/confirm), PlayerMovementController (WASD movement and a press that walks). MapWindow itself should stay thin glue
/// over those, not accumulate gameplay logic of its own.
///
/// Reads the world only through IMapViewQuery (PLAN-presentation-data-layer.md, Stage 2) -- never a
/// component pool. MapWindowArchitectureTests enforces that.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class MapWindow : Window, IContentDropTarget
{
    private readonly IMapViewQuery _mapView;
    private readonly MapViewState _mapViewState;
    private readonly TileMapCamera _camera;
    private readonly ActionTargetingController _actionTargeting;
    private readonly PlayerMovementController _playerMovement;
    private readonly ContextMenuController _contextMenuController;
    private readonly AdminContextMenuOptions _adminContextMenuOptions;
    private readonly PointerState _pointerState;
    private readonly FloatingTextController _floatingTextController;
    private readonly FloatingTextRenderer _floatingTextRenderer;
    private readonly MapRenderer _renderer;
    private readonly MapGameOverlay _overlay;
    private readonly MapDebugOverlay _debugOverlay;
    private readonly MapItemLabels _itemLabels;

    /// <summary>The names over item piles and corpses, shown while Left Alt is held.</summary>
    internal MapItemLabels ItemLabels => _itemLabels;

    /// <summary>This frame's "an earlier hotkey handler already used this key" set -- cleared and repopulated every OnHotkeysAction call, before PlayerMovementController.HandleInput reads it. See that class's own doc comment for why this exists (today: Dodge's directional confirm claiming WASD ahead of plain movement).</summary>
    private readonly HashSet<Keys> _claimedKeysThisFrame = [];

    /// <summary>The entities whose drawn sprites overhangs fade over this frame (OverhangFade). A field so it isn't reallocated per frame.</summary>
    private readonly List<int> _watchedEntityIds = [];
    private readonly List<MapGroundMark> _groundMarks = [];

    private readonly int _tileDepth;

    /// <summary>Whether the simulation is currently paused.</summary>
    /// <remarks>The player's own pause, toggled by Space while this window holds focus (see OnHotkeysAction), or the inspector's Edit mode (MapViewState.IsEditingComponents), which holds it while on. GameLoop.Update gates EcsContext.Update on this flag -- see the "Pause modality" TODO item for why this is one of several independent, not-yet-generalized pause sources GameLoop currently OR's together.</remarks>
    public bool IsPaused => _mapViewState.IsGamePaused;

    /// <summary>
    /// Lets Space's pause toggle (see OnHotkeysAction) check whether typed characters are going
    /// somewhere else (UiInputController.IsTakingTypedText) and skip if so -- e.g. typing a space
    /// into a search box, or into an open list's type-ahead search, must never also pause the
    /// game. Settable rather than a constructor dependency
    /// since UiInputController (the actual source of truth for "what's focused") is built after
    /// MapWindow -- see ShellBootstrapper.Build's own ordering notes. Null (before that
    /// wiring runs, and in tests that construct a MapWindow directly) means "assume nothing else
    /// is focused," matching today's unconditional behavior.
    /// </summary>
    public Func<bool>? IsTakingTypedText { get; set; }

    /// <summary>Opens an entity's items in the window they open in, once TryOpenContainer has allowed it -- ItemWindowCoordinator.OpenContainer.</summary>
    /// <remarks>Settable because the coordinator is built after MapWindow. Null (in tests that build a MapWindow alone) offers no "Open", "Loot" or "Trade" and opens nothing.</remarks>
    public Action<int, ContainerWindowKind>? OnOpenContainerRequested { get; set; }

    /// <summary>Moves everything a chest or pile holds to the player once TryTakeAll has allowed it -- ItemWindowCoordinator's, over LootCommands.TakeAll. Null offers no "Take All".</summary>
    public Action<int>? OnTakeAllRequested { get; set; }

    /// <summary>Whether Take All would move anything out of an entity -- ItemWindowCoordinator's, over LootCommands.CanTakeAll.</summary>
    public Func<int, bool> CanTakeAllFrom { get; set; } = static _ => true;

    /// <summary>
    /// Invoked whenever a map-tile click sets Basic inspection (see SelectMapNodes) or the
    /// right-click "Inspect" option sets Detail inspection (see TryOpenEntityContextMenuAt) --
    /// lets ShellBootstrapper un-minimize InspectionWindow without MapWindow needing a direct
    /// reference to it, the same settable-delegate shape OnOpenContainerRequested above already uses.
    /// </summary>
    public Action? OnInspectionOpened { get; set; }

    /// <summary>Internal, not private, so tests can inspect an opened corpse context menu (its option list, an option's Enabled state) without needing to also thread one through every existing MapWindow test helper's return tuple.</summary>
    internal ContextMenuController ContextMenuController => _contextMenuController;

    /// <summary>Constructs the map viewport, wired to the world/camera/targeting/movement collaborators it renders and delegates input to.</summary>
    public MapWindow(
        ElementServices services,
        IMapViewQuery mapView,
        MapViewState mapViewState,
        EventBus eventBus,
        TileMapCamera camera,
        MapRenderer renderer,
        MapGameOverlay overlay,
        MapDebugOverlay debugOverlay,
        MapItemLabels itemLabels,
        ActionTargetingController actionTargeting,
        PlayerMovementController playerMovement,
        ContextMenuController contextMenuController,
        FloatingTextController floatingTextController,
        FloatingTextRenderer floatingTextRenderer,
        AdminContextMenuOptions adminContextMenuOptions,
        PointerState pointerState) : base(services)
    {
        _mapView = mapView;
        _mapViewState = mapViewState;

        _camera = camera;
        _cameraFollow = new TileMapCameraFollow(camera, GameMapView.PlayerFollow);
        _renderer = renderer;
        _overlay = overlay;
        _debugOverlay = debugOverlay;
        _itemLabels = itemLabels;
        mapViewState.EntityPicker = new LabelsFirstEntityPicker(itemLabels, renderer.EntityPicker);
        _actionTargeting = actionTargeting;
        _playerMovement = playerMovement;
        _contextMenuController = contextMenuController;
        _adminContextMenuOptions = adminContextMenuOptions;
        _pointerState = pointerState;
        _floatingTextController = floatingTextController;
        _floatingTextRenderer = floatingTextRenderer;

        _actionTargeting.WalkToUseRequested += WalkToUse;

        // The renderer's cached images are told when the terrain under them changes -- World.SetTerrain
        // and World.SetStructure publish these for every runtime change, streaming per row.
        eventBus.Subscribe<TerrainChangedEvent>(changed => _renderer.InvalidateTerrainIn(new MapBounds(changed.X, changed.Y, changed.X + 1, changed.Y + 1, Depth: 1)));
        eventBus.Subscribe<StructureChangedEvent>(changed => _renderer.InvalidateTerrainIn(new MapBounds(changed.Position.X, changed.Position.Y, changed.Position.X + 1, changed.Position.Y + 1, Depth: 1)));
        eventBus.Subscribe<TerrainLoadedEvent>(loaded => _renderer.InvalidateTerrainIn(loaded.Area));
        eventBus.Subscribe<TerrainUnloadingEvent>(unloading => _renderer.InvalidateTerrainIn(unloading.Area));

        _tileDepth = mapView.Bounds.Depth;
    }

    /// <summary>One-time setup once this window's own content size is known -- camera sizing and the initial camera position.</summary>
    /// <remarks>Snaps the camera to the player's spawn position if it already exists at this point. In real gameplay the player already exists by the time this ever runs -- WorldSessionBootstrapper.Build spawns it before ShellBootstrapper.Build ever constructs a MapWindow -- but this still has to tolerate the player not existing, for a MapWindow built directly (e.g. tests) without going through that same sequence.</remarks>
    public override void Initialize()
    {
        base.Initialize();

        _camera.Initialize(ContentSize);

        SetCurrentMapLayer(_mapViewState.CurrentMapLayer);

        if (TryGetPlayerPosition(out var playerPosition))
        {
            SnapCameraToPlayer(playerPosition);
            _lastKnownPlayerPosition = playerPosition;
        }
    }

    private readonly TileMapCameraFollow _cameraFollow;

    /// <summary>Whether the press now held on the map started no walk (a Ctrl+click, an armed confirm, a cancel or menu click, a drag), so the camera waits for its release: what was under the cursor at the press must still be there when the click lands.</summary>
    private bool _pressHoldsCamera;

    /// <summary>Whether the camera follows the player when they move: only Admin Mode's panning stops it; Home, or Admin Mode switched off, resumes it.</summary>
    private bool _cameraFollowsPlayer = true;

    /// <summary>The player's position as last seen by Update, which tells a step from a jump by it.</summary>
    private Vector3Int _lastKnownPlayerPosition;

    /// <summary>Admin Mode as of the last Update, so the frame it is switched off homes the camera on the player.</summary>
    private bool _wasAdminModeOn = AdminMode.IsOn;

    /// <summary>Per-frame camera-follow and hover-tracking.</summary>
    /// <remarks>
    /// The slides (MapEntityMotion) come first: floating text, the camera and the pointer all read where entities are drawn.
    /// The camera follows a step after a pause (TileMapCameraFollow) and snaps to a jump, and only while it follows the
    /// player -- Admin Mode's camera drag decouples it until Home recouples it.
    /// Switching Admin Mode off homes the camera too, as Home does.
    /// </remarks>
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        _mapViewState.EntityMotion.Update(_mapViewState.Sight, _camera);
        FinishArrivalOnceDrawnThere();
        _actionTargeting.Tick();
        _floatingTextController.Update();

        if (_camera.RefreshScrollLimitsIfBoundsChanged())
        {
            _renderer.InvalidateTerrain();
        }

        if (_wasAdminModeOn && !AdminMode.IsOn)
        {
            HomeCameraOnPlayer();
        }
        _wasAdminModeOn = AdminMode.IsOn;

        FollowPlayer((float)gameTime.ElapsedGameTime.TotalSeconds);
        ReturnFromLayerNoLongerSensed();

        _itemLabels.Update(isShown: (_pointerState.HeldModifiers & KeyModifiers.Alt) != 0);

        // Over another window (the hotbar, a menu), the tile beneath it isn't hovered: the cursor isn't on the map. Nor is
        // one while something is dragged: a drop never confirms an armed action, so no preview invites one -- unless the
        // drag armed a drop (DragDropArming), whose preview shows where the release will put it.
        _actionTargeting.UpdateHoveredTile(IsPointerOver && (!_pointerState.ContentDrag.Visible || _mapViewState.ArmedDrop is not null) ? _pointerState.CursorPosition : null, ContentAbsolutePosition, isShiftHeld: (_pointerState.HeldModifiers & KeyModifiers.Shift) != 0);

        _lastClickPick = null;
        HoveredClick = DecideHoveredClick();

        // Last, after the camera-follow above, so a frame that re-centres rebuilds the renderer's
        // images against the new scroll position.
        _renderer.Update(_mapViewState.CurrentMapLayer);
    }

    /// <summary>Opens the chest or shop a walk has reached once the player's last step has finished sliding.</summary>
    private void FinishArrivalOnceDrawnThere()
    {
        Vector3Int? position = TryGetPlayerPosition(out var playerPosition) ? playerPosition : null;
        var motion = _mapViewState.EntityMotion;
        _playerMovement.UpdateArrival(
            position,
            isSliding: motion.OffsetOf(_mapView.PlayerEntityId, playerPosition) != Vector2.Zero,
            hasDodged: position is not null && motion.IsDodgingTo(_mapView.PlayerEntityId, playerPosition));
    }

    private void FollowPlayer(float elapsedSeconds)
    {
        if (!_mapView.TryGetOccupant(_mapView.PlayerEntityId, out var player))
        {
            return;
        }

        var position = player.Position;
        var hasMoved = position != _lastKnownPlayerPosition;
        var isJump = position.Z != _lastKnownPlayerPosition.Z
            || System.Math.Max(System.Math.Abs(position.X - _lastKnownPlayerPosition.X), System.Math.Abs(position.Y - _lastKnownPlayerPosition.Y)) > 1;
        if (position.Z != _lastKnownPlayerPosition.Z)
        {
            SetCurrentMapLayer(position.Z);
        }

        _lastKnownPlayerPosition = position;
        if (!_cameraFollowsPlayer)
        {
            return;
        }

        var drawnPosition = new Vector2(position.X, position.Y) + _mapViewState.EntityMotion.OffsetOf(_mapView.PlayerEntityId, position);
        if (isJump)
        {
            _cameraFollow.SnapTo(drawnPosition);
            return;
        }

        _cameraFollow.Update(_mapViewState.EntityMotion.HasSimulationAdvanced ? elapsedSeconds : 0f, new TileGround(drawnPosition, new Vector2(player.Size.X, player.Size.Y)), hasMoved, IsCameraHeld());
    }

    /// <summary>Shows the player's own layer again once the sense that let them view another has ended.</summary>
    private void ReturnFromLayerNoLongerSensed()
    {
        if (IsShowingAnotherLayer(out var playerPosition) && !_mapViewState.Sight.CanView(_mapViewState.CurrentMapLayer))
        {
            SetCurrentMapLayer(playerPosition.Z);
        }
    }

    /// <summary>Whether the map shows another layer than the one the player is on, where they can only look.</summary>
    private bool IsShowingAnotherLayer(out Vector3Int playerPosition) =>
        TryGetPlayerPosition(out playerPosition) && playerPosition.Z >= 0 && playerPosition.Z != _mapViewState.CurrentMapLayer;

    /// <summary>Whether a press that started no walk is still down on the map, or something dragged is over it.</summary>
    private bool IsCameraHeld()
    {
        _pressHoldsCamera &= _pointerState.IsButtonHeld;
        return _pressHoldsCamera || (_pointerState.ContentDrag.Visible && IsPointerOver);
    }

    /// <summary>
    /// Delegates to ActionTargetingController.UpdateHoveredTile -- kept as a method on MapWindow
    /// (internal, not private) since MapWindowTests exercises it directly the same way it does
    /// Window.HandleHotkeys, simulating a mouse position without a real OS cursor.
    /// </summary>
    internal void UpdateHoveredTile(Point? mousePosition) => _actionTargeting.UpdateHoveredTile(mousePosition, ContentAbsolutePosition);

    /// <summary>Read-only view of the armed ability's current hit-footprint -- see ActionTargetingController.HoveredFootprint.</summary>
    internal TileSet HoveredFootprint => _actionTargeting.HoveredFootprint;

    /// <inheritdoc cref="ActionTargetingController.IsArmedConfirmRefused"/>
    internal bool IsArmedConfirmRefused => _actionTargeting.IsArmedConfirmRefused;

    private bool TryGetPlayerPosition(out Vector3Int position)
    {
        var found = _mapView.TryGetOccupant(_mapView.PlayerEntityId, out var player);
        position = player.Position;
        return found;
    }

    /// <summary>Follows the player again and centres on them, on their layer: Home, and Admin Mode switched off.</summary>
    private void HomeCameraOnPlayer()
    {
        _cameraFollowsPlayer = true;
        if (TryGetPlayerPosition(out var playerPosition))
        {
            SnapCameraToPlayer(playerPosition);
        }
    }

    private void SnapCameraToPlayer(Vector3Int position)
    {
        SetCurrentMapLayer(position.Z);
        _cameraFollow.SnapTo(new Vector2(position.X, position.Y));
    }

    /// <summary>The single place [0, _tileDepth - 1] clamping happens for MapViewState.CurrentMapLayer -- shared by ChangeLayer, SnapToPlayer, and Initialize's own re-clamp against whatever depth this particular Map turns out to have.</summary>
    private void SetCurrentMapLayer(int layer)
    {
        _mapViewState.CurrentMapLayer = System.Math.Clamp(layer, 0, _tileDepth - 1);
    }

    /// <summary>Draws one frame of the map viewport: the world (MapRenderer) with the selection's ring on its ground, then targeting highlights, then Admin Mode's debug lines, then floating text.</summary>
    /// <remarks>The selection ring lies on the ground, so the renderer draws it under what stands there; targeting highlights come after the world so they land on whatever is on the tile -- terrain, an occupant's sprite or glyph, or glow -- with no depth buffer to sort them.</remarks>
    public override void DrawContent(GameTime gameTime)
    {
        var spriteBatch = Render.Batch;

        var inspectedEntityId = _mapViewState.InspectedEntityId >= 0 && _mapViewState.Sight.CanSee(_mapViewState.InspectedEntityId) ? _mapViewState.InspectedEntityId : -1;
        OverhangFade.CollectWatchedEntities(_watchedEntityIds, _mapView.PlayerEntityId, _mapViewState.InspectionMode, inspectedEntityId);
        _overlay.CollectGroundMarks(_groundMarks);
        AddHoveredMark(_groundMarks);
        _renderer.Draw(_mapViewState.CurrentMapLayer, _watchedEntityIds, _groundMarks);
        _overlay.Draw(spriteBatch);
        _debugOverlay.Draw(spriteBatch);
        _floatingTextRenderer.Draw(spriteBatch, _mapViewState.CurrentMapLayer);
        _itemLabels.Draw(spriteBatch, IsPointerOver ? PointInView(_pointerState.CursorPosition) : null);
    }

    /// <summary>The hovered tile's outline: around the footprint of the entity a press here would act on, else the tile under the cursor once the player has explored it. Nothing while something is dragged.</summary>
    /// <remarks>With Ctrl held the click inspects, so it is around the player too when the cursor is on them.</remarks>
    internal void AddHoveredMark(List<MapGroundMark> groundMarks)
    {
        var target = (_pointerState.HeldModifiers & KeyModifiers.Control) != 0 ? MapPickTarget.Anything : MapPickTarget.AnythingButPlayer;
        if (!IsPointerOver || _pointerState.ContentDrag.Visible || !TryGetHoveredHit(_pointerState.CursorPosition, target, out var hit))
        {
            return;
        }

        if (hit.PickedEntityId is { } entityId && _mapView.TryGetOccupant(entityId, out var occupant))
        {
            groundMarks.Add(MapGroundMark.Outline(new Point(occupant.Position.X, occupant.Position.Y), occupant.Size, MapPointerPalette.HoveredOutlineColor));
        }
        else if (_mapViewState.Sight.IsExplored(hit.GroundTile.X, hit.GroundTile.Y, hit.GroundTile.Z))
        {
            groundMarks.Add(MapGroundMark.Outline(new Point(hit.GroundTile.X, hit.GroundTile.Y), new Vector2Byte(1, 1), MapPointerPalette.HoveredOutlineColor));
        }
    }

    private Point PointInView(Point screenPosition) =>
        new((int)(screenPosition.X - ContentAbsolutePosition.X), (int)(screenPosition.Y - ContentAbsolutePosition.Y));

    /// <summary>What the cursor says when Page Up or Page Down finds a layer the player can't sense.</summary>
    public const string LayerNotSensedText = "You can't sense that layer";

    /// <summary>Raised when ChangeLayer is refused, the player not sensing the layer it would show.</summary>
    public event Action? LayerViewRefused;

    /// <summary>Switches the single MapLayer this window renders, by delta layers, to one the player may view: their own or one they can sense (IMapSight.CanView), every layer in Admin Mode.</summary>
    /// <remarks>
    /// Stored on MapViewState.CurrentMapLayer, not locally, so SelectionWindowContent can scope
    /// the inspector to the same layer this window is actually showing. Called from OnHotkeysAction (Page Up/Down).
    /// </remarks>
    /// <param name="delta">Layers to move by -- positive moves up, negative moves down (clamped to the map's own depth by SetCurrentMapLayer).</param>
    public void ChangeLayer(int delta)
    {
        var layer = System.Math.Clamp(_mapViewState.CurrentMapLayer + delta, 0, _tileDepth - 1);
        if (!_mapViewState.Sight.CanView(layer))
        {
            LayerViewRefused?.Invoke();
            return;
        }

        SetCurrentMapLayer(layer);
    }

    /// <summary>Scrolls the camera by scrollChange tiles, clamped against the map edge.</summary>
    /// <param name="scrollChange">The requested scroll delta, in tiles.</param>
    public void UpdateScrollPosition(Point scrollChange)
    {
        _camera.ScrollBy(scrollChange);
    }

    /// <summary>Sets MapViewState.SelectedMapNodePosition to whatever map tile mousePosition resolves to, if any.</summary>
    /// <remarks>A miss (cursor off the map) is a no-op -- the previous selection, if any, stays selected rather than being cleared by clicking empty space. This is the ordinary inspector click-select path; see OnContentClickAction for why an armed ability/item's click-to-confirm takes over first when something is armed.</remarks>
    /// <param name="mousePosition">The raw mouse position (e.g. from Mouse.GetState()), not pre-translated to this window's content area -- resolved against ContentAbsolutePosition internally, the same as UpdateHoveredTile/TryConfirmActivation.</param>
    public void SelectMapNodes(Point mousePosition)
    {
        if (TryGetPointerHit(mousePosition, out var hit))
        {
            _mapViewState.SelectedMapNodePosition = new Point(hit.Tile.X, hit.Tile.Y);
            _mapViewState.InspectionMode = InspectionMode.Basic;
            _mapViewState.InspectedEntityId = -1;
            OnInspectionOpened?.Invoke();
        }
    }

    /// <summary>
    /// A press of the Move button, as it goes down: on a container, pile, corpse or shop the player can open, open it, or
    /// walk to it and then open it; on something that can be attacked, use the default attack on it (TryAttack), or walk up to it with
    /// none bound; on anything else alive, walk up to it; otherwise walk to the tile -- with Alt, Force Move to the
    /// tile, refused when it is blocked, unless the press is on an item label, which goes to what it names. Not while anything is
    /// armed (the click confirms it) nor with Ctrl held (the click inspects). With Shift held (stand) it only ever attacks, from where the player is.
    /// </summary>
    /// <returns>False when it leaves the press to the click.</returns>
    private bool TryActOnPress(Point mousePosition, KeyModifiers modifiers)
    {
        var action = DecideClick(mousePosition, modifiers);
        switch (action.Kind)
        {
            case MapClickKind.None:
            case MapClickKind.Inspect:
                return false;

            case MapClickKind.OnAnotherLayer:
                _playerMovement.Refuse(action.Tile, OtherLayerText);
                return false;

            case MapClickKind.AttackInPlace:
                _isPressOnEntity = TryAttack(action.EntityId, action.Tile, standsInPlace: true);
                return _isPressOnEntity;
        }

        _isPressForceMove = (modifiers & KeyModifiers.Alt) != 0;
        _isPressOnEntity = action.Kind is MapClickKind.OpenContainer or MapClickKind.AttackOrWalkUpTo;
        switch (action.Kind)
        {
            case MapClickKind.OpenContainer:
                OpenOrWalkToContainer(action.EntityId, action.Tile);
                break;

            case MapClickKind.AttackOrWalkUpTo:
                if (!TryAttack(action.EntityId, action.Tile))
                {
                    _playerMovement.WalkToEntity(action.EntityId, action.Tile, arrivalLabel: null, onArrival: null);
                }

                break;

            default:
                _playerMovement.WalkTo(action.Tile, isForceMove: action.Kind == MapClickKind.ForceMove);
                break;
        }

        return true;
    }

    /// <summary>What a click of the Move button at mousePosition with these modifiers does, without doing it -- the one answer the press, the click and the cursor text read.</summary>
    /// <remarks>Anything armed takes the click first, then Ctrl (inspect), then Shift (stand). Asked every frame the pointer is over the map.</remarks>
    internal MapClickAction DecideClick(Point mousePosition, KeyModifiers modifiers)
    {
        if (_mapViewState.IsAnythingArmed)
        {
            return _actionTargeting.ArmedLayerRefusalText is { } armedRefusal ? new MapClickAction(MapClickKind.None, Text: armedRefusal, IsRefused: true) : default;
        }

        if ((modifiers & KeyModifiers.Control) != 0)
        {
            return TryGetClickHit(mousePosition, MapPickTarget.Anything, out var inspected) ? new MapClickAction(MapClickKind.Inspect, inspected.Tile, Text: InspectText) : default;
        }

        if (!TryGetClickHit(mousePosition, MapPickTarget.AnythingButPlayer, out var hit))
        {
            return default;
        }

        if (IsShowingAnotherLayer(out _))
        {
            return new MapClickAction(MapClickKind.OnAnotherLayer, hit.Tile, Text: OtherLayerText, IsRefused: true);
        }

        var isAltHeld = (modifiers & KeyModifiers.Alt) != 0;
        if ((modifiers & KeyModifiers.Shift) != 0)
        {
            return isAltHeld ? default : DecideClickInPlace(hit);
        }

        if (isAltHeld && !hit.IsOnItemLabel)
        {
            return IsKnownBlocked(hit.GroundTile)
                ? new MapClickAction(MapClickKind.ForceMove, hit.GroundTile, Text: PlayerMovementController.TileBlockedText, IsRefused: true)
                : new MapClickAction(MapClickKind.ForceMove, hit.GroundTile, Text: ForceMoveText);
        }

        foreach (var entityId in hit.OccupantEntityIds)
        {
            if (entityId == _mapView.PlayerEntityId)
            {
                continue;
            }

            var interaction = _mapView.GetInteraction(entityId);
            if (interaction.WindowKind != ContainerWindowKind.None)
            {
                return new MapClickAction(MapClickKind.OpenContainer, hit.Tile, entityId, OpenOptionLabel(in interaction));
            }

            if (_mapView.TryGetOccupant(entityId, out var occupant) && !occupant.IsDead)
            {
                return new MapClickAction(MapClickKind.AttackOrWalkUpTo, hit.Tile, entityId, AttackText(in interaction));
            }
        }

        return new MapClickAction(MapClickKind.Walk, hit.GroundTile);
    }

    private bool IsKnownBlocked(Vector3Int tile) => _playerMovement.Walk?.IsKnownBlockedAt(tile) ?? false;

    /// <summary>With Shift held the player stands: the click only attacks the topmost thing under it.</summary>
    private MapClickAction DecideClickInPlace(MapPointerHit hit)
    {
        foreach (var entityId in hit.OccupantEntityIds)
        {
            if (entityId != _mapView.PlayerEntityId)
            {
                return new MapClickAction(MapClickKind.AttackInPlace, hit.Tile, entityId, AttackText(_mapView.GetInteraction(entityId)));
            }
        }

        return default;
    }

    /// <summary>The name of the default attack a click uses on the entity; null when it wouldn't attack: nothing bound, not something a click attacks, or paused, when an attack is refused.</summary>
    private string? AttackText(in EntityInteractionView interaction) =>
        interaction.CanBeAttacked && !IsPaused ? _playerMovement.DefaultAttackName : null;

    private const string InspectText = "Inspect";

    /// <summary>What the cursor says over the map, and when it is clicked, while it shows another layer than the player's.</summary>
    public const string OtherLayerText = "Not on your layer";

    private const string ForceMoveText = "Force Move";

    /// <summary>What a click of the Move button under the cursor would do now (DecideClick); nothing with the cursor not on the map, a drag, or a button already down, whose held walk ignores what the cursor passes over.</summary>
    internal MapClickAction HoveredClick { get; private set; }

    private MapClickAction DecideHoveredClick() =>
        IsPointerOver && !_pointerState.ContentDrag.Visible && !_pointerState.IsButtonHeld
            ? DecideClick(_pointerState.CursorPosition, _pointerState.HeldModifiers)
            : default;

    /// <summary>Uses the default attack on entityId (PlayerMovementController.Attack) -- a press on it and its menu's "Attack". False only when a press has nothing to attack with, or nothing to attack: a refusal is said at the cursor.</summary>
    internal bool TryAttack(int entityId, Vector3Int entityTile, bool standsInPlace = false)
    {
        if (_playerMovement.DefaultAttackBlocker is null || !_mapView.GetInteraction(entityId).CanBeAttacked)
        {
            return false;
        }

        _playerMovement.Attack(entityId, entityTile, IsPaused, standsInPlace);
        return true;
    }

    /// <summary>While the Move button stays down after a press on the ground, the walk follows the cursor (PlayerMovementController.HoldWalkTo), searching only at the next step -- once the cursor has moved a drag's distance from where it went down, so a click held still keeps its walk while the camera follows the player. A press on a container or creature keeps it until the button is let go, wherever the cursor goes.</summary>
    private void HoldWalk(Point mousePosition, bool isDrag)
    {
        if (!isDrag || _mapViewState.IsAnythingArmed || _isPressOnEntity || IsShowingAnotherLayer(out _) || !TryGetPointerHit(mousePosition, MapPickTarget.AnythingButPlayer, out var hit))
        {
            return;
        }

        _playerMovement.HoldWalkTo(hit.GroundTile, _isPressForceMove);
    }

    /// <summary>Whether Alt was held as the Move button went down: the held walk is Force Move too.</summary>
    private bool _isPressForceMove;

    /// <summary>Whether the Move button went down on a container or creature: the press's walk to it is held to the end, never steered by the cursor.</summary>
    private bool _isPressOnEntity;

    /// <summary>One button's press on the map, from as it goes down until its click is dealt with.</summary>
    private sealed class MapPress(MapMouseButton button, MapMouseAction action, Point position, KeyModifiers modifiers)
    {
        public MapMouseButton Button { get; } = button;

        /// <summary>What the button did as it went down.</summary>
        public MapMouseAction Action { get; } = action;

        public Point Position { get; } = position;

        public KeyModifiers Modifiers { get; } = modifiers;

        /// <summary>Whether it started the player's walk or attack, so holding it steers.</summary>
        public bool HasStartedWalk { get; set; }

        /// <summary>Whether it drags the camera.</summary>
        public bool IsPanning { get; set; }

        public bool IsDrag { get; set; }
    }

    private MapPress? _leftPress;
    private MapPress? _rightPress;

    private MapMouseAction ActionOf(MapMouseButton button) => _mapViewState.MouseButtons.ActionOf(button, _mapViewState.IsAnythingArmed);

    /// <remarks>Taken only when something follows it as it is held: a walk, a camera drag, or a cancel or menu click, which a drag calls off.</remarks>
    protected override bool OnContentPressAction(Point mousePosition, KeyModifiers modifiers)
    {
        _leftPress = BeginPress(MapMouseButton.Left, mousePosition, modifiers);
        return _leftPress.HasStartedWalk || _leftPress.IsPanning || _leftPress.Action == MapMouseAction.CancelOrMenu;
    }

    protected override void OnContentPressHeldAction(Point mousePosition, bool isDrag) => HoldPress(_leftPress, mousePosition, isDrag);

    protected override void OnContentPressReleasedAction(Point mousePosition, bool isDrag) => ReleasePress(_leftPress, isDrag);

    protected override bool OnContentClickAction(Point mousePosition)
    {
        var press = _leftPress;
        _leftPress = null;
        Click(MapMouseButton.Left, press, mousePosition, InputModifiers);
        return true;
    }

    /// <remarks>Only to move or confirm. A right press that cancels or opens the menu stays a right tap, and one that also drags the camera a right drag.</remarks>
    protected override bool TakesRightPress => ActionOf(MapMouseButton.Right) != MapMouseAction.CancelOrMenu;

    protected override void OnRightPressAction(Point mousePosition, KeyModifiers modifiers) => _rightPress = BeginPress(MapMouseButton.Right, mousePosition, modifiers);

    protected override void OnRightPressHeldAction(Point mousePosition, bool isDrag) => HoldPress(_rightPress, mousePosition, isDrag);

    protected override void OnRightPressReleasedAction(Point mousePosition, bool isDrag)
    {
        var press = _rightPress;
        _rightPress = null;
        ReleasePress(press, isDrag);
        if (press is not null && ContentRectangle.Contains(mousePosition))
        {
            Click(MapMouseButton.Right, press, mousePosition, press.Modifiers);
        }
    }

    private MapPress BeginPress(MapMouseButton button, Point mousePosition, KeyModifiers modifiers)
    {
        var press = new MapPress(button, ActionOf(button), mousePosition, modifiers);
        press.HasStartedWalk = press.Action == MapMouseAction.Move && TryActOnPress(mousePosition, modifiers);
        press.IsPanning = button == _mapViewState.MouseButtons.PanButton && TryBeginPan();
        _pressHoldsCamera = !press.HasStartedWalk;
        return press;
    }

    private void HoldPress(MapPress? press, Point mousePosition, bool isDrag)
    {
        if (press is null)
        {
            return;
        }

        if (press.HasStartedWalk)
        {
            HoldWalk(mousePosition, isDrag);
        }

        if (press.IsPanning)
        {
            PanTo(new Vector2(mousePosition.X - press.Position.X, mousePosition.Y - press.Position.Y));
        }
    }

    private void ReleasePress(MapPress? press, bool isDrag)
    {
        if (press is null)
        {
            return;
        }

        press.IsDrag = isDrag;
        if (press.IsPanning)
        {
            EndPan();
        }
    }

    /// <summary>
    /// What a click of button does, once it is let go. It confirms what is armed -- or, when that can't be used there from
    /// where the player stands but could be from somewhere, walks into range and confirms on arrival -- with Alt, a Force Move into range.
    /// With Shift (stand and use), or with the player's Walk Into Range setting off, it never walks: it lands as far as reach goes toward the clicked tile. With nothing
    /// armed, Ctrl+click of the Move button is the inspector's click-select; a plain one's press already walked. The other button cancels, or opens the menu.
    /// </summary>
    /// <remarks>
    /// Something armed or disarmed while the button was held can change what it does. A press that moved or confirmed then
    /// never cancels or opens a menu as it ends, nor the other way around: holding the right button to walk and pressing a
    /// spell's key mustn't cancel the spell as the button is let go.
    /// </remarks>
    /// <param name="press">Null for a click whose press the map wasn't told of.</param>
    private void Click(MapMouseButton button, MapPress? press, Point mousePosition, KeyModifiers modifiers)
    {
        var action = ActionOf(button);
        if (press is not null && (press.Action == MapMouseAction.CancelOrMenu) != (action == MapMouseAction.CancelOrMenu))
        {
            return;
        }

        if (press is { IsDrag: true } && (press.IsPanning || action == MapMouseAction.CancelOrMenu))
        {
            return;
        }

        switch (action)
        {
            case MapMouseAction.Confirm:
                _actionTargeting.TryConfirmActivation(mousePosition, ContentAbsolutePosition, isForceMove: (modifiers & KeyModifiers.Alt) != 0, isShiftHeld: (modifiers & KeyModifiers.Shift) != 0);
                break;

            case MapMouseAction.CancelOrMenu:
                CancelOrOpenMenu(mousePosition);
                break;

            case MapMouseAction.Move when DecideClick(mousePosition, modifiers).Kind == MapClickKind.Inspect:
                SelectMapNodes(mousePosition);
                break;
        }
    }

    /// <summary>Walks into range of armedWalk's aim and uses it on arrival, disarming it once the walk has taken it over -- the one path an armed click, a re-press of the armed slot and a drag released out of reach take.</summary>
    private void WalkToUse(ArmedWalk armedWalk, bool isForceMove)
    {
        var activation = armedWalk.Activation;
        if (activation.Drop is not null && _mapView.FindDropReceiverAt(armedWalk.Selection.AimedTile, out _) == DropReceiverKind.Container)
        {
            armedWalk = armedWalk with { Label = DropCursorText.AddText };
        }

        if (_playerMovement.WalkToUse(armedWalk, IsPaused, () => UseOnArrival(activation), isForceMove))
        {
            _actionTargeting.DisarmIfArmed(activation);
        }
    }

    /// <summary>Uses what a walk into range set out to use, on arrival, at the aim as it stands now (a marked entity followed) -- whatever has been armed since, which stays armed: arming something only shows its reach. When it can't be used, the cursor says why and nothing is armed again.</summary>
    private void UseOnArrival(ArmedActivation activation)
    {
        if (_playerMovement.Walk is { } walk && _actionTargeting.TryActivateAtTile(activation, walk.AimedTile, walk.FollowedEntityId) is { } refusal)
        {
            _playerMovement.Refuse(walk.AimedTile, refusal);
        }
    }

    /// <summary>Opens entityId's items when the player can reach them now; when only distance stands in the way, walks until the footprints touch and opens them then -- the one path a click and the menu's "Open"/"Loot"/"Trade" take. Refused, the cursor says why.</summary>
    /// <param name="onOpened">Runs once they are open, at once or on arrival; never when they aren't.</param>
    internal bool OpenOrWalkToContainer(int entityId, Vector3Int entityTile, Action? onOpened = null)
    {
        if (TryOpenContainer(entityId))
        {
            _playerMovement.DropWaitingArrival();
            onOpened?.Invoke();
            return true;
        }

        var interaction = _mapView.GetInteraction(entityId);
        if (OnOpenContainerRequested is null)
        {
            return false;
        }

        if (interaction.AccessRefusal == ContainerAccessRefusal.OutOfReach)
        {
            return _playerMovement.WalkToEntity(entityId, entityTile, OpenOptionLabel(interaction), () => OpenContainerOrSayWhy(entityId, entityTile, onOpened));
        }

        SayWhyContainerIsRefused(interaction.AccessRefusal, entityTile);
        return false;
    }

    /// <summary>Opens entityId's items on arrival beside it, or says why not (its loot reserved, which only reach could hide until then).</summary>
    private void OpenContainerOrSayWhy(int entityId, Vector3Int entityTile, Action? onOpened)
    {
        if (TryOpenContainer(entityId))
        {
            onOpened?.Invoke();
            return;
        }

        SayWhyContainerIsRefused(_mapView.GetInteraction(entityId).AccessRefusal, entityTile);
    }

    private void SayWhyContainerIsRefused(ContainerAccessRefusal refusal, Vector3Int entityTile)
    {
        if (refusal == ContainerAccessRefusal.LootReserved && !AllowsAccess(refusal))
        {
            _playerMovement.Refuse(entityTile, DropRefusalText.LootReserved);
        }
    }

    /// <summary>Opens entityId's items in their window, if it has one the player can reach now (ContainerAccess, AllowsAccess) -- what OpenOrWalkToContainer opens through, at once or on arrival.</summary>
    internal bool TryOpenContainer(int entityId)
    {
        var interaction = _mapView.GetInteraction(entityId);
        if (OnOpenContainerRequested is not { } openContainer || interaction.WindowKind == ContainerWindowKind.None || !AllowsAccess(interaction.AccessRefusal))
        {
            return false;
        }

        openContainer(entityId, interaction.WindowKind);
        return true;
    }

    /// <summary>A chest or an item pile -- a container whose items open in a loot window, not a corpse -- offers Take All on the map, as its loot window does.</summary>
    private static bool OffersTakeAll(in EntityInteractionView interaction) =>
        interaction.WindowKind == ContainerWindowKind.Loot && interaction.IsContainer;

    /// <summary>Whether Take All would take something now: it offers it, the player can reach it, and it holds anything -- the option's Enabled and TryTakeAll's check.</summary>
    private bool CanTakeAll(int entityId, in EntityInteractionView interaction) =>
        OffersTakeAll(in interaction) && AllowsAccess(interaction.AccessRefusal) && interaction.HoldsAnything && CanTakeAllFrom(entityId);

    /// <summary>Takes everything entityId holds when it can (CanTakeAll) -- the map's "Take All", the same command as the loot window's (LootCommands.TakeAll).</summary>
    internal bool TryTakeAll(int entityId)
    {
        var interaction = _mapView.GetInteraction(entityId);
        if (OnTakeAllRequested is not { } takeAll || !CanTakeAll(entityId, in interaction))
        {
            return false;
        }

        takeAll(entityId);
        return true;
    }

    /// <summary>Whether "Open"/"Loot"/"Trade" can be taken: the items can be reached now, or once the player walks there (OpenOrWalkToContainer).</summary>
    private static bool CanOpenOrWalkTo(ContainerAccessRefusal refusal) =>
        AllowsAccess(refusal) || refusal == ContainerAccessRefusal.OutOfReach;

    /// <summary>Whether the player may reach a container's items despite refusal: only when there is none, or Admin Mode overrides a loot reservation.</summary>
    internal static bool AllowsAccess(ContainerAccessRefusal refusal) =>
        refusal == ContainerAccessRefusal.None || (refusal == ContainerAccessRefusal.LootReserved && AdminMode.IsOn);

    /// <summary>TryGetPointerHit for a reader that may pick anything drawn there.</summary>
    internal bool TryGetPointerHit(Point screenPosition, out MapPointerHit hit) => TryGetPointerHit(screenPosition, MapPickTarget.Anything, out hit);

    /// <summary>What is under screenPosition on the layer shown: the entity whose item label or sprite is there (IMapEntityPicker) and the tile it stands on, else the tile of ground, with the occupants the player can see on that tile topmost first -- false where nothing is picked and the ground is off the map.</summary>
    /// <remarks>What stands at the map's edge reaches over ground that is off it: there the ground is the picked entity's own tile. Asked every frame the pointer is over the map, so an unchanged tile with unchanged occupants hands back the hit it made last time.</remarks>
    internal bool TryGetPointerHit(Point screenPosition, MapPickTarget target, out MapPointerHit hit)
    {
        var isGroundOnMap = _camera.TryGetHoveredTile(screenPosition, ContentAbsolutePosition, out var mapPosition);
        var groundTile = new Vector3Int(mapPosition.X, mapPosition.Y, _mapViewState.CurrentMapLayer);
        var tile = groundTile;
        int? pickedEntityId = null;
        var isOnItemLabel = false;
        var refusesDrop = false;
        if (_mapViewState.EntityPicker.TryPick(screenPosition, ContentAbsolutePosition, _mapViewState.CurrentMapLayer, target, out var pick))
        {
            pickedEntityId = pick.EntityId;
            isOnItemLabel = pick.IsOnItemLabel;
            refusesDrop = pick.RefusesDrop;
            tile = pick.Tile;
        }
        else if (!isGroundOnMap)
        {
            hit = null!;
            return false;
        }

        if (!isGroundOnMap)
        {
            groundTile = tile;
        }

        _seenOccupants.Clear();
        foreach (var entityId in _mapView.GetOccupants(tile))
        {
            if (_mapViewState.Sight.CanSee(entityId))
            {
                _seenOccupants.Add(entityId);
            }
        }

        var occupants = CollectionsMarshal.AsSpan(_seenOccupants);
        if (_lastPointerHit is { } lastHit && lastHit.Tile == tile && lastHit.GroundTile == groundTile && lastHit.PickedEntityId == pickedEntityId && lastHit.IsOnItemLabel == isOnItemLabel && lastHit.RefusesDrop == refusesDrop && occupants.SequenceEqual(_lastPointerHitOccupants))
        {
            hit = lastHit;
            return true;
        }

        _lastPointerHitOccupants = occupants.ToArray();
        hit = new MapPointerHit(tile, OrderTopmostFirst(tile, occupants, pickedEntityId)) { GroundTile = groundTile, PickedEntityId = pickedEntityId, IsOnItemLabel = isOnItemLabel, RefusesDrop = refusesDrop };
        _lastPointerHit = hit;
        return true;
    }

    /// <summary>What DecideClick last found under the pointer since this Update began, a miss included; null before it has looked.</summary>
    private (Point ScreenPosition, MapPickTarget Target, MapPointerHit? Hit)? _lastClickPick;

    /// <summary>TryGetPointerHit for DecideClick, kept for the hovered outline drawn after it (TryGetHoveredHit).</summary>
    private bool TryGetClickHit(Point screenPosition, MapPickTarget target, out MapPointerHit hit)
    {
        var isHit = TryGetPointerHit(screenPosition, target, out hit);
        _lastClickPick = (screenPosition, target, isHit ? hit : null);
        return isHit;
    }

    /// <summary>TryGetPointerHit, or what DecideClick found at the same place this Update: a frame's outline and its cursor text are one pick.</summary>
    private bool TryGetHoveredHit(Point screenPosition, MapPickTarget target, out MapPointerHit hit)
    {
        if (_lastClickPick is { } last && last.ScreenPosition == screenPosition && last.Target == target)
        {
            hit = last.Hit!;
            return last.Hit is not null;
        }

        return TryGetPointerHit(screenPosition, target, out hit);
    }

    private MapPointerHit? _lastPointerHit;

    /// <summary>The occupants _lastPointerHit was made from, in the map's own order, to tell when they changed.</summary>
    private int[] _lastPointerHitOccupants = [];

    /// <summary>The occupants of the tile under the pointer the player can see (MapViewState.Sight): a hit names only those.</summary>
    private readonly List<int> _seenOccupants = [];

    private int[] OrderTopmostFirst(Vector3Int tile, ReadOnlySpan<int> occupants, int? pickedEntityId)
    {
        var ordered = occupants.ToArray();
        var ranks = new int[ordered.Length];
        for (var index = 0; index < ordered.Length; index++)
        {
            ranks[index] = ordered[index] == pickedEntityId ? -1 : DrawnRankFromTop(tile, ordered[index]) * ordered.Length + index;
        }

        Array.Sort(ranks, ordered);
        return ordered;
    }

    /// <summary>0 for what the map draws on top of a tile -- a Phasing occupant, then the Blocking one, then Tiny ones, then corpses -- and 4 for anything it doesn't draw.</summary>
    private int DrawnRankFromTop(Vector3Int tile, int entityId)
    {
        if (!_mapView.TryGetOccupant(entityId, out var occupant))
        {
            return 4;
        }

        if (occupant.IsDead)
        {
            return 3;
        }

        if ((occupant.Kind & NonBlockingKind.Phasing) != 0)
        {
            return 0;
        }

        if (_mapView.GetBlockingEntityId(tile) == entityId)
        {
            return 1;
        }

        return (occupant.Kind & NonBlockingKind.Tiny) != 0 ? 2 : 4;
    }

    /// <summary>A drop on the map goes to the container or corpse whose sprite is under it, else to the tile of ground there and what stands on it (MapPointerHit); off the map, nowhere.</summary>
    public object? DropTargetFor(object payload, Point position) => TryGetPointerHit(position, MapPickTarget.DropReceiver, out var hit) ? hit : null;

    /// <summary>
    /// The button that neither moves nor confirms first tries to cancel an armed/pending action (see
    /// CancelArmedOrPendingAction's own doc comment); only when that was a no-op -- nothing to
    /// cancel -- does it fall through to opening a corpse's context menu, the same "cancel wins
    /// if there's anything to cancel" precedence a confirm has over an inspect. A walk into range is pending too, but after what is armed: disarming
    /// something armed only to see its reach leaves the walk going, and the next tap stops it.
    /// </summary>
    private void CancelOrOpenMenu(Point mousePosition)
    {
        if (!_actionTargeting.CancelArmedOrPendingAction() && !_playerMovement.StopWalkingToUse())
        {
            TryOpenEntityContextMenuAt(mousePosition);
        }
    }

    /// <remarks>Does nothing when the right button moves or confirms: that press was taken (TakesRightPress), so a tap comes only when a menu was closed by it or its spell was disarmed while it was held.</remarks>
    protected override bool OnRightClickTapAction(Point mousePosition)
    {
        if (ActionOf(MapMouseButton.Right) == MapMouseAction.CancelOrMenu)
        {
            CancelOrOpenMenu(mousePosition);
        }

        return true;
    }

    /// <summary>
    /// Opens a stacked context menu for what is under mousePosition -- every occupant (Blocking or not) of the picked entity's tile, that entity first, each its own group:
    /// a read-only name header (see DropdownOption.Header -- also the visual separator from the next group, no blank divider
    /// needed), "Open", "Loot" or "Trade" first if that entity's items open in a window (OpenOrWalkToContainer: open now, or walk there
    /// and open), "Attack" if it can be attacked (TryAttack, the menu twin of a press on it), then always "Inspect" (Details/Admin inspection -- see MapViewState.InspectionMode's own doc comment on why
    /// Admin isn't a separate option yet) -- then, for the tile of ground under the cursor, the structure's and the terrain's
    /// names as headers and "Walk here", the menu twin of a press on the ground, unless the player knows the tile can't be walked on. Internal, not private, so tests can simulate a right-click-tap at a specific screen position
    /// directly. Off the map it opens nothing. Each option is disabled rather than omitted when it can't currently be taken
    /// ("Loot (reserved)") so the player sees why, rather than the menu silently missing an option.
    /// </summary>
    internal void TryOpenEntityContextMenuAt(Point mousePosition)
    {
        if (!TryGetPointerHit(mousePosition, out var hit))
        {
            return;
        }

        var groundTile = hit.GroundTile;
        var mapPosition = new Point(groundTile.X, groundTile.Y);

        List<DropdownOption> options = [];

        var plainClick = DecideClick(mousePosition, KeyModifiers.None);
        foreach (var entityId in hit.OccupantEntityIds)
        {
            AddEntityGroup(options, entityId, hit.Tile, isClickTarget: plainClick.EntityId == entityId);
        }

        if (_mapView.TryGetStructure(mapPosition.X, mapPosition.Y, _mapViewState.CurrentMapLayer, out var structure))
        {
            options.Add(DropdownOption.Header(structure.Name));
        }

        if (_mapView.TryGetTerrain(mapPosition.X, mapPosition.Y, _mapViewState.CurrentMapLayer, out var terrain))
        {
            options.Add(DropdownOption.Header(terrain.Name));
        }

        if (!IsKnownBlocked(groundTile))
        {
            var label = plainClick.Kind == MapClickKind.Walk ? "Walk here" + DefaultOptionMark : "Walk here";
            options.Add(new DropdownOption(label, null, !IsShowingAnotherLayer(out _), () => _playerMovement.WalkTo(groundTile)));
        }

        if (AdminMode.IsOn)
        {
            _adminContextMenuOptions.AddTileOptions(options, groundTile);
        }

        if (options.Count > 0)
        {
            _contextMenuController.Open(new Vector2(mousePosition.X, mousePosition.Y), options, indentsUnderHeadings: true);
        }
    }

    /// <summary>Appends one occupant's own group to the tile's stacked menu -- a read-only name header, then whatever options it offers.</summary>
    /// <param name="isClickTarget">Whether a plain click of the Move button there opens or attacks this entity, so that option is marked (DefaultOptionMark).</param>
    private void AddEntityGroup(List<DropdownOption> options, int entityId, Vector3Int entityTile, bool isClickTarget)
    {
        var interaction = _mapView.GetInteraction(entityId);
        var isOnPlayersLayer = !IsShowingAnotherLayer(out _);
        options.Add(DropdownOption.Header(interaction.Name));

        if (interaction.WindowKind != ContainerWindowKind.None && OnOpenContainerRequested is not null)
        {
            var label = OpenOptionLabel(interaction);
            options.Add(new DropdownOption(isClickTarget ? label + DefaultOptionMark : label, null, isOnPlayersLayer && CanOpenOrWalkTo(interaction.AccessRefusal), () => OpenOrWalkToContainer(entityId, entityTile)));
        }

        if (OffersTakeAll(in interaction) && OnTakeAllRequested is not null)
        {
            options.Add(new DropdownOption("Take All", null, CanTakeAll(entityId, in interaction), () => TryTakeAll(entityId)));
        }

        if (interaction.CanBeAttacked)
        {
            var isDefault = isClickTarget && _playerMovement.DefaultAttackName is not null;
            options.Add(new DropdownOption(isDefault ? "Attack" + DefaultOptionMark : "Attack", null, isOnPlayersLayer && _playerMovement.DefaultAttackBlocker is ActivationBlocker.None, () => TryAttack(entityId, entityTile)));
        }

        options.Add(new DropdownOption("Inspect", null, true, () => InspectEntity(entityId)));

        if (AdminMode.IsOn)
        {
            _adminContextMenuOptions.AddEntityOptions(options, entityId);
        }
    }

    /// <summary>Follows the menu option a plain click of the Move button takes: the one the cursor text names.</summary>
    internal const string DefaultOptionMark = " *";

    /// <summary>"Trade" for a standing shop, "Open" for a chest, an item pile or a destroyed shop, "Loot" for a corpse -- "Open (reserved)" or "Loot (reserved)" while its loot is someone else's and Admin Mode doesn't override it. The menu, the cursor and a walk's destination all say this.</summary>
    private static string OpenOptionLabel(in EntityInteractionView interaction)
    {
        if (interaction.WindowKind == ContainerWindowKind.Shop)
        {
            return "Trade";
        }

        var isReserved = interaction.AccessRefusal == ContainerAccessRefusal.LootReserved && !AdminMode.IsOn;
        if (interaction.IsContainer)
        {
            return isReserved ? "Open (reserved)" : "Open";
        }

        return isReserved ? "Loot (reserved)" : "Loot";
    }

    /// <summary>Sets Detail or Admin inspection (AdminMode.IsOn) on the entity and un-minimizes InspectionWindow; inspecting neither checks nor starts the action lock.</summary>
    private void InspectEntity(int entityId)
    {
        _mapViewState.InspectionMode = MapViewState.EntityInspectionMode;
        _mapViewState.InspectedEntityId = entityId;
        OnInspectionOpened?.Invoke();
    }

    /// <summary>Escape cancels what is armed or pending first, and only then stops the player's walk: disarming something armed only to see its reach leaves a walk into range going.</summary>
    protected override bool OnEscapeAction() =>
        _actionTargeting.CancelArmedOrPendingAction() || _playerMovement.StopWalking();

    /// <summary>The map's own hotkeys -- only invoked while this window holds focus (see UiInputController.RouteHotkeysToFocusedWindow).</summary>
    protected override void OnHotkeysAction(KeyboardState keyboardState, KeyboardState previousKeyboardState)
    {
        if (WasKeyPressed(keyboardState, previousKeyboardState, Keys.Space) && !(IsTakingTypedText?.Invoke() ?? false))
        {
            _mapViewState.IsPausedByPlayer = !_mapViewState.IsPausedByPlayer;
        }

        if (AdminMode.IsOn && WasKeyPressed(keyboardState, previousKeyboardState, Keys.Home))
        {
            HomeCameraOnPlayer();
        }

        if (WasKeyPressed(keyboardState, previousKeyboardState, Keys.PageUp))
        {
            ChangeLayer(1);
        }
        if (WasKeyPressed(keyboardState, previousKeyboardState, Keys.PageDown))
        {
            ChangeLayer(-1);
        }

        if (!IsPaused)
        {
            _claimedKeysThisFrame.Clear();
            _actionTargeting.ClaimKeysOfThisFramesDodge(keyboardState, _claimedKeysThisFrame);
            _playerMovement.HandleInput(keyboardState, previousKeyboardState, _claimedKeysThisFrame);
        }
    }

    /// <summary>Whether a drag is panning the map: one started in Admin Mode, the only time the camera leaves the player (IMPLEMENTATION-NOTES "Pathfinding and click-to-move").</summary>
    private bool _isPanning;

    /// <summary>In Admin Mode, snapshots the scroll position as a camera drag starts, so PanTo always has a fixed anchor to measure the drag against; outside it a drag moves nothing.</summary>
    private bool TryBeginPan()
    {
        _isPanning = AdminMode.IsOn;
        if (_isPanning)
        {
            _camera.BeginDrag();
        }

        return _isPanning;
    }

    protected override void OnRightDragStartAction()
    {
        _pressHoldsCamera = true;
        if (_mapViewState.MouseButtons.PanButton == MapMouseButton.Right)
        {
            TryBeginPan();
        }
    }

    protected override void OnRightDragAction(Vector2 totalPixelDeltaSinceStart)
    {
        if (_mapViewState.MouseButtons.PanButton == MapMouseButton.Right)
        {
            PanTo(totalPixelDeltaSinceStart);
        }
    }

    protected override void OnRightDragEndAction()
    {
        if (_mapViewState.MouseButtons.PanButton == MapMouseButton.Right)
        {
            EndPan();
        }
    }

    private void PanTo(Vector2 totalPixelDeltaSinceStart)
    {
        if (!_isPanning || totalPixelDeltaSinceStart == Vector2.Zero)
        {
            return;
        }

        _cameraFollowsPlayer = false;
        _cameraFollow.Rest();
        var scrollChange = _camera.ApplyDrag(totalPixelDeltaSinceStart);
        if (scrollChange != Point.Zero)
        {
            UpdateScrollPosition(scrollChange);
        }
    }

    private void EndPan()
    {
        if (!_isPanning)
        {
            return;
        }

        _isPanning = false;
        var snap = _camera.EndDrag();
        if (snap != Point.Zero)
        {
            UpdateScrollPosition(snap);
        }
    }
}
