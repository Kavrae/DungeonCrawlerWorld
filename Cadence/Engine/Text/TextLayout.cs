using System.Text;

namespace Engine.Text;

/// <summary>Text arranged into lines that fit a width, and where each character is in them.</summary>
/// <remarks>
/// <para>
/// Immutable: keep one until its text, font, width or mode changes, and never make one per frame. Every index is one in
/// Text, whatever was added at a line's end to show it. X runs from a line's left and Y from the first line's top, and
/// every line is LineHeight tall.
/// </para>
/// <para>
/// A wrapped line ends at a space, which is then on neither line, or within a word that doesn't fit, but never inside a
/// character (TextCharacters): a space joined to what is beside it, such as an accent, is part of the word. A change of
/// style is never a place to break. Nor is anywhere between an icon (TextStyle.Icon) and the word after it, unless the
/// line has room for nothing else. "\n" (or "\r\n") always ends a line and is on neither line. The spaces at the end of
/// a paragraph stay on its last line, however full it is, so typing one never starts another line. A single line breaks
/// nowhere: a "\n" in it is measured and drawn as the font does.
/// </para>
/// </remarks>
public sealed class TextLayout
{
    private readonly ITextMeasurer _textMeasurer;
    private readonly TextStyle _baseStyle;
    private readonly TextLayoutLine[] _lines;
    private TextLayoutSegment[]? _segments;
    private string? _shownText;
    private float? _drawnWidthWithoutTrailingSpaces;

    private TextLayout(FormattedText text, ITextMeasurer textMeasurer, float lineHeight, TextStyle baseStyle, TextLayoutLine[] lines)
    {
        Text = text;
        LineHeight = lineHeight;
        _textMeasurer = textMeasurer;
        _baseStyle = baseStyle;
        _lines = lines;
        IsDecorated = HasDecoration(baseStyle);
        foreach (var styleRange in text.StyleRanges)
        {
            IsDecorated |= HasDecoration(styleRange.Style);
        }

        foreach (var line in lines)
        {
            Width = System.Math.Max(Width, line.Width);
            DrawnWidth = System.Math.Max(DrawnWidth, line.Width + line.Overhang);
        }
    }

    /// <summary>A layout with no lines, which takes no room: nothing is shown, rather than one empty line.</summary>
    public static TextLayout Blank { get; } = new(FormattedText.Empty, new BlankTextMeasurer(), 0f, TextStyle.Plain, []);

    public FormattedText Text { get; }

    public float LineHeight { get; }

    /// <summary>The width of the widest line.</summary>
    public float Width { get; }

    /// <summary>How much room across the text needs: Width, or more where slanted text ends a line and leans past it.</summary>
    public float DrawnWidth { get; }

    /// <summary>DrawnWidth, less the spaces that end a line, which draw nothing and can run past the width it was laid out in.</summary>
    /// <remarks>Measured the first time it is asked for.</remarks>
    public float DrawnWidthWithoutTrailingSpaces => _drawnWidthWithoutTrailingSpaces ??= MeasureDrawnWidthWithoutTrailingSpaces();

    public float Height => LineHeight * _lines.Length;

    public int LineCount => _lines.Length;

    public ReadOnlySpan<TextLayoutLine> Lines => _lines;

    /// <summary>Whether the end of the text isn't shown.</summary>
    public bool IsCut => _lines.Length > 0 && _lines[^1].Ending == TextLineEnding.Ellipsis;

    /// <summary>Whether any of the text is underlined or struck through.</summary>
    public bool IsDecorated { get; }

    /// <summary>What is drawn, in order, line by line; an empty line has none.</summary>
    /// <remarks>Made the first time it is asked for, so a layout that is only measured never pays for it.</remarks>
    public ReadOnlySpan<TextLayoutSegment> Segments => _segments ??= BuildSegments();

    /// <summary>Everything drawn, its lines separated by "\n".</summary>
    /// <remarks>Text.Text itself, not a copy, when all of it is drawn on one line in one style.</remarks>
    public string ShownText => _shownText ??= BuildShownText();

    /// <param name="maximumWidth">How wide a line may be, its overhang included. A wrapped line of one character can be wider, since every line shows at least one; so can a "..." alone, and the spaces that end a paragraph.</param>
    /// <param name="baseStyle">The style of whatever shows the text, which the text's own styles are inside.</param>
    public static TextLayout Create(FormattedText text, ITextMeasurer textMeasurer, float lineHeight, float maximumWidth, TextLayoutMode mode, TextStyle baseStyle = default)
    {
        var lineBreaker = new LineBreaker(text, textMeasurer, maximumWidth, baseStyle.Emphasis);
        switch (mode)
        {
            case TextLayoutMode.SingleLineEllipsis:
                lineBreaker.AddSingleLineWithEllipsis();
                break;
            case TextLayoutMode.WrapHyphenated:
                lineBreaker.AddWrappedLines(hyphenatesWords: true);
                break;
            case TextLayoutMode.WrapExact:
                lineBreaker.AddWrappedLines(hyphenatesWords: false);
                break;
            default:
                lineBreaker.AddLine(0, text.Length, TextLineEnding.None);
                break;
        }

        return new TextLayout(text, textMeasurer, lineHeight, baseStyle, [.. lineBreaker.Lines]);
    }

    /// <summary>The line index is on; where two lines meet at index with nothing between them, the first.</summary>
    /// <remarks>0 when there are no lines.</remarks>
    public int LineIndexOf(int index)
    {
        var low = 0;
        var high = System.Math.Max(0, _lines.Length - 1);
        while (low < high)
        {
            var middle = low + (high - low) / 2;
            if (_lines[middle].End < index)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }

    /// <summary>How far index is from the left of its line.</summary>
    public float XOf(int index)
    {
        if (_lines.Length == 0)
        {
            return 0f;
        }

        var line = _lines[LineIndexOf(index)];
        return MeasureRange(line.Start, System.Math.Clamp(index, line.Start, line.End));
    }

    /// <summary>The index at a point: on the nearest line, and within it, when the point is outside the text.</summary>
    /// <param name="roundToNearest">See TextMeasurement.FindIndexAt.</param>
    public int IndexAt(float x, float y, bool roundToNearest) =>
        _lines.Length == 0
            ? 0
            : IndexOnLine(System.Math.Clamp((int)(y / LineHeight), 0, _lines.Length - 1), x, roundToNearest);

    /// <summary>The index at x on one line, within it when x is outside the line.</summary>
    /// <param name="roundToNearest">See TextMeasurement.FindIndexAt.</param>
    public int IndexOnLine(int lineIndex, float x, bool roundToNearest)
    {
        var line = _lines[lineIndex];
        return TextMeasurement.FindIndexAt(_textMeasurer, Text, line.Start, line.End, x, roundToNearest, _baseStyle.Emphasis);
    }

    /// <summary>Where the characters from start up to end are: one part for each line that shows any.</summary>
    public List<TextLayoutRangePart> GetRangeParts(int start, int end)
    {
        var rangeParts = new List<TextLayoutRangePart>();
        for (var lineIndex = LineIndexOf(start); lineIndex < _lines.Length && _lines[lineIndex].Start < end; lineIndex++)
        {
            var line = _lines[lineIndex];
            var partStart = System.Math.Max(start, line.Start);
            var partEnd = System.Math.Min(end, line.End);
            if (partStart < partEnd)
            {
                rangeParts.Add(new TextLayoutRangePart(lineIndex, MeasureRange(line.Start, partStart), MeasureRange(line.Start, partEnd)));
            }
        }

        return rangeParts;
    }

    private float MeasureRange(int start, int end) => TextMeasurement.MeasureRange(_textMeasurer, Text, start, end, _baseStyle.Emphasis);

    private float MeasureDrawnWidthWithoutTrailingSpaces()
    {
        var widest = 0f;
        foreach (var line in _lines)
        {
            var lastDrawnEnd = line.Start + Text.Text.AsSpan(line.Start, line.Length).TrimEnd(' ').Length;
            if (line.Ending != TextLineEnding.None || lastDrawnEnd == line.End)
            {
                widest = System.Math.Max(widest, line.Width + line.Overhang);
            }
            else if (lastDrawnEnd > line.Start)
            {
                var lastDrawnStyle = Text.StyleAt(lastDrawnEnd - 1);
                var overhang = lastDrawnStyle.Icon is null ? _textMeasurer.MeasureOverhang(lastDrawnStyle.Emphasis | _baseStyle.Emphasis) : 0f;
                widest = System.Math.Max(widest, MeasureRange(line.Start, lastDrawnEnd) + overhang);
            }
        }

        return widest;
    }

    private TextLayoutSegment[] BuildSegments()
    {
        var segments = new List<TextLayoutSegment>(_lines.Length);
        for (var lineIndex = 0; lineIndex < _lines.Length; lineIndex++)
        {
            var line = _lines[lineIndex];
            var endingText = EndingText(line.Ending);
            if (line.Length == 0 && endingText.Length > 0)
            {
                segments.Add(new TextLayoutSegment(lineIndex, endingText, _baseStyle, 0f, line.Width));
                continue;
            }

            var x = 0f;
            var position = line.Start;
            while (position < line.End)
            {
                var pieceEnd = System.Math.Min(TextMeasurement.StylePieceEnd(Text, position, out var style), line.End);
                var segmentText = Text.Text.Substring(position, pieceEnd - position);
                var segmentStyle = style.Within(_baseStyle);
                if (segmentStyle.Icon is not null)
                {
                    segments.Add(new TextLayoutSegment(lineIndex, segmentText, segmentStyle, x, _textMeasurer.IconWidth));
                    x += _textMeasurer.IconWidth;
                    position = pieceEnd;
                    if (pieceEnd == line.End && endingText.Length > 0)
                    {
                        var endingStyle = segmentStyle with { Icon = null };
                        segments.Add(new TextLayoutSegment(lineIndex, endingText, endingStyle, x, _textMeasurer.MeasureWidth(endingText, endingStyle.Emphasis)));
                    }

                    continue;
                }

                if (pieceEnd == line.End)
                {
                    segmentText += endingText;
                }

                var segmentWidth = _textMeasurer.MeasureWidth(segmentText, segmentStyle.Emphasis);
                segments.Add(new TextLayoutSegment(lineIndex, segmentText, segmentStyle, x, segmentWidth));
                x += segmentWidth;
                position = pieceEnd;
            }
        }

        return [.. segments];
    }

    private string BuildShownText()
    {
        var segments = Segments;
        if (_lines.Length <= 1 && segments.Length <= 1)
        {
            return segments.IsEmpty ? string.Empty : segments[0].Text;
        }

        var shownText = new StringBuilder();
        var shownLineIndex = 0;
        foreach (var segment in segments)
        {
            shownText.Append('\n', segment.LineIndex - shownLineIndex).Append(segment.Text);
            shownLineIndex = segment.LineIndex;
        }

        return shownText.Append('\n', _lines.Length - 1 - shownLineIndex).ToString();
    }

    private static bool HasDecoration(TextStyle style) => (style.Emphasis & (TextEmphasis.Underline | TextEmphasis.Strikethrough)) != 0;

    private static string EndingText(TextLineEnding ending) => ending switch
    {
        TextLineEnding.Hyphen => "-",
        TextLineEnding.Ellipsis => "...",
        _ => string.Empty,
    };

    private sealed class BlankTextMeasurer : ITextMeasurer
    {
        public float MeasureWidth(ReadOnlySpan<char> text, TextEmphasis emphasis) => 0f;

        public float MeasureOverhang(TextEmphasis emphasis) => 0f;

        public float IconWidth => 0f;
    }

    /// <summary>Breaks one text into lines.</summary>
    private sealed class LineBreaker(FormattedText text, ITextMeasurer textMeasurer, float maximumWidth, TextEmphasis surroundingEmphasis)
    {
        /// <summary>A shorter word is never hyphenated.</summary>
        private const int MinimumHyphenatedWordLength = 6;

        /// <summary>The fewest characters a hyphenated word has on each side of its hyphen.</summary>
        private const int MinimumCharactersBesideHyphen = 3;

        private readonly string _characters = text.Text;

        /// <summary>maximumWidth, or nothing when it is negative, as a window being resized can briefly make it.</summary>
        private readonly float _wrapWidth = System.Math.Max(0f, maximumWidth);

        public List<TextLayoutLine> Lines { get; } = [];

        public void AddLine(int start, int end, TextLineEnding ending) =>
            Lines.Add(new TextLayoutLine(start, end - start, MeasureRange(start, end) + MeasureEnding(end, ending), ending, MeasureOverhang(start, end, ending)));

        public void AddSingleLineWithEllipsis()
        {
            if (maximumWidth <= 0 || MeasureRange(0, text.Length) + MeasureOverhang(0, text.Length, TextLineEnding.None) <= maximumWidth)
            {
                AddLine(0, text.Length, TextLineEnding.None);
                return;
            }

            AddLine(0, FindEndBeforeEnding(0, text.Length, maximumWidth, TextLineEnding.Ellipsis), TextLineEnding.Ellipsis);
        }

        public void AddWrappedLines(bool hyphenatesWords)
        {
            var paragraphStart = 0;
            while (true)
            {
                var newlineIndex = _characters.IndexOf('\n', paragraphStart);
                var paragraphEnd = newlineIndex < 0 ? _characters.Length : newlineIndex;
                if (paragraphEnd > paragraphStart && _characters[paragraphEnd - 1] == '\r')
                {
                    paragraphEnd--;
                }

                AddWrappedParagraph(paragraphStart, paragraphEnd, hyphenatesWords);
                if (newlineIndex < 0)
                {
                    return;
                }

                paragraphStart = newlineIndex + 1;
            }
        }

        private void AddWrappedParagraph(int paragraphStart, int paragraphEnd, bool hyphenatesWords)
        {
            var paragraph = _characters.AsSpan(paragraphStart, paragraphEnd - paragraphStart);
            var lastWordEnd = paragraphStart + TextCharacters.EndOf(paragraph, paragraph.TrimEnd(' ').Length);
            var lineStart = paragraphStart;
            var lineWidth = 0f;
            var wordStart = paragraphStart;
            while (wordStart < lastWordEnd)
            {
                var spaceIndex = FindSpaceBetweenWords(wordStart, lastWordEnd);
                var wordEnd = spaceIndex < 0 ? lastWordEnd : spaceIndex;
                var isFirstWordOnLine = wordStart == lineStart;
                var widthBeforeWord = isFirstWordOnLine ? 0f : lineWidth + MeasureRange(wordStart - 1, wordStart);
                var widthWithWord = widthBeforeWord + MeasureRange(wordStart, wordEnd);

                if (widthWithWord + MeasureOverhang(wordStart, wordEnd, TextLineEnding.None) > _wrapWidth)
                {
                    if (hyphenatesWords && TryFindHyphenatedBreak(wordStart, wordEnd, _wrapWidth - widthBeforeWord, out var hyphenatedBreak))
                    {
                        AddLine(lineStart, hyphenatedBreak, TextLineEnding.Hyphen);
                        lineStart = wordStart = hyphenatedBreak;
                        continue;
                    }

                    if (!isFirstWordOnLine)
                    {
                        AddLine(lineStart, wordStart - 1, TextLineEnding.None);
                        lineStart = wordStart;
                        continue;
                    }

                    var breakWithinWord = System.Math.Max(
                        wordStart + TextCharacters.Next(_characters.AsSpan(wordStart, wordEnd - wordStart), 0),
                        BeforeIconEndingAt(wordStart, FindEndBeforeEnding(wordStart, wordEnd, _wrapWidth, TextLineEnding.None)));
                    if (breakWithinWord < wordEnd)
                    {
                        AddLine(lineStart, breakWithinWord, TextLineEnding.None);
                        lineStart = wordStart = breakWithinWord;
                        continue;
                    }
                }

                lineWidth = widthWithWord;
                if (spaceIndex < 0)
                {
                    break;
                }

                wordStart = spaceIndex + 1;
            }

            AddLine(lineStart, paragraphEnd, TextLineEnding.None);
        }

        /// <summary>The first space from wordStart up to end that is a whole character and isn't the one between an icon and its word, or -1; wordStart must be where a character starts.</summary>
        private int FindSpaceBetweenWords(int wordStart, int end)
        {
            var characters = _characters.AsSpan(wordStart, end - wordStart);
            for (var index = 0; index < characters.Length; index++)
            {
                if (characters[index] == ' ' &&
                    TextCharacters.StartOf(characters, index) == index &&
                    TextCharacters.StartOf(characters, index + 1) == index + 1 &&
                    !IsIconBefore(wordStart + index))
                {
                    return wordStart + index;
                }
            }

            return -1;
        }

        private bool IsIconBefore(int index) => index > 0 && text.StyleAt(index - 1).Icon is not null;

        /// <summary>lineEnd, or where the icon before it starts when the line would end with one, or with one and its space, and something is before it.</summary>
        private int BeforeIconEndingAt(int lineStart, int lineEnd)
        {
            var iconEnd = lineEnd > lineStart && _characters[lineEnd - 1] == ' ' ? lineEnd - 1 : lineEnd;
            if (iconEnd <= lineStart || !IsIconBefore(iconEnd))
            {
                return lineEnd;
            }

            var iconStart = lineStart + TextCharacters.Previous(_characters.AsSpan(lineStart, iconEnd - lineStart), iconEnd - lineStart);
            return iconStart > lineStart ? iconStart : lineEnd;
        }

        /// <summary>Where the word's letters start: past its last icon and the space after that, if it has any.</summary>
        private int FindLettersStart(int wordStart, int wordEnd)
        {
            var lettersStart = wordStart;
            foreach (var styleRange in text.StyleRanges)
            {
                if (styleRange.Style.Icon is not null && styleRange.Start < wordEnd && styleRange.End > wordStart)
                {
                    lettersStart = System.Math.Min(styleRange.End, wordEnd);
                }
            }

            return lettersStart > wordStart && lettersStart < wordEnd && _characters[lettersStart] == ' ' ? lettersStart + 1 : lettersStart;
        }

        /// <summary>Finds the last place the word can be split so that its start and a hyphen fit in availableWidth.</summary>
        private bool TryFindHyphenatedBreak(int wordStart, int wordEnd, float availableWidth, out int hyphenatedBreak)
        {
            hyphenatedBreak = wordStart;
            var spaceWidth = textMeasurer.MeasureWidth(" ", surroundingEmphasis);
            var lettersStart = FindLettersStart(wordStart, wordEnd);
            if (wordEnd - lettersStart < MinimumHyphenatedWordLength || availableWidth < spaceWidth * (MinimumHyphenatedWordLength + 1))
            {
                return false;
            }

            var lastAllowedBreak = wordStart + TextCharacters.StartOf(_characters.AsSpan(wordStart, wordEnd - wordStart), wordEnd - wordStart - MinimumCharactersBesideHyphen);
            hyphenatedBreak = FindEndBeforeEnding(wordStart, lastAllowedBreak, availableWidth, TextLineEnding.Hyphen);
            return hyphenatedBreak >= lettersStart + MinimumCharactersBesideHyphen;
        }

        /// <summary>The last index from start to end where the characters from start, then ending, then any overhang, fit in availableWidth; start when none do.</summary>
        private int FindEndBeforeEnding(int start, int end, float availableWidth, TextLineEnding ending)
        {
            var index = TextMeasurement.FindIndexAt(textMeasurer, text, start, end, availableWidth, roundToNearest: false, surroundingEmphasis);
            while (index > start && MeasureRange(start, index) + MeasureEnding(index, ending) + MeasureOverhang(start, index, ending) > availableWidth)
            {
                index = start + TextCharacters.Previous(_characters.AsSpan(start, end - start), index - start);
            }

            return index;
        }

        private float MeasureRange(int start, int end) => TextMeasurement.MeasureRange(textMeasurer, text, start, end, surroundingEmphasis);

        /// <summary>How wide ending is in the style of the character before index, the last on its line.</summary>
        private float MeasureEnding(int index, TextLineEnding ending)
        {
            if (ending == TextLineEnding.None)
            {
                return 0f;
            }

            return textMeasurer.MeasureWidth(EndingText(ending), EmphasisBefore(index));
        }

        /// <summary>How far what is drawn last, of the characters from start up to end and then ending, can lean past its width; 0 when that is an icon or draws nothing, as a space does.</summary>
        private float MeasureOverhang(int start, int end, TextLineEnding ending)
        {
            var endsUpright = ending == TextLineEnding.None && (start == end || char.IsWhiteSpace(_characters[end - 1]) || IsIconBefore(end));
            return endsUpright ? 0f : textMeasurer.MeasureOverhang(EmphasisBefore(end));
        }

        /// <summary>The emphasis of the character before index, which a line's ending there takes too.</summary>
        private TextEmphasis EmphasisBefore(int index) =>
            index > 0 ? text.StyleAt(index - 1).Emphasis | surroundingEmphasis : surroundingEmphasis;
    }
}
