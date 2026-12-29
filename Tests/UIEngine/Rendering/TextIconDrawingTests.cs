using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SpriteFormat;
using Tests.Presentation.MapRendering;
using UIEngine.Fonts;
using UIEngine.Rendering;
using TextStyle = Engine.Text.TextStyle;

namespace Tests.UIEngine.Rendering;

[TestClass]
[DoNotParallelize]
public sealed class TextIconDrawingTests
{
    private const string Fire = "\U0001F525";
    private const string SheetPath = "icons.png";

    private static readonly Guid SpriteId = new("b3f0a1de-0000-4000-8000-000000000001");
    private static readonly TextStyle BoldRed = new(TextEmphasis.Bold, TextColorReference.FromPackedRgba(Color.Red.PackedValue));

    private static FontStashTextMeasurer Measurer => TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(12));

    private sealed class RecordingTarget : ISpriteDrawTarget
    {
        public readonly List<(Rectangle Destination, Color Color, SpriteDrawStyle Style)> Sprites = [];
        public readonly List<(string Text, SpriteFontBase Font, Color Color, SpriteDrawStyle Style)> Strings = [];

        public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, SpriteDrawStyle style) => Sprites.Add((destination, color, style));

        public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, SpriteDrawStyle style) => throw new AssertFailedException("The icon isn't turned.");

        public void FillRectangle(Rectangle destination, Color color, SpriteDrawStyle style) => throw new AssertFailedException("An icon has no rectangle.");

        public void FillRectangle(Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Color color, SpriteDrawStyle style) => throw new AssertFailedException("The text isn't underlined.");

        public void FillDisc(Vector2 centre, float radius, Color color, SpriteDrawStyle style) => throw new AssertFailedException("Nothing here draws a disc.");

        public void FillDiamond(Vector2 topLeft, Vector2 size, Color color, SpriteDrawStyle style) => throw new AssertFailedException("An icon has no diamond.");

        public Vector2 SnapToWholePixel(Vector2 position) => position;

        public void DrawString(SpriteFontBase font, string text, Vector2 position, Color color, SpriteDrawStyle style, GlyphSynthesis glyphSynthesis) => Strings.Add((text, font, color, style));

        public void DrawOutlinedString(SpriteFontBase font, string text, Vector2 position, Color fillColor, float alphaMultiplier, SpriteDrawStyle style) => throw new AssertFailedException("A layout outlines its segments together.");
    }

    private static SpriteSheetService SpriteService(bool hasTexture)
    {
        var entry = new SpriteManifestEntry("Flame", [TestSpriteSheets.Cell(SheetPath, 0, 0)]) { Id = SpriteId };
        var service = new SpriteSheetService(null, "NoSuchSpritesheets", new SpriteManifestResolver(SpriteManifest.FromEntries([entry], TestSpriteSheets.Of(SheetPath), global::Presentation.MapRendering.GameMapView.PlacementRules)));
        Assert.IsTrue(service.Sprites.TryGetFirst(SpriteId, out var sprite));
        if (hasTexture)
        {
            sprite.Sheet.Texture = MapDrawRecording.TextureStandIn();
        }

        return service;
    }

    private static TextLayout Layout => Measurer.LayOut(new FormattedTextBuilder().Append("12 ").AppendIcon(SpriteId, Fire, BoldRed).Append(" fire", BoldRed).Build(), float.PositiveInfinity, TextLayoutMode.SingleLine);

    private static RecordingTarget Drawn(bool hasTexture, bool outline = false, float alphaMultiplier = 1f, bool usesTextColors = true)
    {
        var target = new RecordingTarget();
        TextLayoutRenderer.Draw(target, Measurer, TestTextColors.Empty, SpriteService(hasTexture), Layout, Vector2.Zero, Color.White, outline, alphaMultiplier, usesTextColors: usesTextColors);
        return target;
    }

    [TestMethod]
    public void AnIconWithASprite_IsDrawnWhole_InItsOwnColors_InASquareAsTallAsTheLine()
    {
        var target = Drawn(hasTexture: true, alphaMultiplier: 0.5f);

        var lineHeight = (int)Measurer.IconWidth;
        var (destination, color, style) = target.Sprites.Single();
        Assert.AreEqual(new Rectangle((int)MathF.Round(Layout.Segments[1].X), 0, lineHeight, lineHeight), destination);
        Assert.AreEqual(Color.White * 0.5f, color);
        Assert.AreEqual(SpriteDrawStyle.Plain, style);
        CollectionAssert.AreEqual(new[] { "12 ", " fire" }, target.Strings.Select(static drawn => drawn.Text).ToArray());
    }

    [TestMethod]
    public void AnIconWithNoSpriteToDraw_IsItsGlyph_InItsColor_InTheRegularFace()
    {
        var target = Drawn(hasTexture: false);

        Assert.IsEmpty(target.Sprites);
        var glyph = target.Strings.Single(static drawn => drawn.Text == Fire);
        Assert.AreSame(Measurer.Font, glyph.Font);
        Assert.AreEqual(Color.Red, glyph.Color);
    }

    [TestMethod]
    public void InADisabledControl_TheSpriteIsGrey_AndTheGlyphIsInTheControlsColor()
    {
        Assert.AreEqual(SpriteDrawMode.Desaturate, Drawn(hasTexture: true, usesTextColors: false).Sprites.Single().Style.Mode);
        Assert.AreEqual(Color.White, Drawn(hasTexture: false, usesTextColors: false).Strings.Single(static drawn => drawn.Text == Fire).Color);
    }

    [TestMethod]
    public void OutlinedText_OutlinesTheGlyphOnce_AndNeverTheSprite()
    {
        Assert.IsFalse(Drawn(hasTexture: true, outline: true).Sprites.Single().Style.OutlineOnly);

        var glyphs = Drawn(hasTexture: false, outline: true).Strings.Where(static drawn => drawn.Text == Fire).ToArray();
        CollectionAssert.AreEqual(new[] { true, false }, glyphs.Select(static drawn => drawn.Style.OutlineOnly).ToArray());
    }

    [TestMethod]
    public void AnIcon_IsExactlyAsTallAsItsLine_AtEverySize()
    {
        foreach (var fontSize in new[] { 10, 12, 14, 18, 24 })
        {
            var font = TestFonts.Shared.GetFont(fontSize);
            var textLayout = TestFonts.Shared.GetTextMeasurer(font).LayOut(new FormattedTextBuilder().AppendIcon(SpriteId, Fire).Build(), float.PositiveInfinity, TextLayoutMode.SingleLine);

            Assert.AreEqual(MathF.Ceiling(font.LineHeight), textLayout.Width);
            Assert.AreEqual((float)font.LineHeight, textLayout.Height);
        }
    }

    [TestMethod]
    public void TheInkCentreOfAnIcon_IsItsSquares()
    {
        var textLayout = Measurer.LayOut(new FormattedTextBuilder().AppendIcon(SpriteId, Fire).Build(), float.PositiveInfinity, TextLayoutMode.SingleLine);

        Assert.AreEqual(new Vector2(textLayout.Width / 2f, textLayout.LineHeight / 2f), Measurer.MeasureInkCenter(textLayout));
    }
}
