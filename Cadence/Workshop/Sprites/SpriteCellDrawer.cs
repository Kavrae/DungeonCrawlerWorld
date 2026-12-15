using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SpriteFormat;
using UIEngine.Rendering;

namespace Workshop.Sprites;

/// <summary>Draws a manifest cell -- its sheet's pixels, turned, flipped and tinted as the cell says -- the way the map draws a sprite (SpriteRenderer), so a preview through the sprite effect looks as the game does.</summary>
/// <param name="sheets">The sheets as they are held now: read on every draw, so an edit to a sheet's grid shows at once.</param>
/// <param name="sheetExists">Whether a sheet path names a PNG in the spritesheets folder that can be drawn; a cell on any other draws nothing (the Error List names it).</param>
/// <param name="reachBox">The reach of the game's projection, which sprites are held to (WorkshopHostOptions.SpriteReachBox).</param>
public sealed class SpriteCellDrawer(SpriteSheetService spriteSheetService, Func<SpriteSheets> sheets, Func<string, bool> sheetExists, SpriteReachBox reachBox)
{
    /// <summary>The sheets cells are drawn from, as they are held now.</summary>
    public SpriteSheets Sheets => sheets();

    /// <summary>Whether a sheet path is a file in the spritesheets folder.</summary>
    public bool SheetExists(string sheetPath) => sheetExists(sheetPath);

    /// <summary>The box sprites are held to: the reach of the game's projection.</summary>
    public SpriteReachBox ReachBox => reachBox;

    private readonly Dictionary<string, SpriteSheet> _sheetsByPath = new(StringComparer.Ordinal);

    /// <summary>The texture of the sheet at path, or null when its file can't be drawn now (asked again on each call, so a file put there later draws once FilesChanged has been told).</summary>
    public Texture2D? TextureOf(string sheetPath)
    {
        if (!sheetExists(sheetPath))
        {
            return null;
        }

        if (!_sheetsByPath.TryGetValue(sheetPath, out var sheet))
        {
            sheet = new SpriteSheet(sheetPath);
            _sheetsByPath.Add(sheetPath, sheet);
        }

        return spriteSheetService.GetTexture(sheet);
    }

    /// <summary>Something under the spritesheets folder changed on disk: every texture is read from its file again when next drawn.</summary>
    public void FilesChanged() => spriteSheetService.ForgetTextures();

    /// <summary>cell stretched over the rectangle topLeft and size describe, faded by alphaMultiplier.</summary>
    public void Draw<TTarget>(TTarget target, SpriteManifestCell cell, Vector2 topLeft, Vector2 size, float alphaMultiplier = 1f)
        where TTarget : ISpriteDrawTarget
    {
        if (sheets().SheetOf(cell) is not { } sheet || TextureOf(sheet.Path) is not { } texture)
        {
            return;
        }

        var source = cell.SourceRectangleOn(sheet);
        var tint = cell.TintColor is { } cellTint ? new Color(cellTint.R, cellTint.G, cellTint.B, cellTint.A) : Color.White;
        SpriteRenderer.Draw(target, texture, new Rectangle(source.X, source.Y, source.Width, source.Height), topLeft, size, SpriteFit.Fill, tint * alphaMultiplier, SpriteCellTransform.Of(cell));
    }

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
