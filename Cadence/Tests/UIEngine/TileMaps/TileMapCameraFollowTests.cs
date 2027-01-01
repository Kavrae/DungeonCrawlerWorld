using Engine.Tiles;
using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Cadence.Tests.UIEngine.TileMaps;

[TestClass]
public sealed class TileMapCameraFollowTests
{
    private const float FrameSeconds = 1f / 60f;
    private static readonly Vector2 ViewSize = new(1280, 768);
    private static readonly TileMapCameraFollowOptions Options = new(DelaySeconds: 0.2f, EaseSeconds: 0.3f, MarginTiles: 2, WalkGapSeconds: 0.75f);

    private static ITileProjection ProjectionOf(bool isIsometric) => isIsometric ? new IsometricProjection() : new ThreeQuarterProjection();

    private static TileGround GroundAt(Vector2 position, int size = 1) => new(position, new Vector2(size));

    private static TileMapCamera CameraAt(bool isIsometric, Vector2 center)
    {
        var camera = new TileMapCamera(new WideOpenArea(), ProjectionOf(isIsometric), 64);
        camera.Initialize(ViewSize);
        camera.CenterOn(center);
        return camera;
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AfterAStep_TheCameraWaitsItsDelay_ThenSettlesOnThePlayer_WithoutPassingThem(bool isIsometric)
    {
        var camera = CameraAt(isIsometric, new Vector2(500, 500));
        var follow = new TileMapCameraFollow(camera, Options);
        var player = new Vector2(501, 500);

        follow.Update(FrameSeconds, GroundAt(player), hasStepped: true, isHeld: false);
        for (var frame = 1; frame < 11; frame++)
        {
            follow.Update(FrameSeconds, GroundAt(player), hasStepped: false, isHeld: false);
            Assert.AreEqual(500f, camera.CenterPosition.X, $"Frame {frame} is within the delay.");
        }

        var previous = 500f;
        for (var frame = 0; frame < 60; frame++)
        {
            follow.Update(FrameSeconds, GroundAt(player), hasStepped: false, isHeld: false);
            Assert.IsGreaterThanOrEqualTo(previous, camera.CenterPosition.X);
            Assert.IsLessThanOrEqualTo(501f, camera.CenterPosition.X);
            previous = camera.CenterPosition.X;
        }

        Assert.AreEqual(player, camera.CenterPosition);
        Assert.IsFalse(follow.IsEasing);
    }

    [TestMethod]
    [DataRow(1, 0, 1, false, false)]
    [DataRow(1, 0, 1, false, true)]
    [DataRow(-1, 0, 1, true, false)]
    [DataRow(-1, 0, 1, true, true)]
    [DataRow(0, 1, 1, true, false)]
    [DataRow(0, 1, 1, true, true)]
    [DataRow(0, -1, 3, true, false)]
    [DataRow(0, -1, 3, true, true)]
    [DataRow(1, 1, 3, true, false)]
    [DataRow(1, 1, 3, true, true)]
    [DataRow(-1, -1, 1, true, false)]
    [DataRow(-1, -1, 1, true, true)]
    [DataRow(1, -1, 1, true, false)]
    [DataRow(1, -1, 1, true, true)]
    [DataRow(-1, 1, 3, false, false)]
    [DataRow(-1, 1, 3, false, true)]
    public void HoweverFarThePlayerWalks_TheirFootprintStaysInsideTheMargin(int stepX, int stepY, int size, bool isHeld, bool isIsometric)
    {
        var camera = CameraAt(isIsometric, new Vector2(500, 500));
        var follow = new TileMapCameraFollow(camera, Options);
        const float RoundingPixels = 2f;
        var margin = new Vector2(camera.CurrentTileSize.X, camera.CurrentTileSize.Y) * Options.MarginTiles - new Vector2(RoundingPixels);

        for (var frame = 0; frame < 600; frame++)
        {
            var player = new Vector2(500 + stepX * frame / 8f, 500 + stepY * frame / 8f);
            follow.Update(FrameSeconds, GroundAt(player, size), hasStepped: frame % 8 == 0, isHeld);

            foreach (var corner in new[] { Vector2.Zero, new Vector2(size, 0), new Vector2(0, size), new Vector2(size, size) })
            {
                var onScreen = camera.TileToScreen(player + corner);
                Assert.IsTrue(onScreen.X >= margin.X && onScreen.X <= ViewSize.X - margin.X && onScreen.Y >= margin.Y && onScreen.Y <= ViewSize.Y - margin.Y, $"Frame {frame}: corner {corner} is at {onScreen}.");
            }
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AtASteadyWalk_ThePlayerHoldsTheirPlaceOnTheScreen_ToThePixel(bool isIsometric)
    {
        var camera = CameraAt(isIsometric, new Vector2(500, 500));
        var follow = new TileMapCameraFollow(camera, Options);
        var drawnAt = new HashSet<Vector2>();

        for (var frame = 0; frame < 300; frame++)
        {
            var player = new Vector2(500 + frame / 15f, 500);
            follow.Update(FrameSeconds, GroundAt(player), hasStepped: frame % 15 == 0, isHeld: false);
            if (frame >= 120)
            {
                var tile = new Point((int)MathF.Ceiling(player.X), 500);
                var footprint = camera.FootprintOnScreen(tile, new Point(1, 1)).Translated(camera.TileOffsetOnScreen(player - new Vector2(tile.X, tile.Y)));
                drawnAt.Add(footprint.GroundAnchor);
            }
        }

        Assert.IsLessThanOrEqualTo(2, drawnAt.Select(position => position.X).Distinct().Count());
        Assert.IsLessThanOrEqualTo(2, drawnAt.Select(position => position.Y).Distinct().Count());
    }

    private sealed class WideOpenArea : ITileMapArea
    {
        public MapBounds Bounds { get; } = new(0, 0, 1000, 1000, 1);

        public bool IsOnMap(int x, int y) => Bounds.Contains(x, y);
    }
}
