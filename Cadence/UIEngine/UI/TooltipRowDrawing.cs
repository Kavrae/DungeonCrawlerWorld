using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace UIEngine.UI;

/// <summary>One TooltipRow's three texts, each laid out on one line.</summary>
public readonly record struct TooltipRowLayouts(TextLayout Left, TextLayout Middle, TextLayout Right);

/// <summary>Lays out and draws a block of TooltipRow lines -- a Tooltip's rows under its body text, or a TooltipRowsElement on its own.</summary>
/// <remarks>Laying out is separate from drawing so a caller does it once per change of rows, never per draw.</remarks>
public static class TooltipRowDrawing
{
    /// <summary>Gap between the middle column's shared start and the widest LeftText before it, so a range never sits flush against its label.</summary>
    private const float MiddleColumnGap = 6f;

    /// <summary>Replaces rowLayouts' contents with each row's layouts, parallel to rows.</summary>
    public static void LayOutRows(FontStashTextMeasurer fontMeasurer, IReadOnlyList<TooltipRow> rows, List<TooltipRowLayouts> rowLayouts)
    {
        rowLayouts.Clear();
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            rowLayouts.Add(new TooltipRowLayouts(LayOut(row.LeftText), LayOut(row.MiddleText), LayOut(row.RightText)));
        }

        TextLayout LayOut(FormattedText text) =>
            text.IsEmpty ? TextLayout.Blank : fontMeasurer.LayOut(text, float.PositiveInfinity, TextLayoutMode.SingleLine);
    }

    /// <summary>Where every row's MiddleText starts: past the widest LeftText among rows that have one, plus a gap -- 0 when none has one.</summary>
    public static float MeasureMiddleColumnLeft(IReadOnlyList<TooltipRow> rows, IReadOnlyList<TooltipRowLayouts> rowLayouts)
    {
        var widestLeftText = 0f;
        var anyMiddleText = false;
        for (var index = 0; index < rows.Count; index++)
        {
            if (rows[index].IsDivider || rows[index].MiddleText.IsEmpty)
            {
                continue;
            }

            anyMiddleText = true;
            widestLeftText = System.Math.Max(widestLeftText, rowLayouts[index].Left.DrawnWidth);
        }

        return anyMiddleText ? widestLeftText + MiddleColumnGap : 0f;
    }

    /// <summary>Draws rows one line each from topLeft down, rowWidth wide: a rule for a divider, otherwise the left, middle and right columns, and an inner glow around a row that has one.</summary>
    /// <remarks>
    /// RightText is inset from the row's right edge by the glow's width, on every row so the column lines up, so it never sits under the glow's brightest ring.
    /// A null elapsedSinceRowGlowPulseStart draws every row's glow steady, whatever its GlowAnimation.
    /// </remarks>
    public static void Draw<TTarget>(TTarget target, FontStashTextMeasurer fontMeasurer, TextColorPalette textColors, IReadOnlyList<TooltipRow> rows, IReadOnlyList<TooltipRowLayouts> rowLayouts, float middleColumnLeft, Vector2 topLeft, float rowWidth, TimeSpan? elapsedSinceRowGlowPulseStart)
        where TTarget : ISpriteDrawTarget
    {
        var font = fontMeasurer.Font;
        var rowSize = new Vector2(rowWidth, font.LineHeight);
        var rightColumnSize = new Vector2(System.Math.Max(0f, rowSize.X - GlowRenderer.FadeRingCount), rowSize.Y);

        for (var rowIndex = 0; rowIndex < rows.Count; rowIndex++)
        {
            var row = rows[rowIndex];
            var rowPosition = topLeft + new Vector2(0, font.LineHeight * rowIndex);
            var rowBounds = new Rectangle((int)rowPosition.X, (int)rowPosition.Y, (int)rowSize.X, (int)rowSize.Y);

            if (row.IsDivider)
            {
                var lineRectangle = new Rectangle(rowBounds.X, rowBounds.Y + rowBounds.Height / 2, rowBounds.Width, 1);
                target.FillRectangle(lineRectangle, row.Color);
                continue;
            }

            var (left, middle, right) = rowLayouts[rowIndex];
            TextLayoutRenderer.Draw(target, fontMeasurer, textColors, left, rowPosition, row.Color);
            TextLayoutRenderer.Draw(target, fontMeasurer, textColors, middle, rowPosition + new Vector2(middleColumnLeft, 0), row.Color);
            TextLayoutRenderer.Draw(target, fontMeasurer, textColors, right, LabelRenderer.GetRightAlignedPosition(font, right.DrawnWidth, rowPosition, rightColumnSize), row.Color);

            if (row.GlowColor is not { } glowColor)
            {
                continue;
            }

            if (elapsedSinceRowGlowPulseStart is { } elapsed)
            {
                GlowRenderer.Draw(target, rowBounds, glowColor, GlowMode.InteriorFade, row.GlowAnimation, elapsed);
                continue;
            }

            GlowRenderer.Draw(target, rowBounds, glowColor, GlowMode.InteriorFade);
        }
    }
}
