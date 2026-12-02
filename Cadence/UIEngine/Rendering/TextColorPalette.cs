using Engine.Text;
using Microsoft.Xna.Framework;

namespace UIEngine.Rendering;

/// <summary>The colours the names in formatted text stand for.</summary>
/// <remarks>Read as text is drawn, never kept in a layout. A name with no colour is drawn in the text's own colour, and reported to problems once.</remarks>
/// <param name="colorsByName">Each colour as it is drawn: premultiplied by its alpha.</param>
public sealed class TextColorPalette(IReadOnlyDictionary<string, Color> colorsByName, TextWriter problems)
{
    private readonly HashSet<string> _reportedNames = new(StringComparer.Ordinal);

    /// <summary>The colour to draw colorReference's text in: its own, or ownColor when it has none.</summary>
    public Color Resolve(TextColorReference colorReference, Color ownColor)
    {
        if (colorReference.PackedRgba is { } packedRgba)
        {
            var color = new Color { PackedValue = packedRgba };
            return Color.FromNonPremultiplied(color.R, color.G, color.B, color.A);
        }

        if (colorReference.Name is not { } name)
        {
            return ownColor;
        }

        if (colorsByName.TryGetValue(name, out var namedColor))
        {
            return namedColor;
        }

        if (_reportedNames.Add(name))
        {
            problems.WriteLine($"[Text] No colour is named \"{name}\": its text is drawn in its usual colour.");
        }

        return ownColor;
    }
}
