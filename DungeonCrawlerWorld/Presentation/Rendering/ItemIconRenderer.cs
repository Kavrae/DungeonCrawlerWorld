using FontStashSharp;
using Microsoft.Xna.Framework;
using UIEngine.Rendering;

namespace Presentation.Rendering;

/// <summary>Shared "item stack quantity, bottom-left corner, shadowed for legibility over any background" draw primitive -- bottom-left for consistency with ShopItemStackCell/TradeItemStackCell's own quantity placement, both of which reserve the bottom-right corner for price. InventoryItemStackCell is the one remaining consumer today (HotbarContent moved to its own bottom-center "x{n}" badge, see HotbarContent's own doc comment).</summary>
public static class ItemIconRenderer
{
    private static readonly Color QuantityShadowColor = Color.Black;
    private static readonly Color QuantityTextColor = Color.White;
    private static readonly Vector2 QuantityShadowOffset = new(-1, -1);
    private static readonly Vector2 QuantityTextPadding = new(0, 0);

    /// <summary>Draws a stack's quantity text bottom-left; the caller draws none for a lone stack, which doesn't need a number. A wand's own remaining/max charges used to replace this outright ("5/6" instead of the plain count) but that's shown in the hover tooltip now instead -- every item's badge is just its plain Quantity, charges or not.</summary>
    /// <param name="quantityTextSize">quantityText's measured size, from the caller's TextSizeCache.</param>
    public static void DrawQuantityBadge(SpriteEffectBatch spriteBatch, SpriteFontBase quantityFont, string quantityText, Vector2 quantityTextSize, Vector2 contentPosition, Vector2 contentSize) =>
        DrawBottomAligned(spriteBatch, quantityFont, quantityText, quantityTextSize, contentPosition, contentSize, alignRight: false, QuantityTextColor);

    /// <summary>
    /// Same shadowed-for-legibility-over-any-background styling DrawQuantityBadge already uses,
    /// generalized to either bottom corner and a caller-chosen text color -- TradeItemStackCell's
    /// own bottom-left quantity / bottom-right total-price pair (the price colored favorable/
    /// unfavorable, the same way ShopItemStackCell's own price line already is).
    /// </summary>
    /// <param name="textSize">text's measured size, from the caller's TextSizeCache.</param>
    public static void DrawBottomAligned(SpriteEffectBatch spriteBatch, SpriteFontBase font, string text, Vector2 textSize, Vector2 contentPosition, Vector2 contentSize, bool alignRight, Color textColor)
    {
        var x = alignRight ? contentPosition.X + contentSize.X - textSize.X - QuantityTextPadding.X : contentPosition.X + QuantityTextPadding.X;
        DrawShadowed(spriteBatch, font, text, new Vector2(x, contentPosition.Y + contentSize.Y - textSize.Y - QuantityTextPadding.Y), textColor);
    }

    /// <summary>Draws how many stacks an icon stands for in its top right corner, styled as its quantity is.</summary>
    /// <param name="stackCountTextSize">stackCountText's measured size, from the caller's TextSizeCache.</param>
    public static void DrawStackCountBadge(SpriteEffectBatch spriteBatch, SpriteFontBase font, string stackCountText, Vector2 stackCountTextSize, Vector2 contentPosition, Vector2 contentSize) =>
        DrawShadowed(spriteBatch, font, stackCountText, new Vector2(contentPosition.X + contentSize.X - stackCountTextSize.X - QuantityTextPadding.X, contentPosition.Y + QuantityTextPadding.Y), QuantityTextColor);

    private static void DrawShadowed(SpriteEffectBatch spriteBatch, SpriteFontBase font, string text, Vector2 textPosition, Color textColor)
    {
        spriteBatch.DrawString(font, text, textPosition, QuantityShadowColor);
        spriteBatch.DrawString(font, text, textPosition + QuantityShadowOffset, textColor);
    }
}
