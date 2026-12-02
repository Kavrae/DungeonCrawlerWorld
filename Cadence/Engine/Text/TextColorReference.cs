using System.Buffers.Binary;
using System.Globalization;

namespace Engine.Text;

/// <summary>The colour a piece of text asks for: a name a palette gives a colour to, a colour itself, or none.</summary>
/// <remarks>The default value is None: the text keeps the colour of whatever surrounds it. A name is kept as a name, so changing the palette changes every text that uses it. Two references are equal when they ask for the same thing, not when a palette would give them the same colour.</remarks>
public readonly record struct TextColorReference
{
    private TextColorReference(string? name, uint? packedRgba)
    {
        Name = name;
        PackedRgba = packedRgba;
    }

    public static TextColorReference None => default;

    /// <summary>The colour's name, or null when this isn't a named colour.</summary>
    public string? Name { get; }

    /// <summary>The colour itself, or null when this is a name or None.</summary>
    /// <remarks>Red is the lowest byte, then green, blue and alpha. The colour is not premultiplied by its alpha.</remarks>
    public uint? PackedRgba { get; }

    public bool IsNone => Name is null && PackedRgba is null;

    /// <exception cref="ArgumentException">name isn't one IsValidName accepts.</exception>
    public static TextColorReference FromName(string name)
    {
        if (!IsValidName(name))
        {
            throw new ArgumentException($"'{name}' is not a text colour name: one is ASCII letters and digits, starting with a letter.", nameof(name));
        }

        return new TextColorReference(name, null);
    }

    /// <param name="packedRgba">See PackedRgba.</param>
    public static TextColorReference FromPackedRgba(uint packedRgba) => new(null, packedRgba);

    /// <summary>Whether name can name a colour: ASCII letters and digits, starting with a letter.</summary>
    /// <remarks>Every name a colour can be given can also be written in a [color=...] tag.</remarks>
    public static bool IsValidName(ReadOnlySpan<char> name)
    {
        if (name.IsEmpty || !char.IsAsciiLetter(name[0]))
        {
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads what a [color=...] tag holds: a name, "#RRGGBB" or "#RRGGBBAA".</summary>
    internal static bool TryParse(ReadOnlySpan<char> colorText, out TextColorReference color)
    {
        if (colorText.StartsWith('#'))
        {
            return TryParseHexadecimal(colorText[1..], out color);
        }

        if (!IsValidName(colorText))
        {
            color = None;
            return false;
        }

        color = new TextColorReference(colorText.ToString(), null);
        return true;
    }

    private static bool TryParseHexadecimal(ReadOnlySpan<char> hexadecimalDigits, out TextColorReference color)
    {
        color = None;
        if (hexadecimalDigits.Length is not (6 or 8) ||
            !uint.TryParse(hexadecimalDigits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var writtenValue))
        {
            return false;
        }

        var redFirstRgba = hexadecimalDigits.Length == 6 ? (writtenValue << 8) | 0xFF : writtenValue;
        color = FromPackedRgba(BinaryPrimitives.ReverseEndianness(redFirstRgba));
        return true;
    }
}
