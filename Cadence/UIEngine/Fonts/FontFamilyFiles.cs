namespace UIEngine.Fonts;

/// <summary>The font files a FontService draws text with, named within its fonts directory.</summary>
/// <param name="Regular">Draws everything that isn't bold or italic, and what the other faces lack.</param>
/// <param name="Fallbacks">Tried in order for a character no face has.</param>
public sealed record FontFamilyFiles(string Regular, IReadOnlyList<string> Fallbacks)
{
    public string? Bold { get; init; }

    public string? Italic { get; init; }

    public string? BoldItalic { get; init; }

    /// <summary>The file a face is drawn from, and what is synthesized over it.</summary>
    /// <remarks>A face with no file of its own comes from the closest one that has: bold italic from the bold file slanted, else the italic file emboldened, else the regular one with both.</remarks>
    public (string FileName, bool IsBoldSynthesized, bool IsItalicSynthesized) FaceFor(bool isBold, bool isItalic)
    {
        if (isBold && isItalic && BoldItalic is not null)
        {
            return (BoldItalic, false, false);
        }

        if (isBold && Bold is not null)
        {
            return (Bold, false, isItalic);
        }

        if (isItalic && Italic is not null)
        {
            return (Italic, isBold, false);
        }

        return (Regular, isBold, isItalic);
    }
}
