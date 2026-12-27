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
            var (drawnTopLeft, drawnSize) = (topLeft, size);
            if (fit == SpriteFit.Contain && (spriteView.Sizes is not null || IconDraws.Channel.Listener is not null))
            {
                var wholeSprite = spriteView;
                (drawnTopLeft, drawnSize) = SpriteFitMath.Contain(topLeft, size, new Point(spriteView.SourceRectangle.Width, spriteView.SourceRectangle.Height), spriteView.Transform);
                fit = SpriteFit.Fill;
                var pixels = PixelRectangle.Snapped(drawnTopLeft, drawnSize);
                var longerEdge = Math.Max(pixels.Width, pixels.Height);
                (spriteView, texture) = BestSizeOf(spriteSheetService, spriteView, texture, longerEdge);
                IconDraws.Channel.Listener?.IconDrawn(wholeSprite, longerEdge, spriteView, IsAsLargeAs(spriteView, longerEdge));
            }

            SpriteRenderer.Draw(target, texture, spriteView.SourceRectangle, drawnTopLeft, drawnSize, fit, TintOf(spriteView, spriteTint) * alphaMultiplier, spriteView.Transform, style);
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

    /// <summary>Draws a sprite whose sheet can be drawn as an icon the size of text: pixel for pixel from a size that already fits the square, else from its small copy, at its own size (SpriteSheetService.GetSmallSprite), else fitted from its sheet.</summary>
    /// <param name="squareSize">The square it stands in, each edge a whole number of pixels.</param>
    public static void DrawSmallSprite<TTarget>(TTarget target, SpriteSheetService spriteSheetService, SpriteView sprite, Texture2D sheetTexture, Vector2 topLeft, Vector2 squareSize, float alphaMultiplier = 1f, SpriteDrawStyle style = default)
        where TTarget : ISpriteDrawTarget
    {
        var squarePixels = (int)Math.Min(squareSize.X, squareSize.Y);
        var wholeSprite = sprite;
        (sprite, sheetTexture) = BestSizeOf(spriteSheetService, sprite, sheetTexture, squarePixels);
        var tint = TintOf(sprite, Color.White) * alphaMultiplier;
        if (wholeSprite.Sizes is not null)
        {
            var cellSize = new Vector2(sprite.SourceRectangle.Width, sprite.SourceRectangle.Height);
            var painted = spriteSheetService.PaintedArea(sprite, Vector2.Zero, cellSize);
            if (Math.Max(painted.Width, painted.Height) <= squarePixels)
            {
                var cellTopLeft = SmallSprites.PlaceIn(topLeft, squareSize, new Point(painted.Width, painted.Height)) - new Vector2(painted.X, painted.Y);
                IconDraws.Channel.Listener?.IconDrawn(wholeSprite, squarePixels, sprite, isPixelForPixel: true);
                SpriteRenderer.Draw(target, sheetTexture, sprite.SourceRectangle, cellTopLeft, cellSize, SpriteFit.Fill, tint, sprite.Transform, style);
                return;
            }
        }

        IconDraws.Channel.Listener?.IconDrawn(wholeSprite, squarePixels, sprite, IsAsLargeAs(sprite, squarePixels));
        if (spriteSheetService.GetSmallSprite(sprite, squarePixels) is not { } smallSprite)
        {
            SpriteRenderer.Draw(target, sheetTexture, sprite.SourceRectangle, topLeft, squareSize, SpriteFit.Contain, tint, sprite.Transform, style);
            return;
        }

        var source = new Rectangle(0, 0, smallSprite.Width, smallSprite.Height);
        var drawnSize = sprite.Transform.IsQuarterTurn ? new Point(source.Height, source.Width) : new Point(source.Width, source.Height);
        SpriteRenderer.Draw(target, smallSprite, source, SmallSprites.PlaceIn(topLeft, squareSize, drawnSize), new Vector2(drawnSize.X, drawnSize.Y), SpriteFit.Fill, tint, sprite.Transform, style);
    }

    /// <summary>What sprite is drawn from as an icon pixels large: the best of its sizes and its own cell (SpriteSizes.For), or its own cell when that size's sheet can't be drawn.</summary>
    private static (SpriteView Sprite, Texture2D Texture) BestSizeOf(SpriteSheetService spriteSheetService, SpriteView sprite, Texture2D texture, int pixels) =>
        sprite.Sizes?.For(pixels, LongerEdgeOf(sprite)) is { } sized && spriteSheetService.GetTexture(sized.Sheet) is { } sizedTexture ? (sized, sizedTexture) : (sprite, texture);

    private static bool IsAsLargeAs(in SpriteView sprite, int pixels) => LongerEdgeOf(sprite) == pixels;

    private static int LongerEdgeOf(in SpriteView sprite) => Math.Max(sprite.SourceRectangle.Width, sprite.SourceRectangle.Height);

    private static Color TintOf(SpriteView sprite, Color spriteTint) => sprite.Tint is { } cellTint ? Multiply(spriteTint, cellTint) : spriteTint;

    /// <summary>Each channel of first multiplied by the same channel of second, as SpriteBatch does a sprite's pixels by its colour.</summary>
    private static Color Multiply(Color first, Color second) =>
        new((byte)(first.R * second.R / 255), (byte)(first.G * second.G / 255), (byte)(first.B * second.B / 255), (byte)(first.A * second.A / 255));
}
