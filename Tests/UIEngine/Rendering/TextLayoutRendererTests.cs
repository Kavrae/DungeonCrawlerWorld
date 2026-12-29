using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UIEngine;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Tests.UIEngine.Rendering;

[TestClass]
[DoNotParallelize]
public sealed class TextLayoutRendererTests
{
    /// <summary>Records strings and lines where SpriteEffectBatch would draw them on screen: moved by DrawOffset, strings put on a whole pixel.</summary>
    private sealed class ScreenRecordingTarget(Vector2 drawOffset, float? clipBottom = null) : ISpriteDrawTarget
    {
        public bool CouldShowBetween(float top, float bottom) => clipBottom is not { } clip || top + drawOffset.Y < clip;

        public readonly List<(string Text, Vector2 ScreenPosition, Color Color, SpriteDrawStyle Style)> Strings = [];
        public readonly List<(SpriteFontBase Font, GlyphSynthesis GlyphSynthesis)> StringFaces = [];
        public readonly List<(Vector2 ScreenPosition, Vector2 Size, Color Color)> Lines = [];

        /// <summary>"text" for each string and "line" for each line, in the order drawn.</summary>
        public readonly List<string> DrawOrder = [];

        public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, SpriteDrawStyle style) => throw new AssertFailedException("Text draws no sprite.");

        public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, SpriteDrawStyle style) => throw new AssertFailedException("Text draws no sprite.");

        public void FillRectangle(Rectangle destination, Color color, SpriteDrawStyle style) => throw new AssertFailedException("Text draws no rectangle.");

        public void FillDisc(Vector2 centre, float radius, Color color, SpriteDrawStyle style) => throw new AssertFailedException("Nothing here draws a disc.");

        public void FillDiamond(Vector2 topLeft, Vector2 size, Color color, SpriteDrawStyle style) => throw new AssertFailedException("Text fills no diamond.");

        public void FillRectangle(Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Color color, SpriteDrawStyle style)
        {
            Lines.Add((position + drawOffset, size, color));
            DrawOrder.Add("line");
        }

        public Vector2 SnapToWholePixel(Vector2 position) => SpriteEffectQuads.OnWholeScreenPixel(position, drawOffset);

        public void DrawString(SpriteFontBase font, string text, Vector2 position, Color color, SpriteDrawStyle style, GlyphSynthesis glyphSynthesis)
        {
            Strings.Add((text, SnapToWholePixel(position) + drawOffset, color, style));
            StringFaces.Add((font, glyphSynthesis));
            DrawOrder.Add("text");
        }

        public void DrawOutlinedString(SpriteFontBase font, string text, Vector2 position, Color fillColor, float alphaMultiplier, SpriteDrawStyle style) => throw new AssertFailedException("A layout outlines its segments together.");
    }

    private static FontStashTextMeasurer Measurer => MeasurerOf(12);

    /// <summary>A measurer with only the regular file, so every other face is synthesized.</summary>
    private static FontStashTextMeasurer SynthesizingMeasurer =>
        new(TestFonts.Shared.GetFont(12), static (regularFont, isBold, isItalic) => new TextFace(regularFont, isBold, isItalic));

    private static FontStashTextMeasurer MeasurerOf(int fontSize) => TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(fontSize));

    private static ScreenRecordingTarget DrawnLayout(FontStashTextMeasurer measurer, string markup, TextColorPalette? textColors = null, bool outline = false, float alphaMultiplier = 1f, bool usesTextColors = true)
    {
        var target = new ScreenRecordingTarget(Vector2.Zero);
        var textLayout = measurer.LayOut(FormattedText.Parse(markup), float.PositiveInfinity, TextLayoutMode.WrapExact);
        TextLayoutRenderer.Draw(target, measurer, textColors ?? TestTextColors.Empty, TestSpriteServices.Empty, textLayout, Vector2.Zero, Color.White, outline, alphaMultiplier, usesTextColors: usesTextColors);
        return target;
    }

    [TestMethod]
    public void LinesTheClipHides_AreNotDrawn()
    {
        var textLayout = Measurer.LayOut(FormattedText.Parse("a\nb\nc\nd\ne\nf"), float.PositiveInfinity, TextLayoutMode.WrapExact);
        var target = new ScreenRecordingTarget(Vector2.Zero, clipBottom: textLayout.LineHeight * 2f);

        TextLayoutRenderer.Draw(target, Measurer, TestTextColors.Empty, TestSpriteServices.Empty, textLayout, Vector2.Zero, Color.White);

        CollectionAssert.AreEqual(new[] { "a", "b", "c" }, target.Strings.Select(drawn => drawn.Text).ToArray(), "Two lines show, and one more is drawn for what its glyphs may draw past their line.");
    }

    private static TextLayout ThreeSegments => Measurer.LayOut(FormattedText.Parse("i[b]W[/b]ide\n[i]x[/i]"), float.PositiveInfinity, TextLayoutMode.WrapExact);

    [TestMethod]
    [DataRow(0f, 0f)]
    [DataRow(0.5f, 0f)]
    [DataRow(1.5f, 0f)]
    [DataRow(0f, 0.5f)]
    [DataRow(0f, 1.5f)]
    [DataRow(0.5f, 0.5f)]
    [DataRow(10.3f, 7.4f)]
    public void Segments_KeepTheirPlacesBesideEachOther_WhereverTheLayoutStarts(float position, float drawOffset)
    {
        var textLayout = ThreeSegments;
        var target = new ScreenRecordingTarget(new Vector2(drawOffset));

        TextLayoutRenderer.Draw(target, Measurer, TestTextColors.Empty, TestSpriteServices.Empty, textLayout, new Vector2(position), Color.White);

        var segments = textLayout.Segments;
        Assert.HasCount(segments.Length, target.Strings);
        for (var index = 0; index < segments.Length; index++)
        {
            var expectedOffset = new Vector2(segments[index].X, segments[index].LineIndex * Measurer.Font.LineHeight);
            var offset = target.Strings[index].ScreenPosition - target.Strings[0].ScreenPosition;
            Assert.AreEqual(expectedOffset.X, offset.X, 0.001f);
            Assert.AreEqual(expectedOffset.Y, offset.Y, 0.001f);
        }
    }

    /// <summary>Text moved onto layouts stays where it was drawn, whatever half pixel its row or its window sits on.</summary>
    [TestMethod]
    public void OneLine_IsDrawnWhereLabelRendererDrawsIt()
    {
        var textLayout = Measurer.LayOut("Scroll", float.PositiveInfinity, TextLayoutMode.SingleLine);
        for (var position = 0f; position < 3f; position += 0.25f)
        {
            for (var drawOffset = 0f; drawOffset < 3f; drawOffset += 0.25f)
            {
                var expected = new ScreenRecordingTarget(new Vector2(drawOffset));
                LabelRenderer.Draw(expected, Measurer.Font, "Scroll", new Vector2(position), Color.White);

                var target = new ScreenRecordingTarget(new Vector2(drawOffset));
                TextLayoutRenderer.Draw(target, Measurer, TestTextColors.Empty, TestSpriteServices.Empty, textLayout, new Vector2(position), Color.White);

                Assert.AreEqual(expected.Strings.Single(), target.Strings.Single(), $"At {position} with an offset of {drawOffset}.");
            }
        }
    }

    [TestMethod]
    public void AnOutlinedLayout_DrawsEveryOutlineBeforeAnyFill_FadedTogether()
    {
        var target = new ScreenRecordingTarget(Vector2.Zero);
        var style = SpriteDrawStyle.Desaturated;

        TextLayoutRenderer.Draw(target, Measurer, TestTextColors.Empty, TestSpriteServices.Empty, ThreeSegments, Vector2.Zero, Color.Yellow, outline: true, alphaMultiplier: 0.5f, style);

        var segmentCount = ThreeSegments.Segments.Length;
        Assert.HasCount(segmentCount * 2, target.Strings);
        for (var index = 0; index < segmentCount; index++)
        {
            var outline = target.Strings[index];
            var fill = target.Strings[index + segmentCount];
            Assert.AreEqual((ContrastTextRenderer.OutlineColor * 0.5f, style with { OutlineOnly = true }), (outline.Color, outline.Style));
            Assert.AreEqual((Color.Yellow * 0.5f, style), (fill.Color, fill.Style));
            Assert.AreEqual((outline.Text, outline.ScreenPosition), (fill.Text, fill.ScreenPosition));
        }
    }

    [TestMethod]
    public void EachSegment_IsDrawnInItsOwnFace()
    {
        var target = DrawnLayout(Measurer, "a[b]b[/b][i]c[/i][b][i]d[/i][/b][u]e[/u]");

        var regular = Measurer.GetFace(TextEmphasis.None);
        var bold = Measurer.GetFace(TextEmphasis.Bold);
        CollectionAssert.AreEqual(
            new[] { regular.Font, bold.Font, regular.Font, bold.Font, regular.Font },
            target.StringFaces.Select(drawn => drawn.Font).ToArray());
        CollectionAssert.AreEqual(
            new[] { 0f, 0f, TextFace.ItalicSlant, TextFace.ItalicSlant, 0f },
            target.StringFaces.Select(drawn => drawn.GlyphSynthesis.Slant).ToArray());
    }

    /// <summary>At 14 pixels the bold font sits a pixel lower than the regular one, and a string is placed by the font its first character comes from.</summary>
    [TestMethod]
    public void EverySegment_StandsOnOneBaseline_WhicheverFontItsCharactersComeFrom()
    {
        Assert.AreNotEqual(MeasurerOf(14).GetFace(TextEmphasis.None).BaselineY, MeasurerOf(14).GetFace(TextEmphasis.Bold).BaselineY, "The fonts this test is about.");

        foreach (var fontSize in new[] { 10, 12, 14, 16, 18, 20, 24 })
        {
            var measurer = MeasurerOf(fontSize);

            var target = DrawnLayout(measurer, "H[b]H[/b]H[b]ЖH[/b][i]★H[/i][b][i]日H[/i][/b]");

            var baselines = target.Strings.Zip(target.StringFaces, (drawn, face) => drawn.ScreenPosition.Y + face.GlyphSynthesis.BaselineY).Distinct().ToArray();
            CollectionAssert.AreEqual(new[] { measurer.GetFace(TextEmphasis.None).BaselineY }, baselines, $"At {fontSize} pixels.");
        }
    }

    /// <summary>The baseline the synthesis is given is where the font really puts an H after that first character.</summary>
    [TestMethod]
    [DataRow("H")]
    [DataRow("Ж")]
    [DataRow("★")]
    [DataRow("日")]
    [DataRow("\U0001F525")]
    public void AFacesBaseline_IsWhereItsFontPutsTheText(string firstCharacter)
    {
        foreach (var fontSize in new[] { 12, 14, 18 })
        {
            foreach (var emphasis in new[] { TextEmphasis.None, TextEmphasis.Bold })
            {
                var face = MeasurerOf(fontSize).GetFace(emphasis);

                var glyphs = face.Font.GetGlyphs(firstCharacter + "xH", Vector2.Zero);

                Assert.AreEqual(glyphs[^1].Bounds.Bottom, face.BaselineYOf(firstCharacter + "x"), 0.001f, $"{emphasis} at {fontSize} pixels.");
            }
        }
    }

    [TestMethod]
    public void ASynthesizedBold_IsASecondCopyAPixelRight_WithRoomForItAfterEveryGlyph()
    {
        var target = DrawnLayout(SynthesizingMeasurer, "a[b]bc[/b]d");

        CollectionAssert.AreEqual(new[] { "a", "bc", "bc", "d" }, target.Strings.Select(drawn => drawn.Text).ToArray());
        Assert.AreEqual(Vector2.UnitX, target.Strings[1].ScreenPosition - target.Strings[2].ScreenPosition);
        Assert.AreEqual(1f, target.StringFaces[1].GlyphSynthesis.CharacterSpacing);

        var regularWidth = SynthesizingMeasurer.MeasureWidth("bc");
        Assert.AreEqual(regularWidth + 2f, SynthesizingMeasurer.MeasureWidth("bc", TextEmphasis.Bold));
        Assert.AreEqual(regularWidth + 2f, target.Strings[3].ScreenPosition.X - target.Strings[2].ScreenPosition.X);
    }

    [TestMethod]
    public void AnOutlinedSynthesizedBold_DrawsBothOutlinesBeforeEitherFill()
    {
        var target = DrawnLayout(SynthesizingMeasurer, "[b]b[/b]c", outline: true);

        CollectionAssert.AreEqual(
            new[] { true, true, true, false, false, false },
            target.Strings.Select(drawn => drawn.Style.OutlineOnly).ToArray());
    }

    [TestMethod]
    public void ADecoration_IsOneLineAcrossNeighboursInOneColor_AndStopsWhereTheColorOrLineChanges()
    {
        var target = DrawnLayout(Measurer, "a[u]b[b]c[/b][color=#FF0000]d[/color][/u]e\n[u]f[/u]");

        Assert.HasCount(3, target.Lines);
        var widthOfA = Measurer.MeasureWidth("a");
        var widthOfBAndC = Measurer.MeasureWidth("b") + Measurer.MeasureWidth("c", TextEmphasis.Bold);
        Assert.AreEqual((new Vector2(widthOfA, Measurer.UnderlineY), new Vector2(widthOfBAndC, 1f), Color.White), target.Lines[0]);
        Assert.AreEqual((new Vector2(widthOfA + widthOfBAndC, Measurer.UnderlineY), new Vector2(Measurer.MeasureWidth("d"), 1f), new Color(255, 0, 0)), target.Lines[1]);
        Assert.AreEqual(new Vector2(0f, Measurer.Font.LineHeight + Measurer.UnderlineY), target.Lines[2].ScreenPosition);
    }

    [TestMethod]
    public void AnOutlinedDecoration_HasABlackEdge_DrawnWithTheOutlines()
    {
        var target = DrawnLayout(Measurer, "[s]ab[/s]", outline: true, alphaMultiplier: 0.5f);

        CollectionAssert.AreEqual(new[] { "text", "line", "text", "line" }, target.DrawOrder);
        var fill = target.Lines[1];
        Assert.AreEqual((fill.ScreenPosition - Vector2.One, fill.Size + new Vector2(2f), ContrastTextRenderer.OutlineColor * 0.5f), target.Lines[0]);
        Assert.AreEqual(Color.White * 0.5f, fill.Color);
    }

    [TestMethod]
    public void Decorations_StayInsideTheirLine()
    {
        foreach (var fontSize in new[] { 10, 12, 14, 16, 18, 20, 24, 72 })
        {
            var measurer = MeasurerOf(fontSize);
            var baselineY = measurer.GetFace(TextEmphasis.None).BaselineY;

            Assert.IsGreaterThan(baselineY, measurer.UnderlineY, $"At {fontSize} pixels.");
            Assert.IsLessThanOrEqualTo(measurer.Font.LineHeight, measurer.UnderlineY + measurer.DecorationThickness, $"At {fontSize} pixels.");
            Assert.IsLessThan(baselineY - 1f, measurer.StrikethroughY + measurer.DecorationThickness - 1f, $"At {fontSize} pixels.");
        }
    }

    [TestMethod]
    public void Colors_AreFoundInThePalette_OrGivenDirectly_OrTheTextsOwn()
    {
        var problems = new StringWriter();
        var textColors = new TextColorPalette(new Dictionary<string, Color> { ["Fire"] = Color.OrangeRed }, problems);

        var target = DrawnLayout(Measurer, "a[color=Fire]b[/color][color=#FF000080]c[/color][color=Nobody]d[/color]", textColors);

        CollectionAssert.AreEqual(
            new[] { Color.White, Color.OrangeRed, Color.FromNonPremultiplied(255, 0, 0, 128), Color.White },
            target.Strings.Select(drawn => drawn.Color).ToArray());

        DrawnLayout(Measurer, "[color=Nobody]d[/color]", textColors);
        Assert.AreEqual(1, problems.ToString().Split("Nobody").Length - 1, "A missing name is reported once.");
    }

    [TestMethod]
    public void TextThatIgnoresItsColors_IsDrawnWhollyInOne()
    {
        var target = DrawnLayout(Measurer, "a[color=#FF0000][u]b[/u][/color]", usesTextColors: false);

        Assert.IsTrue(target.Strings.All(drawn => drawn.Color == Color.White));
        Assert.AreEqual(Color.White, target.Lines.Single().Color);
    }

    /// <summary>Layout places each part where the one before it ends, so the fonts must measure two parts as wide as both together.</summary>
    [TestMethod]
    [DataRow("Deals ", "12 fire")]
    [DataRow("AV", "AVA")]
    [DataRow("T", "o go")]
    [DataRow("Wa", "ve fj")]
    [DataRow("f", "j")]
    [DataRow(" ", " ")]
    public void TheFonts_MeasureTwoParts_AsWideAsBothTogether(string first, string second)
    {
        foreach (var fontSize in new[] { 10, 12, 14, 16, 18, 20, 24 })
        {
            foreach (var measurer in new[] { MeasurerOf(fontSize), SynthesizingMeasurer })
            {
                foreach (var emphasis in new[] { TextEmphasis.None, TextEmphasis.Bold, TextEmphasis.Italic, TextEmphasis.Bold | TextEmphasis.Italic })
                {
                    Assert.AreEqual(
                        measurer.MeasureWidth(first + second, emphasis),
                        measurer.MeasureWidth(first, emphasis) + measurer.MeasureWidth(second, emphasis),
                        $"{emphasis} at {fontSize} pixels.");
                }
            }
        }
    }

    /// <summary>A layout draws its lines LineHeight apart, as the font spaces the lines of one string.</summary>
    [TestMethod]
    public void TheFonts_SpaceLines_OneLineHeightApart()
    {
        foreach (var fontSize in new[] { 12, 14, 16, 24 })
        {
            var font = TestFonts.Shared.GetFont(fontSize);

            var firstLineBounds = font.TextBounds("H", Vector2.Zero, null, 0f, 0f);
            var bothLinesBounds = font.TextBounds("H\nH", Vector2.Zero, null, 0f, 0f);

            Assert.AreEqual(font.LineHeight, bothLinesBounds.Y2 - firstLineBounds.Y2, 0.001f, $"At {fontSize} pixels.");
        }
    }

    [TestMethod]
    public void TheCache_KeepsItsLayout_UntilWhatItIsMadeFromChanges()
    {
        var cache = new TextLayoutCache();
        var otherMeasurer = TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(16));
        var kept = cache.Get(Measurer, "Health Potion", 50, TextLayoutMode.WrapExact);

        Assert.AreSame(kept, cache.Get(Measurer, "Health Potion", 50, TextLayoutMode.WrapExact));
        Assert.AreNotSame(kept, cache.Get(Measurer, "Health Potion", 60, TextLayoutMode.WrapExact));

        var plain = cache.Get(Measurer, "Health Potion", 60, TextLayoutMode.WrapExact);
        var formatted = cache.Get(Measurer, FormattedText.Parse("[b]Health[/b] Potion"), 60, TextLayoutMode.WrapExact);
        Assert.AreNotSame(plain, formatted);
        Assert.AreNotSame(formatted, cache.Get(otherMeasurer, formatted.Text, 60, TextLayoutMode.WrapExact));
    }
}
