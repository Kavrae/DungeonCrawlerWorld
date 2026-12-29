using Tests.UIEngine.TileMaps;
using UIEngine.TileMaps;
using Engine.Math;
using Engine.Tiles;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class TileMapCameraTests
{
    /// <summary>The tiles of each axis that may lie outside the view, which the last scroll position doesn't count.</summary>
    private const int SpareTiles = 2;

    private static Point TileAtViewCentre(TileMapCamera camera, Vector2 viewSize)
    {
        Assert.IsTrue(camera.TryGetHoveredTile(new Point((int)(viewSize.X / 2f), (int)(viewSize.Y / 2f)), Vector2.Zero, out var tile));
        return tile;
    }

    /// <summary>36-pixel tiles in a 360-pixel view: 12 columns and rows, with the +2 partial-tile margin.</summary>
    private static TileMapCamera CameraOverCentredMap()
    {
        var camera = TestMapCameras.Over(TestWorlds.Create(new Map(new MapBounds(-1024, -1024, 1024, 1024, 1))));
        camera.Initialize(new Vector2(360, 360));
        return camera;
    }

    [TestMethod]
    [DataRow(36, -1, 4, 36)]
    [DataRow(36, 1, 4, 29)]
    [DataRow(20, -1, 4, 25)]
    [DataRow(4, 1, 4, 4)]
    [DataRow(2, -1, 1, 3)]
    [DataRow(2, 1, 1, 1)]
    public void StepTileScale_ScalesByOneStep_ByAPixelWhereThatRoundsToNothing_WithinTheLimits(int startScale, int direction, int minimumTileScale, int expectedScale)
    {
        var camera = CameraOverCentredMap();
        camera.SetTileScale(startScale);

        camera.StepTileScale(direction, minimumTileScale, maximumTileScale: 36);

        Assert.AreEqual(expectedScale, camera.TileScale);
    }

    private static TileMapCamera GameCameraOverCentredMap(Vector2 viewSize)
    {
        var camera = TestMapCameras.Over(TestWorlds.Create(new Map(new MapBounds(-1024, -1024, 1024, 1024, 1))));
        camera.SetProjection(GameMapView.Projection);
        camera.Initialize(viewSize);
        return camera;
    }

    [TestMethod]
    public void StepTileScale_InTheGamesView_StepsBetweenScalesWhoseTilesSitOnWholePixels()
    {
        var camera = GameCameraOverCentredMap(new Vector2(700, 500));
        camera.SetTileScale(64);
        List<int> scales = [];

        while (camera.TileScale > 8)
        {
            camera.StepTileScale(1, 8, 64);
            scales.Add(camera.TileScale);
        }

        while (camera.TileScale < 64)
        {
            camera.StepTileScale(-1, 8, 64);
            scales.Add(camera.TileScale);
        }

        Assert.IsTrue(scales.All(scale => scale % GameMapView.Projection.WholePixelScaleStep == 0), string.Join(", ", scales));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void StepTileScaleAround_KeepsThePointUnderTheCursor_InAndOutAgain(bool inTheGamesView)
    {
        var camera = inTheGamesView ? GameCameraOverCentredMap(new Vector2(700, 500)) : CameraOverCentredMap();
        camera.SetTileScale(16);
        camera.CenterOn(new Point(100, -200));
        var cursor = new Vector2(77, 251);
        var held = camera.Transform.ToTile(cursor);

        foreach (var direction in (int[])[-1, -1, -1, 1, 1])
        {
            var tilesAPixel = 2f / camera.TileScale;
            camera.StepTileScaleAround(cursor, direction, 8, 64);

            var now = camera.Transform.ToTile(cursor);
            Assert.IsLessThanOrEqualTo(6 * tilesAPixel, Vector2.Distance(held, now), $"At {camera.TileScale} a tile.");
        }
    }

    [TestMethod]
    public void StepTileScaleAround_AtTheLimit_MovesNothing()
    {
        var camera = GameCameraOverCentredMap(new Vector2(700, 500));
        camera.SetTileScale(64);
        camera.PlaceAt(new Vector2(10.3f, 20.7f), new Vector2(350, 250));
        var before = camera.TileToScreen(Vector2.Zero);

        camera.StepTileScaleAround(new Vector2(30, 40), -1, 8, 64);

        Assert.IsLessThanOrEqualTo(1f, Vector2.Distance(before, camera.TileToScreen(Vector2.Zero)));
    }

    [TestMethod]
    [DataRow(32, 32)]
    [DataRow(6, 4)]
    [DataRow(60, 5)]
    public void FitGround_ShowsTheWholeGroundInTheMiddle_AtTheLargestScaleThatFits(int width, int height)
    {
        var view = new Vector2(700, 500);
        var camera = GameCameraOverCentredMap(view);

        camera.FitGround(new Point(-3, 7), new Point(width, height), headroomTiles: 3f, minimumTileScale: 8, maximumTileScale: 64);

        var ground = camera.FootprintOnScreen(new Point(-3, 7), new Point(width, height));
        var headroom = 3f * ground.TileScreenSize.Y;
        Assert.IsTrue(ground.TopLeft.X >= -1 && ground.TopLeft.Y >= headroom - 1, $"{ground.TopLeft}");
        Assert.IsTrue(ground.TopLeft.X + ground.Size.X <= view.X + 1 && ground.TopLeft.Y + ground.Size.Y <= view.Y + 1);
        Assert.AreEqual(view.X / 2f, ground.TopLeft.X + ground.Size.X / 2f, 1f);
        if (camera.TileScale < 64)
        {
            var larger = GameMapView.Projection.FootprintOnScreen(GameMapView.Projection.TransformFor(camera.TileScale + 4), Point.Zero, new Point(width, height));
            Assert.IsTrue(larger.Size.X > view.X || larger.Size.Y + 3f * larger.TileScreenSize.Y > view.Y, "The next scale up doesn't fit.");
        }
    }

    [TestMethod]
    public void CenterOn_NearTheNegativeEdge_ClampsToTheMapMinimumNotZero()
    {
        var camera = CameraOverCentredMap();

        camera.CenterOn(new Point(-1020, -1020));

        Assert.AreEqual(new Point(-1024, -1024), camera.CurrentScrollPosition);
    }

    [TestMethod]
    public void ScrollBy_PastBothEdges_StopsAtMinimumAndMaximum()
    {
        var camera = CameraOverCentredMap();

        camera.ScrollBy(new Point(-5000, 5000));

        Assert.AreEqual(new Point(-1024, 1024 - (camera.TileRows - SpareTiles)), camera.CurrentScrollPosition);
    }

    /// <summary>Half a tile of drag west of a negative scroll position lands one whole tile further west plus half a tile of offset -- the whole-tile part floors rather than truncating toward zero, so the offset never goes negative.</summary>
    [TestMethod]
    public void ApplyDrag_AtNegativeScroll_FloorsToWholeTilesAndKeepsTheOffsetPositive()
    {
        var camera = CameraOverCentredMap();
        camera.ScrollBy(new Point(-1000, -1000));
        camera.BeginDrag();

        var delta = camera.ApplyDrag(new Vector2(18, 0));

        Assert.AreEqual(new Point(-1, 0), delta);
        Assert.AreEqual(18f, camera.RenderPixelOffset.X);
    }

    /// <summary>The sliding window changes the map's bounds as neighborhoods load and unload; refreshing the limits lets the camera follow them, and pulls it back inside when they shrink.</summary>
    [TestMethod]
    public void RefreshScrollLimitsIfBoundsChanged_FollowsTheMapsBoundsAsNeighborhoodsLoadAndUnload()
    {
        var map = Map.Unbounded(depth: 1);
        map.LoadNeighborhood(0, 0);
        var camera = TestMapCameras.Over(TestWorlds.Create(map));
        camera.Initialize(new Vector2(360, 360));

        map.LoadNeighborhood(1, 0);
        camera.ScrollBy(new Point(5000, 0));
        Assert.AreEqual(1024 - (camera.TileColumns - SpareTiles), camera.CurrentScrollPosition.X, "Still the old limits.");

        Assert.IsTrue(camera.RefreshScrollLimitsIfBoundsChanged());
        camera.ScrollBy(new Point(5000, 0));
        Assert.AreEqual(2048 - (camera.TileColumns - SpareTiles), camera.CurrentScrollPosition.X);

        map.UnloadNeighborhood(1, 0);
        Assert.IsTrue(camera.RefreshScrollLimitsIfBoundsChanged());
        Assert.AreEqual(1024 - (camera.TileColumns - SpareTiles), camera.CurrentScrollPosition.X);
    }

    [TestMethod]
    public void RefreshScrollLimitsIfBoundsChanged_BoundsUnchangedSinceInitialize_ReportsNothingChanged()
    {
        var camera = CameraOverCentredMap();

        Assert.IsFalse(camera.RefreshScrollLimitsIfBoundsChanged());
    }

    /// <summary>The camera reads only the map view, so it works over a stand-in as well as a live session -- what a map editor needs.</summary>
    [TestMethod]
    public void OverAStandInMapView_ScrollsWithinItsBoundsAndResolvesHoveredTiles()
    {
        var camera = ThreeQuarterTestView.CameraOver(new FakeMapView());
        camera.Initialize(new Vector2(360, 360));

        camera.ScrollBy(new Point(5000, -5000));
        Assert.AreEqual(new Point(1024 - (camera.TileColumns - SpareTiles), 0), camera.CurrentScrollPosition);

        Assert.IsTrue(camera.TryGetHoveredTile(new Point(37, 37), Vector2.Zero, out var hovered));
        Assert.AreEqual(new Point(1024 - (camera.TileColumns - SpareTiles) + 1, 1), hovered);
    }

    [TestMethod]
    public void TryGetTileRectangle_TileInsideTheGrid_IsItsScreenRectangle()
    {
        var camera = CameraOverCentredMap();
        camera.ScrollBy(new Point(10, 20));
        var scroll = camera.CurrentScrollPosition;

        Assert.IsTrue(camera.TryGetTileRectangle(scroll.X + 2, scroll.Y + 3, out var tileRectangle));
        Assert.AreEqual(new Rectangle(72, 108, 36, 36), tileRectangle);
    }

    [TestMethod]
    public void TryGetTileRectangle_TileOutsideTheGrid_IsRefused()
    {
        var camera = CameraOverCentredMap();
        var scroll = camera.CurrentScrollPosition;

        Assert.IsFalse(camera.TryGetTileRectangle(scroll.X - 1, scroll.Y, out _));
        Assert.IsFalse(camera.TryGetTileRectangle(scroll.X, scroll.Y + camera.TileRows, out _));
        Assert.IsTrue(camera.TryGetTileRectangle(scroll.X + camera.TileColumns - 1, scroll.Y + camera.TileRows - 1, out _));
    }

    [TestMethod]
    public void TryGetTileRectangle_MidDrag_ShiftsByTheSubTileOffset()
    {
        var camera = CameraOverCentredMap();
        camera.ScrollBy(new Point(1000, 1000));
        camera.BeginDrag();
        camera.ApplyDrag(new Vector2(-10, 0));
        var scroll = camera.CurrentScrollPosition;

        Assert.IsTrue(camera.TryGetTileRectangle(scroll.X + 1, scroll.Y, out var tileRectangle));
        Assert.AreEqual(new Rectangle(26, 0, 36, 36), tileRectangle);
    }

    [TestMethod]
    public void SetTileScale_KeepsTheCentreTile_AndReclampsTheScroll()
    {
        var camera = CameraOverCentredMap();
        camera.CenterOn(new Point(100, -200));

        camera.SetTileScale(18);
        Assert.AreEqual(new Point(100, -200), TileAtViewCentre(camera, new Vector2(360, 360)));

        camera.ScrollBy(new Point(5000, 5000));
        camera.SetTileScale(9);
        Assert.AreEqual(new Point(1024 - (camera.TileColumns - SpareTiles), 1024 - (camera.TileRows - SpareTiles)), camera.CurrentScrollPosition);
    }

    [TestMethod]
    public void SetTileScale_OnAMapSmallerThanTheView_ScrollsNowhere()
    {
        var camera = TestMapCameras.Over(TestWorlds.Create(new Map(new MapBounds(0, 0, 100, 5, 1))));
        camera.Initialize(new Vector2(1256, 400));
        camera.ScrollBy(new Point(100_000, 0));
        Assert.AreEqual(new Point(66, 0), camera.CurrentScrollPosition);

        camera.SetTileScale(9);

        Assert.AreEqual(Point.Zero, camera.CurrentScrollPosition);
    }

    [TestMethod]
    public void SetProjection_KeepsTheCentreTile_AndDropsTheDragOffset()
    {
        var camera = CameraOverCentredMap();
        camera.CenterOn(new Point(100, -200));
        camera.BeginDrag();
        camera.ApplyDrag(new Vector2(-10, 0));

        camera.SetProjection(new StretchedThreeQuarterProjection());

        Assert.AreSame(typeof(StretchedThreeQuarterProjection), camera.Projection.GetType());
        Assert.AreEqual(Vector2.Zero, camera.RenderPixelOffset);
        Assert.AreEqual(new Point(100, -200), TileAtViewCentre(camera, new Vector2(360, 360)));
    }
}
