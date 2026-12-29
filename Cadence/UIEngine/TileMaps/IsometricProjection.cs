using Engine.Tiles;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;

namespace UIEngine.TileMaps;

/// <summary>The 2:1 isometric view: each tile a diamond twice as wide as it is tall, the grid's x running down to the right and its y down to the left, bands drawn along the diagonals x + y, a standing footprint drawn from its south tile.</summary>
/// <remarks>
/// At scale w, tile (x, y)'s top corner is at ((x - y) w/2, (x + y) w/4) and its south corner at the top corner of (x + 1, y + 1).
/// Its reach box counts rows in tile heights (w/2) above the anchor's south corner and columns in tile widths either side of it,
/// and a placed sprite is measured the same way from that corner, its pivot on the footprint's centre, scaled uniformly by its footprint's width on screen.
/// A view shows every tile any part of which it shows, plus one more along each grid axis, so a drag's sub-tile offset is covered.
/// </remarks>
/// <param name="reachBox">How far a placed sprite may draw past its tile; ViewReachBox when null.</param>
public sealed class IsometricProjection(SpriteReachBox? reachBox = null) : ITileProjection
{
    /// <summary>The isometric view's usual reach: eight tile heights above the anchor's south corner, so a creature two tile heights tall at 1x1 stands at its full size up to 3x3; two tile widths to either side of it, nothing below.</summary>
    public static SpriteReachBox ViewReachBox { get; } = new(8, 2, 0);

    public SpriteReachBox ReachBox { get; } = reachBox ?? ViewReachBox;

    public bool UprightSpritesFillTheirGround => false;

    public TileWallStyle WallStyle => TileWallStyle.SlabsOnOpenSides;

    public int WholePixelScaleStep => 4;

    public TileScreenTransform TransformFor(float tileScale) =>
        new(new Vector2(tileScale / 2f, tileScale / 4f), new Vector2(-tileScale / 2f, tileScale / 4f), Vector2.Zero);

    public SpritePlacementRules PlacementRules { get; } = new(reachBox ?? ViewReachBox, SpritePlacementView.Isometric);

    public SpritePlacementFrame PlacementFrameFor(Point footprintTiles) => SpritePlacementFrame.Isometric(footprintTiles.X, footprintTiles.Y, ReachBox);

    public TileFootprintScreen FootprintOnScreen(TileScreenTransform transform, Point position, Point size)
    {
        var top = transform.ToScreen(position);
        var right = transform.ToScreen(new Point(position.X + size.X, position.Y));
        var south = transform.ToScreen(new Point(position.X + size.X, position.Y + size.Y));
        var left = transform.ToScreen(new Point(position.X, position.Y + size.Y));
        var tileSize = TileSizeOf(transform);
        return new TileFootprintScreen(
            new Vector2(left.X, top.Y),
            new Vector2(right.X - left.X, south.Y - top.Y),
            south,
            new Vector2(south.X, south.Y - tileSize.Y / 2f),
            tileSize);
    }

    public void FillVisibleRegion(TileScreenTransform transform, Vector2 viewSize, TileOverscan overscan, TileRegion region)
    {
        var tileSize = TileSizeOf(transform);
        var left = -overscan.Left * tileSize.X;
        var right = viewSize.X + overscan.Right * tileSize.X;
        var top = -overscan.Above * tileSize.Y;
        var bottom = viewSize.Y + overscan.Below * tileSize.Y;
        ReadOnlySpan<Vector2> corners =
        [
            transform.ToTile(new Vector2(left, top)),
            transform.ToTile(new Vector2(right, top)),
            transform.ToTile(new Vector2(right, bottom)),
            transform.ToTile(new Vector2(left, bottom)),
        ];

        var minimumY = float.MaxValue;
        var maximumY = float.MinValue;
        foreach (var corner in corners)
        {
            minimumY = MathF.Min(minimumY, corner.Y);
            maximumY = MathF.Max(maximumY, corner.Y);
        }

        var firstRow = (int)MathF.Floor(minimumY);
        var lastRow = (int)MathF.Floor(maximumY) + 1;
        region.Reset(firstRow, lastRow - firstRow + 1);
        for (var y = firstRow; y <= lastRow; y++)
        {
            if (TryGetXRangeBetween(corners, y - 1f, y + 1f, out var minimumX, out var maximumX))
            {
                region.SetRow(y, (int)MathF.Floor(minimumX), (int)MathF.Floor(maximumX) + 2);
            }
        }
    }

    public int DrawBandOf(Point tile) => tile.X + tile.Y;

    /// <remarks>
    /// x + y of the ground's centre, less the one a single tile's centre adds. It never puts the nearer of two behind the other
    /// while neither is more than one tile longer one way than the other; it can give both the same depth when one is, and
    /// IsInFrontOf then tells them apart. A longer, narrower footprint (1x3) can come out behind what it stands in front of.
    /// </remarks>
    public float DepthOf(TileGround ground) => ground.TopLeft.X + ground.TopLeft.Y + (ground.Size.X + ground.Size.Y) / 2f - 1f;

    public bool IsInFrontOf(TileGround front, TileGround behind)
    {
        var isBesideOrBehind = front.BottomRight.X <= behind.TopLeft.X || front.BottomRight.Y <= behind.TopLeft.Y;
        return !isBesideOrBehind && (front.TopLeft.X >= behind.BottomRight.X || front.TopLeft.Y >= behind.BottomRight.Y);
    }

    public Point AnchorTileOf(Point position, Point size) => new(position.X + size.X - 1, position.Y + size.Y - 1);

    public (Vector2 TopLeft, Vector2 Size) SpriteBoxOnScreen(TileFootprintScreen footprint, Point footprintTiles, SpriteTileArea drawnTiles)
    {
        var tileSize = footprint.TileScreenSize;
        var anchor = footprint.GroundAnchor;
        return (
            new Vector2(anchor.X + drawnTiles.Left * tileSize.X, anchor.Y + drawnTiles.Top * tileSize.Y),
            new Vector2(drawnTiles.Width * tileSize.X, drawnTiles.Height * tileSize.Y));
    }

    public TileFootprintScreen SubdivisionOnScreen(TileFootprintScreen tile, int divisions, Point cell)
    {
        var cellSize = tile.TileScreenSize / divisions;
        var cellTop = new Vector2(
            tile.TopLeft.X + tile.TileScreenSize.X / 2f + (cell.X - cell.Y) * cellSize.X / 2f,
            tile.TopLeft.Y + (cell.X + cell.Y) * cellSize.Y / 2f);
        return new TileFootprintScreen(
            new Vector2(cellTop.X - cellSize.X / 2f, cellTop.Y),
            cellSize,
            new Vector2(cellTop.X, cellTop.Y + cellSize.Y),
            tile.GroundPoint,
            cellSize);
    }

    public void FillGround<TTarget>(TTarget target, TileFootprintScreen footprint, Color color, SpriteDrawStyle style)
        where TTarget : ISpriteDrawTarget
    {
        var tileSize = footprint.TileScreenSize;
        var halfWidth = tileSize.X / 2f;
        var columns = (int)MathF.Round((footprint.GroundAnchor.X - footprint.TopLeft.X) / halfWidth);
        var rows = (int)MathF.Round(footprint.Size.X / halfWidth) - columns;
        var footprintTop = new Vector2(footprint.TopLeft.X + rows * halfWidth, footprint.TopLeft.Y);
        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var tileTop = footprintTop + new Vector2((column - row) * halfWidth, (column + row) * tileSize.Y / 2f);
                target.FillDiamond(new Vector2(tileTop.X - halfWidth, tileTop.Y), tileSize, color, style);
            }
        }
    }

    public Point GridStepFor(ScreenDirection direction) => direction switch
    {
        ScreenDirection.Up => new Point(-1, -1),
        ScreenDirection.Down => new Point(1, 1),
        ScreenDirection.Left => new Point(-1, 1),
        ScreenDirection.Right => new Point(1, -1),
        _ => Point.Zero,
    };

    /// <remarks>Any map tile may be at the view's centre: near an edge the view shows past the map, as every isometric map does at its corners.</remarks>
    public (Point Minimum, Point Maximum) ScrollLimitsFor(MapBounds bounds, Vector2 viewSize, float tileScale)
    {
        var centreOffset = TransformFor(tileScale).TileAt(viewSize / 2f);
        var minimum = new Point(bounds.MinX - centreOffset.X, bounds.MinY - centreOffset.Y);
        var maximum = new Point(
            Math.Max(minimum.X, bounds.MaxX - 1 - centreOffset.X),
            Math.Max(minimum.Y, bounds.MaxY - 1 - centreOffset.Y));
        return (minimum, maximum);
    }

    private static Vector2 TileSizeOf(TileScreenTransform transform) =>
        new(transform.XAxis.X - transform.YAxis.X, transform.XAxis.Y + transform.YAxis.Y);

    private static bool TryGetXRangeBetween(ReadOnlySpan<Vector2> polygon, float minimumY, float maximumY, out float minimumX, out float maximumX)
    {
        minimumX = float.MaxValue;
        maximumX = float.MinValue;
        for (var index = 0; index < polygon.Length; index++)
        {
            var from = polygon[index];
            var to = polygon[(index + 1) % polygon.Length];
            if (from.Y >= minimumY && from.Y <= maximumY)
            {
                minimumX = MathF.Min(minimumX, from.X);
                maximumX = MathF.Max(maximumX, from.X);
            }

            foreach (var boundary in (ReadOnlySpan<float>)[minimumY, maximumY])
            {
                if ((from.Y - boundary) * (to.Y - boundary) < 0f)
                {
                    var crossingX = from.X + (boundary - from.Y) / (to.Y - from.Y) * (to.X - from.X);
                    minimumX = MathF.Min(minimumX, crossingX);
                    maximumX = MathF.Max(maximumX, crossingX);
                }
            }
        }

        return minimumX <= maximumX;
    }
}
