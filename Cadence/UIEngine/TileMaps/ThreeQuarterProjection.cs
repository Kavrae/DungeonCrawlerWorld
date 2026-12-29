using Engine.Tiles;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;

namespace UIEngine.TileMaps;

/// <summary>The 3/4 view: rows of upright tiles, drawn top to bottom, a standing footprint drawn from its bottom-left tile.</summary>
/// <remarks>A view shows its grid from the tile under its top-left corner, every whole tile across it plus two, so a partial tile at each edge is always covered.</remarks>
/// <param name="reachBox">How far a placed sprite may draw past its tile; ViewReachBox when null.</param>
public sealed class ThreeQuarterProjection(SpriteReachBox? reachBox = null) : ITileProjection
{
    private const int PartialTilesPerAxis = 2;

    /// <summary>The 3/4 view's usual reach: two rows above, two columns to either side, nothing below.</summary>
    public static SpriteReachBox ViewReachBox { get; } = new(2, 2, 0);

    public SpriteReachBox ReachBox { get; } = reachBox ?? ViewReachBox;

    public int WholePixelScaleStep => 1;

    public TileScreenTransform TransformFor(float tileScale) => new(new Vector2(tileScale, 0f), new Vector2(0f, tileScale), Vector2.Zero);

    public TileFootprintScreen FootprintOnScreen(TileScreenTransform transform, Point position, Point size)
    {
        var tileSize = TileSizeOf(transform);
        var topLeft = transform.ToScreen(position);
        var footprintSize = new Vector2(size.X * tileSize.X, size.Y * tileSize.Y);
        return new TileFootprintScreen(
            topLeft,
            footprintSize,
            new Vector2(topLeft.X + footprintSize.X / 2f, topLeft.Y + footprintSize.Y),
            new Vector2(topLeft.X + footprintSize.X / 2f, topLeft.Y + footprintSize.Y - tileSize.Y / 2f),
            tileSize);
    }

    public void FillVisibleRegion(TileScreenTransform transform, Vector2 viewSize, TileOverscan overscan, TileRegion region)
    {
        var tileSize = TileSizeOf(transform);
        var topLeft = transform.TileAt(Vector2.Zero);
        var minX = topLeft.X - overscan.Left;
        var maxXExclusive = topLeft.X + TilesAcross(viewSize.X, tileSize.X) + overscan.Right;
        var minY = topLeft.Y - overscan.Above;
        var maxYExclusive = topLeft.Y + TilesAcross(viewSize.Y, tileSize.Y) + overscan.Below;

        region.Reset(minY, maxYExclusive - minY);
        for (var y = minY; y < maxYExclusive; y++)
        {
            region.SetRow(y, minX, maxXExclusive);
        }
    }

    public bool UprightSpritesFillTheirGround => true;

    public TileWallStyle WallStyle => TileWallStyle.FacesAndTops;

    public SpritePlacementRules PlacementRules { get; } = new(reachBox ?? ViewReachBox, SpritePlacementView.ThreeQuarter);

    public SpritePlacementFrame PlacementFrameFor(Point footprintTiles) => SpritePlacementFrame.ThreeQuarter(footprintTiles.X, footprintTiles.Y, ReachBox);

    public int DrawBandOf(Point tile) => tile.Y;

    /// <remarks>The row its bottom edge stands in.</remarks>
    public float DepthOf(TileGround ground) => ground.BottomRight.Y - 1f;

    public bool IsInFrontOf(TileGround front, TileGround behind) => front.TopLeft.Y >= behind.BottomRight.Y;

    public Point AnchorTileOf(Point position, Point size) => new(position.X, position.Y + size.Y - 1);

    public (Vector2 TopLeft, Vector2 Size) SpriteBoxOnScreen(TileFootprintScreen footprint, Point footprintTiles, SpriteTileArea drawnTiles)
    {
        var tileSize = footprint.TileScreenSize;
        var anchor = footprint.GroundAnchor;
        return (
            new Vector2(anchor.X + (drawnTiles.Left - footprintTiles.X / 2f) * tileSize.X, anchor.Y + (drawnTiles.Top - footprintTiles.Y) * tileSize.Y),
            new Vector2(drawnTiles.Width * tileSize.X, drawnTiles.Height * tileSize.Y));
    }

    public TileFootprintScreen SubdivisionOnScreen(TileFootprintScreen tile, int divisions, Point cell)
    {
        var cellSize = new Vector2((int)tile.TileScreenSize.X / divisions, (int)tile.TileScreenSize.Y / divisions);
        var topLeft = new Vector2(tile.TopLeft.X + cell.X * cellSize.X, tile.TopLeft.Y + cell.Y * cellSize.Y);
        return new TileFootprintScreen(topLeft, cellSize, new Vector2(topLeft.X + cellSize.X / 2f, topLeft.Y + cellSize.Y), tile.GroundPoint, cellSize);
    }

    public void FillGround<TTarget>(TTarget target, TileFootprintScreen footprint, Color color, SpriteDrawStyle style)
        where TTarget : ISpriteDrawTarget =>
        target.FillRectangle(footprint.Bounds, color, style);

    public Point GridStepFor(ScreenDirection direction) => direction switch
    {
        ScreenDirection.Up => new Point(0, -1),
        ScreenDirection.Down => new Point(0, 1),
        ScreenDirection.Left => new Point(-1, 0),
        ScreenDirection.Right => new Point(1, 0),
        _ => Point.Zero,
    };

    public (Point Minimum, Point Maximum) ScrollLimitsFor(MapBounds bounds, Vector2 viewSize, float tileScale)
    {
        var minimum = new Point(bounds.MinX, bounds.MinY);
        var maximum = new Point(
            Math.Max(bounds.MinX, bounds.MaxX - WholeTilesAcross(viewSize.X, tileScale)),
            Math.Max(bounds.MinY, bounds.MaxY - WholeTilesAcross(viewSize.Y, tileScale)));
        return (minimum, maximum);
    }

    private static Vector2 TileSizeOf(TileScreenTransform transform) => new(transform.XAxis.X, transform.YAxis.Y);

    private static int WholeTilesAcross(float viewPixels, float tilePixels) => (int)MathF.Floor(viewPixels / tilePixels);

    private static int TilesAcross(float viewPixels, float tilePixels) => WholeTilesAcross(viewPixels, tilePixels) + PartialTilesPerAxis;
}
