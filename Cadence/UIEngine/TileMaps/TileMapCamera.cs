using Engine.Tiles;
using Microsoft.Xna.Framework;

namespace UIEngine.TileMaps;

/// <summary>A map viewport: the tile it is scrolled to, a drag's sub-tile offset, its scale and view size, with every screen and tile answer worked through its projection.</summary>
/// <remarks>
/// Reads the map only through ITileMapArea, so it serves a live session and an authored layout alike. Every method that
/// repositions it returns the scroll change it applied, for a caller keeping state per visible tile. The scale is whole
/// pixels a tile, so tiles meet without seams. A scale or projection change keeps the tile at the view's centre.
/// </remarks>
public sealed class TileMapCamera
{
    /// <summary>How much one zoom step scales a tile (StepTileScale).</summary>
    public const float ZoomStepFactor = 1.25f;

    private readonly ITileMapArea _area;
    private readonly TileRegion _viewRegionAtOrigin = new();
    private readonly List<GridRegion> _gridRegions = [];

    private ITileProjection _projection;
    private int _tileScale;
    private Vector2 _viewSize;
    private TileScreenTransform _unplacedTransform;
    private Point _tileScreenSize;
    private int _tileColumns;
    private int _tileRows;
    private Point _centerOffset;
    private Point _scrollPosition;
    private Point _minimumScrollPosition;
    private Point _maximumScrollPosition;
    private Vector2 _renderPixelOffset;
    private (double X, double Y) _dragStartScrollPosition;
    private MapBounds _scrollLimitBounds;

    public TileMapCamera(ITileMapArea area, ITileProjection projection, int tileScale)
    {
        _area = area;
        _projection = projection;
        _tileScale = Math.Max(1, tileScale);
    }

    public ITileProjection Projection => _projection;

    public int TileScale => _tileScale;

    public Vector2 ViewSize => _viewSize;

    /// <summary>The tile at the grid's top-left.</summary>
    public Point CurrentScrollPosition => _scrollPosition;

    /// <summary>The sub-tile shift of everything drawn, in pixels: a drag's, or a centre between tiles (CenterOn(Vector2)).</summary>
    public Vector2 RenderPixelOffset => _renderPixelOffset;

    /// <summary>One tile's box on screen.</summary>
    public Point CurrentTileSize => _tileScreenSize;

    public int TileColumns => _tileColumns;

    public int TileRows => _tileRows;

    /// <summary>Tile to screen as drawn now: scrolled and dragged.</summary>
    public TileScreenTransform Transform => _unplacedTransform.Translated(-_unplacedTransform.ToScreen(_scrollPosition) - _renderPixelOffset);

    /// <summary>Sizes the grid to a view of viewSize pixels and works out its scroll limits.</summary>
    public void Initialize(Vector2 viewSize)
    {
        _viewSize = viewSize;
        UpdateGrid();
        UpdateScrollLimits();
    }

    /// <summary>Sets the scale in pixels a tile, keeping the tile at the view's centre where it was.</summary>
    public Point SetTileScale(int tileScale)
    {
        var centerTile = _scrollPosition + _centerOffset;
        _tileScale = Math.Max(1, tileScale);
        return Recenter(centerTile);
    }

    /// <summary>Zooms in (a negative direction) or out (a positive one) by ZoomStepFactor, rounded to a scale whose tiles sit on whole pixels (ITileProjection.WholePixelScaleStep) and never to no change, between minimumTileScale and maximumTileScale, keeping the tile at the view's centre where it was.</summary>
    public Point StepTileScale(int direction, int minimumTileScale, int maximumTileScale)
    {
        var scaleStep = _projection.WholePixelScaleStep;
        var tileScale = (int)MathF.Round((direction < 0 ? _tileScale * ZoomStepFactor : _tileScale / ZoomStepFactor) / scaleStep) * scaleStep;
        if (tileScale == _tileScale)
        {
            tileScale += direction < 0 ? scaleStep : -scaleStep;
        }

        return SetTileScale(Math.Clamp(tileScale, minimumTileScale, maximumTileScale));
    }

    /// <summary>As StepTileScale, keeping the point of the map under pointInView, in pixels from the view's top-left corner, where it was: a zoom about the cursor.</summary>
    public void StepTileScaleAround(Vector2 pointInView, int direction, int minimumTileScale, int maximumTileScale)
    {
        var heldTilePosition = Transform.ToTile(pointInView);
        StepTileScale(direction, minimumTileScale, maximumTileScale);
        PlaceAt(heldTilePosition, pointInView);
    }

    /// <summary>Scrolls so tilePosition, a point in tile coordinates, is drawn at pointInView, to the nearest whole pixel and as far as the scroll limits allow.</summary>
    public void PlaceAt(Vector2 tilePosition, Vector2 pointInView) =>
        CenterOn(CenterPosition + tilePosition - Transform.ToTile(pointInView));

    /// <summary>Shows the ground of size tiles from position whole, in the middle of the view: at the largest whole-pixel scale up to maximumTileScale that fits it with headroomTiles tile heights above it for what stands on its far edge, never under minimumTileScale.</summary>
    public void FitGround(Point position, Point size, float headroomTiles, int minimumTileScale, int maximumTileScale)
    {
        var scaleStep = _projection.WholePixelScaleStep;
        for (var tileScale = Math.Max(scaleStep, maximumTileScale / scaleStep * scaleStep); ; tileScale -= scaleStep)
        {
            var ground = _projection.FootprintOnScreen(_projection.TransformFor(tileScale), Point.Zero, size);
            var isLast = tileScale - scaleStep < minimumTileScale;
            if (isLast || (ground.Size.X <= _viewSize.X && ground.Size.Y + headroomTiles * ground.TileScreenSize.Y <= _viewSize.Y))
            {
                SetTileScale(tileScale);
                PlaceAt(new Vector2(position.X + size.X / 2f, position.Y + size.Y / 2f), (_viewSize + new Vector2(0f, headroomTiles * ground.TileScreenSize.Y)) / 2f);
                return;
            }
        }
    }

    /// <summary>Switches the projection, keeping the tile at the view's centre where it was.</summary>
    public Point SetProjection(ITileProjection projection)
    {
        var centerTile = _scrollPosition + _centerOffset;
        _projection = projection;
        return Recenter(centerTile);
    }

    /// <summary>Fills region with the grid's tiles -- every tile the view shows, scrolled, ignoring a drag's sub-tile offset, which the grid's partial tiles cover -- widened by overscan.</summary>
    public void FillGridRegion(TileOverscan overscan, TileRegion region) =>
        _projection.FillVisibleRegion(_unplacedTransform.Translated(-_unplacedTransform.ToScreen(_scrollPosition)), _viewSize, overscan, region);

    /// <summary>FillGridRegion's tiles, worked out once for as long as the camera shows the same grid. Only to be read, and only until the camera next moves or changes scale, view or projection.</summary>
    public TileRegion GridRegionWith(TileOverscan overscan) => GridRegionFor(overscan).Tiles;

    /// <summary>The screen box around the grid's tiles, not dragged (ScreenBoundsOf): what an image of the grid covers.</summary>
    public Rectangle GridScreenBounds
    {
        get
        {
            var grid = GridRegionFor(TileOverscan.None);
            return grid.ScreenBounds ??= ScreenBoundsOf(grid.Tiles);
        }
    }

    private GridRegion GridRegionFor(TileOverscan overscan)
    {
        var transform = _unplacedTransform.Translated(-_unplacedTransform.ToScreen(_scrollPosition));
        GridRegion? found = null;
        foreach (var held in _gridRegions)
        {
            if (held.Overscan == overscan)
            {
                found = held;
                break;
            }
        }

        if (found is null)
        {
            found = new GridRegion(overscan);
            _gridRegions.Add(found);
        }

        if (!ReferenceEquals(found.Projection, _projection) || found.Transform != transform || found.ViewSize != _viewSize)
        {
            _projection.FillVisibleRegion(transform, _viewSize, overscan, found.Tiles);
            found.Projection = _projection;
            found.Transform = transform;
            found.ViewSize = _viewSize;
            found.ScreenBounds = null;
        }

        return found;
    }

    /// <summary>The grid with one overscan, and what the camera showed when it was worked out.</summary>
    private sealed class GridRegion(TileOverscan overscan)
    {
        public TileOverscan Overscan { get; } = overscan;

        public TileRegion Tiles { get; } = new();

        public ITileProjection? Projection { get; set; }

        public TileScreenTransform Transform { get; set; }

        public Vector2 ViewSize { get; set; }

        public Rectangle? ScreenBounds { get; set; }
    }

    /// <summary>Fills region with the tiles overscan reaches around pointInView, a point in pixels from the view's top-left corner: with a reach box's overscan, every tile something drawn over that point could stand on.</summary>
    public void FillRegionAround(Vector2 pointInView, TileOverscan overscan, TileRegion region) =>
        _projection.FillVisibleRegion(Transform.Translated(-pointInView), Vector2.One, overscan, region);

    /// <summary>Tile to screen with the grid's top-left tile at (0, 0), dragged: what the shader's grid textures are placed by.</summary>
    public TileScreenTransform GridTransform => _unplacedTransform.Translated(-_renderPixelOffset);

    /// <summary>The screen box around every tile of region, scrolled and not dragged: what an image of the grid covers.</summary>
    public Rectangle ScreenBoundsOf(TileRegion region)
    {
        var bounds = Rectangle.Empty;
        for (var y = region.MinY; y < region.MaxYExclusive; y++)
        {
            var minX = region.RowMinX(y);
            var maxXExclusive = region.RowMaxXExclusive(y);
            if (maxXExclusive > minX)
            {
                var row = FootprintOnScreen(new Point(minX, y), new Point(maxXExclusive - minX, 1), Vector2.Zero).Bounds;
                bounds = bounds.IsEmpty ? row : Rectangle.Union(bounds, row);
            }
        }

        return bounds;
    }

    /// <summary>The screen position of a point in tile coordinates, where a whole number is a tile's corner.</summary>
    public Vector2 TileToScreen(Vector2 tilePosition) =>
        _unplacedTransform.ToScreen(new Vector2(tilePosition.X - _scrollPosition.X, tilePosition.Y - _scrollPosition.Y)) - _renderPixelOffset;

    /// <summary>The screen box around ground as drawn now, scrolled and dragged; ground may start and end between tiles.</summary>
    public (Vector2 TopLeft, Vector2 BottomRight) BoundsOf(TileGround ground) => Transform.BoundsOf(ground);

    /// <summary>The footprint of size tiles whose top-left tile is position, as drawn now: scrolled and dragged.</summary>
    public TileFootprintScreen FootprintOnScreen(Point position, Point size) => FootprintOnScreen(position, size, _renderPixelOffset);

    /// <summary>The footprint of size tiles whose top-left tile is position, scrolled, and shifted back by pixelOffset in place of the drag's: zero for an image rendered whole-tile.</summary>
    public TileFootprintScreen FootprintOnScreen(Point position, Point size, Vector2 pixelOffset) =>
        _projection.FootprintOnScreen(_unplacedTransform, position - _scrollPosition, size).Translated(-pixelOffset);

    /// <summary>The footprint of size tiles at position as drawn now, or false when its top-left tile is outside the grid.</summary>
    public bool TryGetFootprintOnScreen(Point position, Point size, out TileFootprintScreen footprint)
    {
        if (!_viewRegionAtOrigin.Contains(position.X - _scrollPosition.X, position.Y - _scrollPosition.Y))
        {
            footprint = default;
            return false;
        }

        footprint = FootprintOnScreen(position, size);
        return true;
    }

    /// <summary>The screen box of a map tile, or false when it is outside the grid.</summary>
    public bool TryGetTileRectangle(int mapX, int mapY, out Rectangle tileRectangle)
    {
        var found = TryGetFootprintOnScreen(new Point(mapX, mapY), new Point(1, 1), out var footprint);
        tileRectangle = found ? footprint.Bounds : Rectangle.Empty;
        return found;
    }

    /// <summary>Whether tilePosition is within margin tiles of the grid.</summary>
    public bool IsNearView(Vector2 tilePosition, int margin) =>
        tilePosition.X >= _scrollPosition.X + _viewRegionAtOrigin.MinX - margin
        && tilePosition.X <= _scrollPosition.X + _viewRegionAtOrigin.MaxXExclusive + margin
        && tilePosition.Y >= _scrollPosition.Y + _viewRegionAtOrigin.MinY - margin
        && tilePosition.Y <= _scrollPosition.Y + _viewRegionAtOrigin.MaxYExclusive + margin;

    /// <summary>Centres the view on tile, returning how far the scroll moved.</summary>
    public Point CenterOn(Point tile)
    {
        var previousScrollPosition = _scrollPosition;
        _scrollPosition = Clamped(tile - _centerOffset);
        _renderPixelOffset = Vector2.Zero;
        return _scrollPosition - previousScrollPosition;
    }

    /// <summary>The tile the view is centred on, with the fraction of the way to the next: what CenterOn(Vector2) would be given to put the view where it is.</summary>
    public Vector2 CenterPosition
    {
        get
        {
            var offsetTiles = TilesOf(_renderPixelOffset);
            return new Vector2(
                (float)(_scrollPosition.X + _centerOffset.X + offsetTiles.X),
                (float)(_scrollPosition.Y + _centerOffset.Y + offsetTiles.Y));
        }
    }

    /// <summary>The nearest centre to centerPosition the scroll limits allow.</summary>
    public Vector2 ClampedCenter(Vector2 centerPosition) => new(
        Math.Clamp(centerPosition.X, _minimumScrollPosition.X + _centerOffset.X, _maximumScrollPosition.X + _centerOffset.X),
        Math.Clamp(centerPosition.Y, _minimumScrollPosition.Y + _centerOffset.Y, _maximumScrollPosition.Y + _centerOffset.Y));

    /// <summary>Centres the view between tiles, a whole number centring on that tile as CenterOn(Point) does. The sub-tile shift is whole pixels, so nothing on the map shimmers as the view moves.</summary>
    public void CenterOn(Vector2 centerPosition)
    {
        var scroll = ClampedCenter(centerPosition) - new Vector2(_centerOffset.X, _centerOffset.Y);
        _scrollPosition = new Point((int)MathF.Floor(scroll.X), (int)MathF.Floor(scroll.Y));
        var exactPixelOffset = PixelsOf(scroll.X - _scrollPosition.X, scroll.Y - _scrollPosition.Y);
        _renderPixelOffset = Rounded(exactPixelOffset);
        _roundedAwayPixels = exactPixelOffset - _renderPixelOffset;
        _centeredPixelOffset = _renderPixelOffset;
    }

    /// <summary>What an offset in tiles is on the screen, in whole pixels, rounded together with the view's own sub-tile shift: something moving with the view holds its place on the screen instead of flickering by a pixel.</summary>
    public Vector2 TileOffsetOnScreen(Vector2 offsetTiles) =>
        Rounded(PixelsOf(offsetTiles.X, offsetTiles.Y) - (_renderPixelOffset == _centeredPixelOffset ? _roundedAwayPixels : Vector2.Zero));

    /// <summary>What CenterOn(Vector2) rounded off the sub-tile shift, meaningful while that shift is still _centeredPixelOffset.</summary>
    private Vector2 _roundedAwayPixels;
    private Vector2 _centeredPixelOffset;

    /// <summary>The distance in tiles, along each grid axis, that offsetPixels covers on the screen.</summary>
    public Vector2 PixelOffsetInTiles(Vector2 offsetPixels)
    {
        var tiles = TilesOf(offsetPixels);
        return new Vector2((float)tiles.X, (float)tiles.Y);
    }

    /// <summary>The point under pointerPosition in tile coordinates (a whole number is a tile's corner), for a view whose top-left is at viewPosition, on the map or not.</summary>
    public Vector2 TilePositionAt(Point pointerPosition, Vector2 viewPosition) =>
        Transform.ToTile(new Vector2(pointerPosition.X - viewPosition.X, pointerPosition.Y - viewPosition.Y));

    private static Vector2 Rounded(Vector2 pixels) => new(MathF.Round(pixels.X), MathF.Round(pixels.Y));

    /// <summary>Recomputes the scroll limits, keeping the scroll inside them, when the map's bounds have changed since they were last worked out.</summary>
    /// <returns>Whether the bounds had changed.</returns>
    public bool RefreshScrollLimitsIfBoundsChanged()
    {
        if (_area.Bounds == _scrollLimitBounds)
        {
            return false;
        }

        UpdateScrollLimits();
        _scrollPosition = Clamped(_scrollPosition);
        return true;
    }

    /// <summary>Scrolls by scrollChange tiles within the limits, returning how far it moved.</summary>
    public Point ScrollBy(Point scrollChange)
    {
        var previousScrollPosition = _scrollPosition;
        _scrollPosition = Clamped(_scrollPosition + scrollChange);
        return _scrollPosition - previousScrollPosition;
    }

    /// <summary>Holds the scroll a drag starts from, its sub-tile shift included, so a view between tiles doesn't jump as it is taken hold of.</summary>
    public void BeginDrag()
    {
        var offsetTiles = TilesOf(_renderPixelOffset);
        _dragStartScrollPosition = (_scrollPosition.X + offsetTiles.X, _scrollPosition.Y + offsetTiles.Y);
    }

    /// <summary>Sets the sub-tile offset for a drag of totalPixelDeltaSinceStart pixels so far and returns the whole-tile scroll still needed to reach it, which the caller commits through ScrollBy.</summary>
    public Point ApplyDrag(Vector2 totalPixelDeltaSinceStart)
    {
        var draggedTiles = TilesOf(totalPixelDeltaSinceStart);
        var continuousX = Math.Clamp(_dragStartScrollPosition.X - draggedTiles.X, _minimumScrollPosition.X, _maximumScrollPosition.X);
        var continuousY = Math.Clamp(_dragStartScrollPosition.Y - draggedTiles.Y, _minimumScrollPosition.Y, _maximumScrollPosition.Y);
        var wholeTileScroll = new Point((int)Math.Floor(continuousX), (int)Math.Floor(continuousY));

        _renderPixelOffset = PixelsOf(continuousX - wholeTileScroll.X, continuousY - wholeTileScroll.Y);
        return wholeTileScroll - _scrollPosition;
    }

    /// <summary>Settles a drag's sub-tile offset onto the grid, returning the whole-tile snap still needed, which the caller commits through ScrollBy.</summary>
    public Point EndDrag()
    {
        if (_renderPixelOffset == Vector2.Zero)
        {
            return Point.Zero;
        }

        var offsetTiles = TilesOf(_renderPixelOffset);
        _renderPixelOffset = Vector2.Zero;
        return new Point(offsetTiles.X >= 0.5 ? 1 : 0, offsetTiles.Y >= 0.5 ? 1 : 0);
    }

    /// <summary>The map tile under pointerPosition, for a view whose top-left is at viewPosition; false off the grid or off the map.</summary>
    public bool TryGetHoveredTile(Point pointerPosition, Vector2 viewPosition, out Point tile)
    {
        var relative = _unplacedTransform.TileAt(new Vector2(pointerPosition.X - viewPosition.X, pointerPosition.Y - viewPosition.Y) + _renderPixelOffset);
        if (!_viewRegionAtOrigin.Contains(relative.X, relative.Y))
        {
            tile = default;
            return false;
        }

        tile = relative + _scrollPosition;
        if (!_area.IsOnMap(tile.X, tile.Y))
        {
            tile = default;
            return false;
        }

        return true;
    }

    private Point Recenter(Point centerTile)
    {
        var previousScrollPosition = _scrollPosition;
        UpdateGrid();
        UpdateScrollLimits();
        _scrollPosition = Clamped(centerTile - _centerOffset);
        _renderPixelOffset = Vector2.Zero;
        return _scrollPosition - previousScrollPosition;
    }

    private void UpdateGrid()
    {
        _unplacedTransform = _projection.TransformFor(_tileScale);
        var tileScreenSize = _projection.FootprintOnScreen(_unplacedTransform, Point.Zero, new Point(1, 1)).TileScreenSize;
        _tileScreenSize = new Point((int)MathF.Round(tileScreenSize.X), (int)MathF.Round(tileScreenSize.Y));

        _projection.FillVisibleRegion(_unplacedTransform, _viewSize, TileOverscan.None, _viewRegionAtOrigin);
        _tileColumns = _viewRegionAtOrigin.MaxXExclusive - _viewRegionAtOrigin.MinX;
        _tileRows = _viewRegionAtOrigin.RowCount;
        _centerOffset = new Point(
            FloorHalf(_viewRegionAtOrigin.MinX + _viewRegionAtOrigin.MaxXExclusive),
            FloorHalf(_viewRegionAtOrigin.MinY + _viewRegionAtOrigin.MaxYExclusive));
    }

    private void UpdateScrollLimits()
    {
        _scrollLimitBounds = _area.Bounds;
        (_minimumScrollPosition, _maximumScrollPosition) = _projection.ScrollLimitsFor(_scrollLimitBounds, _viewSize, _tileScale);
    }

    private Point Clamped(Point scrollPosition) => new(
        Math.Clamp(scrollPosition.X, _minimumScrollPosition.X, _maximumScrollPosition.X),
        Math.Clamp(scrollPosition.Y, _minimumScrollPosition.Y, _maximumScrollPosition.Y));

    private (double X, double Y) TilesOf(Vector2 pixels)
    {
        var xAxis = _unplacedTransform.XAxis;
        var yAxis = _unplacedTransform.YAxis;
        var determinant = (double)xAxis.X * yAxis.Y - (double)yAxis.X * xAxis.Y;
        return (
            ((double)yAxis.Y * pixels.X - (double)yAxis.X * pixels.Y) / determinant,
            ((double)xAxis.X * pixels.Y - (double)xAxis.Y * pixels.X) / determinant);
    }

    private Vector2 PixelsOf(double tilesX, double tilesY)
    {
        var xAxis = _unplacedTransform.XAxis;
        var yAxis = _unplacedTransform.YAxis;
        return new Vector2(
            (float)(xAxis.X * tilesX + yAxis.X * tilesY),
            (float)(xAxis.Y * tilesX + yAxis.Y * tilesY));
    }

    private static int FloorHalf(int value) => (int)Math.Floor(value / 2.0);
}
