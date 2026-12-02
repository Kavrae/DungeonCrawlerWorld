namespace UIEngine.Rendering;

/// <summary>What is done to a string's glyphs as they are drawn, to synthesize a face the font has no file for.</summary>
/// <remarks>Where glyphs go and their shape; how they are shaded is SpriteDrawStyle's. The default value is None.</remarks>
/// <param name="Slant">How far each glyph leans: pixels across for each pixel up from its baseline.</param>
/// <param name="BaselineY">How far down from where the string is drawn its baseline is, which a slant leaves in place.</param>
/// <param name="CharacterSpacing">What is added between glyphs.</param>
public readonly record struct GlyphSynthesis(float Slant, float BaselineY, float CharacterSpacing)
{
    public static GlyphSynthesis None => default;
}
