using UIEngine.TileMaps;
using Builders.Palettes;
using Engine.Math;
using FontStashSharp;
using Game.Areas;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Builders.MapAreas;

/// <summary>A preview build drawn by the game's own MapRenderer, one layer at a time: one area with a grid and its transparent cells hatched, or a neighborhood with every stamped area outlined and named; markers as labelled badges and the hovered cell outlined.</summary>
/// <remarks>
/// The wheel zooms about the cursor and the Zoom buttons about the view's centre (TileMapCamera.StepTileScaleAround); a right-drag pans. The overlays are
/// drawn after the renderer, in the element's own content coordinates (its viewport), every one laid on the ground by the
/// camera's projection. An area's cell is transparent on a layer when its
/// symbol is a space, or when the area has no rows for that layer at all. While LoadingText is set, a spinner is drawn
/// over whatever is shown.
/// </remarks>
public sealed class AreaMapView(ElementServices services, SpriteSheetService spriteSheetService)
    : Element(services)
{
    private const int MinimumTileScale = 8;
    private const int MaximumTileScale = GameMapView.DefaultTileScale;
    private const int NeighborhoodTileScale = GameMapView.DefaultTileScale / 4;

    /// <summary>Tile heights left above a fitted area for its far walls.</summary>
    private const float FitHeadroomTiles = 3f;
    private const int MarkerLabelFontSize = 11;
    private const int AreaLabelFontSize = 14;
    private const int HatchSpacingPixels = 6;
    private const int HatchDotPixels = 2;
    private const int AreaOutlinePixels = 2;
    private const int HoverOutlinePixels = 2;
    private const int MaximumHatchDotsPerSide = 5;
    private const int MarkerBadgeDivisions = 3;
    private const float MarkerBadgeAlpha = 0.8f;
    private const int SpinnerDotCount = 8;
    private const int SpinnerDotPixels = 6;
    private const float SpinnerRadius = 18f;
    private const float SpinnerStepsPerSecond = 10f;
    private const float SpinnerTrailFade = 0.85f;

    private static Color GridColor => BuildersPalette.MapGrid;
    private static Color HatchColor => BuildersPalette.MapHatch;
    private static Color MarkerColor => BuildersPalette.AreaMark;
    private static Color MarkerLabelColor => BuildersPalette.MapHighlight;
    private static Color AreaOutlineColor => BuildersPalette.AreaMark;
    private static Color HoveredAreaOutlineColor => BuildersPalette.MapHighlight;
    private static Color HoverColor => BuildersPalette.MapHighlight;
    private static Color LoadingDimColor => BuildersPalette.MapLoadingDim;
    private static readonly Point OneTile = new(1, 1);
    private static readonly IReadOnlyList<int> NoWatchedEntities = [];
    private static readonly IReadOnlyList<MapGroundMark> NoGroundMarks = [];

    private readonly SpriteFontBase _markerFont = services.FontService.GetFont(MarkerLabelFontSize);
    private readonly SpriteFontBase _areaLabelFont = services.FontService.GetFont(AreaLabelFontSize);

    private IMapPreviewScene? _scene;
    private TileMapCamera? _camera;
    private MapRenderer? _renderer;
    private AreaLightingSight? _lightingSight;

    /// <summary>The sprite manifest version the renderer was made under: a renderer keeps what the manifest resolved, so one made under another is made again (SpriteSheetService.ReplaceSprites).</summary>
    private int _rendererSpritesVersion;
    private Point? _hoveredPosition;

    /// <summary>Where the pointer is over the view, in pixels from its top-left corner; null while it isn't over it.</summary>
    private Vector2? _pointerInView;

    /// <summary>The MapLayer shown.</summary>
    public MapLayer Layer { get; private set; } = MapLayer.Ground;

    /// <summary>Whether a shown area's grid is drawn; a neighborhood draws none.</summary>
    public bool ShowsGrid { get; set; } = true;

    /// <summary>Whether the scene is drawn in its own light (AreaLightingSight), every tile in view; otherwise everything is seen and fully lit.</summary>
    public bool ShowsLighting { get; set; }

    /// <summary>Whether walls that stand between the viewer and a floor are cut low, as they are around the player in the game; otherwise every wall is tall.</summary>
    public bool ShowsLowWalls { get; set; }

    /// <summary>The map tile under the pointer, or null when it is off the scene's area (or off the map, for a neighborhood).</summary>
    public Point? HoveredPosition => _hoveredPosition;

    public IMapPreviewScene? Scene => _scene;

    internal TileMapCamera? Camera => _camera;

    /// <summary>Pixels a tile the view draws at, or null while it shows nothing.</summary>
    public int? TileScale => _camera?.TileScale;

    /// <summary>While set, a spinner and this text are drawn over the view: a build is running.</summary>
    public string? LoadingText { get; set; }

    /// <summary>While set (and nothing is loading), this text is drawn over the view, dimmed: why there is nothing to show.</summary>
    public string? MessageText { get; set; }

    /// <summary>The hovered tile changed, to a tile or to none.</summary>
    public event Action<Point?>? HoveredPositionChanged;

    protected override bool RequiresContentViewport => true;

    /// <summary>Shows an area at the largest scale up to the game's that fits it whole, or a neighborhood at NeighborhoodTileScale centred on focus.</summary>
    public void Show(IMapPreviewScene scene, Vector3Int? focus = null)
    {
        _renderer?.Dispose();
        _scene = scene;
        var views = scene.Session.Views;
        _camera = GameMapView.CameraOver(views.MapView);
        _camera.Initialize(ContentSize);
        _renderer = new MapRenderer(views.MapView, views.AuraView, FullMapSight.Instance, MapEntityMotion.None, _camera, Render, FontService, spriteSheetService);
        _lightingSight = LightingSightOf(scene);
        _rendererSpritesVersion = spriteSheetService.SpritesVersion;

        if (scene.Area is { } instance)
        {
            _camera.FitGround(new Point(instance.OriginX, instance.OriginY), new Point(instance.Definition.Width, instance.Definition.Height), FitHeadroomTiles, MinimumTileScale, MaximumTileScale);
        }
        else
        {
            _camera.SetTileScale(NeighborhoodTileScale);
        }

        if (focus is { } focusPosition)
        {
            _camera.CenterOn(new Point(focusPosition.X, focusPosition.Y));
        }

        SetHoveredPosition(null);
    }

    private static AreaLightingSight LightingSightOf(IMapPreviewScene scene)
    {
        if (scene.Area is { } instance)
        {
            return new AreaLightingSight(scene.Session.Internals.LightPreview, instance.OriginX, instance.OriginY, instance.Definition.Width, instance.Definition.Height);
        }

        var bounds = scene.Session.World.Map.Bounds;
        return new AreaLightingSight(scene.Session.Internals.LightPreview, bounds.MinX, bounds.MinY, bounds.MaxX - bounds.MinX, bounds.MaxY - bounds.MinY);
    }

    /// <summary>Shows nothing -- a pooled view never keeps the scene or loading text of its last use.</summary>
    public void Clear()
    {
        _scene = null;
        _camera = null;
        _renderer?.Dispose();
        _renderer = null;
        _lightingSight = null;
        LoadingText = null;
        MessageText = null;
        ClearHover();
    }

    public void SetLayer(MapLayer layer) => Layer = layer;

    /// <summary>Back to the pool: the renderer's render targets are released and nothing of this use is kept.</summary>
    protected override void OnClosed()
    {
        base.OnClosed();
        Clear();
    }

    /// <summary>Zooms in (negative direction) or out (positive) one step, between MinimumTileScale and MaximumTileScale, about the pointer while it is over the view and about the view's centre otherwise.</summary>
    public void StepZoom(int direction) =>
        _camera?.StepTileScaleAround(_pointerInView ?? ContentSize / 2f, direction, MinimumTileScale, MaximumTileScale);

    /// <summary>Follows the pointer at screen position: the tile under it, or none.</summary>
    public void Hover(Point position)
    {
        _pointerInView = new Vector2(position.X, position.Y) - ContentAbsolutePosition;
        if (_camera is not { } camera || _scene is not { } scene || !camera.TryGetHoveredTile(position, ContentAbsolutePosition, out var mapPosition))
        {
            SetHoveredPosition(null);
            return;
        }

        var isOnScene = scene.Area is { } instance
            ? instance.Contains(mapPosition.X, mapPosition.Y)
            : scene.Session.World.IsOnMap(new Vector3Int(mapPosition.X, mapPosition.Y, (int)Layer));
        SetHoveredPosition(isOnScene ? mapPosition : null);
    }

    public void ClearHover()
    {
        _pointerInView = null;
        SetHoveredPosition(null);
    }

    /// <summary>The stamped instance whose box holds the tile, if any.</summary>
    public AreaInstance? InstanceAt(Point position) =>
        _scene?.Stamp.Instances.FirstOrDefault(instance => instance.Contains(position.X, position.Y));

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        if (_renderer is { } renderer && _scene is { } scene && _camera is { } camera && _rendererSpritesVersion != spriteSheetService.SpritesVersion)
        {
            renderer.Dispose();
            var views = scene.Session.Views;
            _renderer = new MapRenderer(views.MapView, views.AuraView, FullMapSight.Instance, MapEntityMotion.None, camera, Render, FontService, spriteSheetService);
            _rendererSpritesVersion = spriteSheetService.SpritesVersion;
        }

        if (_renderer is { } shownRenderer)
        {
            if (ShowsLighting && _lightingSight is { } lightingSight)
            {
                lightingSight.CutsNearWalls = ShowsLowWalls;
                lightingSight.Refresh((int)Layer);
                shownRenderer.Sight = lightingSight;
            }
            else
            {
                shownRenderer.Sight = ShowsLowWalls ? FullMapSight.WithNearWallsCut : FullMapSight.Instance;
            }

            shownRenderer.Update((int)Layer);
        }
    }

    public override void DrawContent(GameTime gameTime)
    {
        var spriteBatch = Render.Batch;
        if (_renderer is { } renderer && _camera is { } camera && _scene is { } scene)
        {
            DrawScene(spriteBatch, renderer, camera, scene);
        }

        if (LoadingText is { } loadingText)
        {
            DrawLoading(spriteBatch, loadingText, gameTime);
        }
        else if (MessageText is { } messageText)
        {
            DrawMessage(spriteBatch, messageText);
        }
    }

    protected override bool OnMouseWheelAction(int notches)
    {
        StepZoom(notches > 0 ? -1 : 1);
        return true;
    }

    protected override void OnRightDragStartAction() => _camera?.BeginDrag();

    protected override void OnRightDragAction(Vector2 totalPixelDeltaSinceStart)
    {
        if (totalPixelDeltaSinceStart != Vector2.Zero && _camera is { } camera)
        {
            camera.ScrollBy(camera.ApplyDrag(totalPixelDeltaSinceStart));
        }
    }

    protected override void OnRightDragEndAction()
    {
        if (_camera is { } camera)
        {
            camera.ScrollBy(camera.EndDrag());
        }
    }

    private void DrawScene(SpriteEffectBatch spriteBatch, MapRenderer renderer, TileMapCamera camera, IMapPreviewScene scene)
    {
        renderer.Draw((int)Layer, NoWatchedEntities, NoGroundMarks);
        DrawMarks(spriteBatch, camera, scene);
    }

    /// <summary>Everything the tool draws over the map: an area's hatching and grid or a neighborhood's area outlines, the markers, and the hovered tile's outline.</summary>
    internal void DrawMarks<TTarget>(TTarget target, TileMapCamera camera, IMapPreviewScene scene)
        where TTarget : ISpriteDrawTarget
    {
        if (scene.Area is { } area)
        {
            DrawAreaCells(target, camera, area);
        }
        else
        {
            DrawInstanceOutlines(target, camera, scene.Stamp);
        }

        foreach (var marker in scene.Stamp.Markers)
        {
            var position = new Point(marker.Position.X, marker.Position.Y);
            if (marker.Position.Z == (int)Layer && camera.TryGetFootprintOnScreen(position, OneTile, out var tile))
            {
                DrawMarker(target, camera, position, tile, marker.Marker.MarkerId);
            }
        }

        if (_hoveredPosition is { } hovered)
        {
            TileGroundLines.DrawOutline(target, camera.Transform, CornerOf(hovered), CornerOf(hovered + OneTile), HoverOutlinePixels, HoverColor);
        }
    }

    /// <summary>A dimmed view with a ring of dots turning about its centre, and the text under it.</summary>
    private void DrawLoading(SpriteEffectBatch spriteBatch, string text, GameTime gameTime)
    {
        spriteBatch.FillRectangle(new Rectangle(0, 0, (int)ContentSize.X, (int)ContentSize.Y), LoadingDimColor);
        var centre = ContentSize / 2;
        var lit = (int)(gameTime.TotalGameTime.TotalSeconds * SpinnerStepsPerSecond) % SpinnerDotCount;
        for (var dot = 0; dot < SpinnerDotCount; dot++)
        {
            var angle = dot * MathHelper.TwoPi / SpinnerDotCount;
            var position = centre + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * SpinnerRadius;
            var stepsBehind = (lit - dot + SpinnerDotCount) % SpinnerDotCount;
            var brightness = 1f - stepsBehind / (float)SpinnerDotCount * SpinnerTrailFade;
            spriteBatch.FillRectangle(new Rectangle((int)position.X - SpinnerDotPixels / 2, (int)position.Y - SpinnerDotPixels / 2, SpinnerDotPixels, SpinnerDotPixels), BuildersPalette.MapHighlight * brightness);
        }

        var textSize = _areaLabelFont.MeasureString(text);
        LabelRenderer.Draw(spriteBatch, _areaLabelFont, text, new Vector2(centre.X - textSize.X / 2, centre.Y + SpinnerRadius + SpinnerDotPixels * 2), BuildersPalette.MapHighlight, outline: true);
    }

    private void DrawMessage(SpriteEffectBatch spriteBatch, string text)
    {
        spriteBatch.FillRectangle(new Rectangle(0, 0, (int)ContentSize.X, (int)ContentSize.Y), LoadingDimColor);
        var textSize = _areaLabelFont.MeasureString(text);
        LabelRenderer.Draw(spriteBatch, _areaLabelFont, text, (ContentSize - textSize) / 2, BuildersPalette.MapHighlight, outline: true);
    }

    private void SetHoveredPosition(Point? position)
    {
        if (position == _hoveredPosition)
        {
            return;
        }

        _hoveredPosition = position;
        HoveredPositionChanged?.Invoke(position);
    }

    /// <summary>Hatching over the area's transparent cells on the shown layer, and the lines between its tiles while ShowsGrid.</summary>
    private void DrawAreaCells<TTarget>(TTarget target, TileMapCamera camera, AreaInstance instance)
        where TTarget : ISpriteDrawTarget
    {
        var area = instance.Definition;
        var rows = area.Layers.RowsOf(Layer);
        var transform = camera.Transform;
        var dotsPerSide = System.Math.Clamp((int)(transform.XAxis.Length() / HatchSpacingPixels), 1, MaximumHatchDotsPerSide);
        for (var y = 0; y < area.Height; y++)
        {
            for (var x = 0; x < area.Width; x++)
            {
                var position = new Point(instance.OriginX + x, instance.OriginY + y);
                if ((rows is null || rows[y][x] == AreaDefinition.TransparentSymbol) && camera.TryGetFootprintOnScreen(position, OneTile, out _))
                {
                    DrawHatching(target, transform, position, dotsPerSide);
                }
            }
        }

        if (ShowsGrid)
        {
            var origin = new Point(instance.OriginX, instance.OriginY);
            TileGroundLines.DrawGrid(target, transform, origin, origin + new Point(area.Width, area.Height), GridColor);
        }
    }

    /// <summary>Each stamped instance's box on the ground, its name over its far corner; the hovered one brighter.</summary>
    private void DrawInstanceOutlines<TTarget>(TTarget target, TileMapCamera camera, AreaStampResult stamp)
        where TTarget : ISpriteDrawTarget
    {
        var hoveredInstance = _hoveredPosition is { } hovered ? InstanceAt(hovered) : null;
        foreach (var instance in stamp.Instances)
        {
            var origin = new Point(instance.OriginX, instance.OriginY);
            var size = new Point(instance.Definition.Width, instance.Definition.Height);
            var box = camera.FootprintOnScreen(origin, size).Bounds;
            if (!box.Intersects(new Rectangle(0, 0, (int)ContentSize.X, (int)ContentSize.Y)))
            {
                continue;
            }

            var color = ReferenceEquals(instance, hoveredInstance) ? HoveredAreaOutlineColor : AreaOutlineColor;
            TileGroundLines.DrawOutline(target, camera.Transform, CornerOf(origin), CornerOf(origin + size), AreaOutlinePixels, color);

            var farCorner = camera.TileToScreen(CornerOf(origin));
            var nameSize = _areaLabelFont.MeasureString(instance.Definition.Name);
            LabelRenderer.Draw(target, _areaLabelFont, instance.Definition.Name, new Vector2(System.Math.Max(box.X, farCorner.X - nameSize.X / 2f), farCorner.Y - nameSize.Y - AreaOutlinePixels), color, outline: true);
        }
    }

    /// <summary>Rows of dots across the tile's ground: reads as hatching over any terrain, in any view.</summary>
    private static void DrawHatching<TTarget>(TTarget target, TileScreenTransform transform, Point position, int dotsPerSide)
        where TTarget : ISpriteDrawTarget
    {
        for (var row = 0; row < dotsPerSide; row++)
        {
            for (var column = 0; column < dotsPerSide; column++)
            {
                var dot = transform.ToScreen(CornerOf(position) + new Vector2(column + 0.5f, row + 0.5f) / dotsPerSide);
                target.FillRectangle(new Rectangle((int)dot.X - HatchDotPixels / 2, (int)dot.Y - HatchDotPixels / 2, HatchDotPixels, HatchDotPixels), HatchColor, SpriteDrawStyle.Plain);
            }
        }
    }

    /// <summary>A badge on the middle of the marker's tile, and its name centred under the tile.</summary>
    private void DrawMarker<TTarget>(TTarget target, TileMapCamera camera, Point position, TileFootprintScreen tile, string label)
        where TTarget : ISpriteDrawTarget
    {
        var middle = MarkerBadgeDivisions / 2;
        camera.Projection.FillGround(target, camera.Projection.SubdivisionOnScreen(tile, MarkerBadgeDivisions, new Point(middle, middle)), MarkerColor * MarkerBadgeAlpha, SpriteDrawStyle.Plain);
        var badgeStart = CornerOf(position) + new Vector2(middle, middle) / MarkerBadgeDivisions;
        TileGroundLines.DrawOutline(target, camera.Transform, badgeStart, badgeStart + Vector2.One / MarkerBadgeDivisions, 1f, BuildersPalette.AreaMarkOutline);

        var labelWidth = _markerFont.MeasureString(label).X;
        LabelRenderer.Draw(target, _markerFont, label, new Vector2(tile.TopLeft.X + (tile.Size.X - labelWidth) / 2f, tile.TopLeft.Y + tile.Size.Y), MarkerLabelColor, outline: true);
    }

    /// <summary>tile's first corner in tile coordinates.</summary>
    private static Vector2 CornerOf(Point tile) => new(tile.X, tile.Y);
}
