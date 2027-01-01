using Engine.Tiles;
using Microsoft.Xna.Framework;
using FontStashSharp;
using Microsoft.Xna.Framework.Graphics;
using SpriteFormat;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Cadence.Tests.UIEngine.TileMaps;

/// <summary>What every projection must answer the same way, whatever it lays tiles out like.</summary>
public abstract class TileProjectionConformanceTests
{
    private const float Tolerance = 0.001f;

    protected virtual float[] Scales => [36f, 18f, 9f, 23.5f];

    private static readonly Vector2[] Placements = [Vector2.Zero, new(-14f, -20f), new(-720f, -684f), new(300f, -50f)];

    private static readonly Point[] SampleTiles = [new(0, 0), new(3, 7), new(-5, 2), new(40, -12), new(1023, 1023)];

    private static readonly Vector2 ViewSize = new(360f, 250f);

    private static readonly Point[] FootprintSizes = [new(1, 1), new(2, 2), new(3, 3), new(1, 3), new(3, 1)];

    private static readonly ScreenDirection[] Directions = Enum.GetValues<ScreenDirection>();

    protected abstract ITileProjection Projection { get; }

    /// <summary>Where a sprite's pivot stands on a footprint in this projection.</summary>
    protected virtual Vector2 PivotPointOf(TileFootprintScreen footprint) => footprint.GroundAnchor;

    private IEnumerable<TileScreenTransform> Transforms() =>
        from scale in Scales
        from placement in Placements
        select Projection.TransformFor(scale).Translated(placement);

    [TestMethod]
    public void ATilePoint_ComesBackFromTheScreen()
    {
        foreach (var transform in Transforms())
        {
            foreach (var tile in SampleTiles)
            {
                var point = new Vector2(tile.X + 0.25f, tile.Y + 0.75f);
                var back = transform.ToTile(transform.ToScreen(point));

                Assert.AreEqual(point.X, back.X, Tolerance, $"{transform}, {tile}");
                Assert.AreEqual(point.Y, back.Y, Tolerance, $"{transform}, {tile}");
            }
        }
    }

    [TestMethod]
    public void ATilesCentre_IsOverThatTile()
    {
        foreach (var transform in Transforms())
        {
            foreach (var tile in SampleTiles)
            {
                Assert.AreEqual(tile, transform.TileAt(transform.ToScreen(new Vector2(tile.X + 0.5f, tile.Y + 0.5f))), transform.ToString());
            }
        }
    }

    [TestMethod]
    public void TheVisibleRegion_HoldsEveryTileThatShows()
    {
        var region = new TileRegion();
        foreach (var transform in Transforms())
        {
            Projection.FillVisibleRegion(transform, ViewSize, TileOverscan.None, region);

            for (var x = 0f; x < ViewSize.X; x += 3.5f)
            {
                for (var y = 0f; y < ViewSize.Y; y += 3.5f)
                {
                    var tile = transform.TileAt(new Vector2(x, y));
                    Assert.IsTrue(region.Contains(tile.X, tile.Y), $"{transform}: pixel ({x}, {y}) shows {tile}, outside the region.");
                }
            }
        }
    }

    [TestMethod]
    public void AGridAlignedRegion_HoldsEveryTileADragOfUnderATileBringsIntoView()
    {
        var region = new TileRegion();
        float[] dragFractions = [0f, 0.5f, 0.999f];
        foreach (var scale in Scales)
        {
            var transform = Projection.TransformFor(scale);
            Projection.FillVisibleRegion(transform, ViewSize, TileOverscan.None, region);

            foreach (var alongX in dragFractions)
            {
                foreach (var alongY in dragFractions)
                {
                    var dragOffset = transform.XAxis * alongX + transform.YAxis * alongY;
                    for (var x = 0f; x < ViewSize.X; x += 3.5f)
                    {
                        for (var y = 0f; y < ViewSize.Y; y += 3.5f)
                        {
                            var tile = transform.TileAt(new Vector2(x, y) + dragOffset);
                            Assert.IsTrue(region.Contains(tile.X, tile.Y), $"scale {scale}, drag ({alongX}, {alongY}): pixel ({x}, {y}) shows {tile}, outside the region.");
                        }
                    }
                }
            }
        }
    }

    [TestMethod]
    public void Overscan_WidensTheRegionOnTheSideItNames()
    {
        var transform = Projection.TransformFor(36f).Translated(new Vector2(-14f, -20f));
        var plain = new TileRegion();
        Projection.FillVisibleRegion(transform, ViewSize, TileOverscan.None, plain);

        foreach (var (overscan, direction) in new[]
        {
            (new TileOverscan(2, 0, 0, 0), ScreenDirection.Left),
            (new TileOverscan(0, 2, 0, 0), ScreenDirection.Up),
            (new TileOverscan(0, 0, 2, 0), ScreenDirection.Right),
            (new TileOverscan(0, 0, 0, 2), ScreenDirection.Down),
        })
        {
            var widened = new TileRegion();
            Projection.FillVisibleRegion(transform, ViewSize, overscan, widened);

            var step = Projection.GridStepFor(direction);
            var addedSomething = false;
            for (var y = plain.MinY; y < plain.MaxYExclusive; y++)
            {
                for (var x = plain.RowMinX(y); x < plain.RowMaxXExclusive(y); x++)
                {
                    Assert.IsTrue(widened.Contains(x, y), $"{overscan} dropped ({x}, {y}).");
                    addedSomething |= !plain.Contains(x + step.X * 2, y + step.Y * 2) && widened.Contains(x + step.X * 2, y + step.Y * 2);
                }
            }

            Assert.IsTrue(addedSomething, $"{overscan} added nothing toward {direction}.");
        }
    }

    [TestMethod]
    public void Bands_RiseDownTheScreen_AndStayAcrossIt()
    {
        foreach (var tile in SampleTiles)
        {
            var band = Projection.DrawBandOf(tile);

            Assert.IsGreaterThan(band, Projection.DrawBandOf(tile + Projection.GridStepFor(ScreenDirection.Down)));
            Assert.IsLessThan(band, Projection.DrawBandOf(tile + Projection.GridStepFor(ScreenDirection.Up)));
            Assert.AreEqual(band, Projection.DrawBandOf(tile + Projection.GridStepFor(ScreenDirection.Left)));
            Assert.AreEqual(band, Projection.DrawBandOf(tile + Projection.GridStepFor(ScreenDirection.Right)));
        }
    }

    [TestMethod]
    public void TheAnchorTile_IsInTheFootprint_InItsLastBand()
    {
        foreach (var position in SampleTiles)
        {
            foreach (var size in FootprintSizes)
            {
                var anchor = Projection.AnchorTileOf(position, size);
                var lastBand = FootprintTiles(position, size).Max(Projection.DrawBandOf);

                Assert.IsTrue(InFootprint(anchor, position, size), $"{anchor} is outside {position} x {size}.");
                Assert.AreEqual(lastBand, Projection.DrawBandOf(anchor), $"{position} x {size}");
            }
        }
    }

    [TestMethod]
    public void AScreenDirection_StepsTheGridThatWayOnTheScreen()
    {
        var transform = Projection.TransformFor(36f);
        foreach (var direction in Directions)
        {
            var step = Projection.GridStepFor(direction);
            var moved = transform.ToScreen(step) - transform.ToScreen(Point.Zero);

            Assert.AreNotEqual(Point.Zero, step, direction.ToString());
            switch (direction)
            {
                case ScreenDirection.Up: Assert.IsLessThan(0f, moved.Y); Assert.AreEqual(0f, moved.X, Tolerance); break;
                case ScreenDirection.Down: Assert.IsGreaterThan(0f, moved.Y); Assert.AreEqual(0f, moved.X, Tolerance); break;
                case ScreenDirection.Left: Assert.IsLessThan(0f, moved.X); Assert.AreEqual(0f, moved.Y, Tolerance); break;
                case ScreenDirection.Right: Assert.IsGreaterThan(0f, moved.X); Assert.AreEqual(0f, moved.Y, Tolerance); break;
            }
        }
    }

    [TestMethod]
    public void AFootprintsBox_BoundsItsGround_AndItsAnchorStandsOnIt()
    {
        foreach (var transform in Transforms())
        {
            foreach (var size in FootprintSizes)
            {
                var position = new Point(3, 7);
                var footprint = Projection.FootprintOnScreen(transform, position, size);
                var corners = new[] { new Vector2(position.X, position.Y), new Vector2(position.X + size.X, position.Y), new Vector2(position.X, position.Y + size.Y), new Vector2(position.X + size.X, position.Y + size.Y) }
                    .Select(transform.ToScreen)
                    .ToArray();

                Assert.AreEqual(corners.Min(corner => corner.X), footprint.TopLeft.X, Tolerance);
                Assert.AreEqual(corners.Min(corner => corner.Y), footprint.TopLeft.Y, Tolerance);
                Assert.AreEqual(corners.Max(corner => corner.X) - corners.Min(corner => corner.X), footprint.Size.X, Tolerance);
                Assert.AreEqual(corners.Max(corner => corner.Y) - corners.Min(corner => corner.Y), footprint.Size.Y, Tolerance);

                var standsOn = transform.TileAt(footprint.GroundAnchor - new Vector2(0f, 0.5f));
                Assert.IsTrue(InFootprint(standsOn, position, size), $"The anchor stands on {standsOn}, outside {position} x {size}.");
                Assert.AreEqual(FootprintTiles(position, size).Max(Projection.DrawBandOf), Projection.DrawBandOf(standsOn));
                Assert.IsTrue(InFootprint(transform.TileAt(footprint.GroundPoint), position, size), $"The ground point is on {transform.TileAt(footprint.GroundPoint)}, outside {position} x {size}.");
            }
        }
    }

    [TestMethod]
    public void ASpriteDrawnOverItsWholeFootprint_FillsTheFootprintsBox()
    {
        foreach (var transform in Transforms())
        {
            foreach (var size in FootprintSizes)
            {
                var footprint = Projection.FootprintOnScreen(transform, new Point(3, 7), size);
                var (topLeft, boxSize) = Projection.SpriteBoxOnScreen(footprint, size, Projection.PlacementFrameFor(size).Footprint);

                Assert.AreEqual(footprint.TopLeft.X, topLeft.X, Tolerance, $"{transform}, {size}");
                Assert.AreEqual(footprint.TopLeft.Y, topLeft.Y, Tolerance, $"{transform}, {size}");
                Assert.AreEqual(footprint.Size.X, boxSize.X, Tolerance, $"{transform}, {size}");
                Assert.AreEqual(footprint.Size.Y, boxSize.Y, Tolerance, $"{transform}, {size}");
            }
        }
    }

    [TestMethod]
    public void ATilesSubdivisions_StayInsideIt_EachOverItsOwnPartOfTheTile_LitAlongItsRow()
    {
        const int Divisions = 3;
        var position = new Point(3, 7);
        foreach (var transform in Transforms())
        {
            var tile = Projection.FootprintOnScreen(transform, position, new Point(1, 1));
            foreach (var column in Enumerable.Range(0, Divisions))
            {
                foreach (var row in Enumerable.Range(0, Divisions))
                {
                    var cell = Projection.SubdivisionOnScreen(tile, Divisions, new Point(column, row));

                    Assert.IsTrue(cell.TopLeft.X >= tile.TopLeft.X - Tolerance && cell.TopLeft.Y >= tile.TopLeft.Y - Tolerance, $"{transform}: {cell} starts outside {tile}");
                    Assert.IsTrue(cell.TopLeft.X + cell.Size.X <= tile.TopLeft.X + tile.Size.X + Tolerance && cell.TopLeft.Y + cell.Size.Y <= tile.TopLeft.Y + tile.Size.Y + Tolerance, $"{transform}: {cell} ends outside {tile}");
                    Assert.AreEqual(tile.GroundPoint, cell.GroundPoint);

                    var centre = transform.ToTile(cell.TopLeft + cell.Size / 2f) - new Vector2(position.X, position.Y);
                    Assert.AreEqual(new Point(column, row), new Point((int)MathF.Floor(centre.X * Divisions), (int)MathF.Floor(centre.Y * Divisions)), $"{transform}: cell ({column}, {row}) is over another part of its tile.");
                }
            }
        }
    }

    [TestMethod]
    public void ScrollLimits_StayInsideTheMap_InOrder()
    {
        foreach (var bounds in new[] { new MapBounds(0, 0, 3072, 3072, 3), new MapBounds(-1024, -2048, 1024, 0, 1), new MapBounds(0, 0, 4, 4, 1) })
        {
            foreach (var scale in Scales)
            {
                var (minimum, maximum) = Projection.ScrollLimitsFor(bounds, ViewSize, scale);

                Assert.IsLessThanOrEqualTo(maximum.X, minimum.X);
                Assert.IsLessThanOrEqualTo(maximum.Y, minimum.Y);
            }
        }
    }

    [TestMethod]
    public void NeighbouringTilesGround_NeverOverlaps_AndStaysInsideEachTilesBox()
    {
        var centre = new Point(3, 7);
        foreach (var transform in WholePixelTransforms())
        {
            var fills = new List<(Point Tile, GroundFillShape Fill)>();
            foreach (var tile in FootprintTiles(centre - new Point(1, 1), new Point(3, 3)))
            {
                var footprint = Projection.FootprintOnScreen(transform, tile, new Point(1, 1));
                var recording = new GroundFillRecording();
                Projection.FillGround(recording, footprint, Color.Black, SpriteDrawStyle.Plain);

                Assert.IsNotEmpty(recording.Fills, $"{transform}: {tile} filled nothing.");
                foreach (var fill in recording.Fills)
                {
                    Assert.IsTrue(footprint.Bounds.Contains(fill.Box), $"{transform}: {tile}'s fill {fill} leaves its box {footprint.Bounds}.");
                    Assert.IsTrue(fill.CoveredPixels().Any(), $"{transform}: {tile}'s fill {fill} covers no pixel.");
                    fills.Add((tile, fill));
                }
            }

            var coveringTile = new Dictionary<Point, Point>();
            foreach (var (tile, fill) in fills)
            {
                foreach (var pixel in fill.CoveredPixels())
                {
                    Assert.IsTrue(!coveringTile.TryGetValue(pixel, out var otherTile) || otherTile == tile, $"{transform}: {tile} and {otherTile} both fill pixel {pixel}.");
                    coveringTile[pixel] = tile;
                }
            }
        }
    }

    [TestMethod]
    public void AFootprintsGround_IsExactlyItsTilesGround()
    {
        var position = new Point(3, 7);
        foreach (var transform in WholePixelTransforms())
        {
            foreach (var size in FootprintSizes)
            {
                var whole = new GroundFillRecording();
                Projection.FillGround(whole, Projection.FootprintOnScreen(transform, position, size), Color.Black, SpriteDrawStyle.Plain);
                var byTile = new GroundFillRecording();
                foreach (var tile in FootprintTiles(position, size))
                {
                    Projection.FillGround(byTile, Projection.FootprintOnScreen(transform, tile, new Point(1, 1)), Color.Black, SpriteDrawStyle.Plain);
                }

                CollectionAssert.AreEquivalent(byTile.CoveredPixels().ToList(), whole.CoveredPixels().ToList(), $"{transform}, {size}");
            }
        }
    }

    [TestMethod]
    public void TheLargestFootprint_StaysInsideTheReachBox()
    {
        Assert.IsTrue(Projection.PlacementFrameFor(new Point(3, 3)).HoldsItsFootprint);
    }

    [TestMethod]
    public void AFootprintsFrame_PlacesAPivotedSpriteOnItsPivotPoint()
    {
        var placement = new SpritePlacement(32, 16, 16);
        foreach (var transform in Transforms())
        {
            foreach (var size in FootprintSizes)
            {
                var footprint = Projection.FootprintOnScreen(transform, new Point(3, 7), size);
                var drawn = SpritePlacementTiles.DrawnTiles(Projection.PlacementFrameFor(size), 32, 16, placement);
                var (topLeft, boxSize) = Projection.SpriteBoxOnScreen(footprint, size, drawn);

                var pivotPoint = PivotPointOf(footprint);
                Assert.AreEqual(pivotPoint.X, topLeft.X + boxSize.X / 2f, Tolerance, $"{transform}, {size}");
                Assert.AreEqual(pivotPoint.Y, topLeft.Y + boxSize.Y, Tolerance, $"{transform}, {size}");
            }
        }
    }

    private IEnumerable<TileScreenTransform> WholePixelTransforms() =>
        Transforms().Where(transform => IsWholePixels(transform.XAxis) && IsWholePixels(transform.YAxis) && IsWholePixels(transform.Origin));

    private static IEnumerable<Point> FootprintTiles(Point position, Point size) =>
        from x in Enumerable.Range(position.X, size.X)
        from y in Enumerable.Range(position.Y, size.Y)
        select new Point(x, y);

    private static bool IsWholePixels(Vector2 step) => step.X == MathF.Round(step.X) && step.Y == MathF.Round(step.Y);

    private static bool InFootprint(Point tile, Point position, Point size) =>
        tile.X >= position.X && tile.X < position.X + size.X && tile.Y >= position.Y && tile.Y < position.Y + size.Y;
}

[TestClass]
public sealed class ThreeQuarterProjectionConformanceTests : TileProjectionConformanceTests
{
    protected override ITileProjection Projection { get; } = new ThreeQuarterProjection();
}

[TestClass]
public sealed class IsometricProjectionConformanceTests : TileProjectionConformanceTests
{
    protected override ITileProjection Projection { get; } = new IsometricProjection();

    protected override float[] Scales => [64f, 128f, 36f, 23.5f];

    protected override Vector2 PivotPointOf(TileFootprintScreen footprint) => footprint.TopLeft + (footprint.Size / 2f);
}

/// <summary>A ground fill's shape: a rectangle or a diamond in its box, covering each pixel whose centre is inside.</summary>
internal readonly record struct GroundFillShape(Rectangle Box, bool IsDiamond)
{
    public IEnumerable<Point> CoveredPixels()
    {
        for (var y = Box.Top; y < Box.Bottom; y++)
        {
            for (var x = Box.Left; x < Box.Right; x++)
            {
                if (!IsDiamond || DiamondCovers(x + 0.5f, y + 0.5f))
                {
                    yield return new Point(x, y);
                }
            }
        }
    }

    private bool DiamondCovers(float x, float y) =>
        MathF.Abs(x - (Box.Left + Box.Width / 2f)) / (Box.Width / 2f) + MathF.Abs(y - (Box.Top + Box.Height / 2f)) / (Box.Height / 2f) < 1f;
}

/// <summary>Records the rectangles and diamonds a ground fill draws; anything else fails.</summary>
internal sealed class GroundFillRecording : ISpriteDrawTarget
{
    public List<GroundFillShape> Fills { get; } = [];

    public IEnumerable<Point> CoveredPixels() => Fills.SelectMany(fill => fill.CoveredPixels());

    public void FillRectangle(Rectangle destination, Color color, SpriteDrawStyle style) => Fills.Add(new GroundFillShape(destination, IsDiamond: false));

    public void FillDisc(Vector2 centre, float radius, Color color, SpriteDrawStyle style) => throw new AssertFailedException("No tile's ground is a disc.");

    public void FillDiamond(Vector2 topLeft, Vector2 size, Color color, SpriteDrawStyle style)
    {
        Assert.IsTrue(IsWholePixel(topLeft) && IsWholePixel(size), $"A diamond at {topLeft} of {size} is not on whole pixels.");
        Fills.Add(new GroundFillShape(new Rectangle((int)topLeft.X, (int)topLeft.Y, (int)size.X, (int)size.Y), IsDiamond: true));
    }

    public void FillRectangle(Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Color color, SpriteDrawStyle style) =>
        throw new AssertFailedException("A ground fill drew a turned rectangle: extend GroundFillRecording to check its shape.");

    public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, SpriteDrawStyle style) =>
        throw new AssertFailedException("A ground fill drew a texture: extend GroundFillRecording to check its shape.");

    public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, SpriteDrawStyle style) =>
        throw new AssertFailedException("A ground fill drew a texture: extend GroundFillRecording to check its shape.");

    public Vector2 SnapToWholePixel(Vector2 position) => position;

    public void DrawString(SpriteFontBase font, string text, Vector2 position, Color color, SpriteDrawStyle style, GlyphSynthesis glyphSynthesis) =>
        throw new AssertFailedException("A ground fill drew text.");

    public void DrawOutlinedString(SpriteFontBase font, string text, Vector2 position, Color fillColor, float alphaMultiplier, SpriteDrawStyle style) =>
        throw new AssertFailedException("A ground fill drew text.");

    private static bool IsWholePixel(Vector2 value) => value.X == MathF.Round(value.X) && value.Y == MathF.Round(value.Y);
}

[TestClass]
public sealed class StretchedThreeQuarterProjectionConformanceTests : TileProjectionConformanceTests
{
    protected override ITileProjection Projection { get; } = new StretchedThreeQuarterProjection();
}
