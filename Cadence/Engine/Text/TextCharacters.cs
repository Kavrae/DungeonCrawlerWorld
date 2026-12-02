using System.Globalization;

namespace Engine.Text;

/// <summary>Finds whole characters as a reader sees them: an emoji made of several chars, or a letter and its accent, is one.</summary>
/// <remarks>
/// These are Unicode's grapheme clusters, so a "\r\n" is one too. Where a character starts can depend on everything before
/// it (flags are pairs), so every text given here starts where a character does. Between two Latin letters nothing
/// before them matters, and finding that costs nothing.
/// </remarks>
public static class TextCharacters
{
    /// <summary>Where the first char that can join another is: the combining accents.</summary>
    private const char FirstJoiningChar = '̀';

    /// <summary>The start of the character index is inside, or index itself between two characters.</summary>
    public static int StartOf(ReadOnlySpan<char> text, int index)
    {
        if (IsPlainlyBetweenCharacters(text, index))
        {
            return index;
        }

        var start = 0;
        while (start < index)
        {
            var end = Next(text, start);
            if (end > index)
            {
                return start;
            }

            start = end;
        }

        return index;
    }

    /// <summary>The end of the character index is inside, or index itself between two characters.</summary>
    public static int EndOf(ReadOnlySpan<char> text, int index)
    {
        var start = StartOf(text, index);
        return start == index ? index : Next(text, start);
    }

    /// <summary>The index after the character that starts at index; index itself at the end of the text.</summary>
    public static int Next(ReadOnlySpan<char> text, int index) =>
        IsPlainlyBetweenCharacters(text, index + 1) ? System.Math.Min(index + 1, text.Length) : index + StringInfo.GetNextTextElementLength(text[index..]);

    /// <summary>The start of the character before index; 0 at the start of the text.</summary>
    public static int Previous(ReadOnlySpan<char> text, int index) => index == 0 ? 0 : StartOf(text, index - 1);

    public static int Count(ReadOnlySpan<char> text)
    {
        var count = 0;
        for (var index = 0; index < text.Length; index = Next(text, index))
        {
            count++;
        }

        return count;
    }

    /// <summary>The index after the first characterCount characters, or the end of a text with no more than that.</summary>
    public static int IndexAfter(ReadOnlySpan<char> text, int characterCount)
    {
        var index = 0;
        for (var passed = 0; passed < characterCount && index < text.Length; passed++)
        {
            index = Next(text, index);
        }

        return index;
    }

    /// <summary>Whether index is between two characters whatever comes before them: at an end of the text, or between two chars that can't join.</summary>
    private static bool IsPlainlyBetweenCharacters(ReadOnlySpan<char> text, int index) =>
        index <= 0 ||
        index >= text.Length ||
        (text[index] < FirstJoiningChar && text[index - 1] < FirstJoiningChar && !(text[index - 1] == '\r' && text[index] == '\n'));
}
