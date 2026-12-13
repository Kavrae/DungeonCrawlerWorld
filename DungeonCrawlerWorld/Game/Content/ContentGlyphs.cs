using Engine.Content;

namespace Game.Content;

/// <summary>How content holds the glyph drawn when a sprite isn't.</summary>
public static class ContentGlyphs
{
    /// <summary>A glyph field's name, its hint saying when the glyph is drawn: it is the fallback for the sprite.</summary>
    public const string DisplayName = "Glyph (drawn in place of the sprite when none is named, or when the sprite is disabled with nothing to replace it)";

    /// <summary>How many characters an editor makes room for in a glyph.</summary>
    public const int EditorWidthInCharacters = 4;

    /// <summary>A glyph field.</summary>
    public static ContentField Field(string key, string displayName) =>
        ContentField.Text(key, displayName) with { EditorWidthInCharacters = EditorWidthInCharacters };
}
