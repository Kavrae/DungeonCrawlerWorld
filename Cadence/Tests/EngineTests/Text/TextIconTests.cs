using Engine.Text;

namespace Cadence.Tests.EngineTests.Text;

/// <summary>Icons among text (FormattedTextBuilder.AppendIcon): what the text is, and how it is laid out.</summary>
[TestClass]
public sealed class TextIconTests
{
    private const string Fire = "\U0001F525";

    private static readonly Guid SpriteId = new("b3f0a1de-0000-4000-8000-000000000001");
    private static readonly TextStyle Bold = new(TextEmphasis.Bold);

    /// <summary>10 for each char and 15 for an icon, so an icon is told apart from the two chars of its glyph.</summary>
    private sealed class IconTextMeasurer : ITextMeasurer
    {
        public float IconWidth => 15f;

        public float MeasureWidth(ReadOnlySpan<char> text, TextEmphasis emphasis) => text.Length * 10f;

        public float MeasureOverhang(TextEmphasis emphasis) => emphasis.HasFlag(TextEmphasis.Italic) ? 3f : 0f;
    }

    /// <summary>text with an icon in place of each "*".</summary>
    private static FormattedText WithIcons(string text, TextStyle iconStyle = default)
    {
        var builder = new FormattedTextBuilder();
        foreach (var character in text)
        {
            _ = character == '*' ? builder.AppendIcon(SpriteId, Fire, iconStyle) : builder.Append(character.ToString());
        }

        return builder.Build();
    }

    private static TextLayout LayOut(FormattedText text, float maximumWidth, TextLayoutMode mode) => TextLayout.Create(text, new IconTextMeasurer(), 20f, maximumWidth, mode);

    private static string[] LinesOf(TextLayout textLayout) => textLayout.ShownText.Replace(Fire, "*").Split('\n');

    private static int IconCount(FormattedText text) => LayOut(text, float.PositiveInfinity, TextLayoutMode.SingleLine).Segments.ToArray().Count(static segment => segment.Style.Icon == SpriteId);

    [TestMethod]
    public void Text_HoldsTheIconsGlyph()
    {
        Assert.AreEqual($"12 {Fire} fire", WithIcons("12 * fire").Text);
        Assert.AreNotEqual<FormattedText>($"12 {Fire} fire", WithIcons("12 * fire"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("ab")]
    public void AGlyphThatIsntOneCharacter_IsRefused(string glyph) =>
        Assert.ThrowsExactly<ArgumentException>(() => new FormattedTextBuilder().AppendIcon(SpriteId, glyph));

    [TestMethod]
    public void SliceJoinAndSurroundingStyles_KeepIcons()
    {
        var text = WithIcons("a*b");

        Assert.AreEqual(1, IconCount(text.Slice(1, 3)));
        Assert.AreEqual(2, IconCount(FormattedText.Join(", ", [text, text])));
        Assert.AreEqual(SpriteId, new FormattedTextBuilder().Append(text, Bold).Build().StyleAt(1).Icon);
    }

    [TestMethod]
    public void TextTypedAfterAnIcon_KeepsItsLook_AndIsText()
    {
        var typed = WithIcons("a*b", Bold).ReplaceText(3, 0, "xy");

        Assert.AreEqual($"a{Fire}xyb", typed.Text);
        Assert.AreEqual(1, IconCount(typed));
        Assert.AreEqual(Bold, typed.StyleAt(3));
    }

    [TestMethod]
    public void IconsSideBySide_AreEachDrawnAlone()
    {
        var segments = LayOut(WithIcons("a**"), float.PositiveInfinity, TextLayoutMode.SingleLine).Segments.ToArray();

        CollectionAssert.AreEqual(new[] { "a", Fire, Fire }, segments.Select(static segment => segment.Text).ToArray());
        CollectionAssert.AreEqual(new[] { 0f, 10f, 25f }, segments.Select(static segment => segment.X).ToArray());
        Assert.AreEqual(15f, segments[2].Width);
    }

    [TestMethod]
    [DataRow(75f, "ab*cdef")]
    [DataRow(74f, "ab*...")]
    [DataRow(65f, "ab*...")]
    [DataRow(64f, "ab...")]
    [DataRow(49f, "a...")]
    public void ACut_BesideAnIcon_NeverMakesTheEllipsisPartOfIt(float maximumWidth, string expected)
    {
        var textLayout = LayOut(WithIcons("ab*cdef"), maximumWidth, TextLayoutMode.SingleLineEllipsis);

        Assert.AreEqual(expected, LinesOf(textLayout).Single());
        Assert.IsLessThanOrEqualTo(maximumWidth, textLayout.DrawnWidth);
        foreach (var segment in textLayout.Segments)
        {
            Assert.AreEqual(segment.Text == Fire, segment.Style.Icon is not null, segment.Text);
        }
    }

    [TestMethod]
    [DataRow("ab * fire", 95f, "ab * fire")]
    [DataRow("ab * fire", 94f, "ab|* fire")]
    [DataRow("ab * fire", 50f, "ab|* fi|re")]
    [DataRow("aaaa* b", 66f, "aaaa|* b")]
    [DataRow("* abcdefghij", 70f, "* abc-|defghij")]
    [DataRow("** abcdefghij", 70f, "** abc|defghij")]
    public void AnIcon_StaysOnItsWordsLine(string text, float maximumWidth, string expectedLines) =>
        CollectionAssert.AreEqual(expectedLines.Split('|'), LinesOf(LayOut(WithIcons(text), maximumWidth, TextLayoutMode.WrapHyphenated)));

    [TestMethod]
    [DataRow(TextLayoutMode.WrapHyphenated)]
    [DataRow(TextLayoutMode.WrapExact)]
    public void AtEveryWidth_NoLineEndsWithAnIcon_UnlessItHoldsNothingElse(TextLayoutMode mode)
    {
        var text = WithIcons("Deals 12 * incomprehensible damage, (* toxic) and x* more");
        for (var width = 1; width < 700; width++)
        {
            var lines = LinesOf(LayOut(text, width, mode));

            Assert.AreEqual(3, lines.Sum(static line => line.Count(static character => character == '*')), $"At {width}.");
            foreach (var line in lines)
            {
                Assert.IsFalse(line.TrimEnd(' ', '-').EndsWith('*') && line.Trim(' ', '-').Length > 1, $"'{line}' at {width}.");
            }
        }
    }

    [TestMethod]
    [DataRow(26f, 2)]
    [DataRow(29f, 4)]
    public void APointOnAnIcon_IsItsNearerSide(float x, int expectedIndex) =>
        Assert.AreEqual(expectedIndex, LayOut(WithIcons("ab*cd"), float.PositiveInfinity, TextLayoutMode.SingleLine).IndexAt(x, 0f, roundToNearest: true));

    [TestMethod]
    public void AnItalicIcon_LeansPastNothing()
    {
        var italic = new TextStyle(TextEmphasis.Italic);

        Assert.AreEqual(25f, LayOut(WithIcons("a*", italic), float.PositiveInfinity, TextLayoutMode.SingleLine).DrawnWidth);
        Assert.AreEqual(25f, LayOut(WithIcons("a*  ", italic), float.PositiveInfinity, TextLayoutMode.SingleLine).DrawnWidthWithoutTrailingSpaces);
    }
}
