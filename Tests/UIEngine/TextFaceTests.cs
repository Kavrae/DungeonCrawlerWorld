using Engine.Text;
using global::Presentation.UI.Chrome;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Tests.UIEngine;

/// <summary>Which font file each face comes from, what is synthesized over it, and how it measures.</summary>
[TestClass]
[DoNotParallelize]
public sealed class TextFaceTests
{
    private static readonly FontFamilyFiles RegularOnly = new("Regular", []);

    private static FontStashTextMeasurer Measurer => TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(18));

    [TestMethod]
    public void AFaceWithItsOwnFile_SynthesizesNothing()
    {
        var files = RegularOnly with { Bold = "Bold", Italic = "Italic", BoldItalic = "BoldItalic" };

        Assert.AreEqual(("Regular", false, false), files.FaceFor(isBold: false, isItalic: false));
        Assert.AreEqual(("Bold", false, false), files.FaceFor(isBold: true, isItalic: false));
        Assert.AreEqual(("Italic", false, false), files.FaceFor(isBold: false, isItalic: true));
        Assert.AreEqual(("BoldItalic", false, false), files.FaceFor(isBold: true, isItalic: true));
    }

    [TestMethod]
    public void AFaceWithNoFile_IsSynthesizedFromTheClosestThatHasOne()
    {
        Assert.AreEqual(("Regular", true, false), RegularOnly.FaceFor(isBold: true, isItalic: false));
        Assert.AreEqual(("Regular", false, true), RegularOnly.FaceFor(isBold: false, isItalic: true));
        Assert.AreEqual(("Regular", true, true), RegularOnly.FaceFor(isBold: true, isItalic: true));
        Assert.AreEqual(("Italic", true, false), (RegularOnly with { Italic = "Italic" }).FaceFor(isBold: true, isItalic: true));
        Assert.AreEqual(("Bold", false, true), (RegularOnly with { Bold = "Bold", Italic = "Italic" }).FaceFor(isBold: true, isItalic: true));
    }

    [TestMethod]
    public void TheGamesBold_IsReal_AndBothItsItalicsAreSlanted()
    {
        var regular = Measurer.GetFace(TextEmphasis.None);
        var bold = Measurer.GetFace(TextEmphasis.Bold);
        var italic = Measurer.GetFace(TextEmphasis.Italic);
        var boldItalic = Measurer.GetFace(TextEmphasis.Bold | TextEmphasis.Italic);

        Assert.AreSame(Measurer.Font, regular.Font);
        Assert.AreNotSame(regular.Font, bold.Font);
        Assert.AreSame(regular.Font, italic.Font);
        Assert.AreSame(bold.Font, boldItalic.Font);
        Assert.IsFalse(regular.IsBoldSynthesized || regular.IsItalicSynthesized || bold.IsBoldSynthesized || bold.IsItalicSynthesized);
        Assert.IsTrue(italic is { IsItalicSynthesized: true, IsBoldSynthesized: false });
        Assert.IsTrue(boldItalic is { IsItalicSynthesized: true, IsBoldSynthesized: false });
    }

    [TestMethod]
    public void TestFonts_AreTheGamesFonts()
    {
        Assert.AreEqual(GameFontFamily.Files.Regular, TestFonts.Files.Regular);
        Assert.AreEqual(GameFontFamily.Files.Bold, TestFonts.Files.Bold);
        Assert.AreEqual(GameFontFamily.Files.Italic, TestFonts.Files.Italic);
        Assert.AreEqual(GameFontFamily.Files.BoldItalic, TestFonts.Files.BoldItalic);
        CollectionAssert.AreEqual(GameFontFamily.Files.Fallbacks.ToArray(), TestFonts.Files.Fallbacks.ToArray());
    }

    /// <summary>The bold file has none of these, so each is the regular font's glyph: never missing, and as wide.</summary>
    [TestMethod]
    [DataRow("Ж", DisplayName = "Cyrillic")]
    [DataRow("Ω", DisplayName = "Greek")]
    [DataRow("Ł", DisplayName = "Polish")]
    [DataRow("€", DisplayName = "Euro sign")]
    public void ACharacterOnlyTheRegularFontHas_IsItsGlyphInBoldToo(string character)
    {
        var regular = Measurer.GetFace(TextEmphasis.None);
        var bold = Measurer.GetFace(TextEmphasis.Bold);

        Assert.IsGreaterThan(0f, regular.MeasureWidth(character));
        Assert.AreEqual(regular.MeasureWidth(character), bold.MeasureWidth(character));
        var regularBounds = regular.Font.GetGlyphs(character, Vector2.Zero).Single().Bounds;
        var boldBounds = bold.Font.GetGlyphs(character, Vector2.Zero).Single().Bounds;
        Assert.AreEqual((regularBounds.Width, regularBounds.Height), (boldBounds.Width, boldBounds.Height));
    }

    [TestMethod]
    public void OnlyASlantedFace_HasAnOverhang_AndItAddsNothingToTheWidth()
    {
        Assert.AreEqual(0f, Measurer.MeasureOverhang(TextEmphasis.None));
        Assert.AreEqual(0f, Measurer.MeasureOverhang(TextEmphasis.Bold));
        Assert.IsGreaterThan(0f, Measurer.MeasureOverhang(TextEmphasis.Italic));
        Assert.AreEqual(Measurer.MeasureWidth("Wolf"), Measurer.MeasureWidth("Wolf", TextEmphasis.Italic));
    }

    /// <summary>Whatever a slanted line ends with, its ink stays within the room its layout asks for.</summary>
    [TestMethod]
    public void SlantedInk_StaysWithinTheDrawnWidth()
    {
        foreach (var fontSize in new[] { 10, 12, 14, 18, 24 })
        {
            var measurer = TestFonts.Shared.GetTextMeasurer(TestFonts.Shared.GetFont(fontSize));
            foreach (var character in "fTldHbkWP1")
            {
                var textLayout = measurer.LayOut(new FormattedTextBuilder().Append($"a{character}", new(TextEmphasis.Italic)).Build(), float.PositiveInfinity, TextLayoutMode.SingleLine);

                var inkRight = measurer.GetFace(TextEmphasis.Italic).GetInkBounds(textLayout.ShownText).X2;

                // A glyph's own ink can already end a pixel past its advance; the slant is what the overhang is for.
                Assert.IsLessThanOrEqualTo(textLayout.DrawnWidth + 1f, inkRight, $"{character} at {fontSize} pixels.");
            }
        }
    }

    /// <summary>The corners at the baseline stay, higher ones move right and lower ones left, and a grown outline quad leans along the same lines.</summary>
    [TestMethod]
    public void ASlantedQuad_LeansAboutItsBaseline_AndItsOutlineWithIt()
    {
        var glyph = SlantedQuad(left: 10f, top: 20f, width: 8f, height: 12f, baselineY: 28f);
        Assert.AreEqual(new Vector2(12f, 20f), glyph[0].Position);
        Assert.AreEqual(new Vector2(20f, 20f), glyph[1].Position);
        Assert.AreEqual(new Vector2(9f, 32f), glyph[2].Position);
        Assert.AreEqual(new Vector2(17f, 32f), glyph[3].Position);

        var outline = SlantedQuad(left: 9f, top: 19f, width: 10f, height: 14f, baselineY: 28f);
        Assert.AreEqual(new Vector2(9f + 9f * TextFace.ItalicSlant, 19f), outline[0].Position);
        Assert.AreEqual(new Vector2(9f - 5f * TextFace.ItalicSlant, 33f), outline[2].Position);
    }

    [TestMethod]
    public void ASlantedQuad_IsClippedByWhereItLeansTo()
    {
        var glyph = SlantedQuad(left: 10f, top: 20f, width: 8f, height: 12f, baselineY: 32f);

        Assert.IsFalse(SpriteEffectQuads.LiesOutside(glyph, new Rectangle(19, 0, 50, 50)), "Its top leans right to 21, past where it would stand upright.");
        Assert.IsTrue(SpriteEffectQuads.LiesOutside(glyph, new Rectangle(21, 0, 50, 50)));
    }

    /// <summary>A pixel that reads exactly between two texels could take either, and flip between them as the text moves.</summary>
    [TestMethod]
    public void TheSlant_NeverReadsExactlyBetweenTwoTexels()
    {
        for (var pixelsFromBaseline = -200; pixelsFromBaseline <= 200; pixelsFromBaseline++)
        {
            var readFrom = 0.5f - (pixelsFromBaseline + 0.5f) * TextFace.ItalicSlant;
            var distanceToTexelEdge = MathF.Abs(readFrom - MathF.Round(readFrom));

            Assert.IsGreaterThan(0.1f, distanceToTexelEdge, $"{pixelsFromBaseline} pixels from the baseline.");
        }
    }

    private static SpriteEffectVertex[] SlantedQuad(float left, float top, float width, float height, float baselineY)
    {
        var corners = new SpriteEffectVertex[SpriteEffectQuads.VerticesPerQuad];
        corners[0].Position = new Vector2(left, top);
        corners[1].Position = new Vector2(left + width, top);
        corners[2].Position = new Vector2(left, top + height);
        corners[3].Position = new Vector2(left + width, top + height);
        SpriteEffectQuads.Slant(corners, TextFace.ItalicSlant, baselineY);
        return corners;
    }
}
