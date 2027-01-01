using Microsoft.Xna.Framework;
using UIEngine.Rendering;

namespace TestSupport;

/// <summary>Text colour palettes for tests.</summary>
public static class TestTextColors
{
    /// <summary>A palette that names no colour and reports nothing.</summary>
    public static TextColorPalette Empty => new(new Dictionary<string, Color>(), TextWriter.Null);
}
