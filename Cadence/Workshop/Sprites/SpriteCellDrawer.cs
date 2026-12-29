using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SpriteFormat;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Workshop.Sprites;

/// <summary>Draws a manifest cell -- its sheet's pixels, turned, flipped and tinted as the cell says -- the way the map draws a sprite (SpriteRenderer), so a preview through the sprite effect looks as the game does.</summary>
/// <param name="sheets">The sheets as they are held now: read on every draw, so an edit to a sheet's grid shows at once.</param>
/// <param name="sheetExists">Whether a sheet path names a PNG in the spritesheets folder that can be drawn; a cell on any other draws nothing (the Error List names it).</param>
/// <param name="projection">The game's projection, which the previews place sprites by and hold them to.</param>
/// <param name="gameTileWidth">Pixels wide the game draws a tile: what a sheet or a cell is first shown at (SpriteGameScale).</param>
public sealed class SpriteCellDrawer(SpriteSheetService spriteSheetService, Func<SpriteSheets> sheets, Func<string, bool> sheetExists, ITileProjection projection, float gameTileWidth)
{
    /// <summary>Pixels wide the game draws a tile.</summary>
    public float GameTileWidth => gameTileWidth;

    /// <summary>The sheets cells are drawn from, as they are held now.</summary>
    public SpriteSheets Sheets => sheets();

    /// <summary>Whether a sheet path is a file in the spritesheets folder.</summary>
    public bool SheetExists(string sheetPath) => sheetExists(sheetPath);

    /// <summary>The game's projection.</summary>
    public ITileProjection Projection => projection;

    /// <summary>How the game's projection places sprites, which their records are checked by.</summary>
    public SpritePlacementRules PlacementRules => projection.PlacementRules;

    private readonly Dictionary<(string Path, bool Smooth), SpriteSheet> _sheetsByPathAndSmoothness = [];

    /// <summary>The texture of sheetRecord, smooth or crisp as it says, or null when its file can't be drawn now (asked again on each call, so a file put there later draws once FilesChanged has been told).</summary>
    public Texture2D? TextureOf(SpriteSheetRecord sheetRecord)
    {
        if (!sheetExists(sheetRecord.Path))
        {
            return null;
        }

        var key = (sheetRecord.Path, sheetRecord.Smooth);
        if (!_sheetsByPathAndSmoothness.TryGetValue(key, out var sheet))
        {
            sheet = new SpriteSheet(sheetRecord.Path, sheetRecord.Smooth);
            _sheetsByPathAndSmoothness.Add(key, sheet);
        }

        return spriteSheetService.GetTexture(sheet);
    }

    /// <summary>Something under the spritesheets folder changed on disk: every texture is read from its file again when next drawn.</summary>
    public void FilesChanged() => spriteSheetService.ForgetTextures();

    /// <summary>cell stretched over the rectangle topLeft and size describe, faded by alphaMultiplier.</summary>
    public void Draw<TTarget>(TTarget target, SpriteManifestCell cell, Vector2 topLeft, Vector2 size, float alphaMultiplier = 1f)
        where TTarget : ISpriteDrawTarget
    {
        if (sheets().SheetOf(cell) is not { } sheet || TextureOf(sheet) is not { } texture)
        {
            return;
        }

        var source = cell.SourceRectangleOn(sheet);
        var tint = cell.TintColor is { } cellTint ? Color.FromNonPremultiplied(cellTint.R, cellTint.G, cellTint.B, cellTint.A) : Color.White;
        SpriteRenderer.Draw(target, texture, new Rectangle(source.X, source.Y, source.Width, source.Height), topLeft, size, SpriteFit.Fill, tint * alphaMultiplier, SpriteCellTransform.Of(cell));
    }

    /// <summary>entry as the game's icons draw it: its own cell with its sizes, those whose sheet can't be drawn left out; null when it has no drawable cell of its own.</summary>
    public SpriteView? IconOf(SpriteManifestEntry entry)
    {
        if (entry.Cells is not [{ } own, ..] || ViewOf(own) is not { } ownView)
        {
            return null;
        }

        var sizes = entry.Sizes.Select(size => (size.Pixels, Sprite: ViewOf(size.Cell))).Where(static size => size.Sprite is not null).Select(static size => (size.Pixels, size.Sprite!.Value));
        return ownView with { Sizes = new SpriteSizes(sizes) };

        SpriteView? ViewOf(SpriteManifestCell cell) =>
            Sheets.SheetOf(cell) is { } sheet && sheetExists(sheet.Path) ? SpriteManifestResolver.ToSpriteView(cell, sheet, placement: null) : null;
    }

    /// <summary>icon drawn into a square of pixels at topLeft, as the game draws an icon that large.</summary>
    public void DrawIcon<TTarget>(TTarget target, SpriteView icon, FontStashTextMeasurer fontMeasurer, Vector2 topLeft, int pixels)
        where TTarget : ISpriteDrawTarget =>
        SpriteOrGlyphRenderer.Draw(target, spriteSheetService, icon, fontMeasurer, string.Empty, Color.White, topLeft, new Vector2(pixels, pixels), SpriteFit.Contain, Color.White);

    /// <summary>A flat rectangle's outline, thickness pixels wide, inside it.</summary>
    public static void DrawOutline<TTarget>(TTarget target, Rectangle rectangle, Color color, int thickness)
        where TTarget : ISpriteDrawTarget
    {
        target.FillRectangle(new Rectangle(rectangle.X, rectangle.Y, rectangle.Width, thickness), color, SpriteDrawStyle.Plain);
        target.FillRectangle(new Rectangle(rectangle.X, rectangle.Bottom - thickness, rectangle.Width, thickness), color, SpriteDrawStyle.Plain);
        target.FillRectangle(new Rectangle(rectangle.X, rectangle.Y, thickness, rectangle.Height), color, SpriteDrawStyle.Plain);
        target.FillRectangle(new Rectangle(rectangle.Right - thickness, rectangle.Y, thickness, rectangle.Height), color, SpriteDrawStyle.Plain);
    }
}
