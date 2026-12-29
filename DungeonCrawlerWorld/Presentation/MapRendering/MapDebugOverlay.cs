using Microsoft.Xna.Framework;
using Presentation.Input;
using Presentation.UI.Chrome;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>Draws the map's debug shapes over everything on it, in Admin Mode only.</summary>
public sealed class MapDebugOverlay(TileMapCamera camera, ProcessingTierDebugShapes processingTierDebugShapes, FontService fontService)
{
    private const float GapBesideLinePixels = 4f;

    private readonly MapDebugShapes _debugShapes = new();
    private readonly FontStashTextMeasurer _labelMeasurer = fontService.GetTextMeasurer(fontService.GetFont(GameFontChrome.MapDebugLabelFontSize));

    public void Draw<TTarget>(TTarget target)
        where TTarget : ISpriteDrawTarget
    {
        if (!AdminMode.IsOn)
        {
            return;
        }

        _debugShapes.Clear();
        processingTierDebugShapes.AddTo(_debugShapes, camera.GridRegionWith(TileOverscan.None));

        var lineThickness = MapGroundLines.ThicknessFor(camera.CurrentTileSize);
        var debugLines = _debugShapes.Lines;
        for (var lineIndex = 0; lineIndex < debugLines.Count; lineIndex++)
        {
            var debugLine = debugLines[lineIndex];
            var start = camera.TileToScreen(debugLine.Start);
            var end = camera.TileToScreen(debugLine.End);
            if (TileGroundLines.TryCutToView(ref start, ref end, camera.ViewSize, lineThickness))
            {
                TileGroundLines.DrawSegment(target, start, end, lineThickness, debugLine.Color);
            }
        }

        var debugLabels = _debugShapes.Labels;
        for (var labelIndex = 0; labelIndex < debugLabels.Count; labelIndex++)
        {
            DrawLabel(target, debugLabels[labelIndex], lineThickness);
        }
    }

    /// <summary>Draws the label clear of its line, or not at all while less of the line shows than the text is wide.</summary>
    private void DrawLabel<TTarget>(TTarget target, in MapDebugLabel debugLabel, float lineThickness)
        where TTarget : ISpriteDrawTarget
    {
        var start = camera.TileToScreen(debugLabel.LineStart);
        var end = camera.TileToScreen(debugLabel.LineEnd);
        var towardSide = camera.TileToScreen(debugLabel.LineStart + debugLabel.Side) - start;
        if (!TileGroundLines.TryCutToView(ref start, ref end, camera.ViewSize, margin: 0f))
        {
            return;
        }

        var labelSize = new Vector2(_labelMeasurer.MeasureWidth(debugLabel.Text), _labelMeasurer.Font.LineHeight);
        var visibleLength = Vector2.Distance(start, end);
        if (visibleLength < labelSize.X)
        {
            return;
        }

        var alongLine = (end - start) / visibleLength;
        var awayFromLine = new Vector2(-alongLine.Y, alongLine.X);
        if (Vector2.Dot(awayFromLine, towardSide) < 0f)
        {
            awayFromLine = -awayFromLine;
        }

        var labelReach = (MathF.Abs(awayFromLine.X) * labelSize.X + MathF.Abs(awayFromLine.Y) * labelSize.Y) / 2f;
        var labelCenter = (start + end) / 2f + awayFromLine * (lineThickness / 2f + GapBesideLinePixels + labelReach);
        LabelRenderer.DrawTextCentered(target, _labelMeasurer, debugLabel.Text, labelCenter - labelSize / 2f, labelSize, debugLabel.Color, outline: true);
    }
}
