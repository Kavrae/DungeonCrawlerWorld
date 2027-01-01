using FontStashSharp;
using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using Presentation.UI.Content;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Presentation.Rendering;

/// <summary>The numbers drawn over an item's icon, shadowed to be legible over any background: a stack's quantity bottom left, in an inventory cell and a hotbar slot alike, and the count of several stacks top right.</summary>
public static class ItemIconRenderer
{
    private static readonly Color QuantityShadowColor = Color.Black;
    private static readonly Color QuantityTextColor = Color.White;
    internal static readonly Vector2 QuantityShadowOffset = new(-1, -1);

    /// <summary>How far in from the bottom corners a quantity's shadow sits: its digits, drawn at QuantityShadowOffset, line up at the side with the key label above them and clear a glow fading inward from the bottom edge.</summary>
    private static readonly Vector2 QuantityTextPadding = new(HotkeyKeyLabel.Padding.X - QuantityShadowOffset.X, GlowRenderer.FadeRingCount + QuantityShadowOffset.Y);

    /// <summary>As wide as the largest stack count can be: 1000, once Obsessive Collector raises the cap.</summary>
    private const string WidestQuantityText = "0000";

    /// <summary>The shadow drawn one pixel to the left of the count.</summary>
    private const float QuantityShadowWidth = 1f;

    /// <summary>The quantity's font for an icon of iconSize: the chrome's fraction of its height, made smaller only as far as the widest count needs to fit its width.</summary>
    public static SpriteFontBase QuantityFontFor(FontService fontService, Vector2 iconSize)
    {
        var fontSize = (int)(iconSize.Y * GameFontChrome.InventoryStackQuantityFontFraction);
        var font = fontService.GetFont(fontSize);
        var widestCountWidth = font.MeasureString(WidestQuantityText).X + QuantityShadowWidth;
        return widestCountWidth <= iconSize.X ? font : fontService.GetFont((int)(fontSize * iconSize.X / widestCountWidth));
    }

    /// <summary>Draws a stack's quantity text bottom-left; the caller draws none for a lone stack, which doesn't need a number. A wand's own remaining/max charges used to replace this outright ("5/6" instead of the plain count) but that's shown in the hover tooltip now instead -- every item's badge is just its plain Quantity, charges or not.</summary>
    /// <param name="quantityTextSize">quantityText's measured size, from the caller's TextSizeCache.</param>
    public static void DrawQuantityBadge(SpriteEffectBatch spriteBatch, SpriteFontBase quantityFont, string quantityText, Vector2 quantityTextSize, Vector2 contentPosition, Vector2 contentSize, float alpha = 1f) =>
        DrawBottomAligned(spriteBatch, quantityFont, quantityText, quantityTextSize, contentPosition, contentSize, alignRight: false, QuantityTextColor, alpha);

    /// <summary>
    /// Same shadowed-for-legibility-over-any-background styling DrawQuantityBadge already uses,
    /// generalized to either bottom corner and a caller-chosen text color -- TradeItemStackCell's
    /// own bottom-left quantity / bottom-right total-price pair (the price colored favorable/
    /// unfavorable, the same way ShopItemStackCell's own price line already is).
    /// </summary>
    /// <param name="textSize">text's measured size, from the caller's TextSizeCache.</param>
    public static void DrawBottomAligned(SpriteEffectBatch spriteBatch, SpriteFontBase font, string text, Vector2 textSize, Vector2 contentPosition, Vector2 contentSize, bool alignRight, Color textColor, float alpha = 1f) =>
        DrawShadowed(spriteBatch, font, text, BottomAlignedPosition(textSize, contentPosition, contentSize, alignRight), textColor, alpha);

    /// <summary>Where a bottom-aligned number's shadow is drawn: QuantityTextPadding in from its corner, less at the side only for a number too wide for the content otherwise.</summary>
    internal static Vector2 BottomAlignedPosition(Vector2 textSize, Vector2 contentPosition, Vector2 contentSize, bool alignRight)
    {
        var sidePadding = System.Math.Clamp(contentSize.X - textSize.X, 0f, QuantityTextPadding.X);
        var x = alignRight ? contentPosition.X + contentSize.X - textSize.X - sidePadding : contentPosition.X + sidePadding;
        return new Vector2(x, contentPosition.Y + contentSize.Y - textSize.Y - QuantityTextPadding.Y);
    }

    /// <summary>Draws how many stacks an icon stands for in its top right corner, styled as its quantity is.</summary>
    /// <param name="stackCountTextSize">stackCountText's measured size, from the caller's TextSizeCache.</param>
    public static void DrawStackCountBadge(SpriteEffectBatch spriteBatch, SpriteFontBase font, string stackCountText, Vector2 stackCountTextSize, Vector2 contentPosition, Vector2 contentSize) =>
        DrawShadowed(spriteBatch, font, stackCountText, new Vector2(contentPosition.X + contentSize.X - stackCountTextSize.X, contentPosition.Y), QuantityTextColor);

    private static void DrawShadowed(SpriteEffectBatch spriteBatch, SpriteFontBase font, string text, Vector2 textPosition, Color textColor, float alpha = 1f)
    {
        spriteBatch.DrawString(font, text, textPosition, QuantityShadowColor * alpha);
        spriteBatch.DrawString(font, text, textPosition + QuantityShadowOffset, textColor * alpha);
    }
}
