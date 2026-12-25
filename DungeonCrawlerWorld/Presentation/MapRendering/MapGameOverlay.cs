using UIEngine.TileMaps;
using System.Diagnostics;
using Engine.Math;
using Game.Modules.Actions;
using Game.Views;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using Presentation.UI;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Presentation.MapRendering;

/// <summary>Draws what the player is doing on the map over the world MapRenderer drew -- targeting and footprint highlights, windup charge fills, the walk's arrival label -- and names the selection's ground mark, which MapRenderer draws under the entities.</summary>
/// <remarks>
/// The game's overlay, not the map's: it reads the player's targeting and inspection state (ActionTargetingController,
/// MapViewState). Everything shown on tiles is written into MapOverlayTexels each frame and drawn as one quad over the visible
/// grid through the sprite effect's tile overlay; a tile outside the grid is ignored. The arrival label is text, drawn after.
/// </remarks>
public sealed class MapGameOverlay : IDisposable
{
    private const float TargetSelectionMaskAlpha = 0.5f;

    /// <summary>Fraction of TargetSelectionMaskAlpha used for the always-visible full-tile backdrop drawn under the growing charge fill -- keeps a multi-tile Delayed action's whole target shape legible from the first frame of the windup, not just once each tile's own fill has grown enough to be seen.</summary>
    private const float ChargeBackdropAlphaFraction = 0.3f;

    private readonly IMapViewQuery _mapView;
    private readonly MapViewState _mapViewState;
    private readonly TileMapCamera _camera;
    private readonly ActionTargetingController _actionTargeting;
    private readonly PlayerMovementController _playerMovement;
    private readonly FontStashTextMeasurer _badgeFontMeasurer;
    /// <summary>How many textures the overlay rotates through, so a frame's upload never writes a texture an earlier frame still in flight on the GPU reads.</summary>
    private const int TexturesInFlight = 3;

    private readonly MapOverlayTexels _texels = new();
    private readonly MapTelegraphTexels _telegraphTexels;
    private readonly MapAreaTexture _telegraphTexture = new();

    private TileRegion _grid = new();
    private readonly Texture2D?[] _textures = new Texture2D?[TexturesInFlight];
    private int _nextTextureIndex;

    public MapGameOverlay(IMapViewQuery mapView, MapViewState mapViewState, TileMapCamera camera, ActionTargetingController actionTargeting, PlayerMovementController playerMovement, FontService fontService)
    {
        _playerMovement = playerMovement;
        _mapView = mapView;
        _telegraphTexels = new MapTelegraphTexels(mapView);
        _mapViewState = mapViewState;
        _camera = camera;
        _actionTargeting = actionTargeting;
        _badgeFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(GameFontChrome.MapBadgeFontSize));
    }

    /// <summary>Fills groundMarks for MapRenderer to draw under what stands on them: the selection's ring -- under the followed entity in Detail inspection, under the selected tile's Blocking occupant, or the tile itself when it has none, otherwise -- then the player's walk as a line and the outline where it ends.</summary>
    public void CollectGroundMarks(List<MapGroundMark> groundMarks)
    {
        groundMarks.Clear();

        if (_mapViewState.InspectionMode == InspectionMode.Detail)
        {
            AddFollowedEntityMark(groundMarks);
        }
        else
        {
            AddSelectedTileMark(groundMarks);
        }

        AddWalkMarks(groundMarks);
    }

    /// <summary>Draws the edges of other creatures' telegraphs, the targeting highlights and charge fills over them as one tile overlay, then the arrival label.</summary>
    public void Draw(SpriteEffectBatch spriteBatch)
    {
        if (!FillTexels().IsEmpty)
        {
            DrawTelegraphAreas(spriteBatch);
            DrawTileOverlay(spriteBatch);
        }

        DrawArrivalLabel(spriteBatch);
    }

    /// <summary>Where other creatures' windups will land, as FillTexels last found it.</summary>
    internal MapTelegraphTexels TelegraphTexels => _telegraphTexels;

    /// <summary>Fills the overlay's texels, and TelegraphTexels, with everything shown on the visible tiles of the layer shown this frame, and returns the overlay's.</summary>
    internal MapOverlayTexels FillTexels()
    {
        _grid = _camera.GridRegionWith(TileOverscan.None);
        _texels.Begin(_grid);
        _telegraphTexels.Begin(_grid, _mapViewState.CurrentMapLayer);
        AddTargetingHighlights();
        AddContainerDropHighlight();
        AddWalkRefusedMarks();
        _telegraphTexels.Update(MapImageKey.Of(_camera, _mapViewState.CurrentMapLayer), _mapViewState.Sight);
        return _texels;
    }

    public void Dispose()
    {
        _telegraphTexture.Dispose();
        for (var index = 0; index < _textures.Length; index++)
        {
            _textures[index]?.Dispose();
            _textures[index] = null;
        }
    }

    /// <summary>The edge around where each other creature's windup will land, hatched where it can't be dodged, as one quad over the tiles that show any. No ring crosses it: the charge fill over it is what moves.</summary>
    private void DrawTelegraphAreas(SpriteEffectBatch spriteBatch)
    {
        if (!_telegraphTexels.HasAny)
        {
            return;
        }

        var scroll = _camera.CurrentScrollPosition;
        var origin = _telegraphTexels.OriginTile;
        var area = new SpriteEffectArea(_telegraphTexture.Ensure(spriteBatch.GraphicsDevice, _telegraphTexels), AreaPalette.Harmful, AreaPalette.HarmfulUndodgeable, Color.Transparent, RingPhase: 0f, IsHatched: true);
        var bounds = _camera.ScreenBoundsOf(_telegraphTexels.DrawnTiles);
        spriteBatch.Glow = SpriteEffectGlow.OfAreaAlone(area, _camera.GridTransform, new Point(origin.X - scroll.X, origin.Y - scroll.Y));
        try
        {
            spriteBatch.FillRectangle(new Vector2(bounds.X, bounds.Y) - _camera.RenderPixelOffset, new Vector2(bounds.Width, bounds.Height), 0f, Vector2.Zero, Color.White, new SpriteDrawStyle(SpriteDrawMode.AreaIndicator));
        }
        finally
        {
            spriteBatch.Glow = SpriteEffectGlow.None;
        }
    }

    private void DrawTileOverlay(SpriteEffectBatch spriteBatch)
    {
        var texture = _textures[_nextTextureIndex];
        if (texture is null || texture.Width != _texels.Width || texture.Height != _texels.Height)
        {
            texture?.Dispose();
            texture = new Texture2D(spriteBatch.GraphicsDevice, _texels.Width, _texels.Height);
            _textures[_nextTextureIndex] = texture;
        }

        _nextTextureIndex = (_nextTextureIndex + 1) % TexturesInFlight;
        texture.SetData(_texels.Texels, 0, _texels.Width * _texels.Height);

        var scroll = _camera.CurrentScrollPosition;
        var texelArea = _camera.FootprintOnScreen(new Point(_grid.MinX, _grid.MinY), new Point(_texels.Columns, _texels.Rows));
        spriteBatch.TileOverlay = SpriteEffectTileOverlay.OverTileGrid(texture, _camera.GridTransform, new Point(_grid.MinX - scroll.X, _grid.MinY - scroll.Y));
        try
        {
            spriteBatch.FillRectangle(texelArea.TopLeft, texelArea.Size, 0f, Vector2.Zero, Color.White, new SpriteDrawStyle(SpriteDrawMode.TileOverlay));
        }
        finally
        {
            spriteBatch.TileOverlay = SpriteEffectTileOverlay.None;
        }
    }

    /// <summary>
    /// Every tile the currently-armed ability could be aimed at (see MapViewState.TargetableTiles,
    /// computed once at arm time) -- a 50% CombatTargetPalette.PlayerArmColor wash for "targetable, not
    /// currently hovered," a 50% PlayerTargetColor wash for whichever of those tiles the armed
    /// shape's hover-resolved footprint (see ActionTargetingController.HoveredFootprint,
    /// recomputed every Update) actually covers right now. Conceptually distinct from
    /// AddSelectedTileMark below (ability targeting vs. the inspector's click-to-select).
    ///
    /// A second pass then adds whatever's left of HoveredFootprint that TargetableTiles didn't
    /// already cover -- needed for a Circle at the path end: TargetableTiles is capped strictly at the action's own
    /// MaximumRange (TargetShapeResolver.ResolveReachable: for a shape at the path end, the anchors in range), but
    /// a Circle's actual hit footprint is AreaSize-radius around the
    /// anchor tile once that anchor passes the range check -- i.e. the real splash can (and
    /// often does) reach past Range even though the anchor itself never could. Without this pass
    /// the highlight understated what the ability actually hits. Safe to always run: every shape
    /// only ever populates HoveredFootprint from an in-range anchor, so this never marks a tile
    /// that wouldn't actually be hit.
    ///
    /// The tile under the cursor is washed too when neither covers it: a click there walks into range and uses it there
    /// (ActionTargetingController.TryConfirmActivationAtTile). Over a wall that is the floor beside it, and nothing when the click
    /// wouldn't walk (HoveredWalkAimTile).
    ///
    /// Once a Delayed ability is actually queued, Disarm already clears TargetableTiles (there's
    /// nothing left to aim), but the player benefits from still seeing exactly which tiles are
    /// about to be hit once the windup ends -- so this falls back to
    /// ActionTargetingController.PendingWindupTargetTiles (the already-resolved, locked-in
    /// footprint) as a charge fill in the confirmed-target green, for as long as that pending action
    /// exists. Separately, every frame, every OTHER entity's own in-flight Delayed windup is
    /// telegraphed too, in orange when it can be dodged and hatched magenta when it can't, with an edge around it -- see
    /// AreaPalette, MapTelegraphTexels and ActionTargetingController.AllPendingWindupTargets -- as long as the
    /// player can see the entity winding up or any tile it will land on (IsTelegraphSeen).
    ///
    /// A tile is marked only while its own MapLayer is the one shown, except those of the player's own windup, marked on
    /// whichever is: the map goes back to the player's layer as the windup starts, and what it will land on may be another.
    /// </summary>
    private void AddTargetingHighlights()
    {
        if (_mapViewState.TargetableTiles is { Count: > 0 } targetableTiles)
        {
            foreach (var tile in targetableTiles)
            {
                var washColor = _actionTargeting.HoveredFootprintContains(tile) ? CombatTargetPalette.PlayerTargetColor : CombatTargetPalette.PlayerArmColor;
                AddTargetWash(tile, washColor * TargetSelectionMaskAlpha);
            }

            foreach (var tile in _actionTargeting.HoveredFootprint)
            {
                if (!targetableTiles.Contains(tile))
                {
                    AddTargetWash(tile, CombatTargetPalette.PlayerTargetColor * TargetSelectionMaskAlpha);
                }
            }

            if (_actionTargeting.HoveredWalkAimTile is { } walkAimTile && !targetableTiles.Contains(walkAimTile) && !_actionTargeting.HoveredFootprintContains(walkAimTile))
            {
                AddTargetWash(walkAimTile, CombatTargetPalette.PlayerTargetColor * TargetSelectionMaskAlpha);
            }
        }
        else if (_actionTargeting.PendingWindupTargetTiles is { } pendingTargetTiles)
        {
            var fillFraction = _mapView.GetChargeFraction(_mapView.PlayerEntityId);
            foreach (var tile in pendingTargetTiles)
            {
                AddChargeFill(tile with { Z = _mapViewState.CurrentMapLayer }, CombatTargetPalette.PlayerTargetColor, fillFraction);
            }
        }

        // AllPendingWindupTargets leaves out the player, whose telegraph is added above (dark green), and scopes this to the Local processing tier.
        foreach (var (entityId, targetTiles, isDodgeable) in _actionTargeting.AllPendingWindupTargets())
        {
            if (!IsTelegraphSeen(_mapViewState.Sight, entityId, targetTiles))
            {
                continue;
            }

            var fillColor = isDodgeable ? AreaPalette.Harmful : AreaPalette.HarmfulUndodgeable;
            var fillFraction = _mapView.GetChargeFraction(entityId);
            foreach (var tile in targetTiles)
            {
                AddChargeFill(tile, fillColor, fillFraction);
                _telegraphTexels.Add(tile, isDodgeable);
            }
        }
    }

    private void AddTargetWash(Vector3Int tile, Color premultiplied)
    {
        if (tile.Z == _mapViewState.CurrentMapLayer)
        {
            _texels.AddWash(tile.X, tile.Y, premultiplied);
        }
    }

    /// <summary>Whether another entity's windup is telegraphed: the player can see the entity winding up, or any tile its attack will land on (PLAN-field-of-view-and-darkness.md, Decision 10).</summary>
    internal static bool IsTelegraphSeen(IMapSight sight, int entityId, IReadOnlyList<Vector3Int> targetTiles)
    {
        if (sight.CanSee(entityId))
        {
            return true;
        }

        foreach (var tile in targetTiles)
        {
            if (sight.At(tile.X, tile.Y, tile.Z).State == MapTileSightState.Seen)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The container a held item is over, washed green when it would take the drop and red when it wouldn't, across its whole footprint.</summary>
    private void AddContainerDropHighlight()
    {
        if (_mapViewState.ContainerDropHighlight is not { } highlight || !_mapView.TryGetOccupant(highlight.EntityId, out var container) || container.Position.Z != _mapViewState.CurrentMapLayer)
        {
            return;
        }

        var washColor = (highlight.Accepts ? GameWindowPalette.ContainerDropAccepted : GameWindowPalette.ContainerDropRefused) * TargetSelectionMaskAlpha;
        for (var offsetX = 0; offsetX < container.Size.X; offsetX++)
        {
            for (var offsetY = 0; offsetY < container.Size.Y; offsetY++)
            {
                _texels.AddWash(container.Position.X + offsetX, container.Position.Y + offsetY, washColor);
            }
        }
    }

    /// <summary>Basic inspection's ring: under the selected tile's Blocking occupant, across its whole footprint, or on the tile alone when nothing the player can see blocks it.</summary>
    private void AddSelectedTileMark(List<MapGroundMark> groundMarks)
    {
        if (_mapViewState.SelectedMapNodePosition is not { } selectedPosition)
        {
            return;
        }

        var blockingEntityId = _mapView.GetBlockingEntityId(new Vector3Int(selectedPosition.X, selectedPosition.Y, _mapViewState.CurrentMapLayer));
        if (blockingEntityId != -1 && _mapViewState.Sight.CanSee(blockingEntityId) && _mapView.TryGetOccupant(blockingEntityId, out var occupant))
        {
            groundMarks.Add(SelectionMark(blockingEntityId, occupant));
            return;
        }

        groundMarks.Add(new MapGroundMark(selectedPosition, new Vector2Byte(1, 1), GameWindowPalette.Selected));
    }

    /// <summary>Detail/Admin inspection's ring, under the followed entity's whole footprint wherever it is this frame, so it moves with the entity as it walks; nothing while it is on another layer than the one shown or the player can't see it.</summary>
    private void AddFollowedEntityMark(List<MapGroundMark> groundMarks)
    {
        var entityId = _mapViewState.InspectedEntityId;
        if (entityId == -1 || !_mapViewState.Sight.CanSee(entityId) || !_mapView.TryGetOccupant(entityId, out var followed) || followed.Position.Z != _mapViewState.CurrentMapLayer)
        {
            return;
        }

        groundMarks.Add(SelectionMark(entityId, followed));
    }

    /// <summary>The player's walk on the ground: a line from the centre of the player's footprint through the centre of the footprint at each step still ahead, then an outline around the footprint it ends on; only on the layer shown. A segment with an end on a tile the player hasn't explored, and the outline around an unexplored end, are drawn at half strength: the path there is a guess, planned as if the dark were open.</summary>
    private void AddWalkMarks(List<MapGroundMark> groundMarks)
    {
        if (_playerMovement.Walk is not { IsWalking: true } walk
            || !_mapView.TryGetOccupant(_mapView.PlayerEntityId, out var player)
            || player.Position.Z != _mapViewState.CurrentMapLayer)
        {
            return;
        }

        var walkerSize = walk.End.Size;
        var from = player.Position;
        var fromIsExplored = true;
        foreach (var step in walk.StepsAhead)
        {
            if (step.Z != _mapViewState.CurrentMapLayer)
            {
                break;
            }

            var stepIsExplored = IsExploredUnder(step, walkerSize);
            groundMarks.Add(MapGroundMark.Line(new Point(from.X, from.Y), new Point(step.X, step.Y), walkerSize, fromIsExplored && stepIsExplored ? PlayerWalkPalette.PathLineColor : PlayerWalkPalette.GuessedPathLineColor));

            from = step;
            fromIsExplored = stepIsExplored;
        }

        var (end, endSize) = walk.End;
        if (end.Z == _mapViewState.CurrentMapLayer)
        {
            groundMarks.Add(MapGroundMark.Outline(new Point(end.X, end.Y), endSize, IsExploredUnder(end, endSize) ? PlayerWalkPalette.DestinationOutlineColor : PlayerWalkPalette.GuessedDestinationOutlineColor));
        }
    }

    /// <summary>Whether the player has explored the middle tile of the footprint of walkerSize at origin.</summary>
    private bool IsExploredUnder(Vector3Int origin, Vector2Byte walkerSize) =>
        _mapViewState.Sight.At(origin.X + (walkerSize.X - 1) / 2, origin.Y + (walkerSize.Y - 1) / 2, origin.Z).State != MapTileSightState.Unexplored;

    /// <summary>A red mark on the tile of a click that could get no closer, for a moment, and on the tile a walk is going to but can't reach while it walks as near as it can (Decision 5).</summary>
    private void AddWalkRefusedMarks()
    {
        if (_playerMovement.RefusedMark is { } refused && Stopwatch.GetElapsedTime(refused.Timestamp) < PlayerMovementController.RefusedMarkDuration)
        {
            AddRefusedMark(refused.Tile);
        }

        if (_playerMovement.Walk is { IsWalking: true, ReachesGoal: false } walk)
        {
            AddRefusedMark(walk.Destination);
        }
    }

    private void AddRefusedMark(Vector3Int tile)
    {
        if (tile.Z == _mapViewState.CurrentMapLayer && _mapViewState.Sight.At(tile.X, tile.Y, tile.Z).State != MapTileSightState.Unexplored)
        {
            _texels.AddWash(tile.X, tile.Y, PlayerWalkPalette.RefusedMarkColor);
        }
    }

    /// <summary>What arriving will do ("Open", "Loot", "Trade", the armed action's name) over where the walk is going: over the entity it goes to while the player sees it, else over the destination tile once explored. A cue, so drawn at full strength.</summary>
    private void DrawArrivalLabel(SpriteEffectBatch spriteBatch)
    {
        if (_playerMovement.Walk is not { IsWalking: true } walk || _playerMovement.ArrivalLabel is not { } label)
        {
            return;
        }

        TileFootprintScreen footprint;
        if (walk.FollowedEntityId is { } entityId && _mapViewState.Sight.CanSee(entityId) && _mapView.TryGetOccupant(entityId, out var occupant) &&
            occupant.Position.Z == walk.Destination.Z)
        {
            if (occupant.Position.Z != _mapViewState.CurrentMapLayer || !_camera.TryGetFootprintOnScreen(new Point(occupant.Position.X, occupant.Position.Y), new Point(occupant.Size.X, occupant.Size.Y), out footprint))
            {
                return;
            }

            footprint = footprint.Translated(_camera.TileOffsetOnScreen(_mapViewState.EntityMotion.OffsetOf(entityId, occupant.Position)));
        }
        else
        {
            var tile = walk.Destination;
            if (tile.Z != _mapViewState.CurrentMapLayer || _mapViewState.Sight.At(tile.X, tile.Y, tile.Z).State == MapTileSightState.Unexplored ||
                !_camera.TryGetFootprintOnScreen(new Point(tile.X, tile.Y), new Point(1, 1), out footprint))
            {
                return;
            }
        }

        var labelArea = new Vector2(footprint.Size.X, footprint.TileScreenSize.Y);
        LabelRenderer.DrawCentered(spriteBatch, _badgeFontMeasurer, label, footprint.TopLeft - new Vector2(0f, labelArea.Y), labelArea, PlayerWalkPalette.ArrivalLabelColor, outline: true);
    }

    private MapGroundMark SelectionMark(int entityId, OccupantView occupant) =>
        new(new Point(occupant.Position.X, occupant.Position.Y), occupant.Size, GameWindowPalette.Selected, SlideOffset: _mapViewState.EntityMotion.OffsetOf(entityId, occupant.Position));

    /// <summary>
    /// A charging Delayed action's own per-tile telegraph -- an always-visible, dim full-tile
    /// backdrop (ChargeBackdropAlphaFraction of the targeting wash's alpha, so a multi-tile target
    /// shape still reads as one coherent zone from the first frame of the windup) plus a brighter
    /// bottom-up fill on top that grows with fillFraction, reaching the targeting wash's full alpha
    /// -- and its own full-tile coverage -- exactly as the action activates.
    /// </summary>
    private void AddChargeFill(Vector3Int tile, Color fillColor, float fillFraction)
    {
        if (tile.Z != _mapViewState.CurrentMapLayer)
        {
            return;
        }

        _texels.AddWash(tile.X, tile.Y, fillColor * (TargetSelectionMaskAlpha * ChargeBackdropAlphaFraction));
        _texels.AddFill(tile.X, tile.Y, fillColor * TargetSelectionMaskAlpha, fillFraction);
    }
}
