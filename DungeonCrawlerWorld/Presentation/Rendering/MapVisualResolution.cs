using Game.Views;
using UIEngine.Rendering;

namespace Presentation.Rendering;

/// <summary>Game's map views resolved for drawing through the loaded sprite manifest.</summary>
public static class MapVisualResolution
{
    /// <summary>visual resolved for drawing: its sprite name and seed to a cell -- the first one for an item, as its icon is --, keeping its glyph for when there is none.</summary>
    public static MapVisual Resolve(this SpriteManifestResolver sprites, EntityVisualView visual)
    {
        SpriteView? sprite = visual.IsItem ? sprites.FirstOrNull(visual.SpriteId)
            : visual.SpriteId is { } name && sprites.TryGetForEntity(name, visual.SpriteSeed, out var picked) ? picked
            : null;
        return new MapVisual(sprite, visual.Glyph, visual.GlyphColor, visual.IsDead, visual.IsItem);
    }

    /// <summary>A cell's terrain or structure as one picture -- a floor's option, a wall face's fallback piece -- for the inspector, which shows it alone rather than joined to its neighbours.</summary>
    public static MapVisual Resolve(this SpriteManifestResolver sprites, TerrainVisualView visual) =>
        visual.SpriteId is { } name && sprites.TryGetTerrainSprites(name, out var terrainSprites) && terrainSprites.TryGetFace(visual.Seed, mask: null, out var face)
            ? new MapVisual(face, string.Empty, default)
            : new MapVisual(null, visual.Glyph, visual.GlyphColor);
}
