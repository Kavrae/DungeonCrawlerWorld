using Engine.Text;

namespace Cadence.Tests.EngineTests.Text;

[TestClass]
public sealed class TextLayoutTests
{
    private const float LineHeight = 20f;
    private const string Fire = "\U0001F525";

    private static readonly TextStyle Bold = new(TextEmphasis.Bold);
    private static readonly TextStyle Italic = new(TextEmphasis.Italic);

    /// <summary>One width for every character, wider when bold, leaning over when italic, and, like the real fonts, unable to measure half a surrogate pair.</summary>
    private sealed class FixedWidthTextMeasurer(float widthPerCharacter, float extraWidthPerBoldCharacter = 0f, float italicOverhang = 0f) : ITextMeasurer
    {
        public float IconWidth => 0f;

        public float MeasureOverhang(TextEmphasis emphasis) => emphasis.HasFlag(TextEmphasis.Italic) ? italicOverhang : 0f;

        public float MeasureWidth(ReadOnlySpan<char> text, TextEmphasis emphasis)
        {
            AssertWholeCharacters(text);
            return text.Length * (widthPerCharacter + (emphasis.HasFlag(TextEmphasis.Bold) ? extraWidthPerBoldCharacter : 0f));
        }
    }

    /// <summary>Space is narrow and every other character very wide, so a word is far wider than a space suggests.</summary>
    private sealed class VariableWidthTextMeasurer : ITextMeasurer
    {
        public float IconWidth => 0f;

        public float MeasureOverhang(TextEmphasis emphasis) => 0f;

        public float MeasureWidth(ReadOnlySpan<char> text, TextEmphasis emphasis)
        {
            var width = 0f;
            foreach (var character in text)
            {
                width += character == ' ' ? 5f : 200f;
            }

            return width;
        }
    }

    [TestMethod]
    [DataRow(50, "abcde")]
    [DataRow(65, "abcde")]
    [DataRow(0, "abcde")]
    [DataRow(-5, "abcde")]
    public void Ellipsis_TextThatFits_OrHasNoWidthAtAll_IsTheSameString(int maximumWidth, string text)
    {
        var layout = LayOut(text, maximumWidth, TextLayoutMode.SingleLineEllipsis);

        Assert.AreSame(text, layout.ShownText);
        Assert.IsFalse(layout.IsCut);
        Assert.AreEqual(50f, layout.Width);
    }

    [TestMethod]
    [DataRow(65, "abc...", 60)]
    [DataRow(60, "abc...", 60)]
    [DataRow(59, "ab...", 50)]
    [DataRow(35, "...", 30)]
    [DataRow(5, "...", 30)]
    public void Ellipsis_TextTooWide_KeepsTheLongestStartThatFitsWithIt(int maximumWidth, string expectedText, int expectedWidth)
    {
        var layout = LayOut("abcdefghij", maximumWidth, TextLayoutMode.SingleLineEllipsis);

        Assert.AreEqual(expectedText, layout.ShownText);
        Assert.IsTrue(layout.IsCut);
        Assert.AreEqual((float)expectedWidth, layout.Width);
    }

    [TestMethod]
    public void SingleLine_IsNeverCut()
    {
        Assert.AreEqual("abcdefghij", LayOut("abcdefghij", 35, TextLayoutMode.SingleLine).ShownText);
    }

    [TestMethod]
    [DataRow("Hi", 100, "Hi")]
    [DataRow("Hello", 50, "Hello")]
    [DataRow("A  B", 100, "A  B")]
    [DataRow("Hello World", 110, "Hello World")]
    [DataRow("Hello World", 109, "Hello\nWorld")]
    [DataRow("Hello World", 100, "Hello\nWorld")]
    [DataRow("ABCDEFGHIJ", 90, "ABCDEFG-\nHIJ")]
    [DataRow("AB\nCDEFGHIJ", 70, "AB\nCDEFG-\nHIJ")]
    [DataRow("ABCDEFGHI", 30, "ABC\nDEF\nGHI")]
    [DataRow("AB", 30, "AB")]
    [DataRow("AB CD", 30, "AB\nCD")]
    [DataRow("ABCDE", 1, "A\nB\nC\nD\nE")]
    [DataRow("ABC", 0, "A\nB\nC")]
    [DataRow("ABC", -5, "A\nB\nC")]
    [DataRow("a\r\nb", 100, "a\nb")]
    [DataRow("a\n\nb", 100, "a\n\nb")]
    [DataRow("a\n", 100, "a\n")]
    [DataRow("\na", 100, "\na")]
    [DataRow("", 100, "")]
    public void WrapHyphenated_BreaksAtSpaces_ThenWithAHyphen_ThenAnywhere(string text, int maximumWidth, string expectedText)
    {
        var layout = LayOut(text, maximumWidth, TextLayoutMode.WrapHyphenated);

        Assert.AreEqual(expectedText, layout.ShownText);
        Assert.AreEqual(expectedText.Split('\n').Length, layout.LineCount);
        Assert.AreEqual(expectedText.Split('\n').Max(line => line.Length) * 10f, layout.Width);
        Assert.AreEqual(layout.LineCount * LineHeight, layout.Height);
    }

    [TestMethod]
    [DataRow("Hello World", 100, "Hello\nWorld")]
    [DataRow("ABCDEFGHIJ", 90, "ABCDEFGHI\nJ")]
    [DataRow("ab ABCDEFGHIJ", 90, "ab\nABCDEFGHI\nJ")]
    [DataRow("abc ", 30, "abc ")]
    [DataRow("abc   ", 30, "abc   ")]
    [DataRow("abc   \nde  ", 30, "abc   \nde  ")]
    [DataRow("ab abc  ", 30, "ab\nabc  ")]
    [DataRow("   ", 10, "   ")]
    [DataRow("ab ́cd ef", 60, "ab ́cd\nef")]
    [DataRow("ab c ́d", 50, "ab\nc ́d")]
    [DataRow("ab  cd", 30, "ab \ncd")]
    [DataRow(" abc", 40, " abc")]
    [DataRow("a\n", 100, "a\n")]
    public void WrapExact_NeverAddsACharacter(string text, int maximumWidth, string expectedText)
    {
        Assert.AreEqual(expectedText, LayOut(text, maximumWidth, TextLayoutMode.WrapExact).ShownText);
    }

    [TestMethod]
    [Timeout(5000, CooperativeCancellation = true)]
    public void Wrap_CharactersWiderThanTheLine_PutsOneOnEach()
    {
        var layout = TextLayout.Create("WWWWWWWWWW", new VariableWidthTextMeasurer(), LineHeight, 40, TextLayoutMode.WrapHyphenated);

        Assert.AreEqual(10, layout.LineCount);
    }

    [TestMethod]
    [DataRow(TextLayoutMode.WrapHyphenated)]
    [DataRow(TextLayoutMode.WrapExact)]
    [DataRow(TextLayoutMode.SingleLineEllipsis)]
    public void EveryMode_KeepsASurrogatePairTogether_AtEveryWidth(TextLayoutMode mode)
    {
        var text = $"a{Fire}{Fire}bcd{Fire}efgh{Fire}{Fire}{Fire}i";
        for (var maximumWidth = 1; maximumWidth < 260; maximumWidth += 3)
        {
            var layout = LayOut(text, maximumWidth, mode);

            foreach (var line in layout.ShownText.Split('\n'))
            {
                AssertWholeCharacters(line);
            }
        }
    }

    [TestMethod]
    [DataRow(TextLayoutMode.WrapHyphenated)]
    [DataRow(TextLayoutMode.WrapExact)]
    [DataRow(TextLayoutMode.SingleLineEllipsis)]
    public void EveryMode_KeepsACharacterOfSeveralCharsTogether_AtEveryWidth(TextLayoutMode mode)
    {
        const string family = "\U0001F468‍\U0001F469‍\U0001F467";
        const string text = $"ab ́cd ️e؀ f  {family} ́ a{family}{family}bcdéfgh{family}ijé́klmn \U0001F44D\U0001F3FD❤️o";
        for (var maximumWidth = 1; maximumWidth < 500; maximumWidth += 3)
        {
            foreach (var line in LayOut(text, maximumWidth, mode).Lines)
            {
                Assert.AreEqual(line.Start, TextCharacters.StartOf(text, line.Start));
                Assert.AreEqual(line.End, TextCharacters.StartOf(text, line.End));
            }
        }
    }

    [TestMethod]
    public void AnIndexFoundInACharacterOfSeveralChars_IsOneOfItsEnds()
    {
        const string family = "\U0001F468‍\U0001F469‍\U0001F467";
        var layout = LayOut($"a{family}b", 1000, TextLayoutMode.WrapExact);
        var left = layout.XOf(1);
        var right = layout.XOf(1 + family.Length);

        for (var x = left + 1; x < right; x++)
        {
            Assert.AreEqual(1, layout.IndexAt(x, 0, roundToNearest: false));
            Assert.AreEqual(x - left > right - x ? 1 + family.Length : 1, layout.IndexAt(x, 0, roundToNearest: true));
        }
    }

    [TestMethod]
    public void EveryIndex_CanBeMeasured_EvenInsideASurrogatePair()
    {
        var layout = LayOut($"a{Fire}b", 1000, TextLayoutMode.WrapExact);

        Assert.AreEqual(10f, layout.XOf(1));
        Assert.AreEqual(10f, layout.XOf(2));
        Assert.AreEqual(30f, layout.XOf(3));
        Assert.AreEqual(1, layout.IndexAt(18, 0, roundToNearest: true));
        Assert.AreEqual(3, layout.IndexAt(22, 0, roundToNearest: true));
        Assert.AreEqual(1, layout.IndexAt(29, 0, roundToNearest: false));
        Assert.HasCount(1, layout.GetRangeParts(2, 3));
    }

    [TestMethod]
    [Timeout(5000, CooperativeCancellation = true)]
    [DataRow(0, 4)]
    [DataRow(4, 4)]
    [DataRow(4, 3)]
    [DataRow(-1, 3)]
    [DataRow(0, -1)]
    public void MeasuringOutsideTheText_Throws(int start, int end)
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TextMeasurement.MeasureRange(new FixedWidthTextMeasurer(10), "abc", start, end));
    }

    [TestMethod]
    public void Blank_HasNoLines_AndEveryQueryAnswersTheStart()
    {
        var layout = TextLayout.Blank;

        Assert.AreEqual(0, layout.LineCount);
        Assert.AreEqual(0f, layout.Height);
        Assert.AreEqual(string.Empty, layout.ShownText);
        Assert.AreEqual(0, layout.LineIndexOf(5));
        Assert.AreEqual(0f, layout.XOf(5));
        Assert.AreEqual(0, layout.IndexAt(50, 50, roundToNearest: true));
        Assert.IsEmpty(layout.GetRangeParts(0, 5));
    }

    [TestMethod]
    public void EmptyText_IsOneEmptyLine()
    {
        var layout = LayOut(string.Empty, 100, TextLayoutMode.WrapExact);

        Assert.AreEqual(new TextLayoutLine(0, 0, 0f, TextLineEnding.None), layout.Lines[0]);
        Assert.AreEqual(1, layout.LineCount);
        Assert.IsTrue(layout.Segments.IsEmpty);
    }

    [TestMethod]
    public void AStyleChange_IsNotAPlaceToBreak()
    {
        var text = FormattedText.Parse("is un[b]believ[/b]able");

        Assert.AreEqual("is\nunbelievable", LayOut(text, 120, TextLayoutMode.WrapExact).ShownText);
    }

    [TestMethod]
    public void Segments_AreOnePerStyleOnEachLine_PlacedOneAfterAnother()
    {
        var layout = LayOut(FormattedText.Parse("ab [b]cd\nef[/b]g"), 1000, TextLayoutMode.WrapExact);

        CollectionAssert.AreEqual(
            new TextLayoutSegment[]
            {
                new(0, "ab ", TextStyle.Plain, 0f, 30f),
                new(0, "cd", Bold, 30f, 20f),
                new(1, "ef", Bold, 0f, 20f),
                new(1, "g", TextStyle.Plain, 20f, 10f),
            },
            layout.Segments.ToArray());
        Assert.AreEqual("ab cd\nefg", layout.ShownText);
    }

    [TestMethod]
    public void AnEnding_TakesTheStyleOfTheCharacterBeforeIt()
    {
        var hyphenated = LayOut(FormattedText.Parse("ABC[b]DEFGHIJ[/b]"), 90, TextLayoutMode.WrapHyphenated).Segments;
        Assert.AreEqual(new TextLayoutSegment(0, "DEFG-", Bold, 30f, 50f), hyphenated[1]);

        var cut = LayOut(FormattedText.Parse("a[b]bcdefgh[/b]"), 60, TextLayoutMode.SingleLineEllipsis).Segments;
        Assert.AreEqual(new TextLayoutSegment(0, "bc...", Bold, 10f, 50f), cut[1]);
    }

    [TestMethod]
    public void TheBaseStyle_IsMeasured_AndSurroundsTheTextsOwnStyles()
    {
        var measurer = new FixedWidthTextMeasurer(10, extraWidthPerBoldCharacter: 2);

        var layout = TextLayout.Create(FormattedText.Parse("ab[i]cd[/i]"), measurer, LineHeight, 47, TextLayoutMode.WrapExact, Bold);

        Assert.AreEqual("abc\nd", layout.ShownText);
        Assert.AreEqual(36f, layout.Width);
        Assert.AreEqual(Bold, layout.Segments[0].Style);
        Assert.AreEqual(Italic.Within(Bold), layout.Segments[1].Style);
        Assert.AreEqual(24f, layout.XOf(2));
    }

    [TestMethod]
    public void AnEnding_IsMeasuredInItsOwnStyle()
    {
        var measurer = new FixedWidthTextMeasurer(10, extraWidthPerBoldCharacter: 10);

        var layout = TextLayout.Create(FormattedText.Parse("ab[b]cdef[/b]"), measurer, LineHeight, 90, TextLayoutMode.SingleLineEllipsis);

        Assert.AreEqual("ab...", layout.ShownText);
        Assert.AreEqual(50f, layout.Width);
    }

    /// <summary>Slanted text needs room to lean where it ends a line, and only there.</summary>
    [TestMethod]
    [DataRow("ab[i]cd[/i]", 43, "abcd", 40, 43)]
    [DataRow("ab[i]cd[/i]", 42, "abc\nd", 30, 33)]
    [DataRow("[i]ab[/i]cd", 40, "abcd", 40, 40)]
    [DataRow("a [i]b[/i]", 32, "a\nb", 10, 13)]
    [DataRow("[i]a[/i]\nbcd", 99, "a\nbcd", 30, 30)]
    [DataRow("ab[i]  [/i]cd", 40, "ab \ncd", 30, 30)]
    [DataRow("ab[i] [/i]", 30, "ab ", 30, 30)]
    public void AnOverhang_TakesRoomAtTheEndOfALine_ButAddsNothingToItsWidth(string markup, int maximumWidth, string expectedText, int expectedWidth, int expectedDrawnWidth)
    {
        var measurer = new FixedWidthTextMeasurer(10, italicOverhang: 3);

        var layout = TextLayout.Create(FormattedText.Parse(markup), measurer, LineHeight, maximumWidth, TextLayoutMode.WrapExact);

        Assert.AreEqual(expectedText, layout.ShownText);
        Assert.AreEqual((float)expectedWidth, layout.Width);
        Assert.AreEqual((float)expectedDrawnWidth, layout.DrawnWidth);
    }

    [TestMethod]
    [DataRow("abc   ", 30, 30)]
    [DataRow("ab[i]c   [/i]", 33, 33)]
    [DataRow("ab[i]c[/i]   ", 33, 33)]
    [DataRow("a  \nbc", 99, 20)]
    [DataRow("   ", 10, 0)]
    [DataRow("ab cd", 99, 50)]
    [DataRow("", 99, 0)]
    public void DrawnWidthWithoutTrailingSpaces_LeavesOutTheSpacesThatEndALine(string markup, int maximumWidth, int expectedWidth)
    {
        var measurer = new FixedWidthTextMeasurer(10, italicOverhang: 3);

        var layout = TextLayout.Create(FormattedText.Parse(markup), measurer, LineHeight, maximumWidth, TextLayoutMode.WrapExact);

        Assert.AreEqual((float)expectedWidth, layout.DrawnWidthWithoutTrailingSpaces);
    }

    [TestMethod]
    [DataRow(43, "abcd")]
    [DataRow(42, "...")]
    [DataRow(53, "abcd")]
    public void ASingleLine_IsCutWhenItsOverhangDoesNotFit(int maximumWidth, string expectedText)
    {
        var measurer = new FixedWidthTextMeasurer(10, italicOverhang: 3);

        var layout = TextLayout.Create(FormattedText.Parse("[i]abcd[/i]"), measurer, LineHeight, maximumWidth, TextLayoutMode.SingleLineEllipsis);

        Assert.AreEqual(expectedText, layout.ShownText);
    }

    [TestMethod]
    public void WhereTwoLinesMeet_TheIndexIsOnTheFirst()
    {
        var layout = LayOut("abcdef", 30, TextLayoutMode.WrapExact);

        Assert.AreEqual("abc\ndef", layout.ShownText);
        Assert.AreEqual(0, layout.LineIndexOf(3));
        Assert.AreEqual(30f, layout.XOf(3));
        Assert.AreEqual(1, layout.LineIndexOf(4));
    }

    [TestMethod]
    public void AroundALineBreak_EachSideIsOnItsOwnLine()
    {
        var layout = LayOut("ab\n\ncd", 1000, TextLayoutMode.WrapExact);

        CollectionAssert.AreEqual(new[] { 0, 0, 0, 1, 2, 2, 2 }, Enumerable.Range(0, 7).Select(layout.LineIndexOf).ToArray());
    }

    [TestMethod]
    [DataRow(14, -50, false, 1)]
    [DataRow(16, 0, false, 1)]
    [DataRow(16, 0, true, 2)]
    [DataRow(14, 0, true, 1)]
    [DataRow(-50, 25, true, 4)]
    [DataRow(500, 25, true, 6)]
    [DataRow(14, 900, true, 5)]
    public void IndexAt_IsOnTheNearestLine_AndWithinIt(int x, int y, bool roundToNearest, int expectedIndex)
    {
        Assert.AreEqual(expectedIndex, LayOut("abc de", 30, TextLayoutMode.WrapExact).IndexAt(x, y, roundToNearest));
    }

    [TestMethod]
    public void GetRangeParts_IsOnePartForEachLineThatShowsAny()
    {
        var layout = LayOut("abc\n\ndef ghi", 30, TextLayoutMode.WrapExact);

        CollectionAssert.AreEqual(
            new TextLayoutRangePart[] { new(0, 10f, 30f), new(2, 0f, 30f), new(3, 0f, 10f) },
            layout.GetRangeParts(1, 10));
        Assert.IsEmpty(layout.GetRangeParts(3, 5));
        Assert.IsEmpty(layout.GetRangeParts(2, 2));
    }

    /// <summary>Random styled text at random widths: the lines hold every character but the separators between them, fit, and agree with the segments and the index queries.</summary>
    [TestMethod]
    [DataRow(TextLayoutMode.WrapHyphenated)]
    [DataRow(TextLayoutMode.WrapExact)]
    public void RandomText_AtRandomWidths_KeepsEveryRule(TextLayoutMode mode)
    {
        var random = new Random(20261201);
        var measurer = new FixedWidthTextMeasurer(10, extraWidthPerBoldCharacter: 3, italicOverhang: 4);
        string[] pieces = ["a", "bcd", "efghijklmnop", " ", "  ", "\n", "\r\n", Fire];
        TextStyle[] styles = [default, Bold, Italic];

        for (var run = 0; run < 500; run++)
        {
            var builder = new FormattedTextBuilder();
            for (var piece = random.Next(15); piece > 0; piece--)
            {
                builder.Append(pieces[random.Next(pieces.Length)], styles[random.Next(styles.Length)]);
            }

            var text = builder.Build();
            var maximumWidth = random.Next(0, 250);
            var layout = TextLayout.Create(text, measurer, LineHeight, maximumWidth, mode);
            var description = $"\"{text.Text.ReplaceLineEndings("|")}\" at {maximumWidth}";

            AssertLinesHoldEveryCharacter(text.Text, layout, description);
            AssertSegmentsMatchLines(layout, description);
            AssertLinesFit(text.Text, layout, maximumWidth, description);
            AssertIndexQueriesAgree(text.Text, layout, description);
        }
    }

    private static TextLayout LayOut(FormattedText text, float maximumWidth, TextLayoutMode mode) =>
        TextLayout.Create(text, new FixedWidthTextMeasurer(10), LineHeight, maximumWidth, mode);

    private static void AssertWholeCharacters(ReadOnlySpan<char> text)
    {
        if (!text.IsEmpty && (char.IsLowSurrogate(text[0]) || char.IsHighSurrogate(text[^1])))
        {
            throw new AssertFailedException($"Half a surrogate pair at an end of \"{text}\".");
        }
    }

    private static void AssertLinesHoldEveryCharacter(string text, TextLayout layout, string description)
    {
        Assert.AreEqual(0, layout.Lines[0].Start, description);
        var position = 0;
        foreach (var line in layout.Lines)
        {
            Assert.IsTrue(text[position..line.Start] is "" or " " or "\n" or "\r\n", description);
            position = line.End;
        }

        Assert.IsTrue(text[position..] is "" or "\r", description);
    }

    private static void AssertSegmentsMatchLines(TextLayout layout, string description)
    {
        var segmentIndex = 0;
        var segments = layout.Segments;
        for (var lineIndex = 0; lineIndex < layout.LineCount; lineIndex++)
        {
            var line = layout.Lines[lineIndex];
            var x = 0f;
            var lineText = string.Empty;
            while (segmentIndex < segments.Length && segments[segmentIndex].LineIndex == lineIndex)
            {
                Assert.AreEqual(x, segments[segmentIndex].X, description);
                x += segments[segmentIndex].Width;
                lineText += segments[segmentIndex].Text;
                segmentIndex++;
            }

            Assert.AreEqual(line.Width, x, description);
            Assert.AreEqual(layout.Text.Text.Substring(line.Start, line.Length) + (line.Ending == TextLineEnding.Hyphen ? "-" : ""), lineText, description);
        }

        Assert.AreEqual(segments.Length, segmentIndex, description);
    }

    private static void AssertLinesFit(string text, TextLayout layout, float maximumWidth, string description)
    {
        foreach (var line in layout.Lines)
        {
            var shown = text.Substring(line.Start, line.Length);
            var isOneCharacter = line.Length == 1 || shown == Fire;
            var endsParagraph = line.End == text.Length || text[line.End] is '\n' or '\r';
            var isFullOfTrailingSpaces = endsParagraph && shown.EndsWith(' ');
            Assert.IsTrue(line.Width + line.Overhang <= maximumWidth || isOneCharacter || isFullOfTrailingSpaces, description);
        }
    }

    private static void AssertIndexQueriesAgree(string text, TextLayout layout, string description)
    {
        for (var lineIndex = 0; lineIndex < layout.LineCount; lineIndex++)
        {
            var line = layout.Lines[lineIndex];
            for (var index = line.Start; index <= line.End; index++)
            {
                var isInsidePair = index > 0 && index < text.Length && char.IsLowSurrogate(text[index]);
                if (isInsidePair || layout.LineIndexOf(index) != lineIndex)
                {
                    continue;
                }

                var y = (lineIndex + 0.5f) * LineHeight;
                Assert.AreEqual(index, layout.IndexAt(layout.XOf(index), y, roundToNearest: true), description);
                Assert.AreEqual(index, layout.IndexAt(layout.XOf(index), y, roundToNearest: false), description);
            }
        }
    }
}
