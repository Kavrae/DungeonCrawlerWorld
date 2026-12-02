using FontStashSharp;

namespace UIEngine.Fonts;

/// <summary>Loads a font family and hands out its fonts by size, wrapping FontStashSharp's dynamic glyph rasterization.</summary>
/// <remarks>Every face falls back to the regular one, then to the family's fallbacks, so a character missing from a bold file is drawn at regular weight rather than not at all.</remarks>
public sealed class FontService : IDisposable
{
    private readonly FontFamilyFiles _fontFamilyFiles;

    /// <summary>The fonts of each face that has a file, by that file's name.</summary>
    private readonly Dictionary<string, FontSystem> _fontSystemsByFileName = new(StringComparer.Ordinal);
    private readonly FontSystem _regularFontSystem;
    private readonly Dictionary<SpriteFontBase, FontStashTextMeasurer> _textMeasurersByFont = new(ReferenceEqualityComparer.Instance);

    /// <param name="fontsDirectory">
    /// Directory containing font files, relative to the exe's output directory (where the
    /// Content project's font files land as "Fonts"). Resolved against
    /// <see cref="AppContext.BaseDirectory"/> rather than the process's current working
    /// directory, since "dotnet run" sets the working directory to the project's source
    /// folder, not its build output.
    /// </param>
    public FontService(string fontsDirectory, FontFamilyFiles fontFamilyFiles)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fontsDirectory);

        _fontFamilyFiles = fontFamilyFiles;
        var resolvedFontsDirectory = Path.Combine(AppContext.BaseDirectory, fontsDirectory);
        string[] sharedFileNames = [fontFamilyFiles.Regular, .. fontFamilyFiles.Fallbacks];
        var sharedFontFiles = Array.ConvertAll(sharedFileNames, ReadFontFile);

        _regularFontSystem = CreateFontSystem(sharedFontFiles);
        _fontSystemsByFileName[fontFamilyFiles.Regular] = _regularFontSystem;
        foreach (var faceFileName in new[] { fontFamilyFiles.Bold, fontFamilyFiles.Italic, fontFamilyFiles.BoldItalic })
        {
            if (faceFileName is not null && !_fontSystemsByFileName.ContainsKey(faceFileName))
            {
                _fontSystemsByFileName[faceFileName] = CreateFontSystem([ReadFontFile(faceFileName), .. sharedFontFiles]);
            }
        }

        byte[] ReadFontFile(string fileName) => File.ReadAllBytes(Path.Combine(resolvedFontsDirectory, fileName));
    }

    /// <summary>The regular font at a size; its measurer's GetFace has its bold and italic faces.</summary>
    public SpriteFontBase GetFont(int fontSize) => _regularFontSystem.GetFont(fontSize);

    /// <summary>The one text measurer for font, made on first request and kept, so measuring never allocates one per call.</summary>
    public FontStashTextMeasurer GetTextMeasurer(SpriteFontBase font)
    {
        if (!_textMeasurersByFont.TryGetValue(font, out var textMeasurer))
        {
            textMeasurer = new FontStashTextMeasurer(font, CreateFace);
            _textMeasurersByFont[font] = textMeasurer;
        }

        return textMeasurer;
    }

    public void Dispose()
    {
        foreach (var fontSystem in _fontSystemsByFileName.Values)
        {
            fontSystem.Dispose();
        }
    }

    /// <summary>The face of regularFont's size that is bold, italic, both or neither.</summary>
    private TextFace CreateFace(SpriteFontBase regularFont, bool isBold, bool isItalic)
    {
        var (fileName, isBoldSynthesized, isItalicSynthesized) = _fontFamilyFiles.FaceFor(isBold, isItalic);
        return new TextFace(_fontSystemsByFileName[fileName].GetFont(regularFont.FontSize), isBoldSynthesized, isItalicSynthesized);
    }

    private static FontSystem CreateFontSystem(IEnumerable<byte[]> fontFiles)
    {
        var fontSystem = new FontSystem();
        foreach (var fontFile in fontFiles)
        {
            fontSystem.AddFont(fontFile);
        }

        return fontSystem;
    }
}
