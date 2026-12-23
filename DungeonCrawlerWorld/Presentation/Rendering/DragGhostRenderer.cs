using Game.Modules.Rarity;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Presentation.Rendering;

/// <summary>
/// A cursor-following copy of a dragged item's icon -- DragGhostContent draws this once, in the
/// User tier (topmost of Base/StaticHud/DynamicHud/User), so it always renders on top regardless
/// of which tier the drag started or will end over. Takes an already-resolved sprite/glyph (the
/// same split SpriteOrGlyphRenderer itself uses) rather than an ItemDefinition, so this stays as
/// ignorant of Game-layer catalog lookups as every other renderer in this namespace --
/// DragGhostContent does that resolution itself.
/// </summary>
public static class DragGhostRenderer
{
    /// <summary>Slightly transparent -- reads as "not yet placed" rather than a fully solid icon, the same affordance most desktop drag-and-drop ghosts use.</summary>
    private const float Alpha = 0.85f;

    public static void Draw(
        SpriteEffectBatch spriteBatch,
        SpriteSheetService spriteSheetService,
        FontStashTextMeasurer glyphFontMeasurer,
        SpriteView? sprite,
        string glyph,
        Color glyphColor,
        Vector2 centerPosition,
        Vector2 size,
        ItemRarity? rarity = null)
    {
        var topLeft = centerPosition - size / 2f;
        if (rarity is { } framedRarity)
        {
            (topLeft, size) = RarityFrameRenderer.Draw(spriteBatch, spriteSheetService, framedRarity, topLeft, size, Color.White, Alpha);
        }

        SpriteOrGlyphRenderer.Draw(spriteBatch, spriteSheetService, sprite, glyphFontMeasurer, glyph, glyphColor, topLeft, size, SpriteFit.Contain, Color.White, Alpha);
    }
}
