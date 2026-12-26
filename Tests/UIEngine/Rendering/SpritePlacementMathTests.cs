using Engine.Math;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SpriteFormat;
using UIEngine.Rendering;
using Tests.UIEngine.TileMaps;
using UIEngine.TileMaps;

namespace Tests.UIEngine.Rendering;

[TestClass]
public sealed class SpritePlacementMathTests
{
    private const float Tolerance = 0.0001f;

    private static readonly Vector2Byte OneByOne = new(1, 1);

    [TestMethod]
    public void DrawnRectangle_NoPixelsPerTile_IsTheFootprintExactly()
    {
        var (topLeft, size) = SpritePlacementMath.DrawnRectangle(new ThreeQuarterProjection(), TestFootprints.At(new Vector2(40, 60), new Point(2, 2), 32), new Vector2Byte(2, 2), new Point(64, 64), placement: null);

        Assert.AreEqual(new Vector2(40, 60), topLeft);
        Assert.AreEqual(new Vector2(64, 64), size);
    }

    [TestMethod]
    [DataRow(16)]
    [DataRow(32)]
    [DataRow(48)]
    public void DrawnRectangle_A64PixelCellAt32PixelsPerTile_IsTwoByTwoTilesAtEveryZoom(int tilePixels)
    {
        var (_, size) = SpritePlacementMath.DrawnRectangle(new ThreeQuarterProjection(), TestFootprints.At(Vector2.Zero, new Point(1, 1), tilePixels), OneByOne, new Point(64, 64), new SpritePlacement(32, 32, 64));

        Assert.AreEqual(new Vector2(2 * tilePixels, 2 * tilePixels), size);
    }

    [TestMethod]
    [DataRow(32, 64)]
    [DataRow(20, 52)]
    [DataRow(40, 30)]
    public void DrawnRectangle_ThePivot_LandsOnTheFootprintsBottomCentre(int pivotX, int pivotY)
    {
        var footprintTopLeft = new Vector2(100, 200);
        var footprintSize = new Vector2(32, 32);
        var placement = new SpritePlacement(32, pivotX, pivotY);

        var (topLeft, size) = SpritePlacementMath.DrawnRectangle(new ThreeQuarterProjection(), TestFootprints.At(footprintTopLeft, new Point(1, 1), footprintSize.X), OneByOne, new Point(64, 64), placement);

        var pivotOnScreen = new Vector2(topLeft.X + pivotX * size.X / 64f, topLeft.Y + pivotY * size.Y / 64f);
        Assert.AreEqual(footprintTopLeft.X + 16, pivotOnScreen.X, Tolerance);
        Assert.AreEqual(footprintTopLeft.Y + 32, pivotOnScreen.Y, Tolerance);
    }

    private static SpriteTileArea DrawnTiles(Vector2Byte footprint, Point source, SpritePlacement placement) =>
        SpritePlacementTiles.DrawnTiles(new ThreeQuarterProjection().PlacementRules.FrameFor(footprint.X, footprint.Y), source.X, source.Y, placement);

    [TestMethod]
    public void DrawnTiles_PlacementScalesPerAxisWithTheFootprint()
    {
        var placement = new SpritePlacement(16, 8, 16);
        var source = new Point(16, 16);

        var oneByOne = DrawnTiles(OneByOne, source, placement);
        var twoByTwo = DrawnTiles(new Vector2Byte(2, 2), source, placement);
        var oneByTwo = DrawnTiles(new Vector2Byte(1, 2), source, placement);

        Assert.AreEqual(new SpriteTileArea(0, 0, 1, 1), oneByOne);
        Assert.AreEqual(new SpriteTileArea(0, 0, 2, 2), twoByTwo);
        Assert.AreEqual(new SpriteTileArea(0, 0, 1, 2), oneByTwo);
    }

    [TestMethod]
    public void DrawnTiles_InsideTheReachBoxAtOneByOne_ButNotAtThreeByThree_IsShrunkAboutItsPivotToFitExactly()
    {
        var placement = new SpritePlacement(16, 8, 48);
        var source = new Point(16, 48);

        var atOneByOne = DrawnTiles(OneByOne, source, placement);
        var atHuge = DrawnTiles(new Vector2Byte(3, 3), source, placement);

        Assert.AreEqual(new SpriteTileArea(0, -2, 1, 1), atOneByOne);
        Assert.AreEqual(0, atHuge.Top, Tolerance);
        Assert.AreEqual(3, atHuge.Bottom, Tolerance);
        Assert.AreEqual(1, atHuge.Left, Tolerance);
        Assert.AreEqual(2, atHuge.Right, Tolerance);
    }

    [TestMethod]
    public void DrawnTiles_AlreadyInsideTheReachBoxAtThreeByThree_IsUntouched()
    {
        var area = DrawnTiles(new Vector2Byte(3, 3), new Point(16, 16), new SpritePlacement(16, 8, 16));

        Assert.AreEqual(new SpriteTileArea(0, 0, 3, 3), area);
    }

    /// <summary>The row walk overscans by the reach box, so nothing in the checked-in manifest may draw outside it at any footprint up to Huge.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DrawnTiles_EveryCheckedInPlacedCell_StaysInsideTheReachBoxAtEveryFootprintUpToHuge(bool isIsometric)
    {
        ITileProjection projection = isIsometric ? new IsometricProjection() : new ThreeQuarterProjection();
        var entries = SpriteManifest.Load(Tests.UIEngine.TestSprites.ShippedManifestPath, projection.PlacementRules).Entries;
        var parts = entries.Select(entry => (entry.Name, Part: entry.Face)).Concat(entries.Where(entry => entry.Top is not null).Select(entry => (entry.Name, Part: entry.Top!)));

        foreach (var (name, part) in parts)
        {
            foreach (var cell in part.Cells.OfType<SpriteManifestCell>())
            {
                for (byte width = 1; width <= 3; width++)
                {
                    for (byte height = 1; height <= 3; height++)
                    {
                        var sheet = Tests.UIEngine.TestSprites.ShippedSheets.SheetOf(cell)!;
                        var frame = projection.PlacementFrameFor(new Point(width, height));
                        var area = SpritePlacementTiles.DrawnTiles(frame, cell.SourceWidthOn(sheet), cell.SourceHeightOn(sheet), part.PlacementFor(cell, sheet));

                        var context = $"{name} at {width}x{height}: {area}";
                        Assert.IsGreaterThanOrEqualTo(frame.Room.Left - Tolerance, area.Left, context);
                        Assert.IsLessThanOrEqualTo(frame.Room.Right + Tolerance, area.Right, context);
                        Assert.IsGreaterThanOrEqualTo(frame.Room.Top - Tolerance, area.Top, context);
                        Assert.IsLessThanOrEqualTo(frame.Room.Bottom + Tolerance, area.Bottom, context);
                    }
                }
            }
        }
    }

    [TestMethod]
    public void UprightPlacement_KeepsASpritesOwn_AndInIsometricGivesOneWithoutOneATileWidthStandingOnItsBottomCentre()
    {
        var own = new SpritePlacement(16, 8, 30);
        var isometric = new IsometricProjection();

        Assert.AreEqual(own, SpritePlacementMath.UprightPlacement(isometric, new Point(16, 32), own));
        Assert.AreEqual(new SpritePlacement(16, 8, 32), SpritePlacementMath.UprightPlacement(isometric, new Point(16, 32), null));
        Assert.IsNull(SpritePlacementMath.UprightPlacement(new ThreeQuarterProjection(), new Point(16, 32), null), "In 3/4 a sprite with no placement still fills its footprint.");
    }

    [TestMethod]
    public void TransformedDrawArguments_TurnAndFlips_ReachSpriteBatchAsRotationAndEffects()
    {
        var transform = new SpriteCellTransform(90, FlipHorizontal: true, FlipVertical: false);

        var arguments = TransformedDrawArguments.For(transform, new Rectangle(0, 0, 16, 16), new Vector2(10, 20), new Vector2(32, 32));

        Assert.AreEqual(MathHelper.PiOver2, arguments.Rotation, Tolerance);
        Assert.AreEqual(SpriteEffects.FlipHorizontally, arguments.Effects);
        Assert.AreEqual(new Vector2(26, 36), arguments.Position);
        Assert.AreEqual(new Vector2(8, 8), arguments.Origin);
        Assert.AreEqual(new Vector2(2, 2), arguments.Scale);
    }

    [TestMethod]
    public void TransformedDrawArguments_QuarterTurnOfANonSquareDestination_TakesEachScaleFromTheOtherAxis()
    {
        var arguments = TransformedDrawArguments.For(new SpriteCellTransform(270, false, true), new Rectangle(0, 0, 16, 16), Vector2.Zero, new Vector2(32, 64));

        Assert.AreEqual(new Vector2(4, 2), arguments.Scale);
        Assert.AreEqual(SpriteEffects.FlipVertically, arguments.Effects);
    }
}
