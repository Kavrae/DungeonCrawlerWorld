using Engine.Text;

namespace Cadence.Tests.EngineTests.Text;

[TestClass]
public sealed class FormattedTextTests
{
    private static readonly TextStyle Bold = new(TextEmphasis.Bold);
    private static readonly TextStyle Italic = new(TextEmphasis.Italic);
    private static readonly TextStyle Fire = new(TextEmphasis.None, TextColorReference.FromName("Fire"));

    private static FormattedText PlainBoldItalicPlain =>
        new FormattedTextBuilder().Append("ab").Append("cd", Bold).Append("ef", Italic).Append("gh").Build();

    [TestMethod]
    public void Default_IsTheEmptyText()
    {
        FormattedText text = default;

        Assert.AreEqual(string.Empty, text.Text);
        Assert.IsTrue(text.IsEmpty);
        Assert.IsFalse(text.HasFormatting);
        Assert.AreEqual((FormattedText)string.Empty, text);
        Assert.AreEqual(((FormattedText)string.Empty).GetHashCode(), text.GetHashCode());
    }

    [TestMethod]
    public void AString_ConvertsAsItIs_NeverReadAsMarkup()
    {
        const string written = "[b]Bob[/b] [[";

        FormattedText text = written;

        Assert.AreSame(written, text.Text);
        Assert.IsFalse(text.HasFormatting);
    }

    [TestMethod]
    public void AMissingString_ConvertsToNoText_AndAnEmptyOneToTheEmptyText()
    {
        FormattedText? fromMissing = Maybe(null);
        FormattedText? fromEmpty = Maybe(string.Empty);
        FormattedText? fromWritten = Maybe("[b]Bob[/b]");
        FormattedText? fromCondition = fromMissing is null ? null : "text";

        Assert.IsNull(fromMissing);
        Assert.AreEqual(FormattedText.Empty, fromEmpty);
        Assert.AreEqual("[b]Bob[/b]", fromWritten?.Text);
        Assert.IsNull(fromCondition);

        static string? Maybe(string? text) => text;
    }

    [TestMethod]
    public void Join_KeepsEachTextsStyles_AndPutsAPlainSeparatorBetweenThem()
    {
        Assert.AreEqual(FormattedText.Parse("[b]a[/b], b, [i]c[/i]"), FormattedText.Join(", ", [FormattedText.Parse("[b]a[/b]"), "b", FormattedText.Parse("[i]c[/i]")]));
        Assert.AreEqual(FormattedText.Parse("[b]a[/b]"), FormattedText.Join(", ", [FormattedText.Parse("[b]a[/b]")]));
        Assert.AreEqual(FormattedText.Empty, FormattedText.Join(", ", []));
        Assert.AreEqual((FormattedText)", ", FormattedText.Join(", ", ["", ""]), "An empty text still has its place.");
    }

    [TestMethod]
    public void ConvertingAString_AllocatesNothing()
    {
        const string written = "12 damage";
        var totalLength = ConvertRepeatedly(written, 1);

        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        totalLength += ConvertRepeatedly(written, 1000);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;

        Assert.AreEqual(0, allocated);
        Assert.AreEqual(1001 * written.Length, totalLength);
    }

    [TestMethod]
    public void Builder_JoinsNeighboursInTheSameStyle_AndSkipsEmptyPieces()
    {
        var text = new FormattedTextBuilder()
            .Append("ab", Bold)
            .Append(string.Empty, Italic)
            .Append("cd", Bold)
            .Append("ef")
            .Append("gh", Bold)
            .Build();

        Assert.AreEqual("abcdefgh", text.Text);
        AssertRanges(text, new(0, 4, Bold), new(6, 2, Bold));
    }

    [TestMethod]
    public void Builder_PutsAnAppendedTextsStylesInsideTheSurroundingStyle()
    {
        var inner = new FormattedTextBuilder().Append("a").Append("b", Italic).Append("c", Fire).Build();
        var surroundingStyle = new TextStyle(TextEmphasis.Bold, TextColorReference.FromName("Ice"));

        var text = new FormattedTextBuilder().Append(inner, surroundingStyle).Build();

        AssertRanges(
            text,
            new(0, 1, surroundingStyle),
            new(1, 1, new TextStyle(TextEmphasis.Bold | TextEmphasis.Italic, TextColorReference.FromName("Ice"))),
            new(2, 1, new TextStyle(TextEmphasis.Bold, TextColorReference.FromName("Fire"))));
    }

    [TestMethod]
    public void Builder_AddedToAfterBuild_LeavesWhatItBuiltAlone()
    {
        var builder = new FormattedTextBuilder().Append("ab", Bold);
        var built = builder.Build();

        var builtLater = builder.Append("cd", Bold).Build();

        Assert.AreEqual("ab", built.Text);
        AssertRanges(built, new TextStyleRange(0, 2, Bold));
        AssertRanges(builtLater, new TextStyleRange(0, 4, Bold));
    }

    [TestMethod]
    public void Equality_ComparesTextAndStyles_HoweverEachWasMade()
    {
        var built = new FormattedTextBuilder().Append("12 ").Append("fi", Fire).Append("re", Fire).Build();
        var parsed = FormattedText.Parse("12 [color=Fire]fire[/color]");

        Assert.IsTrue(built == parsed);
        Assert.IsFalse(built != parsed);
        Assert.AreEqual(built.GetHashCode(), parsed.GetHashCode());
        Assert.AreNotEqual((FormattedText)"12 fire", built);
        Assert.AreNotEqual(built, FormattedText.Parse("13 [color=Fire]fire[/color]"));
    }

    [TestMethod]
    public void Equality_TextsThatDifferOnlyInColor_AreNotEqual()
    {
        Assert.AreNotEqual(FormattedText.Parse("[color=Fire]x[/color]"), FormattedText.Parse("[color=Ice]x[/color]"));
        Assert.AreNotEqual(FormattedText.Parse("[color=#FF0000]x[/color]"), FormattedText.Parse("[color=#FF000080]x[/color]"));
        Assert.AreEqual(FormattedText.Parse("[color=#FF0000]x[/color]"), FormattedText.Parse("[color=#ff0000FF]x[/color]"));
    }

    [TestMethod]
    public void StyleAt_IsTheCharactersOwnStyle()
    {
        var text = PlainBoldItalicPlain;

        TextStyle[] expectedStyles = [default, default, Bold, Bold, Italic, Italic, default, default];
        CollectionAssert.AreEqual(expectedStyles, StylesOf(text));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.StyleAt(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.StyleAt(text.Length));
    }

    [TestMethod]
    public void Slice_KeepsEachCharactersStyle()
    {
        var text = PlainBoldItalicPlain;

        Assert.AreEqual(text, text.Slice(0, text.Length));
        Assert.AreEqual(FormattedText.Empty, text.Slice(3, 0));
        Assert.AreEqual((FormattedText)"gh", text[6..]);

        var acrossStyles = text[1..5];
        Assert.AreEqual("bcde", acrossStyles.Text);
        AssertRanges(acrossStyles, new(1, 2, Bold), new(3, 1, Italic));
    }

    [TestMethod]
    [DataRow(-1, 1)]
    [DataRow(0, -1)]
    [DataRow(0, 9)]
    [DataRow(7, 2)]
    [DataRow(9, 0)]
    [DataRow(1, int.MaxValue)]
    public void APartOutsideTheText_IsRefused_WithFormattingOrWithout(int start, int length)
    {
        foreach (var text in new[] { PlainBoldItalicPlain, PlainBoldItalicPlain.Text })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.Slice(start, length));
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => text.ReplaceText(start, length, "x"));
        }
    }

    [TestMethod]
    [DataRow(0, 0, "Xabc")]
    [DataRow(1, 1, "aXc")]
    [DataRow(3, 0, "abcX")]
    public void ReplaceText_OfPlainText_StaysPlain(int start, int length, string expectedText)
    {
        Assert.AreEqual((FormattedText)expectedText, ((FormattedText)"abc").ReplaceText(start, length, "X"));
    }

    [TestMethod]
    [DataRow(0, 0, "X|ab|*cd|/ef|gh", DisplayName = "At the start")]
    [DataRow(1, 0, "aXb|*cd|/ef|gh", DisplayName = "Before every style")]
    [DataRow(2, 0, "abX|*cd|/ef|gh", DisplayName = "Where a style starts: the style before, none")]
    [DataRow(3, 0, "ab|*cXd|/ef|gh", DisplayName = "Inside a style")]
    [DataRow(4, 0, "ab|*cdX|/ef|gh", DisplayName = "Where two styles meet: the style before")]
    [DataRow(6, 0, "ab|*cd|/efX|gh", DisplayName = "Where a style ends: the style before")]
    [DataRow(8, 0, "ab|*cd|/ef|ghX", DisplayName = "At the end")]
    [DataRow(3, 2, "ab|*cX|/f|gh", DisplayName = "Across two styles")]
    [DataRow(2, 2, "abX|/ef|gh", DisplayName = "A whole style")]
    [DataRow(0, 8, "X", DisplayName = "Everything")]
    public void ReplaceText_TakesTheStyleBeforeIt_AndKeepsTheRest(int start, int length, string expectedPieces)
    {
        var replaced = PlainBoldItalicPlain.ReplaceText(start, length, "X");

        Assert.AreEqual(FromPieces(expectedPieces), replaced);
    }

    [TestMethod]
    public void ReplaceText_AtTheStartOfStyledText_HasNoStyle()
    {
        var replaced = new FormattedTextBuilder().Append("ab", Bold).Build().ReplaceText(0, 0, "X");

        AssertRanges(replaced, new TextStyleRange(1, 2, Bold));
    }

    [TestMethod]
    public void ReplaceText_RemovingWhatIsBetweenTwoRangesOfOneStyle_JoinsThem()
    {
        var text = new FormattedTextBuilder().Append("ab", Bold).Append("-").Append("cd", Bold).Build();

        var replaced = text.ReplaceText(2, 1, string.Empty);

        Assert.AreEqual("abcd", replaced.Text);
        AssertRanges(replaced, new TextStyleRange(0, 4, Bold));
    }

    [TestMethod]
    public void ReplaceText_NeverReadsWhatItInsertsAsMarkup()
    {
        var replaced = new FormattedTextBuilder().Append("ab", Bold).Build().ReplaceText(1, 0, "[/b]");

        Assert.AreEqual("a[/b]b", replaced.Text);
        AssertRanges(replaced, new TextStyleRange(0, 6, Bold));
    }

    /// <summary>Random edits and slices match the same ones made on a list holding a style per character, and the ranges keep their rules.</summary>
    [TestMethod]
    public void RandomEditsAndSlices_MatchAStylePerCharacter()
    {
        var random = new Random(20261201);
        TextStyle[] styles = [default, Bold, Italic, Fire];

        for (var run = 0; run < 100; run++)
        {
            var builder = new FormattedTextBuilder();
            var expectedCharacters = new List<(char Character, TextStyle Style)>();
            for (var piece = random.Next(6); piece > 0; piece--)
            {
                var pieceText = new string((char)('a' + piece), random.Next(4));
                var pieceStyle = styles[random.Next(styles.Length)];
                builder.Append(pieceText, pieceStyle);
                expectedCharacters.AddRange(pieceText.Select(character => (character, pieceStyle)));
            }

            var text = builder.Build();
            for (var edit = 0; edit < 20; edit++)
            {
                var start = random.Next(text.Length + 1);
                var length = random.Next(text.Length - start + 1);
                AssertMatches(expectedCharacters.GetRange(start, length), text.Slice(start, length));

                var insertedText = new string('X', random.Next(4));
                var insertedStyle = start == 0 ? default : expectedCharacters[start - 1].Style;
                expectedCharacters.RemoveRange(start, length);
                expectedCharacters.InsertRange(start, insertedText.Select(character => (character, insertedStyle)));
                text = text.ReplaceText(start, length, insertedText);
                AssertMatches(expectedCharacters, text);
            }
        }
    }

    [TestMethod]
    public void ColorNames_AreAsciiLettersAndDigits_StartingWithALetter()
    {
        Assert.AreEqual("Tier2", TextColorReference.FromName("Tier2").Name);
        foreach (var invalidName in new[] { "", "2Tier", "Light Blue", "Fire]", "#FFFFFF", "Énergie" })
        {
            Assert.ThrowsExactly<ArgumentException>(() => TextColorReference.FromName(invalidName), invalidName);
        }
    }

    [TestMethod]
    public void NoColor_IsNotTransparentBlack()
    {
        Assert.IsTrue(TextColorReference.None.IsNone);
        Assert.IsFalse(TextColorReference.FromPackedRgba(0).IsNone);
        Assert.AreNotEqual(TextColorReference.None, TextColorReference.FromPackedRgba(0));
    }

    private static int ConvertRepeatedly(string written, int count)
    {
        var totalLength = 0;
        for (var conversion = 0; conversion < count; conversion++)
        {
            FormattedText text = written;
            totalLength += text.Length;
        }

        return totalLength;
    }

    /// <summary>Pieces separated by "|": bold when they start with "*", italic when with "/".</summary>
    private static FormattedText FromPieces(string pieces)
    {
        var builder = new FormattedTextBuilder();
        foreach (var piece in pieces.Split('|'))
        {
            switch (piece[0])
            {
                case '*':
                    builder.Append(piece[1..], Bold);
                    break;
                case '/':
                    builder.Append(piece[1..], Italic);
                    break;
                default:
                    builder.Append(piece);
                    break;
            }
        }

        return builder.Build();
    }

    private static TextStyle[] StylesOf(FormattedText text) =>
        [.. Enumerable.Range(0, text.Length).Select(index => text.StyleAt(index))];

    private static void AssertRanges(FormattedText text, params TextStyleRange[] expectedRanges) =>
        CollectionAssert.AreEqual(expectedRanges, text.StyleRanges.ToArray());

    private static void AssertMatches(List<(char Character, TextStyle Style)> expectedCharacters, FormattedText text)
    {
        Assert.AreEqual(new string([.. expectedCharacters.Select(expected => expected.Character)]), text.Text);
        CollectionAssert.AreEqual(expectedCharacters.Select(expected => expected.Style).ToArray(), StylesOf(text));

        var previousRange = default(TextStyleRange);
        foreach (var styleRange in text.StyleRanges)
        {
            Assert.IsGreaterThan(0, styleRange.Length);
            Assert.IsFalse(styleRange.Style.IsPlain);
            Assert.IsGreaterThanOrEqualTo(previousRange.End, styleRange.Start);
            Assert.IsFalse(styleRange.Start == previousRange.End && styleRange.Style == previousRange.Style);
            previousRange = styleRange;
        }

        Assert.IsLessThanOrEqualTo(text.Length, previousRange.End);
        Assert.AreEqual(text.StyleRanges.Length > 0, text.HasFormatting);
    }
}
