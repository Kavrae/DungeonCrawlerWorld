using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UIEngine.Fonts;

namespace UIEngine.Rendering;

/// <summary>
/// The sprite-vs-glyph decision, shared by every per-icon draw site: map entities, folder icons,
/// item cells. sprite is already resolved -- callers decide
/// how (the map view for map entities, SpriteSheetService.Sprites.TryGetFirst by name for HUD/item icons)
/// -- so this stays ignorant of where sprite data comes from, which is the only real difference
/// between call sites. Which tint/glyphColor to pass (e.g. gray for dead/disabled) is each
/// caller's own decision too -- kept out of here so this stays a pure draw primitive. The
/// sprite's own turn/flip and tint (from its manifest cell) always apply, the tint multiplied
/// into the caller's.
/// </summary>
public static class SpriteOrGlyphRenderer
{
    /// <summary>Draws sprite if present and its sheet can be drawn (SpriteSheetService.GetTexture), else glyph if non-empty. Returns whether anything was actually drawn. fit places a sprite only; a glyph is centred on its ink either way. outline defaults false -- a map passes true, since its glyphs sit over arbitrary terrain colours; an icon on a fixed window background doesn't need it.</summary>
    public static bool Draw<TTarget>(
        TTarget target,
        SpriteSheetService spriteSheetService,
        SpriteView? sprite,
        FontStashTextMeasurer glyphFontMeasurer,
        string glyph,
        Color glyphColor,
        Vector2 topLeft,
        Vector2 size,
        SpriteFit fit,
        Color spriteTint,
        float alphaMultiplier = 1f,
        bool outline = false,
        SpriteDrawStyle style = default)
        where TTarget : ISpriteDrawTarget
    {
        if (sprite is { } spriteView && spriteSheetService.GetTexture(spriteView.Sheet) is { } texture)
        {
            SpriteRenderer.Draw(target, texture, spriteView.SourceRectangle, topLeft, size, fit, TintOf(spriteView, spriteTint) * alphaMultiplier, spriteView.Transform, style);
            return true;
        }

        if (!string.IsNullOrEmpty(glyph))
        {
            LabelRenderer.DrawCentered(target, glyphFontMeasurer, glyph, topLeft, size, glyphColor, outline, alphaMultiplier, style);
            return true;
        }

        return false;
    }

    /// <summary>Draw for an icon the size of text: its sprite crisp at that size (DrawSmallSprite), else its glyph.</summary>
    public static bool DrawSmall<TTarget>(
        TTarget target,
        SpriteSheetService spriteSheetService,
        SpriteView? sprite,
        FontStashTextMeasurer glyphFontMeasurer,
        string glyph,
        Color glyphColor,
        Vector2 topLeft,
        Vector2 squareSize,
        float alphaMultiplier = 1f,
        bool outline = false,
        SpriteDrawStyle style = default)
        where TTarget : ISpriteDrawTarget
    {
        if (sprite is { } spriteView && spriteSheetService.GetTexture(spriteView.Sheet) is { } sheetTexture)
        {
            DrawSmallSprite(target, spriteSheetService, spriteView, sheetTexture, topLeft, squareSize, alphaMultiplier, style);
            return true;
        }

        return Draw(target, spriteSheetService, null, glyphFontMeasurer, glyph, glyphColor, topLeft, squareSize, SpriteFit.Contain, Color.White, alphaMultiplier, outline, style);
    }

    /// <summary>Draws a sprite whose sheet can be drawn as an icon the size of text: from its small copy, at its own size (SpriteSheetService.GetSmallSprite), else fitted from its sheet.</summary>
    /// <param name="squareSize">The square it stands in, each edge a whole number of pixels.</param>
    public static void DrawSmallSprite<TTarget>(TTarget target, SpriteSheetService spriteSheetService, SpriteView sprite, Texture2D sheetTexture, Vector2 topLeft, Vector2 squareSize, float alphaMultiplier = 1f, SpriteDrawStyle style = default)
        where TTarget : ISpriteDrawTarget
    {
        var tint = TintOf(sprite, Color.White) * alphaMultiplier;
        if (spriteSheetService.GetSmallSprite(sprite, (int)Math.Min(squareSize.X, squareSize.Y)) is not { } smallSprite)
        {
            SpriteRenderer.Draw(target, sheetTexture, sprite.SourceRectangle, topLeft, squareSize, SpriteFit.Contain, tint, sprite.Transform, style);
            return;
        }

        var source = new Rectangle(0, 0, smallSprite.Width, smallSprite.Height);
        var drawnSize = sprite.Transform.IsQuarterTurn ? new Point(source.Height, source.Width) : new Point(source.Width, source.Height);
        SpriteRenderer.Draw(target, smallSprite, source, SmallSprites.PlaceIn(topLeft, squareSize, drawnSize), new Vector2(drawnSize.X, drawnSize.Y), SpriteFit.Fill, tint, sprite.Transform, style);
    }

    private static Color TintOf(SpriteView sprite, Color spriteTint) => sprite.Tint is { } cellTint ? Multiply(spriteTint, cellTint) : spriteTint;

    /// <summary>Each channel of first multiplied by the same channel of second, as SpriteBatch does a sprite's pixels by its colour.</summary>
    private static Color Multiply(Color first, Color second) =>
        new((byte)(first.R * second.R / 255), (byte)(first.G * second.G / 255), (byte)(first.B * second.B / 255), (byte)(first.A * second.A / 255));
}
