using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using System.Text;

namespace UIEngine.Fonts;

/// <summary>One font at one size, with what is synthesized over it to make it bold or italic.</summary>
/// <remarks>From FontStashTextMeasurer.GetFace. Not thread-safe, like the font itself.</remarks>
public sealed class TextFace
{
    /// <summary>How far a synthesized italic leans: pixels across for each pixel up, about 14 degrees.</summary>
    /// <remarks>
    /// Exactly a quarter. Glyphs are point sampled, and at a quarter no pixel ever reads from exactly between two texels,
    /// where rounding would choose one or the other and make moving text shimmer.
    /// </remarks>
    public const float ItalicSlant = 0.25f;

    /// <summary>Letters reaching the font's highest ascender.</summary>
    private const string AscenderReference = "bdfhkl";

    private readonly StringBuilder _measuredText = new();
    private readonly Dictionary<int, float> _baselinesByFirstCharacter = [];

    internal TextFace(SpriteFontBase font, bool isBoldSynthesized, bool isItalicSynthesized)
    {
        Font = font;
        IsBoldSynthesized = isBoldSynthesized;
        IsItalicSynthesized = isItalicSynthesized;
        BaselineY = MeasureBaselineY(string.Empty);
        Overhang = isItalicSynthesized
            ? MathF.Ceiling((BaselineY - font.TextBounds(AscenderReference, Vector2.Zero, null, 0f, 0f).Y) * ItalicSlant)
            : 0f;
    }

    public SpriteFontBase Font { get; }

    /// <summary>Whether bold is a second copy of each glyph drawn a pixel to the right, with a pixel more between glyphs.</summary>
    public bool IsBoldSynthesized { get; }

    /// <summary>Whether italic is each glyph slanted about its baseline by ItalicSlant.</summary>
    public bool IsItalicSynthesized { get; }

    /// <summary>How far each glyph leans, or 0 when none is synthesized.</summary>
    public float Slant => IsItalicSynthesized ? ItalicSlant : 0f;

    /// <summary>What is added after each glyph, to make room for a synthesized bold's second copy.</summary>
    public float CharacterSpacing => IsBoldSynthesized ? 1f : 0f;

    /// <summary>How far a slanted ascender can lean past the width measured for it.</summary>
    public float Overhang { get; }

    /// <summary>How far down from where text in this font is drawn its baseline is.</summary>
    public float BaselineY { get; }

    public float MeasureWidth(ReadOnlySpan<char> text)
    {
        if (text.IsEmpty)
        {
            return 0f;
        }

        _measuredText.Clear().Append(text);

        // FontStashSharp spaces only between glyphs; the last one's second copy needs its pixel too, so that two
        // parts of a text measure as wide as both together.
        return Font.MeasureString(_measuredText, null, CharacterSpacing).X + CharacterSpacing;
    }

    /// <summary>How far down from where text is drawn its own baseline is.</summary>
    /// <remarks>FontStashSharp places a whole string by the font its first character comes from, so one starting with a character this face's font lacks has that fallback font's baseline. Measured once per first character.</remarks>
    public float BaselineYOf(string text)
    {
        if (text.Length == 0 || !Rune.TryGetRuneAt(text, 0, out var firstCharacter) || Rune.IsControl(firstCharacter))
        {
            return BaselineY;
        }

        if (!_baselinesByFirstCharacter.TryGetValue(firstCharacter.Value, out var baselineY))
        {
            baselineY = MeasureBaselineY(firstCharacter.ToString());
            _baselinesByFirstCharacter[firstCharacter.Value] = baselineY;
        }

        return baselineY;
    }

    /// <summary>The ink of text drawn at (0, 0), the copies and slant synthesized over it included.</summary>
    public Bounds GetInkBounds(string text)
    {
        var bounds = Font.TextBounds(text, Vector2.Zero, null, CharacterSpacing, 0f);
        if (IsBoldSynthesized)
        {
            bounds.X2 += 1f;
        }

        if (IsItalicSynthesized)
        {
            var baselineY = BaselineYOf(text);
            bounds.X += (baselineY - bounds.Y2) * Slant;
            bounds.X2 += (baselineY - bounds.Y) * Slant;
        }

        return bounds;
    }

    /// <summary>The bottom of an "H", which stands on the baseline, drawn after precedingText.</summary>
    private float MeasureBaselineY(string precedingText) =>
        Font.GetGlyphs(precedingText + "H", Vector2.Zero)[^1].Bounds.Bottom;
}
