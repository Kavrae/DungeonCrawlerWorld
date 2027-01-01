using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Microsoft.Xna.Framework;

namespace UIEngine.UI;

/// <summary>Where the user left a window and how big they made it, each null while they never changed it.</summary>
/// <remarks>As text, in whole pixels: "300,150" for the position, "1100x600" for the size, "300,150 1100x600" for both.</remarks>
public readonly record struct WindowPlacement(Point? Position, Point? Size) : IParsable<WindowPlacement>
{
    private const char PartSeparator = ' ';
    private const char PositionSeparator = ',';
    private const char SizeSeparator = 'x';

    /// <summary>This placement with what change names taken from position and size.</summary>
    public WindowPlacement With(PlacementChange change, Vector2 position, Vector2 size) => new(
        change.HasFlag(PlacementChange.Position) ? Rounded(position) : Position,
        change.HasFlag(PlacementChange.Size) ? Rounded(size) : Size);

    public override string ToString()
    {
        var position = Position is { } savedPosition ? Join(savedPosition, PositionSeparator) : null;
        var size = Size is { } savedSize ? Join(savedSize, SizeSeparator) : null;
        return position is not null && size is not null ? $"{position}{PartSeparator}{size}" : position ?? size ?? string.Empty;
    }

    public static WindowPlacement Parse(string text, IFormatProvider? provider) =>
        TryParse(text, provider, out var placement) ? placement : throw new FormatException($"'{text}' is not a window placement.");

    /// <summary>Reads what ToString writes; false for anything else, no text and a size that isn't above zero included.</summary>
    public static bool TryParse([NotNullWhen(true)] string? text, IFormatProvider? provider, out WindowPlacement result)
    {
        result = default;
        if (text is null)
        {
            return false;
        }

        var parts = text.Split(PartSeparator);
        Point? position = TryParsePair(parts[0], PositionSeparator, NumberStyles.AllowLeadingSign, out var parsedPosition) ? parsedPosition : null;
        Point? size = TryParsePair(parts[^1], SizeSeparator, NumberStyles.None, out var parsedSize) && parsedSize is { X: > 0, Y: > 0 } ? parsedSize : null;
        var partsRead = (position is null ? 0 : 1) + (size is null ? 0 : 1);
        if (partsRead == 0 || partsRead != parts.Length)
        {
            return false;
        }

        result = new WindowPlacement(position, size);
        return true;
    }

    private static Point Rounded(Vector2 value) => new((int)MathF.Round(value.X), (int)MathF.Round(value.Y));

    private static string Join(Point value, char separator) => string.Create(CultureInfo.InvariantCulture, $"{value.X}{separator}{value.Y}");

    private static bool TryParsePair(string text, char separator, NumberStyles styles, out Point pair)
    {
        pair = default;
        var numbers = text.Split(separator);
        if (numbers.Length != 2
            || !int.TryParse(numbers[0], styles, CultureInfo.InvariantCulture, out var x)
            || !int.TryParse(numbers[1], styles, CultureInfo.InvariantCulture, out var y))
        {
            return false;
        }

        pair = new Point(x, y);
        return true;
    }
}
