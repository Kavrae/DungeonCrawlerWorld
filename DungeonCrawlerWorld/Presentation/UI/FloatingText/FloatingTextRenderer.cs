using UIEngine.TileMaps;
using FontStashSharp;
using Game.Modules.StatusEffects;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.MapRendering;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using UIEngine.Fonts;
using UIEngine.Rendering;

namespace Presentation.UI.FloatingText;

/// <summary>Draws FloatingTextController's active texts over the map, oldest first.</summary>
/// <remarks>
/// A text is one row, centred horizontally on its position. Rising text has its bottom edge there, so it starts at the
/// top of the entity's footprint on screen; falling text has its top edge there, so it starts at its bottom. It moves
/// straight up or down the screen, in any projection. The row is an optional status effect icon (stacks added, Immune), an optional yellow "!" (a critical hit),
/// then the label. Heals read "+N", stacks "+N", damage a plain "N". A critical hit's row starts CritPopScale times its
/// size and shrinks back over CritPopFrames. A status effect's icon is HeldEffectIcons': its sprite when the
/// manifest has it, otherwise its glyph in the effect's color. Amount strings are cached up to
/// MaxCachedAmount so drawing a text allocates nothing. Texts are published for the whole Local tier, far wider than the
/// viewport, so a text more than ViewportMarginTiles outside the view on screen is skipped before any measuring. The font is sized in proportion to the camera's scale against the game's, and to the player's Text Size. A kind the player turned off is not drawn.
/// </remarks>
public sealed class FloatingTextRenderer(
    FloatingTextController controller,
    FloatingTextDisplay display,
    TileMapCamera camera,
    FontService fontService,
    SpriteSheetService spriteSheetService)
{
    private const int MaxCachedAmount = 9999;
    private const string CriticalMarker = "!";
    private const string DodgedLabel = "Dodge";
    private const string ImmuneLabel = "Immune";
    private const float IconGapFraction = 0.15f;
    private const int ViewportMarginTiles = 2;

    private readonly FloatingTextController _controller = controller;
    private readonly FloatingTextDisplay _display = display;
    private readonly TileMapCamera _camera = camera;
    private readonly FontService _fontService = fontService;
    private readonly SpriteSheetService _spriteSheetService = spriteSheetService;

    private readonly string?[] _amountTexts = new string?[MaxCachedAmount + 1];
    private readonly string?[] _plusAmountTexts = new string?[MaxCachedAmount + 1];
    private readonly Dictionary<StatusEffectType, SpriteView?> _statusEffectSprites = [];

    public void Draw(SpriteEffectBatch spriteBatch, int currentMapLayer)
    {
        var baseFontSize = Math.Max(1, (int)MathF.Round(GameFontChrome.FloatingTextFontSize * _display.TextScale * _camera.TileScale / (float)GameMapView.DefaultTileScale));
        for (var index = 0; index < _controller.ActiveTextCount; index++)
        {
            ref readonly var text = ref _controller.GetActiveText(index);
            if (text.MapLayer == currentMapLayer && _display.Shows(text.Kind))
            {
                DrawText(spriteBatch, text, baseFontSize);
            }
        }
    }

    private void DrawText(SpriteEffectBatch spriteBatch, in FloatingTextInstance text, int baseFontSize)
    {
        var screenPosition = StartOnScreen(_camera, text) + (FloatingTextMotion.GetOffsetTiles(text.AgeFrames, text.HorizontalDirection, text.VerticalDirection) + new Vector2(text.JitterTiles, 0f)) * _camera.TileScale;
        if (!IsNearView(_camera, screenPosition))
        {
            return;
        }

        var isCritical = (text.Flags & FloatingTextFlags.Critical) != 0;
        var font = _fontService.GetFont(isCritical ? GetCritPopFontSize(baseFontSize, text.AgeFrames) : baseFontSize);
        var alpha = FloatingTextMotion.GetAlpha(text.AgeFrames, _display.LifetimeFrames);

        var hasIcon = text.Kind is FloatingTextKind.StatusEffectStacksAdded or FloatingTextKind.Immune;
        var iconSize = hasIcon ? font.LineHeight : 0f;
        var iconGap = hasIcon ? font.LineHeight * IconGapFraction : 0f;
        var markerWidth = isCritical ? font.MeasureString(CriticalMarker).X : 0f;
        var label = GetLabel(text.Kind, text.Amount);
        var labelWidth = font.MeasureString(label).X;

        var rowWidth = iconSize + iconGap + markerWidth + labelWidth;
        var rowTop = MathF.Round(text.VerticalDirection > 0 ? screenPosition.Y : screenPosition.Y - font.LineHeight);
        var cursorX = MathF.Round(screenPosition.X - rowWidth / 2f);

        if (hasIcon)
        {
            DrawStatusEffectIcon(spriteBatch, font, text.EffectType, new Vector2(cursorX, rowTop), iconSize, alpha);
            cursorX += iconSize + iconGap;
        }

        if (isCritical)
        {
            ContrastTextRenderer.Draw(spriteBatch, font, CriticalMarker, new Vector2(cursorX, rowTop), alpha, FloatingTextPalette.CriticalMarkerColor);
            cursorX += markerWidth;
        }

        ContrastTextRenderer.Draw(spriteBatch, font, label, new Vector2(cursorX, rowTop), alpha, FloatingTextPalette.GetColor(text.Kind, text.EffectType));
    }

    /// <summary>Whether screenPosition is within ViewportMarginTiles tile widths of the view.</summary>
    /// <remarks>Measured on the screen: the box of tiles around an isometric view is mostly outside it.</remarks>
    internal static bool IsNearView(TileMapCamera camera, Vector2 screenPosition)
    {
        var margin = ViewportMarginTiles * camera.TileScale;
        return screenPosition.X >= -margin && screenPosition.X <= camera.ViewSize.X + margin &&
            screenPosition.Y >= -margin && screenPosition.Y <= camera.ViewSize.Y + margin;
    }

    /// <summary>Where text starts on the screen: its footprint's top (rising) or bottom (falling) on screen, at its centre across.</summary>
    public static Vector2 StartOnScreen(TileMapCamera camera, in FloatingTextInstance text)
    {
        var center = camera.TileToScreen(text.FootprintCenterTiles);
        var (topLeft, bottomRight) = camera.BoundsOf(new TileGround(text.FootprintCenterTiles - text.FootprintSizeTiles / 2f, text.FootprintSizeTiles));
        return new Vector2(center.X, text.VerticalDirection > 0 ? bottomRight.Y : topLeft.Y);
    }

    private void DrawStatusEffectIcon(SpriteEffectBatch spriteBatch, SpriteFontBase font, StatusEffectType effectType, Vector2 topLeft, float size, float alpha)
    {
        var glyph = HeldEffectIcons.StatusEffect(effectType).Glyph;
        SpriteOrGlyphRenderer.DrawSmall(spriteBatch, _spriteSheetService, GetStatusEffectSprite(effectType), _fontService.GetTextMeasurer(font), glyph, FloatingTextPalette.GetStatusEffectColor(effectType), topLeft, new Vector2(size, size), alpha, outline: true);
    }

    private SpriteView? GetStatusEffectSprite(StatusEffectType effectType)
    {
        if (!_statusEffectSprites.TryGetValue(effectType, out var sprite))
        {
            sprite = _spriteSheetService.Sprites.FirstOrNull(HeldEffectIcons.StatusEffect(effectType).SpriteId);
            _statusEffectSprites[effectType] = sprite;
        }

        return sprite;
    }

    private static int GetCritPopFontSize(int baseFontSize, int ageFrames)
    {
        var popProgress = MathHelper.Clamp((float)ageFrames / FloatingTextChrome.CritPopFrames, 0f, 1f);
        return (int)MathF.Round(baseFontSize * MathHelper.Lerp(FloatingTextChrome.CritPopScale, 1f, popProgress));
    }

    private string GetLabel(FloatingTextKind kind, ushort amount) => kind switch
    {
        FloatingTextKind.Dodged => DodgedLabel,
        FloatingTextKind.Immune or FloatingTextKind.DamageImmune => ImmuneLabel,
        FloatingTextKind.Healed or FloatingTextKind.Regenerated or FloatingTextKind.StatusEffectStacksAdded => GetAmountText(_plusAmountTexts, amount, "+"),
        _ => GetAmountText(_amountTexts, amount, string.Empty),
    };

    private static string GetAmountText(string?[] cache, ushort amount, string prefix)
    {
        if (amount > MaxCachedAmount)
        {
            return prefix + amount;
        }

        return cache[amount] ??= prefix + amount;
    }
}
