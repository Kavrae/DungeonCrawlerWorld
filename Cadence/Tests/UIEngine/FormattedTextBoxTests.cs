using Engine.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.Fields;

namespace Cadence.Tests.UIEngine;

/// <summary>Editing formatted text and emoji, with keys, typing and clicks through a real UiInputController. The clipboard is each test's own, never the user's.</summary>
[TestClass]
[DoNotParallelize]
public sealed class FormattedTextBoxTests
{
    private const string Grin = "\U0001F600";
    private const string Heart = "❤️";
    private const string Thumb = "\U0001F44D\U0001F3FD";
    private const string Family = "\U0001F468‍\U0001F469‍\U0001F467";
    private const string AccentedLetter = "é";

    /// <summary>Three symbols joined into one character, as an emoji family is, but each in the tests' font, so it takes up room.</summary>
    private const string JoinedSymbols = "\u00A9\u200D\u00AE\u200D\u2122";

    private ControlTestHarness _harness = null!;
    private TextBox _textBox = null!;
    private string _clipboard = null!;

    [TestInitialize]
    public void Initialize()
    {
        _harness = new ControlTestHarness();
        _clipboard = "Untouched";
    }

    /// <summary>A focused box showing markup, with the caret at caretIndex.</summary>
    private void Show(string markup, int caretIndex = 0, bool multiline = false, float width = 400)
    {
        _textBox = _harness.Pool.CreateElement<TextBox>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 100), Size = new Vector2(width, 120), MaximumSize = ControlTestHarness.ScreenSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, CanUserScrollVertical = multiline },
            Text = new TextOptions { Multiline = multiline },
        });
        _textBox.Initialize();
        _textBox.ReadClipboard = () => _clipboard;
        _textBox.WriteClipboard = text => _clipboard = text;
        _textBox.HasClipboardText = () => _clipboard.Length > 0;
        _harness.Layers.Add(UiLayer.DynamicHud, _textBox);
        _harness.Input.FocusElement(_textBox);
        _textBox.SetTextShowingStart(FormattedText.Parse(markup));
        PressTimes(caretIndex, Keys.Right);
    }

    private void PressTimes(int times, params Keys[] keys)
    {
        for (var time = 0; time < times; time++)
        {
            _harness.Press(keys);
        }
    }

    private void AssertShows(string markup) => Assert.AreEqual(FormattedText.Parse(markup), _textBox.FormattedText);

    [TestMethod]
    [DataRow(0, "xab[b]cd[/b][i]ef[/i]gh", DisplayName = "At the start: no style")]
    [DataRow(1, "axb[b]cd[/b][i]ef[/i]gh", DisplayName = "In plain text: no style")]
    [DataRow(2, "abx[b]cd[/b][i]ef[/i]gh", DisplayName = "Before a style: the plain text before it")]
    [DataRow(3, "ab[b]cxd[/b][i]ef[/i]gh", DisplayName = "Inside a style: that style")]
    [DataRow(4, "ab[b]cdx[/b][i]ef[/i]gh", DisplayName = "Between two styles: the one before")]
    [DataRow(6, "ab[b]cd[/b][i]efx[/i]gh", DisplayName = "At the end of a style: that style")]
    [DataRow(8, "ab[b]cd[/b][i]ef[/i]ghx", DisplayName = "At the end: the last character's style")]
    public void TypedText_TakesTheStyleOfTheCharacterBeforeIt(int caretIndex, string expectedMarkup)
    {
        Show("ab[b]cd[/b][i]ef[/i]gh", caretIndex);

        _harness.Type("x");

        AssertShows(expectedMarkup);
    }

    [TestMethod]
    public void TextTypedAtTheStartOfAStyledText_HasNoStyle()
    {
        Show("[b]bold[/b]");

        _harness.Type("x");
        _harness.Type("y");

        AssertShows("xy[b]bold[/b]");
    }

    [TestMethod]
    public void DeletingAcrossStyles_ShortensThem_AndUndoAndRedoRestoreTextAndStyles()
    {
        const string before = "ab[b]cd[/b][i]ef[/i]gh";
        Show(before, caretIndex: 3);
        PressTimes(2, Keys.LeftShift, Keys.Right);

        _harness.Press(Keys.Delete);
        AssertShows("ab[b]c[/b][i]f[/i]gh");

        _harness.Press(Keys.LeftControl, Keys.Z);
        AssertShows(before);

        _harness.Press(Keys.LeftControl, Keys.Y);
        AssertShows("ab[b]c[/b][i]f[/i]gh");
    }

    [TestMethod]
    public void BackspaceAndDelete_TakeOneCharacterEach_AndUndoAsOneStep()
    {
        Show("ab[b]cd[/b]ef", caretIndex: 4);

        _harness.Press(Keys.Back);
        _harness.Press(Keys.Delete);
        AssertShows("ab[b]c[/b]f");

        _harness.Press(Keys.LeftControl, Keys.Z);
        AssertShows("ab[b]cd[/b]ef");
        Assert.IsFalse(_textBox.CanUndo);
    }

    [TestMethod]
    public void TypingOverASelection_TakesTheStyleOfTheCharacterBeforeIt_AsOneStep()
    {
        Show("ab[b]cd[/b]ef", caretIndex: 2);
        var changes = new List<string>();
        _textBox.TextChanged += changes.Add;
        PressTimes(2, Keys.LeftShift, Keys.Right);

        _harness.Type("x");

        AssertShows("abxef");
        CollectionAssert.AreEqual(new[] { "abxef" }, changes, "Replacing a selection is one change.");

        _harness.Press(Keys.LeftControl, Keys.Z);
        AssertShows("ab[b]cd[/b]ef");
    }

    /// <summary>Only the style changes, so there is something to undo but no new characters to report.</summary>
    [TestMethod]
    public void TypingTheSameCharacterOverAStyledOne_CanBeUndone()
    {
        Show("a[b]b[/b]", caretIndex: 1);
        var changes = new List<string>();
        _textBox.TextChanged += changes.Add;
        _harness.Press(Keys.LeftShift, Keys.Right);

        _harness.Type("b");
        AssertShows("ab");

        _harness.Press(Keys.LeftControl, Keys.Z);
        AssertShows("a[b]b[/b]");
        Assert.IsEmpty(changes);
    }

    [TestMethod]
    public void TagsTypedOrPasted_AreShownAsWritten_InTheStyleAroundThem()
    {
        const string tags = "[i]hi[/i]";
        var expected = new FormattedTextBuilder().Append("a").Append("b" + tags + tags, new TextStyle(TextEmphasis.Bold)).Append("c").Build();
        Show("a[b]b[/b]c", caretIndex: 2);

        _harness.Type(tags);
        _clipboard = tags;
        _harness.Press(Keys.LeftControl, Keys.V);

        Assert.AreEqual(expected, _textBox.FormattedText);
    }

    [TestMethod]
    public void ACopyAcrossStylesAndAWrappedLine_IsTheCharactersAlone()
    {
        const string text = "Some words, incomprehensibilities and unbelievable ones\nthen another line";
        Show("Some [b]words, incomprehens[/b]ibilities [i]and unbelievable ones\nthen[/i] another line", multiline: true, width: 70);
        Assert.IsGreaterThan(4, _textBox.TextLayout.LineCount);

        _harness.Press(Keys.LeftControl, Keys.A);
        _harness.Press(Keys.LeftControl, Keys.C);

        Assert.AreEqual(text, _clipboard);
    }

    [TestMethod]
    public void ACut_PutsTheCharactersAloneOnTheClipboard_AndUndoBringsTheStylesBack()
    {
        Show("ab[b]cd[/b][i]ef[/i]gh", caretIndex: 3);
        PressTimes(2, Keys.LeftShift, Keys.Right);

        _harness.Press(Keys.LeftControl, Keys.X);

        Assert.AreEqual("de", _clipboard);
        AssertShows("ab[b]c[/b][i]f[/i]gh");

        _harness.Press(Keys.LeftControl, Keys.Z);
        AssertShows("ab[b]cd[/b][i]ef[/i]gh");
    }

    [TestMethod]
    public void AMaskedBox_IgnoresFormatting_AndCopiesNothing()
    {
        Show("s[b]ecr[/b]et");
        _textBox.MaskCharacter = '*';
        _harness.Press(Keys.LeftControl, Keys.A);
        _harness.Press(Keys.LeftControl, Keys.C);

        Assert.AreEqual((FormattedText)"******", _textBox.TextLayout.Text);
        Assert.AreEqual((FormattedText)"******", _textBox.VisibleTextLayout.Text);
        Assert.AreEqual("Untouched", _clipboard);

        _harness.Press(Keys.End);
        _harness.Type("s");

        Assert.AreEqual((FormattedText)"*******", _textBox.TextLayout.Text);
        Assert.AreEqual("secrets", _textBox.OriginalText);
    }

    [TestMethod]
    public void ALongLine_ShowsThePartByTheCaret_WithItsFormatting()
    {
        Show("[i]A long start that cannot all be shown[/i], then [b]a bold end[/b]", width: 100);
        StringAssert.StartsWith(_textBox.VisibleTextLayout.Text.Text, "A long");
        Assert.AreEqual(TextEmphasis.Italic, _textBox.VisibleTextLayout.Text.StyleAt(0).Emphasis);

        _harness.Press(Keys.End);

        var shown = _textBox.VisibleTextLayout.Text;
        StringAssert.EndsWith(shown.Text, "bold end");
        Assert.AreEqual(TextEmphasis.Bold, shown.StyleAt(shown.Length - 1).Emphasis);
    }

    [TestMethod]
    public void AReadOnlyBox_ShowsFormattingAndCopiesIt_ButTakesNoEdits()
    {
        Show("a[b]b[/b]c");
        _textBox.IsReadOnly = true;
        _clipboard = "pasted";
        _harness.Press(Keys.LeftControl, Keys.V);
        _harness.Type("x");
        _harness.Press(Keys.Delete);
        AssertShows("a[b]b[/b]c");

        _harness.Press(Keys.LeftControl, Keys.A);
        _harness.Press(Keys.LeftControl, Keys.C);

        Assert.AreEqual("abc", _clipboard);
    }

    /// <summary>Each char arrives on its own, as FNA raises it, with nothing after it and then with text after it.</summary>
    [TestMethod]
    [DataRow(Grin)]
    [DataRow(Heart)]
    [DataRow(Thumb)]
    [DataRow(Family)]
    [DataRow(AccentedLetter)]
    public void ATypedEmoji_IsOneCharacter_ToEveryKey(string emoji)
    {
        Show(string.Empty);
        _harness.Type(emoji);
        _harness.Press(Keys.Home);
        _harness.Type("a" + emoji + "b");
        Assert.AreEqual("a" + emoji + "b" + emoji, _textBox.OriginalText);

        _harness.Press(Keys.Home);
        PressTimes(2, Keys.Right);
        _harness.Type("|");
        Assert.AreEqual("a" + emoji + "|b" + emoji, _textBox.OriginalText, "Right went over the whole of it.");

        PressTimes(2, Keys.Left);
        _harness.Type("|");
        Assert.AreEqual("a|" + emoji + "|b" + emoji, _textBox.OriginalText, "Left went back over the whole of it.");

        _harness.Press(Keys.Delete);
        Assert.AreEqual("a||b" + emoji, _textBox.OriginalText);

        _harness.Press(Keys.End);
        _harness.Press(Keys.Back);
        Assert.AreEqual("a||b", _textBox.OriginalText);

        _harness.Type(emoji);
        _harness.Press(Keys.LeftShift, Keys.Left);
        _harness.Press(Keys.LeftControl, Keys.C);
        Assert.AreEqual(emoji, _clipboard, "Shift+Left selected the whole of it.");
    }

    [TestMethod]
    public void AnEmojiTypedBeforeAnother_StaysWhole_AndTheCaretStaysBetweenThem()
    {
        Show(Grin);

        _harness.Type(Family);
        _harness.Type("|");

        Assert.AreEqual(Family + "|" + Grin, _textBox.OriginalText);
    }

    /// <summary>An accent joins the letter before it, and a letter typed before a lone accent takes the accent: the caret goes past both.</summary>
    [TestMethod]
    public void TextThatJoinsWhatIsBesideIt_LeavesTheCaretAfterBoth()
    {
        Show("́z");

        _harness.Type("e");
        _harness.Type("|");

        Assert.AreEqual("é|z", _textBox.OriginalText);
    }

    [TestMethod]
    public void HalfAnEmoji_WaitsForItsOtherHalf_AndIsDroppedWithoutIt()
    {
        Show(string.Empty);

        _harness.Type("a\uD83D");
        Assert.AreEqual("a", _textBox.OriginalText);

        _harness.Type("\uDE00b");
        Assert.AreEqual("a" + Grin + "b", _textBox.OriginalText);

        _harness.Type("\uD83D");
        _harness.Type("c\uDE00");
        Assert.AreEqual("a" + Grin + "bc", _textBox.OriginalText);
    }

    [TestMethod]
    [DataRow(false, DisplayName = "Never scrolled across")]
    [DataRow(true, DisplayName = "Can be scrolled across")]
    public void SpacesPastTheRightEdge_KeepTheCaretAndTheHighlightInTheBox(bool canScrollAcross)
    {
        Show("abc", multiline: true, width: 100);
        _textBox.CanUserScrollHorizontal = canScrollAcross;
        _harness.Press(Keys.LeftControl, Keys.End);
        var caretBeforeSpaces = _textBox.CaretRectangle;

        _harness.Type(new string(' ', 100));

        Assert.AreEqual(1, _textBox.TextLayout.LineCount);
        Assert.IsGreaterThan(_textBox.ContentSize.X, _textBox.TextLayout.Width, "Precondition: the spaces run past the edge.");
        Assert.AreEqual(0f, _textBox.MaxScrollOffset.X);
        Assert.IsGreaterThan(caretBeforeSpaces.X, _textBox.CaretRectangle.X);
        Assert.IsLessThanOrEqualTo(_textBox.ContentSize.X, _textBox.CaretRectangle.Right);

        _harness.Press(Keys.LeftControl, Keys.A);
        Assert.IsLessThanOrEqualTo(_textBox.ContentSize.X, _textBox.SelectionRectangles.Single().Right);

        _harness.Press(Keys.LeftControl, Keys.End);
        _harness.Press(Keys.LeftShift, Keys.Left);
        Assert.IsEmpty(_textBox.SelectionRectangles, "A space wholly past the edge has no highlight to show.");

        _harness.Press(Keys.LeftControl, Keys.End);
        _harness.Press(Keys.Back);
        Assert.AreEqual("abc" + new string(' ', 99), _textBox.OriginalText, "The caret is still where it was in the text.");
    }

    [TestMethod]
    public void HalfAnEmoji_WaitsOneUpdateOnly()
    {
        Show(string.Empty);

        _harness.Type("\uD83D");
        _harness.Frame();
        _harness.Type("\uDE00a");

        Assert.AreEqual("a", _textBox.OriginalText);
    }

    /// <summary>At every width, so the joined space is tried at each place on its line.</summary>
    [TestMethod]
    public void ASpaceJoinedToAnAccent_IsNotAPlaceToWrap_AndHomeStaysOnTheLine()
    {
        const string text = "aaaa b ́cc";
        var wrappedBetweenWordsCount = 0;
        for (var width = 30; width < 150; width++)
        {
            Initialize();
            Show(text, multiline: true, width: width);
            foreach (var line in _textBox.TextLayout.Lines)
            {
                Assert.AreEqual(line.Start, TextCharacters.StartOf(text, line.Start), $"At width {width}.");
            }

            if (_textBox.TextLayout.LineCount != 2 || _textBox.TextLayout.Lines[1].Start != 5)
            {
                continue;
            }

            wrappedBetweenWordsCount++;
            _harness.Press(Keys.LeftControl, Keys.End);
            _harness.Press(Keys.Home);
            _harness.Type("|");
            Assert.AreEqual("aaaa |b ́cc", _textBox.OriginalText, $"At width {width}.");
        }

        Assert.IsGreaterThan(0, wrappedBetweenWordsCount, "Precondition: some width wraps the text between its words.");
    }

    [TestMethod]
    public void AClickOnAJoinedCharacter_PutsTheCaretAtItsNearerEnd()
    {
        Show(JoinedSymbols + "end");
        var measurer = TestFonts.Shared.GetTextMeasurer(_textBox.ContentFont);
        var width = measurer.MeasureWidth(JoinedSymbols);
        var left = _textBox.ContentAbsolutePosition.X + WindowChrome.ControlTextInset;
        var middle = (int)(_textBox.ContentAbsolutePosition.Y + WindowChrome.ControlTextInset + _textBox.ContentFont.LineHeight / 2f);

        _harness.Click(new Point((int)(left + width * 0.4f), middle));
        _harness.Type("<");
        Assert.AreEqual("<" + JoinedSymbols + "end", _textBox.OriginalText);

        _harness.Press(Keys.Back);
        WaitOutTheDoubleClick();
        _harness.Click(new Point((int)(left + width * 0.6f), middle));
        _harness.Type(">");
        Assert.AreEqual(JoinedSymbols + ">end", _textBox.OriginalText);
    }

    private void WaitOutTheDoubleClick()
    {
        for (var frame = 0; frame < 60; frame++)
        {
            _harness.Frame();
        }
    }

    [TestMethod]
    public void TheMaximumLength_CountsAnEmojiAsOne_TypedOrPasted()
    {
        Show(string.Empty);
        _textBox.MaximumLength = 3;

        _harness.Type(Family + Thumb);
        _harness.Type(Heart + Grin);
        Assert.AreEqual(Family + Thumb + Heart, _textBox.OriginalText);

        _clipboard = "a" + Family + Grin + "b";
        _harness.Press(Keys.LeftControl, Keys.A);
        _harness.Press(Keys.LeftControl, Keys.V);
        Assert.AreEqual("a" + Family + Grin, _textBox.OriginalText, "The paste is cut between characters.");
    }

    [TestMethod]
    public void AtTheMaximumLength_AnAccentStillJoinsALetter()
    {
        Show(string.Empty);
        _textBox.MaximumLength = 1;

        _harness.Type("e");
        _harness.Type("́");
        _harness.Type("x");

        Assert.AreEqual(AccentedLetter, _textBox.OriginalText);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void RandomEdits_NeverSplitACharacter_AndUndoGoesBackToTheStart(bool multiline)
    {
        string[] characters = ["a", "b", " ", Grin, Heart, Thumb, Family, AccentedLetter, JoinedSymbols];
        Keys[][] keys =
        [
            [Keys.Left], [Keys.Right], [Keys.Back], [Keys.Delete], [Keys.Home], [Keys.End], [Keys.Up], [Keys.Down],
            [Keys.LeftControl, Keys.Left], [Keys.LeftControl, Keys.Right], [Keys.LeftControl, Keys.Back], [Keys.LeftControl, Keys.Delete],
            [Keys.LeftShift, Keys.Left], [Keys.LeftShift, Keys.Right], [Keys.LeftShift, Keys.Home], [Keys.LeftControl, Keys.X], [Keys.LeftControl, Keys.V],
        ];
        const string start = "a[b]b " + Family + "[/b]" + Heart + "[i] " + Thumb + "a[/i]" + AccentedLetter + JoinedSymbols;
        var random = new Random(20261201);
        for (var round = 0; round < 20; round++)
        {
            Initialize();
            Show(start, multiline: multiline, width: 60);
            _clipboard = Family + "a" + Heart;
            for (var step = 0; step < 60; step++)
            {
                if (random.Next(3) == 0)
                {
                    _harness.Type(string.Concat(Enumerable.Range(0, random.Next(1, 3)).Select(_ => characters[random.Next(characters.Length)])));
                }
                else if (random.Next(4) == 0)
                {
                    _harness.Click(new Point(_textBox.ContentRectangle.X + random.Next(50), _textBox.ContentRectangle.Y + random.Next(Math.Min(40, _textBox.ContentRectangle.Height))));
                }
                else
                {
                    _harness.Press(keys[random.Next(keys.Length)]);
                }

                AssertWhole(_textBox.OriginalText);
                AssertWhole(_clipboard);
                if (!multiline)
                {
                    AssertWhole(_textBox.VisibleTextLayout.Text.Text);
                }
            }

            while (_textBox.CanUndo)
            {
                _harness.Press(Keys.LeftControl, Keys.Z);
            }

            AssertShows(start);
        }

        void AssertWhole(string text)
        {
            for (var index = 0; index < text.Length; index = TextCharacters.Next(text, index))
            {
                CollectionAssert.Contains(characters, text[index..TextCharacters.Next(text, index)]);
            }
        }
    }

    [TestMethod]
    public void AChosenChoice_ShowsItsFormatting_ButItsValueAndFreeTextAreTheCharactersAlone()
    {
        _harness.Pool.RegisterFactory(() => new SearchableChoiceField(TestElementServices.For(_harness.Pool, TestFonts.Shared), _harness.Dropdowns));
        FormattedText[] choices = [FormattedText.Parse("un[b]believ[/b]able"), "Plain"];
        var field = _harness.AddRoot<SearchableChoiceField>(new Vector2(100, 100), new Vector2(200, 24), field => field.Configure(choices, 0, allowsFreeText: true));
        Assert.AreEqual(choices[0], field.FormattedText);
        Assert.AreEqual("unbelievable", field.CommittedText);

        _harness.Click(field);
        _harness.Press(Keys.LeftControl, Keys.Right);
        _harness.Type("x");
        field.RevertTypedText();
        Assert.AreEqual(choices[0], field.FormattedText, "The choice comes back with its formatting.");

        _harness.Press(Keys.Home);
        PressTimes(4, Keys.Right);
        _harness.Type("x");
        Assert.AreEqual(FormattedText.Parse("un[b]bexliev[/b]able"), field.FormattedText);

        field.CommitTypedText();
        Assert.AreEqual("unbexlievable", field.CommittedText);
        Assert.AreEqual((FormattedText)"unbexlievable", field.FormattedText, "Free text has no formatting.");
    }
}
