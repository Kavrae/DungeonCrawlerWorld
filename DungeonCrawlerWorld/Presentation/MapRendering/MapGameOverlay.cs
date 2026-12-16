using UIEngine.TileMaps;
using Engine.Math;
using Game.Views;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

using Presentation.UI;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Presentation.MapRendering;

/// <summary>Draws what the player is doing on the map over the world MapRenderer drew -- targeting and footprint highlights, windup charge fills, Dodge's WASD hints -- and names the selection's ground mark, which MapRenderer draws under the entities.</summary>
/// <remarks>
/// The game's overlay, not the map's: it reads the player's targeting and inspection state (ActionTargetingController,
/// MapViewState). Everything shown on tiles is written into MapOverlayTexels each frame and drawn as one quad over the visible
/// grid through the sprite effect's tile overlay; a tile outside the grid is ignored. Dodge's letters are text, drawn after.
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
    private readonly FontStashTextMeasurer _badgeFontMeasurer;
    /// <summary>How many textures the overlay rotates through, so a frame's upload never writes a texture an earlier frame still in flight on the GPU reads.</summary>
    private const int TexturesInFlight = 3;

    private readonly MapOverlayTexels _texels = new();

    private readonly TileRegion _grid = new();
    private readonly Texture2D?[] _textures = new Texture2D?[TexturesInFlight];
    private int _nextTextureIndex;

    public MapGameOverlay(IMapViewQuery mapView, MapViewState mapViewState, TileMapCamera camera, ActionTargetingController actionTargeting, FontService fontService)
    {
        _mapView = mapView;
        _mapViewState = mapViewState;
        _camera = camera;
        _actionTargeting = actionTargeting;
        _badgeFontMeasurer = fontService.GetTextMeasurer(fontService.GetFont(GameFontChrome.MapBadgeFontSize));
    }

    /// <summary>Fills groundMarks with the selection's ring for MapRenderer to draw under what stands on it: under the followed entity in Detail inspection, under the selected tile's Blocking occupant -- or the tile itself when it has none -- otherwise.</summary>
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
    }

    /// <summary>Draws the targeting highlights as one tile overlay, then Dodge's letters.</summary>
    public void Draw(SpriteEffectBatch spriteBatch)
    {
        _camera.FillGridRegion(TileOverscan.None, _grid);
        _texels.Begin(_grid);
        AddTargetingHighlights();
        AddContainerDropHighlight();

        if (!_texels.IsEmpty)
        {
            DrawTileOverlay(spriteBatch);
        }

        DrawDodgeDirectionalHints(spriteBatch);
    }

    public void Dispose()
    {
        for (var index = 0; index < _textures.Length; index++)
        {
            _textures[index]?.Dispose();
            _textures[index] = null;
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
    /// Once a Delayed ability is actually queued, Disarm already clears TargetableTiles (there's
    /// nothing left to aim), but the player benefits from still seeing exactly which tiles are
    /// about to be hit once the windup ends -- so this falls back to
    /// ActionTargetingController.PendingWindupTargetTiles (the already-resolved, locked-in
    /// footprint) as a charge fill in the confirmed-target green, for as long as that pending action
    /// exists. Separately, every frame, every OTHER entity's own in-flight Delayed windup is
    /// telegraphed too, in red or yellow depending on whether it's Dodgeable -- see
    /// CombatTargetPalette and ActionTargetingController.AllPendingWindupTargets -- as long as the
    /// player can see the entity winding up or any tile it will land on (IsTelegraphSeen).
    /// </summary>
    private void AddTargetingHighlights()
    {
        if (_mapViewState.TargetableTiles is { Count: > 0 } targetableTiles)
        {
            foreach (var tile in targetableTiles)
            {
                var washColor = _actionTargeting.HoveredFootprintContains(tile) ? CombatTargetPalette.PlayerTargetColor : CombatTargetPalette.PlayerArmColor;
                _texels.AddWash(tile.X, tile.Y, washColor * TargetSelectionMaskAlpha);
            }

            foreach (var tile in _actionTargeting.HoveredFootprint)
            {
                if (!targetableTiles.Contains(tile))
                {
                    _texels.AddWash(tile.X, tile.Y, CombatTargetPalette.PlayerTargetColor * TargetSelectionMaskAlpha);
                }
            }
        }
        else if (_actionTargeting.PendingWindupTargetTiles is { } pendingTargetTiles)
        {
            var fillFraction = _mapView.GetChargeFraction(_mapView.PlayerEntityId);
            foreach (var tile in pendingTargetTiles)
            {
                AddChargeFill(tile.X, tile.Y, CombatTargetPalette.PlayerTargetColor, fillFraction);
            }
        }

        // The player's own telegraph is already added above (dark green), so it's skipped here.
        // AllPendingWindupTargets itself already scopes this to the Local processing tier.
        foreach (var (entityId, targetTiles, isDodgeable) in _actionTargeting.AllPendingWindupTargets())
        {
            if (entityId == _mapView.PlayerEntityId || !IsTelegraphSeen(_mapViewState.Sight, entityId, targetTiles))
            {
                continue;
            }

            var fillColor = isDodgeable ? CombatTargetPalette.EnemyDodgeableColor : CombatTargetPalette.EnemyUndodgeableColor;
            var fillFraction = _mapView.GetChargeFraction(entityId);
            foreach (var tile in targetTiles)
            {
                AddChargeFill(tile.X, tile.Y, fillColor, fillFraction);
            }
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

    /// <summary>
    /// While Dodge is armed, labels the tile each WASD key aims at on its side of the player's footprint
    /// (DodgeFootprint.SideTile) with that key -- the only action whose confirm can come from a movement key
    /// instead of its own hotkey (ActionTargetingController.TryClaimDodgeDirectionalKey), so it
    /// needs its own affordance the player wouldn't otherwise expect. Diagonal neighbors are still
    /// reachable (click, or same-key-then-click), just not via a single key -- no hint drawn there.
    /// A direction Dodge can't step to (not in TargetableTiles: PlayerCommands.CanStepToward) gets no hint, as its key does nothing.
    /// </summary>
    private void DrawDodgeDirectionalHints(SpriteEffectBatch spriteBatch)
    {
        if (!_mapViewState.ArmedActionIsDodge || _mapViewState.TargetableTiles is not { } targetableTiles || !_mapView.TryGetOccupant(_mapView.PlayerEntityId, out var player))
        {
            return;
        }

        foreach (var (_, label, direction) in DodgeFootprint.DirectionalKeys)
        {
            var tile = DodgeFootprint.SideTile(_camera.Projection.StepOf(direction), player.Position, player.Size);
            if (!targetableTiles.Contains(tile) || !_camera.TryGetFootprintOnScreen(new Point(tile.X, tile.Y), new Point(1, 1), out var hintTile))
            {
                continue;
            }

            LabelRenderer.DrawCentered(spriteBatch, _badgeFontMeasurer, label, hintTile.TopLeft, hintTile.Size, Color.White, outline: true);
        }
    }

    /// <summary>The container a held item is over, washed green when it would take the drop and red when it wouldn't, across its whole footprint.</summary>
    private void AddContainerDropHighlight()
    {
        if (_mapViewState.ContainerDropHighlight is not { } highlight || !_mapView.TryGetOccupant(highlight.EntityId, out var container))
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
            groundMarks.Add(SelectionMark(occupant));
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

        groundMarks.Add(SelectionMark(followed));
    }

    private static MapGroundMark SelectionMark(OccupantView occupant) =>
        new(new Point(occupant.Position.X, occupant.Position.Y), occupant.Size, GameWindowPalette.Selected);

    /// <summary>
    /// A charging Delayed action's own per-tile telegraph -- an always-visible, dim full-tile
    /// backdrop (ChargeBackdropAlphaFraction of the targeting wash's alpha, so a multi-tile target
    /// shape still reads as one coherent zone from the first frame of the windup) plus a brighter
    /// bottom-up fill on top that grows with fillFraction, reaching the targeting wash's full alpha
    /// -- and its own full-tile coverage -- exactly as the action activates.
    /// </summary>
    private void AddChargeFill(int mapNodeX, int mapNodeY, Color fillColor, float fillFraction)
    {
        _texels.AddWash(mapNodeX, mapNodeY, fillColor * (TargetSelectionMaskAlpha * ChargeBackdropAlphaFraction));
        _texels.AddFill(mapNodeX, mapNodeY, fillColor * TargetSelectionMaskAlpha, fillFraction);
    }
}
