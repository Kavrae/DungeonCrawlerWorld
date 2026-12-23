using Engine.Tiles;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Tests.UIEngine.TileMaps;

/// <summary>A test-only projection: the 3/4 view with each tile three quarters as tall as it is wide.</summary>
internal sealed class StretchedThreeQuarterProjection : ITileProjection
{
    private const float HeightPerWidth = 0.75f;
    private const int PartialTilesPerAxis = 2;

    public SpriteReachBox ReachBox => ThreeQuarterProjection.ViewReachBox;

    public SpritePlacementRules PlacementRules { get; } = new ThreeQuarterProjection().PlacementRules;

    public int WholePixelScaleStep => 4;

    public bool UprightSpritesFillTheirGround => true;

    public TileWallStyle WallStyle => TileWallStyle.FacesAndTops;

    public float DepthOf(TileGround ground) => ground.BottomRight.Y - 1f;

    public bool IsInFrontOf(TileGround front, TileGround behind) => front.TopLeft.Y >= behind.BottomRight.Y;

    public SpritePlacementFrame PlacementFrameFor(Point footprintTiles) => SpritePlacementFrame.ThreeQuarter(footprintTiles.X, footprintTiles.Y, ReachBox);

    public TileScreenTransform TransformFor(float tileScale) => new(new Vector2(tileScale, 0f), new Vector2(0f, tileScale * HeightPerWidth), Vector2.Zero);

    public TileFootprintScreen FootprintOnScreen(TileScreenTransform transform, Point position, Point size)
    {
        var tileSize = new Vector2(transform.XAxis.X, transform.YAxis.Y);
        var topLeft = transform.ToScreen(position);
        var footprintSize = new Vector2(size.X * tileSize.X, size.Y * tileSize.Y);
        return new TileFootprintScreen(topLeft, footprintSize, new Vector2(topLeft.X + footprintSize.X / 2f, topLeft.Y + footprintSize.Y), new Vector2(topLeft.X + footprintSize.X / 2f, topLeft.Y + footprintSize.Y - tileSize.Y / 2f), tileSize);
    }

    public void FillVisibleRegion(TileScreenTransform transform, Vector2 viewSize, TileOverscan overscan, TileRegion region)
    {
        var topLeft = transform.TileAt(Vector2.Zero);
        var minX = topLeft.X - overscan.Left;
        var maxXExclusive = topLeft.X + TilesAcross(viewSize.X, transform.XAxis.X) + overscan.Right;
        var minY = topLeft.Y - overscan.Above;
        var maxYExclusive = topLeft.Y + TilesAcross(viewSize.Y, transform.YAxis.Y) + overscan.Below;

        region.Reset(minY, maxYExclusive - minY);
        for (var y = minY; y < maxYExclusive; y++)
        {
            region.SetRow(y, minX, maxXExclusive);
        }
    }

    public int DrawBandOf(Point tile) => tile.Y;

    public Point AnchorTileOf(Point position, Point size) => new(position.X, position.Y + size.Y - 1);

    public (Vector2 TopLeft, Vector2 Size) SpriteBoxOnScreen(TileFootprintScreen footprint, Point footprintTiles, SpriteTileArea drawnTiles) =>
        (new Vector2(footprint.TopLeft.X + drawnTiles.Left * footprint.TileScreenSize.X, footprint.TopLeft.Y + drawnTiles.Top * footprint.TileScreenSize.Y),
         new Vector2(drawnTiles.Width * footprint.TileScreenSize.X, drawnTiles.Height * footprint.TileScreenSize.Y));

    public void FillGround<TTarget>(TTarget target, TileFootprintScreen footprint, Color color, SpriteDrawStyle style)
        where TTarget : ISpriteDrawTarget =>
        target.FillRectangle(footprint.Bounds, color, style);

    public TileFootprintScreen SubdivisionOnScreen(TileFootprintScreen tile, int divisions, Point cell)
    {
        var cellSize = tile.TileScreenSize / divisions;
        var topLeft = tile.TopLeft + new Vector2(cell.X * cellSize.X, cell.Y * cellSize.Y);
        return new TileFootprintScreen(topLeft, cellSize, new Vector2(topLeft.X + cellSize.X / 2f, topLeft.Y + cellSize.Y), tile.GroundPoint, cellSize);
    }

    public Point GridStepFor(ScreenDirection direction) => direction switch
    {
        ScreenDirection.Up => new Point(0, -1),
        ScreenDirection.Down => new Point(0, 1),
        ScreenDirection.Left => new Point(-1, 0),
        _ => new Point(1, 0),
    };

    public (Point Minimum, Point Maximum) ScrollLimitsFor(MapBounds bounds, Vector2 viewSize, float tileScale) =>
        (new Point(bounds.MinX, bounds.MinY),
         new Point(
             Math.Max(bounds.MinX, bounds.MaxX - TilesAcross(viewSize.X, tileScale)),
             Math.Max(bounds.MinY, bounds.MaxY - TilesAcross(viewSize.Y, tileScale * HeightPerWidth))));

    private static int TilesAcross(float viewPixels, float tilePixels) => (int)MathF.Floor(viewPixels / tilePixels) + PartialTilesPerAxis;
}

[TestClass]
public sealed class StretchedThreeQuarterProjectionConformanceTests : TileProjectionConformanceTests
{
    protected override ITileProjection Projection { get; } = new StretchedThreeQuarterProjection();
}
