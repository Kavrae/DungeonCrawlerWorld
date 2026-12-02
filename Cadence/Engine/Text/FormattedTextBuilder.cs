using System.Text;

namespace Engine.Text;

/// <summary>Builds a FormattedText from pieces whose styles are already known.</summary>
/// <remarks>Reads no markup: every piece is added exactly as it is. Neighbouring pieces in the same style become one range. It can go on being added to after Build.</remarks>
public sealed class FormattedTextBuilder
{
    private readonly StringBuilder _text = new();
    private readonly List<TextStyleRange> _styleRanges = [];

    public FormattedTextBuilder Append(string text) => AppendCharacters(text, TextStyle.Plain);

    public FormattedTextBuilder Append(string text, TextStyle style) => AppendCharacters(text, style);

    public FormattedTextBuilder Append(FormattedText text) => AppendPart(text, 0, text.Length, TextStyle.Plain);

    /// <summary>Adds text with its own styles inside surroundingStyle.</summary>
    public FormattedTextBuilder Append(FormattedText text, TextStyle surroundingStyle) => AppendPart(text, 0, text.Length, surroundingStyle);

    public FormattedText Build() => new(_text.ToString(), _styleRanges.Count == 0 ? null : [.. _styleRanges]);

    internal FormattedTextBuilder AppendCharacters(ReadOnlySpan<char> characters, TextStyle style)
    {
        if (characters.IsEmpty)
        {
            return this;
        }

        var start = _text.Length;
        _text.Append(characters);
        if (style.IsPlain)
        {
            return this;
        }

        if (_styleRanges.Count > 0 && _styleRanges[^1] is var lastStyleRange && lastStyleRange.End == start && lastStyleRange.Style == style)
        {
            _styleRanges[^1] = lastStyleRange with { Length = lastStyleRange.Length + characters.Length };
            return this;
        }

        _styleRanges.Add(new TextStyleRange(start, characters.Length, style));
        return this;
    }

    /// <summary>Adds the length characters of text from start, with their own styles inside surroundingStyle.</summary>
    internal FormattedTextBuilder AppendPart(FormattedText text, int start, int length, TextStyle surroundingStyle)
    {
        var characters = text.Text.AsSpan();
        var end = start + length;
        var appendedEnd = start;
        foreach (var styleRange in text.StyleRanges)
        {
            var styledStart = System.Math.Max(styleRange.Start, start);
            var styledEnd = System.Math.Min(styleRange.End, end);
            if (styledStart >= styledEnd)
            {
                continue;
            }

            AppendCharacters(characters[appendedEnd..styledStart], surroundingStyle);
            AppendCharacters(characters[styledStart..styledEnd], styleRange.Style.Within(surroundingStyle));
            appendedEnd = styledEnd;
        }

        return AppendCharacters(characters[appendedEnd..end], surroundingStyle);
    }
}
