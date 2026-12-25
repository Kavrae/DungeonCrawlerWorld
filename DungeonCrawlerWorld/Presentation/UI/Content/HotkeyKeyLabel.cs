using FontStashSharp;
using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Presentation.UI.Content;

/// <summary>A hotbar slot's key, drawn over the top-left of an icon: on the slot itself, and on every Actions or Inventory cell showing what a slot is bound to.</summary>
public static class HotkeyKeyLabel
{
    /// <summary>How far in from the top-left corner of the slot's or cell's area inside its border the key sits.</summary>
    public static readonly Vector2 Padding = new(2f, 0f);

    /// <summary>The key's font, one size wherever it is drawn: the chrome's fraction of a hotbar slot's height.</summary>
    public static SpriteFontBase FontFrom(FontService fontService) => fontService.GetFont((int)(HotbarContent.SlotSize.Y * GameFontChrome.HotbarOverlayFontFraction));

    public static void Draw(SpriteEffectBatch spriteBatch, SpriteFontBase font, string keyLabel, Rectangle bounds, float alpha = 1f) =>
        ContrastTextRenderer.Draw(spriteBatch, font, keyLabel, new Vector2(bounds.X + Padding.X, bounds.Y + Padding.Y), alpha);
}
