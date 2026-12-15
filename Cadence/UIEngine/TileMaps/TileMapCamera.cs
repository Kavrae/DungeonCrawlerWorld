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
    private Point _dragStartScrollPosition;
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

    /// <summary>A drag's sub-tile shift of everything drawn, in pixels.</summary>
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

    /// <summary>Zooms in (a negative direction) or out (a positive one) by ZoomStepFactor, or by one pixel where that rounds to no change, between minimumTileScale and maximumTileScale, keeping the tile at the view's centre where it was.</summary>
    public Point StepTileScale(int direction, int minimumTileScale, int maximumTileScale)
    {
        var tileScale = (int)MathF.Round(direction < 0 ? _tileScale * ZoomStepFactor : _tileScale / ZoomStepFactor);
        if (tileScale == _tileScale)
        {
            tileScale += direction < 0 ? 1 : -1;
        }

        return SetTileScale(Math.Clamp(tileScale, minimumTileScale, maximumTileScale));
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

    /// <summary>Holds the scroll a drag starts from.</summary>
    public void BeginDrag() => _dragStartScrollPosition = _scrollPosition;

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
