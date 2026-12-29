using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.UIEngine.Rendering;

/// <summary>The drawing helpers draw the same way to any ISpriteDrawTarget, and hand the style they are given to every draw.</summary>
[TestClass]
[DoNotParallelize]
public sealed class SpriteDrawTargetTests
{
    private sealed class RecordingDrawTarget : ISpriteDrawTarget
    {
        public readonly List<(Rectangle Destination, Rectangle? Source, Color Color, SpriteDrawStyle Style)> Rectangles = [];
        public readonly List<(Vector2 Position, Rectangle? Source, Color Color, float Rotation, Vector2 Origin, Vector2 Scale, SpriteEffects Effects, SpriteDrawStyle Style)> TransformedDraws = [];
        public readonly List<(string Text, Vector2 Position, Color Color, SpriteDrawStyle Style)> Strings = [];
        public readonly List<(string Text, Vector2 Position, Color FillColor, float AlphaMultiplier, SpriteDrawStyle Style)> OutlinedStrings = [];

        public void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, SpriteDrawStyle style) =>
            Rectangles.Add((destination, source, color, style));

        public void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, SpriteDrawStyle style) =>
            TransformedDraws.Add((position, source, color, rotation, origin, scale, effects, style));
public void FillRectangle(Rectangle destination, Color color, SpriteDrawStyle style) =>            Rectangles.Add((destination, null, color, style));        public void FillRectangle(Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Color color, SpriteDrawStyle style) =>            TransformedDraws.Add((position, null, color, rotation, normalizedOrigin, size, SpriteEffects.None, style));

        public void FillDisc(Vector2 centre, float radius, Color color, SpriteDrawStyle style) => TransformedDraws.Add((centre, null, color, 0f, Vector2.Zero, new Vector2(radius * 2f), SpriteEffects.None, style));

        public void FillDiamond(Vector2 topLeft, Vector2 size, Color color, SpriteDrawStyle style) =>
            TransformedDraws.Add((topLeft, null, color, 0f, Vector2.Zero, size, SpriteEffects.None, style));

        public Vector2 SnapToWholePixel(Vector2 position) => position;

        public void DrawString(SpriteFontBase font, string text, Vector2 position, Color color, SpriteDrawStyle style, GlyphSynthesis glyphSynthesis) =>
            Strings.Add((text, position, color, style));

        public void DrawOutlinedString(SpriteFontBase font, string text, Vector2 position, Color fillColor, float alphaMultiplier, SpriteDrawStyle style) =>
            OutlinedStrings.Add((text, position, fillColor, alphaMultiplier, style));
    }

    private static readonly SpriteDrawStyle Style = new(SpriteDrawMode.Plain);

    /// <summary>The label leaves how to outline to the target -- the batch's two draws per glyph -- at a whole pixel.</summary>
    [TestMethod]
    public void OutlinedLabel_IsOneOutlinedString_RoundedToAWholePixel_WithTheStyle()
    {
        var target = new RecordingDrawTarget();

        LabelRenderer.Draw(target, TestFonts.Shared.GetFont(18), "g", new Vector2(10.4f, 20.6f), Color.Yellow, outline: true, alphaMultiplier: 0.5f, style: Style);

        Assert.IsEmpty(target.Strings);
        Assert.AreEqual(("g", new Vector2(10, 21), Color.Yellow, 0.5f, Style), target.OutlinedStrings.Single());
    }

    /// <summary>Contrast text (a countdown, a key label) is one outlined string, rounded, white by default, faded fill and outline together.</summary>
    [TestMethod]
    public void ContrastText_IsOneOutlinedString_RoundedAndWhiteByDefault()
    {
        var target = new RecordingDrawTarget();

        ContrastTextRenderer.Draw(target, TestFonts.Shared.GetFont(18), "12", new Vector2(4.6f, 7.2f), alphaMultiplier: 0.5f);

        Assert.IsEmpty(target.Strings);
        Assert.AreEqual(("12", new Vector2(5, 7), ContrastTextRenderer.FillColor, 0.5f, SpriteDrawStyle.Plain), target.OutlinedStrings.Single());
    }

    [TestMethod]
    public void PlainLabel_IsOneDraw_WithTheStyle()
    {
        var target = new RecordingDrawTarget();

        LabelRenderer.Draw(target, TestFonts.Shared.GetFont(18), "g", new Vector2(10, 20), Color.Yellow, style: Style);

        Assert.HasCount(1, target.Strings);
        Assert.AreEqual(Style, target.Strings[0].Style);
    }

    [TestMethod]
    public void GlyphWithNoSprite_IsDrawnCentredThroughTheTarget_WithTheStyle()
    {
        var target = new RecordingDrawTarget();
        var drawn = SpriteOrGlyphRenderer.Draw(target, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), null, TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(18)), "g", Color.Red, new Vector2(0, 0), new Vector2(32, 32), SpriteFit.Contain, Color.White, outline: false, style: Style);

        Assert.IsTrue(drawn);
        Assert.HasCount(1, target.Strings);
        Assert.AreEqual(Style, target.Strings[0].Style);
    }

    [TestMethod]
    public void ContainedSprite_DrawsTheFittedWholePixelRectangle()
    {
        var target = new RecordingDrawTarget();
        var source = new Rectangle(0, 0, 16, 32);

        SpriteRenderer.Draw(target, null!, source, new Vector2(0.5f, 0), new Vector2(41, 40), SpriteFit.Contain, Color.White);

        Assert.AreEqual(new Rectangle(11, 0, 20, 40), target.Rectangles.Single().Destination);
    }

    [TestMethod]
    public void FilledSprite_IsStretchedOverTheRectangle()
    {
        var target = new RecordingDrawTarget();
        var source = new Rectangle(0, 0, 16, 32);

        SpriteRenderer.Draw(target, null!, source, Vector2.Zero, new Vector2(40, 40), SpriteFit.Fill, Color.White);

        Assert.AreEqual(new Rectangle(0, 0, 40, 40), target.Rectangles.Single().Destination);
    }

    [TestMethod]
    public void ContainedQuarterTurnedSprite_IsCentredOnTheFittedRectangle_ScaledToItsTurnedSize()
    {
        var target = new RecordingDrawTarget();
        var source = new Rectangle(0, 0, 16, 32);

        SpriteRenderer.Draw(target, null!, source, Vector2.Zero, new Vector2(40, 40), SpriteFit.Contain, Color.White, new SpriteFormat.SpriteCellTransform(90, false, false));

        var draw = target.TransformedDraws.Single();
        Assert.AreEqual(new Vector2(20, 30), draw.Position);
        Assert.AreEqual(new Vector2(20f / 16f, 40f / 32f), draw.Scale);
    }

    /// <summary>SpriteBatch's rectangle shapes reach the target's rectangle draw unchanged, plain unless a style is given.</summary>
    [TestMethod]
    public void SpriteBatchRectangleShapes_AreTheTargetsRectangleDraw()
    {
        var target = new RecordingDrawTarget();
        var destination = new Rectangle(3, 4, 30, 40);
        var source = new Rectangle(16, 0, 16, 16);

        target.Draw(null!, destination, Color.Red);
        target.Draw(null!, destination, Color.Red, Style with { Mode = SpriteDrawMode.Desaturate });
        target.Draw(null!, destination, source, Color.Red);

        CollectionAssert.AreEqual(
            new[]
            {
                (destination, (Rectangle?)null, Color.Red, SpriteDrawStyle.Plain),
                (destination, (Rectangle?)null, Color.Red, SpriteDrawStyle.Desaturated),
                (destination, (Rectangle?)source, Color.Red, SpriteDrawStyle.Plain),
            },
            target.Rectangles);
        Assert.IsEmpty(target.TransformedDraws);
    }

    /// <summary>SpriteBatch's position shapes are the target's transformed draw with SpriteBatch's defaults: unturned, origin at the top-left, unscaled, unflipped.</summary>
    [TestMethod]
    public void SpriteBatchPositionShapes_AreTheTransformedDraw_WithSpriteBatchsDefaults()
    {
        var target = new RecordingDrawTarget();
        var position = new Vector2(5, 6);
        var source = new Rectangle(0, 16, 16, 16);

        target.Draw(null!, position, Color.Blue);
        target.Draw(null!, position, source, Color.Blue);
        target.Draw(null!, position, source, Color.Blue, 0.5f, new Vector2(8, 8), 2f, SpriteEffects.FlipHorizontally);
        target.Draw(null!, position, source, Color.Blue, 0.5f, new Vector2(8, 8), new Vector2(2, 3), SpriteEffects.FlipVertically);

        CollectionAssert.AreEqual(
            new[]
            {
                (position, (Rectangle?)null, Color.Blue, 0f, Vector2.Zero, Vector2.One, SpriteEffects.None, SpriteDrawStyle.Plain),
                (position, (Rectangle?)source, Color.Blue, 0f, Vector2.Zero, Vector2.One, SpriteEffects.None, SpriteDrawStyle.Plain),
                (position, (Rectangle?)source, Color.Blue, 0.5f, new Vector2(8, 8), new Vector2(2, 2), SpriteEffects.FlipHorizontally, SpriteDrawStyle.Plain),
                (position, (Rectangle?)source, Color.Blue, 0.5f, new Vector2(8, 8), new Vector2(2, 3), SpriteEffects.FlipVertically, SpriteDrawStyle.Plain),
            },
            target.TransformedDraws);
    }

    [TestMethod]
    public void SpriteBatchDrawString_IsThePlainString()
    {
        var target = new RecordingDrawTarget();

        target.DrawString(TestFonts.Shared.GetFont(18), "g", new Vector2(1, 2), Color.Green);

        Assert.AreEqual(("g", new Vector2(1, 2), Color.Green, SpriteDrawStyle.Plain), target.Strings.Single());
    }

    [TestMethod]
    public void InteriorFade_IsOneQuadOverTheBounds_FadedInward_KeepingTheStyle()
    {
        var target = new RecordingDrawTarget();
        var litStyle = Style.WithGlowAtPixel();

        GlowRenderer.Draw(target, new Rectangle(10, 20, 32, 16), Color.LightGreen, GlowMode.InteriorFade, 0.5f, litStyle);

        Assert.AreEqual(
            (new Rectangle(10, 20, 32, 16), (Rectangle?)null, Color.LightGreen * 0.25f, litStyle with { Mode = SpriteDrawMode.FadeInward, ModeParameter = GlowRenderer.FadeRingCount }),
            target.Rectangles.Single());
    }

    [TestMethod]
    public void ExteriorFade_IsOneQuadOverTheBoundsGrownByTheDepth_FadedOutward()
    {
        var target = new RecordingDrawTarget();
        var depth = GlowRenderer.FadeRingCount;

        GlowRenderer.Draw(target, new Rectangle(10, 20, 32, 16), Color.Gold, GlowMode.ExteriorFade);

        Assert.AreEqual(
            (new Rectangle(10 - depth, 20 - depth, 32 + depth * 2, 16 + depth * 2), (Rectangle?)null, Color.Gold * 0.5f, new SpriteDrawStyle(SpriteDrawMode.FadeOutward, ModeParameter: (byte)depth)),
            target.Rectangles.Single());
    }

    [TestMethod]
    public void InteriorFull_IsOneUnfadedQuadOverTheBounds()
    {
        var target = new RecordingDrawTarget();

        GlowRenderer.Draw(target, new Rectangle(10, 20, 32, 16), Color.Gold, GlowMode.InteriorFull, style: Style);

        Assert.AreEqual((new Rectangle(10, 20, 32, 16), (Rectangle?)null, Color.Gold * 0.5f, Style), target.Rectangles.Single());
    }

    [TestMethod]
    public void PulsingGlow_HalfAPeriodIn_DrawsAtItsMinimumStrength()
    {
        var target = new RecordingDrawTarget();
        var pulse = GlowAnimation.Pulse(TimeSpan.FromSeconds(2));

        GlowRenderer.Draw(target, new Rectangle(10, 20, 32, 16), Color.Gold, GlowMode.InteriorFull, pulse, TimeSpan.FromSeconds(1), style: Style);

        Assert.AreEqual(Color.Gold * (GlowRenderer.FadeMaximumAlpha * GlowAnimation.DefaultPulseMinimumStrength), target.Rectangles.Single().Color);
    }

    [TestMethod]
    public void PulsingGlow_AfterItsCycles_DrawsAtFullStrength()
    {
        var target = new RecordingDrawTarget();
        var pulse = GlowAnimation.Pulse(TimeSpan.FromSeconds(2));

        GlowRenderer.Draw(target, new Rectangle(10, 20, 32, 16), Color.Gold, GlowMode.InteriorFull, pulse, TimeSpan.FromSeconds(11), style: Style);

        Assert.AreEqual(Color.Gold * GlowRenderer.FadeMaximumAlpha, target.Rectangles.Single().Color);
    }

    private static readonly Rectangle AreaInsideBorder = new(12, 22, 28, 12);
    private static readonly Rectangle OuterBounds = new(10, 20, 32, 16);
    private static readonly Rectangle GrownOuterBounds = new(5, 15, 42, 26);

    [TestMethod]
    public void AFillHighlight_StaysInsideTheBorder()
    {
        var target = new RecordingDrawTarget();

        ElementHighlight.Fill(Color.Gold).Draw(target, AreaInsideBorder, OuterBounds);

        Assert.AreEqual((AreaInsideBorder, (Rectangle?)null, Color.Gold, default(SpriteDrawStyle)), target.Rectangles.Single());
    }

    [TestMethod]
    public void AnOutlineHighlight_IsOnePixelJustInsideTheBorder()
    {
        var target = new RecordingDrawTarget();

        ElementHighlight.Outline(Color.Gold).Draw(target, AreaInsideBorder, OuterBounds);

        Assert.HasCount(4, target.Rectangles);
        Assert.IsTrue(target.Rectangles.All(static edge => AreaInsideBorder.Contains(edge.Destination) && Math.Min(edge.Destination.Width, edge.Destination.Height) == 1));
    }

    [TestMethod]
    [DataRow(GlowMode.InteriorFull)]
    [DataRow(GlowMode.InteriorFade)]
    [DataRow(GlowMode.ExteriorFade)]
    public void AGlowHighlight_FadesInwardFromTheBorder_AndOutwardFromTheOuterEdge(GlowMode mode)
    {
        var target = new RecordingDrawTarget();

        ElementHighlight.Glow(Color.Gold, mode, 0.5f).Draw(target, AreaInsideBorder, OuterBounds);

        var glow = target.Rectangles.Single();
        Assert.AreEqual(mode == GlowMode.ExteriorFade ? GrownOuterBounds : AreaInsideBorder, glow.Destination);
        Assert.AreEqual(Color.Gold * (GlowRenderer.FadeMaximumAlpha * 0.5f), glow.Color);
    }

    [TestMethod]
    public void AGlowHighlightBothWays_LeavesTheBorderClear()
    {
        var target = new RecordingDrawTarget();

        ElementHighlight.Glow(Color.Gold, GlowMode.InteriorAndExteriorFade).Draw(target, AreaInsideBorder, OuterBounds);

        CollectionAssert.AreEqual(new[] { GrownOuterBounds, AreaInsideBorder }, target.Rectangles.Select(static glow => glow.Destination).ToArray());
        CollectionAssert.AreEqual(new[] { SpriteDrawMode.FadeOutward, SpriteDrawMode.FadeInward }, target.Rectangles.Select(static glow => glow.Style.Mode).ToArray());
    }

    [TestMethod]
    public void AGlowBothWays_IsAnOutwardAndAnInwardFadeOnTheSameBounds()
    {
        var target = new RecordingDrawTarget();

        GlowRenderer.Draw(target, OuterBounds, Color.Gold, GlowMode.InteriorAndExteriorFade);

        CollectionAssert.AreEqual(new[] { GrownOuterBounds, OuterBounds }, target.Rectangles.Select(static glow => glow.Destination).ToArray());
    }
}
