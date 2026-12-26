using Builders.Editing;
using Game.Terrain;
using Workshop.Editing;

namespace Builders.Terrain;

/// <summary>How a terrain looks, and where its record holds that look -- for the warning that two records look the same.</summary>
public static class TerrainAppearance
{
    public static ContentAppearanceFields Fields { get; } = new(TerrainContentCodecs.GlyphKey, TerrainContentCodecs.SpriteKey);

    public static ContentAppearance Of(TerrainDefinition definition) =>
        new(definition.Id, definition.Name, definition.Glyph, definition.GlyphColor.PackedValue, definition.SpriteId);
}
