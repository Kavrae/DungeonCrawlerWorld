using UIEngine.TileMaps;
using Engine.Math;
using Game.Modules.Core.Components;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using UIEngine.Rendering;

namespace Tests.Presentation.MapRendering;

[TestClass]
public sealed class MapCameraGeometryRecordedTests
{
    private static readonly Vector2 ViewSize = new(360, 360);
    private static readonly Vector3Int ViewCentre = new(25, 25, (int)MapLayer.Ground);
    private static readonly Vector2 ContentPosition = new(10, 20);

    private static readonly Vector2[] DrawPoints = [new(0, 0), new(17, 5), new(35.5f, 36), new(100, 200), new(359, 359), new(-14, -20)];

    private static readonly Point[] Tiles = [new(25, 25), new(24, 25), new(26, 24), new(19, 19), new(30, 30), new(18, 25), new(31, 31), new(40, 40)];

    private static readonly Point[] Pointers = [new(10, 20), new(45, 56), new(46, 57), new(200, 300), new(369, 379), new(9, 19), new(800, 800)];

    [TestMethod]
    [DataRow(MapRendererDrawRuleTests.CameraSetting.GameScale)]
    [DataRow(MapRendererDrawRuleTests.CameraSetting.HalfScale)]
    [DataRow(MapRendererDrawRuleTests.CameraSetting.MidDrag)]
    public void Geometry_AsRecorded(MapRendererDrawRuleTests.CameraSetting cameraSetting)
    {
        var map = new FakeMapView();
        var camera = ThreeQuarterTestView.CameraOver(map);
        camera.Initialize(ViewSize);
        if (cameraSetting == MapRendererDrawRuleTests.CameraSetting.HalfScale)
        {
            camera.SetTileScale(18);
        }

        camera.CenterOn(new Point(ViewCentre.X, ViewCentre.Y));
        if (cameraSetting == MapRendererDrawRuleTests.CameraSetting.MidDrag)
        {
            camera.BeginDrag();
            camera.ScrollBy(camera.ApplyDrag(new Vector2(-50, -20)));
        }

        var recording = new MapDrawRecording();
        recording.Add($"Camera scroll ({camera.CurrentScrollPosition.X}, {camera.CurrentScrollPosition.Y}) tile ({camera.CurrentTileSize.X}, {camera.CurrentTileSize.Y}) grid {camera.TileColumns}x{camera.TileRows} offset {MapDrawRecording.Format(camera.RenderPixelOffset)}");

        var margin = MapGlowTexels.OverscanFor(ThreeQuarterTestView.ReachBox);
        var glowTransform = SpriteEffectTileTransform.Inverting(camera.GridTransform, new Point(-margin.Left, -margin.Above));
        recording.Add($"Glow transform {MapDrawRecording.Format(glowTransform)}");
        foreach (var point in DrawPoints)
        {
            recording.Add($"Glow texel at {MapDrawRecording.Format(point)}: {MapDrawRecording.Format(glowTransform.PositionOf(point))}");
        }

        var overlayTransform = SpriteEffectTileTransform.Inverting(camera.GridTransform, Point.Zero);
        var overlayQuad = camera.FootprintOnScreen(camera.CurrentScrollPosition, new Point(camera.TileColumns, camera.TileRows));
        recording.Add($"Overlay quad at {MapDrawRecording.Format(overlayQuad.TopLeft)} size {MapDrawRecording.Format(overlayQuad.Size)} transform {MapDrawRecording.Format(overlayTransform)}");
        foreach (var point in DrawPoints)
        {
            recording.Add($"Overlay texel at {MapDrawRecording.Format(point)}: {MapDrawRecording.Format(overlayTransform.PositionOf(point))}");
        }

        foreach (var tile in Tiles)
        {
            recording.Add(camera.TryGetTileRectangle(tile.X, tile.Y, out var rectangle)
                ? $"Tile ({tile.X}, {tile.Y}) rectangle {MapDrawRecording.Format(rectangle)}"
                : $"Tile ({tile.X}, {tile.Y}) not in the grid");
            recording.Add($"Tile ({tile.X}, {tile.Y}) centre top on screen {MapDrawRecording.Format(camera.TileToScreen(new Vector2(tile.X + 0.5f, tile.Y)))}");
        }

        foreach (var pointer in Pointers)
        {
            recording.Add(camera.TryGetHoveredTile(pointer, ContentPosition, out var hovered)
                ? $"Pointer ({pointer.X}, {pointer.Y}) over ({hovered.X}, {hovered.Y})"
                : $"Pointer ({pointer.X}, {pointer.Y}) over nothing");
        }

        RecordedDraws.AssertMatches($"CameraGeometry.{cameraSetting}", recording.Text);
    }
}
