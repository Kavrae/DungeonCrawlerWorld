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

        Assert.AreEqual(new Point(-1024, 1024 - camera.TileRows), camera.CurrentScrollPosition);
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
        Assert.AreEqual(1024 - camera.TileColumns, camera.CurrentScrollPosition.X, "Still the old limits.");

        Assert.IsTrue(camera.RefreshScrollLimitsIfBoundsChanged());
        camera.ScrollBy(new Point(5000, 0));
        Assert.AreEqual(2048 - camera.TileColumns, camera.CurrentScrollPosition.X);

        map.UnloadNeighborhood(1, 0);
        Assert.IsTrue(camera.RefreshScrollLimitsIfBoundsChanged());
        Assert.AreEqual(1024 - camera.TileColumns, camera.CurrentScrollPosition.X);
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
        var camera = GameMapView.CameraOver(new FakeMapView());
        camera.Initialize(new Vector2(360, 360));

        camera.ScrollBy(new Point(5000, -5000));
        Assert.AreEqual(new Point(1024 - camera.TileColumns, 0), camera.CurrentScrollPosition);

        Assert.IsTrue(camera.TryGetHoveredTile(new Point(37, 37), Vector2.Zero, out var hovered));
        Assert.AreEqual(new Point(1024 - camera.TileColumns + 1, 1), hovered);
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
        Assert.AreEqual(new Point(100, -200), camera.CurrentScrollPosition + new Point(camera.TileColumns / 2, camera.TileRows / 2));

        camera.ScrollBy(new Point(5000, 5000));
        camera.SetTileScale(9);
        Assert.AreEqual(new Point(1024 - camera.TileColumns, 1024 - camera.TileRows), camera.CurrentScrollPosition);
    }

    [TestMethod]
    public void SetTileScale_OnAMapSmallerThanTheView_ScrollsNowhere()
    {
        var camera = TestMapCameras.Over(TestWorlds.Create(new Map(new MapBounds(0, 0, 100, 5, 1))));
        camera.Initialize(new Vector2(1256, 400));
        camera.ScrollBy(new Point(100_000, 0));
        Assert.AreEqual(new Point(64, 0), camera.CurrentScrollPosition);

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
        Assert.AreEqual(new Point(100, -200), camera.CurrentScrollPosition + new Point(camera.TileColumns / 2, camera.TileRows / 2));
    }
}
