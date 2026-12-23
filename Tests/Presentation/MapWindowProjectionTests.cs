using Engine.Math;
using Game.Modules.Core.Components;
using Game.Modules.Movement.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Presentation.UI;
using UIEngine.Input;
using UIEngine.TileMaps;

namespace Tests.Presentation;

/// <summary>The map window's pointer does the same whichever way the map is drawn.</summary>
[TestClass]
[DoNotParallelize]
public sealed class MapWindowProjectionTests
{
    private static readonly Vector3Int PlayerPosition = new(100, 100, 0);

    private static TestMapWindows.MapWindowHarness Build(bool isIsometric)
    {
        var harness = TestMapWindows.Create(300, 300, 1, PlayerPosition, projection: isIsometric ? new IsometricProjection() : new ThreeQuarterProjection());
        harness.ComponentManager.Merge(TestMapWindows.PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        harness.Camera.CenterOn(new Point(PlayerPosition.X, PlayerPosition.Y));
        return harness;
    }

    private static Point MiddleOf(TestMapWindows.MapWindowHarness harness, int x, int y)
    {
        var onScreen = harness.Camera.TileToScreen(new Vector2(x + 0.5f, y + 0.5f)) + harness.MapWindow.ContentAbsolutePosition;
        return new Point((int)onScreen.X, (int)onScreen.Y);
    }

    [TestMethod]
    [DataRow(false, 104, 100)]
    [DataRow(true, 104, 100)]
    [DataRow(false, 97, 102)]
    [DataRow(true, 97, 102)]
    public void APressOnFloor_WalksThePlayerToThatTile(bool isIsometric, int x, int y)
    {
        var harness = Build(isIsometric);

        Assert.IsTrue(harness.MapWindow.HandlePress(MiddleOf(harness, x, y), KeyModifiers.None));

        Assert.AreEqual(new Vector3Int(x, y, 0), harness.ComponentManager.GetPackedPool<MovementComponent>().GetReadonly(TestMapWindows.PlayerEntityId).TargetMapPosition);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ACtrlClick_SelectsTheTile(bool isIsometric)
    {
        var harness = Build(isIsometric);
        var point = MiddleOf(harness, 103, 98);

        Assert.IsFalse(harness.MapWindow.HandlePress(point, KeyModifiers.Control));
        harness.MapWindow.HandleClick(point, KeyModifiers.Control);

        Assert.AreEqual(new Point(103, 98), harness.MapViewState.SelectedMapNodePosition);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OverGroundOffTheMap_OnlyAPickedEntityIsHit_AndTheGroundIsItsTile(bool isIsometric)
    {
        var harness = Build(isIsometric);
        harness.Camera.CenterOn(new Point(0, 0));
        var offTheMap = MiddleOf(harness, -1, -1);

        Assert.IsFalse(harness.MapWindow.TryGetPointerHit(offTheMap, out _));

        harness.MapViewState.EntityPicker = new PicksThePlayer();
        Assert.IsTrue(harness.MapWindow.TryGetPointerHit(offTheMap, out var hit));
        Assert.AreEqual(PlayerPosition, hit.Tile);
        Assert.AreEqual(PlayerPosition, hit.GroundTile);
    }

    private sealed class PicksThePlayer : IMapEntityPicker
    {
        public bool TryPick(Point screenPosition, Vector2 viewPosition, int mapLayer, MapPickTarget target, out MapEntityPick pick)
        {
            pick = new MapEntityPick(TestMapWindows.PlayerEntityId, PlayerPosition, new Point(PlayerPosition.X, PlayerPosition.Y), new Vector2Byte(1, 1));
            return true;
        }
    }
}
