using Engine.ECS.Components.Stores;
using Engine.Math;
using Game.Modules.Core.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Input;
using Presentation.MapRendering;
using Tests.UIEngine.TileMaps;
using UIEngine.TileMaps;

namespace Tests.Presentation.MapRendering;

[TestClass]
[DoNotParallelize]
public sealed class MapDebugOverlayTests
{
    private const int Size = Neighborhoods.SizeTiles;
    private const int Columns = 30;
    private const int Rows = 20;

    [TestMethod]
    [DataRow(Size - 10, 100, new[] { Size }, new int[0], DisplayName = "Across an upright border")]
    [DataRow(100, Size - 10, new int[0], new[] { Size }, DisplayName = "Across a level border")]
    [DataRow(Size - 10, Size - 10, new[] { Size }, new[] { Size }, DisplayName = "Across a corner")]
    [DataRow(-10, -10, new[] { 0 }, new[] { 0 }, DisplayName = "Across the corner at the origin")]
    [DataRow(-Size - 10, -Size - 10, new[] { -Size }, new[] { -Size }, DisplayName = "Across a negative corner")]
    [DataRow(100, 100, new int[0], new int[0], DisplayName = "Inside a neighborhood")]
    [DataRow(-500, -500, new int[0], new int[0], DisplayName = "Inside a negative neighborhood")]
    public void TheBordersInView_AreLinesAcrossIt_SplitAtTheirCorners(int scrollX, int scrollY, int[] borderXs, int[] borderYs)
    {
        var debugShapes = ShapesAround(new Point(scrollX, scrollY), ViewOver(BuildResolver(null)));

        var expected = new List<(Vector2 Start, Vector2 End)>();
        int[] stopsY = [scrollY, .. borderYs, scrollY + Rows];
        foreach (var borderX in borderXs)
        {
            for (var stop = 1; stop < stopsY.Length; stop++)
            {
                expected.Add((new Vector2(borderX, stopsY[stop - 1]), new Vector2(borderX, stopsY[stop])));
            }
        }

        int[] stopsX = [scrollX, .. borderXs, scrollX + Columns];
        foreach (var borderY in borderYs)
        {
            for (var stop = 1; stop < stopsX.Length; stop++)
            {
                expected.Add((new Vector2(stopsX[stop - 1], borderY), new Vector2(stopsX[stop], borderY)));
            }
        }

        CollectionAssert.AreEqual(expected, debugShapes.Lines.Select(static line => (line.Start, line.End)).ToList());
    }

    [TestMethod]
    public void EachSideOfABorder_NamesItsOwnNeighborhood()
    {
        var resolver = BuildResolver(new Vector3Int(5, 100, 1));
        var debugShapes = new MapDebugShapes();
        var tierShapes = new ProcessingTierDebugShapes(ViewOver(resolver));

        CollectionAssert.AreEqual(
            new[] { (-Vector2.UnitX, "(-1, 0) Borough, frozen"), (Vector2.UnitX, "(0, 0) Neighborhood") },
            BorderLabels(tierShapes, debugShapes, new Point(-10, 100)));

        resolver.Transitions.Enqueue(-1, 0, 0, ProcessingTierTransitionBand.Freezing);
        Assert.AreEqual("(-1, 0) Borough, changing", BorderLabels(tierShapes, debugShapes, new Point(-10, 100))[0].Text);

        Assert.AreEqual("(-2, 0) not loaded", BorderLabels(tierShapes, debugShapes, new Point(-Size - 10, 100))[0].Text);
    }

    [TestMethod]
    public void ANeighborhoodsText_IsTheSameStringUntilItsStateChanges()
    {
        var resolver = BuildResolver(new Vector3Int(5, 100, 1));
        var debugShapes = new MapDebugShapes();
        var tierShapes = new ProcessingTierDebugShapes(ViewOver(resolver));

        var firstText = BorderLabels(tierShapes, debugShapes, new Point(-10, 100))[1].Text;
        Assert.AreSame(firstText, BorderLabels(tierShapes, debugShapes, new Point(-10, 100))[1].Text);

        resolver.SetReferencePosition(new Vector3Int(-5, 100, 1));
        Assert.AreNotEqual(firstText, BorderLabels(tierShapes, debugShapes, new Point(-10, 100))[1].Text);
    }

    [TestMethod]
    public void BothLocalSquares_AreOutlinedAndLabelled()
    {
        var processingTierView = ViewOver(BuildResolver(new Vector3Int(500, 500, 1)));

        var debugShapes = ShapesAround(new Point(400, 400), processingTierView);

        var expected = new MapDebugShapes();
        expected.AddOutline(processingTierView.LocalExitArea!.Value, debugShapes.Lines[0].Color);
        expected.AddOutline(processingTierView.LocalArea!.Value, debugShapes.Lines[^1].Color);
        CollectionAssert.AreEqual(expected.Lines.ToList(), debugShapes.Lines.ToList());
        Assert.AreNotEqual(debugShapes.Lines[0].Color, debugShapes.Lines[^1].Color);
        Assert.HasCount(8, debugShapes.Labels);
        Assert.AreEqual($"Local until ({ProcessingTierResolver.LocalExitRadiusTiles})", debugShapes.Labels[0].Text);
        Assert.AreEqual($"Local ({ProcessingTierResolver.LocalRadiusTiles})", debugShapes.Labels[^1].Text);
    }

    [TestMethod]
    public void TheOverlay_DrawsOnlyInAdminMode()
    {
        var harness = TestMapWindows.Create(400, 400, 3, new Vector3Int(200, 200, 1));
        var shownTile = harness.Camera.CurrentScrollPosition;
        var overlay = OverlayWithReference(harness.Camera, new Vector3Int(shownTile.X + 5 - ProcessingTierResolver.LocalRadiusTiles, shownTile.Y, 1));

        var drawnOutsideAdminMode = new MapDrawRecording();
        overlay.Draw(drawnOutsideAdminMode);
        var drawnInAdminMode = DrawInAdminMode(overlay);

        Assert.IsEmpty(drawnOutsideAdminMode.Draws);
        var expectedX = harness.Camera.TileToScreen(new Vector2(shownTile.X + 6, shownTile.Y)).X;
        Assert.IsTrue(drawnInAdminMode.Draws.Any(draw => draw.Kind == RecordedDrawKind.TurnedFill && System.Math.Abs(draw.Position.X - expectedX) < 0.01f && System.Math.Abs(draw.TurnedEnd.X - expectedX) < 0.01f), "The Local square's right edge is drawn where the camera puts it.");
    }

    [TestMethod]
    [DataRow(false, DisplayName = "3/4")]
    [DataRow(true, DisplayName = "Isometric")]
    public void ALabel_IsDrawnInsideItsSquare_ClearOfTheLine(bool isIsometric)
    {
        var harness = TestMapWindows.Create(400, 400, 3, new Vector3Int(200, 200, 1), projection: isIsometric ? new IsometricProjection() : null);
        var overlay = OverlayWithReference(harness.Camera, new Vector3Int(200 - ProcessingTierResolver.LocalRadiusTiles, 200, 1));

        var label = DrawInAdminMode(overlay).Draws.Single(static draw => draw.Text.StartsWith("Local (", StringComparison.Ordinal));

        var font = TestFonts.Shared.GetFont(global::Presentation.UI.Chrome.GameFontChrome.MapDebugLabelFontSize);
        var textSize = new Vector2(font.MeasureString(label.Text).X, font.LineHeight);
        foreach (var corner in new[] { Vector2.Zero, new Vector2(textSize.X, 0f), new Vector2(0f, textSize.Y), textSize })
        {
            Assert.IsLessThan(201f, harness.Camera.Transform.ToTile(label.Position + corner).X, "Every corner of the text is on the player's side of the edge at x = 201.");
        }
    }

    [TestMethod]
    public void ALineShowingLessThanItsLabelsWidth_HasNoLabel()
    {
        var harness = TestMapWindows.Create(400, 400, 3, new Vector3Int(200, 200, 1));
        var shownTile = harness.Camera.CurrentScrollPosition;
        var overlay = OverlayWithReference(harness.Camera, new Vector3Int(shownTile.X - ProcessingTierResolver.LocalRadiusTiles, shownTile.Y - ProcessingTierResolver.LocalRadiusTiles, 1));

        var drawn = DrawInAdminMode(overlay);

        Assert.IsTrue(drawn.Draws.Any(static draw => draw.Kind == RecordedDrawKind.TurnedFill));
        Assert.IsFalse(drawn.Draws.Any(static draw => draw.Text.StartsWith("Local (", StringComparison.Ordinal)), "Only one tile of each edge shows.");
    }

    private static MapDrawRecording DrawInAdminMode(MapDebugOverlay overlay)
    {
        var recording = new MapDrawRecording();
        AdminMode.IsOn = true;
        try
        {
            overlay.Draw(recording);
        }
        finally
        {
            AdminMode.IsOn = false;
        }

        return recording;
    }

    private static MapDebugOverlay OverlayWithReference(TileMapCamera camera, Vector3Int reference) =>
        new(camera, new ProcessingTierDebugShapes(ViewOver(BuildResolver(reference))), TestFonts.Shared);

    private static MapDebugShapes ShapesAround(Point scroll, ProcessingTierView processingTierView)
    {
        var debugShapes = new MapDebugShapes();
        new ProcessingTierDebugShapes(processingTierView).AddTo(debugShapes, TestRegions.Around(scroll, Columns, Rows));
        return debugShapes;
    }

    private static List<(Vector2 Side, string Text)> BorderLabels(ProcessingTierDebugShapes tierShapes, MapDebugShapes debugShapes, Point scroll)
    {
        debugShapes.Clear();
        tierShapes.AddTo(debugShapes, TestRegions.Around(scroll, Columns, Rows));
        return debugShapes.Labels.Where(static label => label.Text.StartsWith('(')).Select(static label => (label.Side, label.Text)).ToList();
    }

    private static ProcessingTierResolver BuildResolver(Vector3Int? reference)
    {
        var resolver = new ProcessingTierResolver(
            new DirectComponentPool<ProcessingTierComponent>(1, static (ref existing, incoming) => existing = incoming),
            new DirectComponentPool<TransformComponent>(1, static (ref existing, incoming) => existing = incoming),
            new ProcessingTierEvents());
        if (reference is { } position)
        {
            resolver.SetReferencePosition(position);
        }

        return resolver;
    }

    /// <summary>A view over a map with neighborhoods (-1, 0) and (0, 0) loaded.</summary>
    private static ProcessingTierView ViewOver(ProcessingTierResolver resolver)
    {
        var map = Map.Unbounded(3);
        map.LoadNeighborhood(-1, 0);
        map.LoadNeighborhood(0, 0);
        return new ProcessingTierView(resolver, TestWorlds.Create(map));
    }
}
