using Microsoft.Xna.Framework;
using Presentation.Rendering;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Presentation.UI;

/// <summary>The one marker for "this stack is junk": a small Gold coin in the top-right corner of its icon, the corner no key label or count uses.</summary>
public static class JunkMarker
{
    private const int Size = 14;

    private const float RightInset = 1f;

    /// <param name="iconWidth">The width of the icon's square, which starts at the left of the area drawn in.</param>
    public static void Draw(SpriteEffectBatch spriteBatch, SpriteSheetService spriteSheetService, FontService fontService, float iconWidth) =>
        SpriteOrGlyphRenderer.DrawSmall(
            spriteBatch,
            spriteSheetService,
            spriteSheetService.Sprites.FirstOrNull(CurrencyLook.Gold.SpriteId),
            fontService.GetTextMeasurer(fontService.GetFont(Size)),
            CurrencyLook.Gold.Glyph,
            CurrencyLook.Gold.GlyphColor,
            new Vector2(System.MathF.Floor(iconWidth) - Size - RightInset, 0f),
            new Vector2(Size, Size),
            outline: true);
}
