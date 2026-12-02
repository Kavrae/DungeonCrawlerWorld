namespace Engine.Json;

/// <summary>Positions in a JSON string as it is written, quotes and escapes included.</summary>
public static class JsonStringText
{
    private const int UnicodeEscapeLength = 6;
    private const int ShortEscapeLength = 2;

    /// <summary>The index in stringText of the character at characterIndex of the string it stands for; its closing quote for the string's length.</summary>
    /// <param name="stringText">A valid JSON string with its quotes, as JsonElement.GetRawText gives it.</param>
    public static int IndexOfCharacter(ReadOnlySpan<char> stringText, int characterIndex)
    {
        var index = 1;
        for (var character = 0; character < characterIndex; character++)
        {
            index += LengthOfCharacterAt(stringText, index);
        }

        return index;
    }

    private static int LengthOfCharacterAt(ReadOnlySpan<char> stringText, int index)
    {
        if (stringText[index] != '\\')
        {
            return 1;
        }

        return stringText[index + 1] == 'u' ? UnicodeEscapeLength : ShortEscapeLength;
    }
}
