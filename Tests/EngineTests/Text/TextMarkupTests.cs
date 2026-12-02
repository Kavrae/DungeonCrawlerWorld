using Engine.Text;
using System.Globalization;

namespace Tests.EngineTests.Text;

[TestClass]
public sealed class TextMarkupTests
{
    private static readonly TextStyle Bold = new(TextEmphasis.Bold);
    private static readonly TextStyle Italic = new(TextEmphasis.Italic);
    private static readonly TextStyle BoldItalic = new(TextEmphasis.Bold | TextEmphasis.Italic);

    [TestMethod]
    [DataRow("b", TextEmphasis.Bold)]
    [DataRow("i", TextEmphasis.Italic)]
    [DataRow("u", TextEmphasis.Underline)]
    [DataRow("s", TextEmphasis.Strikethrough)]
    public void EachEmphasisTag_StylesWhatItSurrounds(string tagName, TextEmphasis emphasis)
    {
        var text = ParseWithoutProblems($"a[{tagName}]bc[/{tagName}]d");

        Assert.AreEqual("abcd", text.Text);
        AssertRanges(text, new TextStyleRange(1, 2, new TextStyle(emphasis)));
    }

    [TestMethod]
    public void TextWithNoBracket_IsTheSameString()
    {
        const string markup = "12 / 30 < 50%]";

        Assert.AreSame(markup, ParseWithoutProblems(markup).Text);
    }

    [TestMethod]
    public void NestedTags_Combine()
    {
        var text = ParseWithoutProblems("[b]a[i]b[/i]c[/b]d");

        Assert.AreEqual("abcd", text.Text);
        AssertRanges(text, new(0, 1, Bold), new(1, 1, BoldItalic), new(2, 1, Bold));
    }

    [TestMethod]
    public void ATagInsideItself_LastsUntilTheOuterOneCloses()
    {
        AssertRanges(ParseWithoutProblems("[b]a[b]b[/b]c[/b]d"), new TextStyleRange(0, 3, Bold));
    }

    [TestMethod]
    public void NeighbouringTagsOfOneStyle_BecomeOneRange()
    {
        AssertRanges(ParseWithoutProblems("[b]a[/b][b]b[/b]"), new TextStyleRange(0, 2, Bold));
        AssertRanges(ParseWithoutProblems("[b][i]a[/i][/b][i][b]b[/b][/i]"), new TextStyleRange(0, 2, BoldItalic));
    }

    [TestMethod]
    public void EmptyTags_LeaveNothing()
    {
        Assert.AreEqual((FormattedText)"ab", ParseWithoutProblems("a[b][/b][color=Fire][/color]b"));
        Assert.AreEqual(FormattedText.Empty, ParseWithoutProblems("[b][/b]"));
    }

    [TestMethod]
    public void AnInnerColor_ReplacesTheOuterOneUntilItCloses()
    {
        var text = ParseWithoutProblems("[color=Fire]a[color=Ice][b]b[/b][/color]c[/color]");
        var fire = new TextStyle(TextEmphasis.None, TextColorReference.FromName("Fire"));

        AssertRanges(text, new(0, 1, fire), new(1, 1, new TextStyle(TextEmphasis.Bold, TextColorReference.FromName("Ice"))), new(2, 1, fire));
    }

    /// <summary>Red is the lowest byte, as in a packed content colour; with no alpha given, the colour is opaque.</summary>
    [TestMethod]
    [DataRow("#FF8800", 0xFF0088FFu)]
    [DataRow("#ff880040", 0x400088FFu)]
    [DataRow("#01020304", 0x04030201u)]
    public void AHexadecimalColor_IsPackedRedFirst(string written, uint expectedPackedRgba)
    {
        var text = ParseWithoutProblems($"[color={written}]x[/color]");

        Assert.AreEqual(TextColorReference.FromPackedRgba(expectedPackedRgba), text.StyleAt(0).Color);
    }

    [TestMethod]
    [DataRow("[[", "[")]
    [DataRow("[[b]", "[b]")]
    [DataRow("[[[[", "[[")]
    [DataRow("a]b", "a]b")]
    [DataRow("][[]", "][]")]
    public void ADoubledBracketIsOne_AndALoneClosingOneIsItself(string markup, string expectedText)
    {
        Assert.AreEqual((FormattedText)expectedText, ParseWithoutProblems(markup));
    }

    [TestMethod]
    public void AnEscapedBracketInsideATag_TakesItsStyle()
    {
        var text = ParseWithoutProblems("[b]a[[b]c[/b]");

        Assert.AreEqual("a[b]c", text.Text);
        AssertRanges(text, new TextStyleRange(0, 5, Bold));
    }

    [TestMethod]
    public void AThirdBracket_StartsATag()
    {
        var text = ParseWithoutProblems("[[[b]x[/b]");

        Assert.AreEqual("[x", text.Text);
        AssertRanges(text, new TextStyleRange(1, 1, Bold));
    }

    [TestMethod]
    public void ANewLine_DoesNotEndAStyle()
    {
        AssertRanges(ParseWithoutProblems("[b]a\nb[/b]"), new TextStyleRange(0, 3, Bold));
    }

    [TestMethod]
    [DataRow("a[blink]b", 1, "[blink] is not a tag")]
    [DataRow("a[B]b", 1, "[B] is not a tag")]
    [DataRow("a[b ]b", 1, "[b ] is not a tag")]
    [DataRow("a[b=1]b", 1, "[b=1] is not a tag")]
    [DataRow("a[]b", 1, "[] is not a tag")]
    [DataRow("a[/]b", 1, "[/] is not a tag")]
    [DataRow("a[/blink]b", 1, "[/blink] is not a tag")]
    [DataRow("a[/color=Fire]b", 1, "[/color=Fire] is not a tag")]
    [DataRow("a[colors=Fire]b", 1, "[colors=Fire] is not a tag")]
    [DataRow("a[color]b", 1, "\"\" is not a colour")]
    [DataRow("a[color=]b", 1, "\"\" is not a colour")]
    [DataRow("a[color=Light Blue]b", 1, "\"Light Blue\" is not a colour")]
    [DataRow("a[color=#FFF]b", 1, "\"#FFF\" is not a colour")]
    [DataRow("a[color=#GG0000]b", 1, "\"#GG0000\" is not a colour")]
    [DataRow("a[color=# FF000]b", 1, "\"# FF000\" is not a colour")]
    [DataRow("a[/b]b", 1, "[/b] closes nothing")]
    [DataRow("ab[", 2, "no \"]\"")]
    [DataRow("ab[b", 2, "no \"]\"")]
    public void AMistake_IsShownAsWritten_AndReportedWhereItIs(string markup, int expectedPosition, string expectedMessagePart)
    {
        var isCorrect = FormattedText.TryParse(markup, out var text, out var problems);

        Assert.IsFalse(isCorrect);
        Assert.AreEqual((FormattedText)markup, text);
        Assert.AreEqual(expectedPosition, problems.Single().Position);
        StringAssert.Contains(problems.Single().Message, expectedMessagePart);
        Assert.AreEqual(text, FormattedText.Parse(markup));
    }

    [TestMethod]
    public void ATagLeftOpen_RunsToTheEnd_AndIsReportedWhereItOpened()
    {
        var isCorrect = FormattedText.TryParse("a[b]b[i]c", out var text, out var problems);

        Assert.IsFalse(isCorrect);
        Assert.AreEqual("abc", text.Text);
        AssertRanges(text, new(1, 1, Bold), new(2, 1, BoldItalic));
        CollectionAssert.AreEqual(new[] { 1, 5 }, problems.Select(problem => problem.Position).ToArray());
        StringAssert.Contains(problems[0].Message, "[b] is never closed");
        StringAssert.Contains(problems[1].Message, "[i] is never closed");
    }

    [TestMethod]
    public void OverlappingTags_ShowTheWrongClosingTag_AndReportBothTagsInOrder()
    {
        FormattedText.TryParse("[b]a[i]b[/b]c[/i]d", out var text, out var problems);

        Assert.AreEqual("ab[/b]cd", text.Text);
        AssertRanges(text, new(0, 1, Bold), new(1, 6, BoldItalic), new(7, 1, Bold));
        CollectionAssert.AreEqual(new[] { 0, 8 }, problems.Select(problem => problem.Position).ToArray());
        StringAssert.Contains(problems[1].Message, "[i] is still open");
    }

    [TestMethod]
    public void AnUnfinishedTag_DoesNotHideTheTagAfterIt()
    {
        FormattedText.TryParse("[b [i]x[/i]", out var text, out var problems);

        Assert.AreEqual("[b x", text.Text);
        AssertRanges(text, new TextStyleRange(3, 1, Italic));
        Assert.AreEqual(0, problems.Single().Position);
    }

    [TestMethod]
    [DataRow("[b]Bob")]
    [DataRow("Bob[/b]")]
    [DataRow("[[")]
    [DataRow("[")]
    [DataRow("color=Fire]")]
    public void Format_InsertsAStringExactlyAsItIs(string name)
    {
        var text = FormattedText.Format($"Killed by [b]{name}[/b]!");

        Assert.AreEqual($"Killed by {name}!", text.Text);
        AssertRanges(text, new TextStyleRange(10, name.Length, Bold));
    }

    [TestMethod]
    public void Format_InsertsAFormattedTextInsideTheFormattingAroundIt()
    {
        var name = new FormattedTextBuilder().Append("[b]").Append("Bob", Italic).Build();

        var text = FormattedText.Format($"a[b]{name}[/b]{name}");

        Assert.AreEqual("a[b]Bob[b]Bob", text.Text);
        AssertRanges(text, new(1, 3, Bold), new(4, 3, BoldItalic), new(10, 3, Italic));
    }

    [TestMethod]
    public void Format_KeepsANullableFormattedTextsFormatting()
    {
        FormattedText? present = FormattedText.Parse("[i]x[/i]");
        FormattedText? absent = null;

        var text = FormattedText.Format($"{present}{absent}");

        Assert.AreEqual(present.Value, text);
    }

    /// <summary>A value can't become part of a tag: neither a whole tag nor the "[" or "]" around one is read across it.</summary>
    [TestMethod]
    public void Format_ATagSplitByAValue_IsShownAsWritten()
    {
        var value = "b";

        Assert.AreEqual((FormattedText)"[b]x", FormattedText.Format($"[{value}]x"));
        Assert.AreEqual((FormattedText)"[color=b]x", FormattedText.Format($"[color={value}]x"));
    }

    [TestMethod]
    public void Format_FormatsOtherValuesAsAnyInterpolatedStringDoes()
    {
        string? absentName = null;
        int? absentCount = null;
        var amount = 1234.5f;

        var text = FormattedText.Format($"[b]{amount:N1}[/b]|{7}|{TextEmphasis.Bold}|{absentName}|{absentCount}|{{}}");

        Assert.AreEqual($"{amount.ToString("N1", CultureInfo.CurrentCulture)}|7|Bold|||{{}}", text.Text);
    }

    [TestMethod]
    public void TryParse_AColourNameThatIsntKnown_IsAMistake_ThoughItsTagIsRead()
    {
        var knownColorNames = new HashSet<string> { "Frost", "Fire" };

        Assert.IsTrue(FormattedText.TryParse("[color=Fire]a[/color][color=#102030]b[/color]", out _, out _, knownColorNames));
        Assert.IsTrue(FormattedText.TryParse("[color=Fier]a[/color]", out _, out _));
        Assert.IsFalse(FormattedText.TryParse("ab[color=fire]c[/color]", out var text, out var problems, knownColorNames));

        Assert.HasCount(1, problems);
        Assert.AreEqual(2, problems[0].Position);
        StringAssert.Contains(problems[0].Message, "\"fire\"");
        StringAssert.Contains(problems[0].Message, "Fire, Frost");
        Assert.AreEqual("abc", text.Text);
        Assert.AreEqual(TextColorReference.FromName("fire"), text.StyleAt(2).Color);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("plain")]
    [DataRow("[b]Bob[/b]")]
    [DataRow("[[ ] [")]
    public void EscapeMarkup_ShowsTheTextAsItIs(string text)
    {
        Assert.AreEqual((FormattedText)text, ParseWithoutProblems(FormattedText.EscapeMarkup(text)));
    }

    [TestMethod]
    [DataRow("a[x]", 1, "character 2: Wrong.")]
    [DataRow("a\nbc[x]", 4, "line 2, character 3: Wrong.")]
    [DataRow("[x]\n", 0, "line 1, character 1: Wrong.")]
    public void AProblem_SaysWhereItIs(string markup, int position, string expected)
    {
        Assert.AreEqual(expected, new TextMarkupProblem(position, "Wrong.").DescribeIn(markup));
    }

    private static FormattedText ParseWithoutProblems(string markup)
    {
        var isCorrect = FormattedText.TryParse(markup, out var text, out var problems);

        Assert.IsTrue(isCorrect, string.Join("; ", problems));
        Assert.AreEqual(0, problems.Count);
        Assert.AreEqual(text, FormattedText.Parse(markup));
        return text;
    }

    private static void AssertRanges(FormattedText text, params TextStyleRange[] expectedRanges) =>
        CollectionAssert.AreEqual(expectedRanges, text.StyleRanges.ToArray());
}
