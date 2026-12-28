using System.Globalization;
using FontStashSharp;
using Game.Modules.Actions;
using Microsoft.Xna.Framework;
using Presentation.UI.ColorPalettes;
using UIEngine;
using UIEngine.Rendering;

namespace Presentation.UI;

/// <summary>What using something takes, drawn along the bottom of its icon: each resource's amount in its own colour (CostBadgePalette), mana then health, to one decimal place since a modifier can leave a fraction.</summary>
/// <remarks>One per cell or slot: each amount's text is built and measured only when it changes, not every frame it is drawn.</remarks>
internal sealed class CostBadges
{
    private readonly KeyedCache<float, string> _manaText = new();
    private readonly TextSizeCache _manaTextSize = new();
    private readonly KeyedCache<float, string> _healthText = new();
    private readonly TextSizeCache _healthTextSize = new();

    /// <summary>The width costs take, each amount with gap after it; 0 when they are free.</summary>
    public float WidthOf(SpriteFontBase font, ActivationCostTotals costs, float gap) =>
        WidthOf(font, _manaText, _manaTextSize, costs.Mana, gap) + WidthOf(font, _healthText, _healthTextSize, costs.Health, gap);

    /// <summary>Draws costs from left, gap apart, their text ending at bottom; nothing for a resource that takes none.</summary>
    public void Draw(SpriteEffectBatch spriteBatch, SpriteFontBase font, ActivationCostTotals costs, float left, float bottom, float gap, float alpha = 1f)
    {
        var healthLeft = left + DrawOne(spriteBatch, font, _manaText, _manaTextSize, costs.Mana, CostBadgePalette.Mana, left, bottom, gap, alpha);
        DrawOne(spriteBatch, font, _healthText, _healthTextSize, costs.Health, CostBadgePalette.Health, healthLeft, bottom, gap, alpha);
    }

    /// <returns>The width drawn, with the gap after it.</returns>
    private static float DrawOne(SpriteEffectBatch spriteBatch, SpriteFontBase font, KeyedCache<float, string> texts, TextSizeCache textSize, float amount, Color color, float left, float bottom, float gap, float alpha)
    {
        if (amount <= 0)
        {
            return 0f;
        }

        var text = TextOf(texts, amount);
        var size = textSize.SizeOf(font, text);
        ContrastTextRenderer.Draw(spriteBatch, font, text, new Vector2(left, bottom - size.Y), alpha, color);
        return size.X + gap;
    }

    private static float WidthOf(SpriteFontBase font, KeyedCache<float, string> texts, TextSizeCache textSize, float amount, float gap) =>
        amount <= 0 ? 0f : textSize.SizeOf(font, TextOf(texts, amount)).X + gap;

    private static string TextOf(KeyedCache<float, string> texts, float amount) =>
        texts.Get(amount, static cost => cost.ToString("0.#", CultureInfo.InvariantCulture));
}
