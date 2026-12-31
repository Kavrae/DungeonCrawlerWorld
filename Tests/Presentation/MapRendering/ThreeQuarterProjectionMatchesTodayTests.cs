using Engine.Math;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.MapRendering;
using Presentation.UI;
using SpriteFormat;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class ThreeQuarterProjectionMatchesTodayTests
{
    private static readonly ThreeQuarterProjection Projection = new();
    private static readonly Vector2 ViewSize = new(360, 250);
    private static readonly Vector2 ContentPosition = new(10, 20);

    private static readonly Point[] Tiles = [new(25, 25), new(19, 19), new(30, 31), new(0, 0), new(1023, 1023)];

    private static readonly Point[] Pointers = [new(10, 20), new(45, 56), new(46, 57), new(200, 260), new(369, 269), new(9, 19)];

    private static readonly Point[] FootprintSizes = [new(1, 1), new(2, 2), new(3, 3)];

    public enum CameraSetting
    {
        GameScale,
        HalfScale,
        QuarterScale,
        MidDrag,
    }

    public static IEnumerable<object[]> CameraSettings => Enum.GetValues<CameraSetting>().Select(setting => new object[] { setting });

    private static TileMapCamera Camera(FakeMapView map, CameraSetting setting)
    {
        var camera = ThreeQuarterTestView.CameraOver(map);
        camera.Initialize(ViewSize);
        if (setting is CameraSetting.HalfScale or CameraSetting.QuarterScale)
        {
            camera.SetTileScale(setting == CameraSetting.HalfScale ? 18 : 9);
        }

        camera.CenterOn(new Point(25, 25));
        if (setting == CameraSetting.MidDrag)
        {
            camera.BeginDrag();
            camera.ScrollBy(camera.ApplyDrag(new Vector2(-50, -20)));
        }

        return camera;
    }

    private static TileScreenTransform PlacedLike(TileMapCamera camera)
    {
        var transform = Projection.TransformFor(camera.CurrentTileSize.X);
        return transform.Translated(-transform.ToScreen(camera.CurrentScrollPosition) - camera.RenderPixelOffset);
    }

    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void TileToScreen_IsTheCameras(CameraSetting setting)
    {
        var camera = Camera(new FakeMapView(), setting);
        var transform = PlacedLike(camera);

        foreach (var tile in Tiles)
        {
            var point = new Vector2(tile.X + 0.5f, tile.Y);
            Assert.AreEqual(camera.TileToScreen(point), transform.ToScreen(point), tile.ToString());
            Assert.AreEqual(camera.TileToScreen(new Vector2(tile.X, tile.Y)), transform.ToScreen(tile), tile.ToString());
        }
    }

    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void TheTileUnderThePointer_IsTheCameras(CameraSetting setting)
    {
        var camera = Camera(new FakeMapView(), setting);
        var transform = PlacedLike(camera);

        foreach (var pointer in Pointers)
        {
            if (camera.TryGetHoveredTile(pointer, ContentPosition, out var hovered))
            {
                Assert.AreEqual(hovered, transform.TileAt(new Vector2(pointer.X, pointer.Y) - ContentPosition), pointer.ToString());
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void TheVisibleRegion_IsTheCamerasGrid(CameraSetting setting)
    {
        var camera = Camera(new FakeMapView(), setting);
        var region = new TileRegion();

        Projection.FillVisibleRegion(PlacedLike(camera), ViewSize, TileOverscan.None, region);

        Assert.AreEqual(camera.CurrentScrollPosition.Y, region.MinY);
        Assert.AreEqual(camera.TileRows, region.RowCount);
        for (var y = region.MinY; y < region.MaxYExclusive; y++)
        {
            Assert.AreEqual(camera.CurrentScrollPosition.X, region.RowMinX(y));
            Assert.AreEqual(camera.CurrentScrollPosition.X + camera.TileColumns, region.RowMaxXExclusive(y));
        }
    }

    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void AFootprintOnScreen_IsWhatTheRendererDraws(CameraSetting setting)
    {
        var camera = Camera(new FakeMapView(), setting);
        var transform = PlacedLike(camera);
        var tileSize = camera.CurrentTileSize;

        foreach (var position in Tiles)
        {
            foreach (var size in FootprintSizes)
            {
                var footprint = Projection.FootprintOnScreen(transform, position, size);
                var topLeft = camera.TileToScreen(new Vector2(position.X, position.Y));
                var footprintSize = new Vector2(size.X * tileSize.X, size.Y * tileSize.Y);

                Assert.AreEqual(topLeft, footprint.TopLeft);
                Assert.AreEqual(footprintSize, footprint.Size);
                Assert.AreEqual(new Vector2(topLeft.X + footprintSize.X / 2f, topLeft.Y + footprintSize.Y - tileSize.Y / 2f), footprint.GroundPoint);
                Assert.AreEqual(new Vector2(tileSize.X, tileSize.Y), footprint.TileScreenSize);
                Assert.AreEqual(new Vector2(topLeft.X + footprintSize.X / 2f, topLeft.Y + footprintSize.Y), footprint.GroundAnchor);
            }
        }
    }

    [TestMethod]
    [DynamicData(nameof(CameraSettings))]
    public void ScrollLimits_AreTheCameras(CameraSetting setting)
    {
        var map = new FakeMapView();
        var camera = Camera(map, setting);
        var (minimum, maximum) = Projection.ScrollLimitsFor(map.Bounds, ViewSize, camera.CurrentTileSize.X);

        camera.ScrollBy(new Point(-100_000, -100_000));
        Assert.AreEqual(minimum, camera.CurrentScrollPosition);
        camera.ScrollBy(new Point(200_000, 200_000));
        Assert.AreEqual(maximum, camera.CurrentScrollPosition);
    }

    [TestMethod]
    public void TheAnchorTile_IsTheDrawOrdersBottomLeft()
    {
        foreach (var size in FootprintSizes)
        {
            Assert.AreEqual(new Point(10, 20 + size.Y - 1), Projection.AnchorTileOf(new Point(10, 20), size));
        }
    }

    [TestMethod]
    public void EachKeysScreenDirection_StepsAsTheKeyDoesToday()
    {
        var stepOfKey = new Dictionary<Keys, Point>
        {
            [Keys.W] = new(0, -1),
            [Keys.S] = new(0, 1),
            [Keys.A] = new(-1, 0),
            [Keys.D] = new(1, 0),
        };

        foreach (var (action, _, direction) in MovementKeys.All)
        {
            Assert.AreEqual(stepOfKey[action.Setting.DefaultValue.Key!.Value], Projection.GridStepFor(direction), action.Name);
        }
    }

    [TestMethod]
    public void TheReachBox_IsTodays()
    {
        Assert.AreEqual(new SpriteReachBox(2, 2, 0), Projection.ReachBox);
    }
}
