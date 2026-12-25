using SpriteFormat;
using UIEngine.Rendering;

namespace TestSupport;

/// <summary>Sprite services for tests.</summary>
public static class TestSpriteServices
{
    /// <summary>One holding no sprites, so every icon in text draws its glyph and nothing needs a graphics device.</summary>
    public static SpriteSheetService Empty => new(null, "Spritesheets", new SpriteManifestResolver(SpriteManifest.FromEntries([], TestSpriteSheets.Of(Array.Empty<SpriteSheetRecord>()), default)));
}
