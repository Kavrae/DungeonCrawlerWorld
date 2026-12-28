using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;

namespace UIEngine.Rendering;

/// <summary>Draws a TextLayout, each segment in its own face, colour and decorations, and each icon as its sprite.</summary>
/// <remarks>
/// <para>
/// The whole layout is put on a whole pixel once, as LabelRenderer and then the target do for one string, and everything
/// in it is placed a whole number of pixels from there. Putting each segment on a pixel apart could leave a gap or an
/// overlap where two meet. Every segment stands on the regular face's baseline, whichever font its characters come from.
/// </para>
/// <para>
/// An outlined layout draws every outline -- glyphs, a synthesized bold's second copies, and underlines and
/// strikethroughs -- before any fill, so no outline covers what is beside it. Neighbouring segments decorated alike in one
/// colour share one line.
/// </para>
/// <para>
/// An icon's sprite is drawn whole but for its cell's empty margins, shrunk to exactly its pixels (SmallSprites), in its own
/// colours and with no outline, in a square as tall as the line. One with no
/// sprite to draw has its character centred in the same square, in the text's colour and never bold or slanted.
/// </para>
/// <para>
/// A line the target's clip hides is skipped, with a line's height to spare either side for what a glyph draws past its line.
/// </para>
/// </remarks>
public static class TextLayoutRenderer
{
    /// <param name="fontMeasurer">The font the layout was made in.</param>
    /// <param name="spriteSheetService">Where icons' sprites are found.</param>
    /// <param name="position">The top-left of the first line.</param>
    /// <param name="color">The colour of text with none of its own.</param>
    /// <param name="outline">See LabelRenderer.Draw.</param>
    /// <param name="alphaMultiplier">Fades the text, its outline included.</param>
    /// <param name="usesTextColors">False draws all of it in color, whatever the text's own colours, and its icons' sprites in grey: a disabled control's text.</param>
    public static void Draw<TTarget>(TTarget target, FontStashTextMeasurer fontMeasurer, TextColorPalette textColors, SpriteSheetService spriteSheetService, TextLayout textLayout, Vector2 position, Color color, bool outline = false, float alphaMultiplier = 1f, SpriteDrawStyle style = default, bool usesTextColors = true)
        where TTarget : ISpriteDrawTarget
    {
        var origin = target.SnapToWholePixel(new Vector2(MathF.Round(position.X), MathF.Round(position.Y)));
        var coloring = new TextColoring(usesTextColors ? textColors : null, color, alphaMultiplier);
        if (outline)
        {
            var outlineColoring = new TextColoring(null, ContrastTextRenderer.OutlineColor, alphaMultiplier);
            DrawGlyphs(target, fontMeasurer, spriteSheetService, textLayout, origin, outlineColoring, style with { OutlineOnly = true });
            DrawDecorations(target, fontMeasurer, textLayout, origin, outlineColoring, style, growth: 1f);
        }

        DrawGlyphs(target, fontMeasurer, spriteSheetService, textLayout, origin, coloring, style);
        DrawDecorations(target, fontMeasurer, textLayout, origin, coloring, style, growth: 0f);
    }

    /// <param name="TextColors">Where text's own colours are found; null ignores them.</param>
    private readonly record struct TextColoring(TextColorPalette? TextColors, Color OwnColor, float AlphaMultiplier)
    {
        public Color ColorOf(TextStyle textStyle) => (TextColors?.Resolve(textStyle.Color, OwnColor) ?? OwnColor) * AlphaMultiplier;
    }

    private static void DrawGlyphs<TTarget>(TTarget target, FontStashTextMeasurer fontMeasurer, SpriteSheetService spriteSheetService, TextLayout textLayout, Vector2 origin, TextColoring coloring, SpriteDrawStyle style)
        where TTarget : ISpriteDrawTarget
    {
        var regularBaselineY = fontMeasurer.GetFace(TextEmphasis.None).BaselineY;
        foreach (var segment in textLayout.Segments)
        {
            var lineTop = origin.Y + LineTop(textLayout, segment.LineIndex);
            if (!target.CouldShowBetween(lineTop - textLayout.LineHeight, lineTop + textLayout.LineHeight * 2f))
            {
                continue;
            }

            if (segment.Style.Icon is { } spriteId)
            {
                var iconTopLeft = origin + new Vector2(MathF.Round(segment.X), LineTop(textLayout, segment.LineIndex));
                DrawIcon(target, fontMeasurer, spriteSheetService, spriteId, segment, iconTopLeft, new Vector2(segment.Width, textLayout.LineHeight), coloring, style);
                continue;
            }

            var face = fontMeasurer.GetFace(segment.Style.Emphasis);
            var baselineY = face.BaselineYOf(segment.Text);
            var position = origin + new Vector2(MathF.Round(segment.X), LineTop(textLayout, segment.LineIndex) + MathF.Round(regularBaselineY - baselineY));
            var segmentColor = coloring.ColorOf(segment.Style);
            var glyphSynthesis = new GlyphSynthesis(face.Slant, baselineY, face.CharacterSpacing);
            if (face.IsBoldSynthesized)
            {
                target.DrawString(face.Font, segment.Text, position + Vector2.UnitX, segmentColor, style, glyphSynthesis);
            }

            target.DrawString(face.Font, segment.Text, position, segmentColor, style, glyphSynthesis);
        }
    }

    private static void DrawIcon<TTarget>(TTarget target, FontStashTextMeasurer fontMeasurer, SpriteSheetService spriteSheetService, Guid spriteId, in TextLayoutSegment segment, Vector2 topLeft, Vector2 size, TextColoring coloring, SpriteDrawStyle style)
        where TTarget : ISpriteDrawTarget
    {
        if (spriteSheetService.Sprites.FirstOrNull(spriteId) is not { } sprite || spriteSheetService.GetTexture(sprite.Sheet) is not { } sheetTexture)
        {
            LabelRenderer.DrawCentered(target, fontMeasurer, segment.Text, topLeft, size, coloring.ColorOf(segment.Style), style: style);
            return;
        }

        if (style.OutlineOnly)
        {
            return;
        }

        var spriteStyle = coloring.TextColors is null ? style with { Mode = SpriteDrawMode.Desaturate } : style;
        SpriteOrGlyphRenderer.DrawSmallSprite(target, spriteSheetService, sprite, sheetTexture, topLeft, size, coloring.AlphaMultiplier, spriteStyle);
    }

    /// <param name="growth">How far each line is drawn past its own edges on every side: an outline's pixel.</param>
    private static void DrawDecorations<TTarget>(TTarget target, FontStashTextMeasurer fontMeasurer, TextLayout textLayout, Vector2 origin, TextColoring coloring, SpriteDrawStyle style, float growth)
        where TTarget : ISpriteDrawTarget
    {
        if (!textLayout.IsDecorated)
        {
            return;
        }

        DrawDecoration(target, textLayout, TextEmphasis.Underline, fontMeasurer.UnderlineY, fontMeasurer.DecorationThickness, origin, coloring, style, growth);
        DrawDecoration(target, textLayout, TextEmphasis.Strikethrough, fontMeasurer.StrikethroughY, fontMeasurer.DecorationThickness, origin, coloring, style, growth);
    }

    private static void DrawDecoration<TTarget>(TTarget target, TextLayout textLayout, TextEmphasis decoration, float decorationY, float thickness, Vector2 origin, TextColoring coloring, SpriteDrawStyle style, float growth)
        where TTarget : ISpriteDrawTarget
    {
        var segments = textLayout.Segments;
        for (var index = 0; index < segments.Length; index++)
        {
            var first = segments[index];
            if ((first.Style.Emphasis & decoration) == 0)
            {
                continue;
            }

            var decorationColor = coloring.ColorOf(first.Style);
            var last = first;
            while (index + 1 < segments.Length &&
                segments[index + 1].LineIndex == first.LineIndex &&
                (segments[index + 1].Style.Emphasis & decoration) != 0 &&
                coloring.ColorOf(segments[index + 1].Style) == decorationColor)
            {
                index++;
                last = segments[index];
            }

            var left = MathF.Round(first.X);
            var position = origin + new Vector2(left - growth, LineTop(textLayout, first.LineIndex) + decorationY - growth);
            var size = new Vector2(MathF.Round(last.X + last.Width) - left + growth * 2f, thickness + growth * 2f);
            target.FillRectangle(position, size, 0f, Vector2.Zero, decorationColor, style);
        }
    }

    private static float LineTop(TextLayout textLayout, int lineIndex) => MathF.Round(lineIndex * textLayout.LineHeight);
}
