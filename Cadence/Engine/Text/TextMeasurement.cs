namespace Engine.Text;

/// <summary>Measures parts of a FormattedText, each character in its own style.</summary>
/// <remarks>
/// An index between the two halves of a surrogate pair (an emoji) is treated as the one before the pair, because a font
/// can't measure half of one. Finding an index goes further and never finds one inside a character (TextCharacters).
/// </remarks>
public static class TextMeasurement
{
    /// <summary>How wide the characters from start up to end are drawn, inside surroundingEmphasis.</summary>
    /// <exception cref="ArgumentOutOfRangeException">start or end is outside the text.</exception>
    public static float MeasureRange(ITextMeasurer textMeasurer, FormattedText text, int start, int end, TextEmphasis surroundingEmphasis = TextEmphasis.None)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(start, text.Length);
        ArgumentOutOfRangeException.ThrowIfNegative(end);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, text.Length);

        var characters = text.Text.AsSpan();
        var position = SurrogatePairStart(characters, start);
        var measuredEnd = SurrogatePairStart(characters, end);
        var width = 0f;
        while (position < measuredEnd)
        {
            var pieceEnd = StylePieceEnd(text, position, out var style);
            if (style.Icon is null)
            {
                pieceEnd = System.Math.Min(pieceEnd, measuredEnd);
                width += textMeasurer.MeasureWidth(characters[position..pieceEnd], style.Emphasis | surroundingEmphasis);
            }
            else if (pieceEnd <= measuredEnd)
            {
                width += textMeasurer.IconWidth;
            }

            position = pieceEnd;
        }

        return width;
    }

    /// <summary>The index from start to end that is targetX to the right of start, never inside a character; both must be where one starts or ends.</summary>
    /// <param name="roundToNearest">Picks the gap between characters nearest targetX; otherwise the last one not past it, which is the start of the character there.</param>
    public static int FindIndexAt(ITextMeasurer textMeasurer, FormattedText text, int start, int end, float targetX, bool roundToNearest, TextEmphasis surroundingEmphasis = TextEmphasis.None)
    {
        var characters = text.Text.AsSpan();
        var low = start;
        var high = end;
        while (low < high)
        {
            var middle = low + (high - low + 1) / 2;
            if (MeasureRange(textMeasurer, text, start, middle, surroundingEmphasis) > targetX)
            {
                high = middle - 1;
            }
            else
            {
                low = middle;
            }
        }

        var range = characters[start..end];
        var index = start + TextCharacters.StartOf(range, low - start);
        if (!roundToNearest || index >= end)
        {
            return index;
        }

        var nextIndex = start + TextCharacters.Next(range, index - start);
        var widthBefore = MeasureRange(textMeasurer, text, start, index, surroundingEmphasis);
        var widthAfter = MeasureRange(textMeasurer, text, start, nextIndex, surroundingEmphasis);
        return targetX - widthBefore > widthAfter - targetX ? nextIndex : index;
    }

    /// <summary>index, or the one before it when index is between the two halves of a surrogate pair.</summary>
    private static int SurrogatePairStart(ReadOnlySpan<char> characters, int index) =>
        IsInsideSurrogatePair(characters, index) ? index - 1 : index;

    /// <summary>Where the run of one style at index ends, never inside a surrogate pair; an icon is a run of its own, whatever is beside it.</summary>
    internal static int StylePieceEnd(FormattedText text, int index, out TextStyle style)
    {
        var pieceEnd = text.StyleEndAt(index, out style);
        if (IsInsideSurrogatePair(text.Text, pieceEnd))
        {
            pieceEnd++;
        }

        return style.Icon is null ? pieceEnd : index + TextCharacters.Next(text.Text.AsSpan(index, pieceEnd - index), 0);
    }

    private static bool IsInsideSurrogatePair(ReadOnlySpan<char> characters, int index) =>
        index > 0 && index < characters.Length && char.IsLowSurrogate(characters[index]) && char.IsHighSurrogate(characters[index - 1]);
}
