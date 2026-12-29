using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using SpriteFormat;

namespace UIEngine.Rendering;

/// <summary>
/// Where sprites come from: the manifest that turns a sprite name into its cell (Sprites), and
/// the spritesheet textures those cells are cut from, loaded and cached by relative path.
/// </summary>
/// <remarks>
/// Mirrors FontService's directory/AppContext.BaseDirectory resolution convention. Construction
/// does no texture I/O and never touches graphicsDevice -- both happen lazily inside GetTexture,
/// on first request for a given path -- so this type is safe to construct in headless tests that
/// never call GetTexture.
/// </remarks>
public sealed class SpriteSheetService
{
    private readonly GraphicsDevice? _graphicsDevice;
    private readonly string _spritesheetsDirectory;
    private readonly Dictionary<(string Path, bool Smooth), LoadedSheet> _sheetsByPath = [];
    private readonly HashSet<string> _failedPaths = new(StringComparer.Ordinal);
    private readonly SpriteOpaqueParts _opaqueParts = new();
    private readonly Dictionary<(SpriteSheet Sheet, Rectangle Source, int SquareSize), Texture2D?> _smallSprites = [];
    private readonly DecodedSheets _decodedSheets;
    private int _texturesVersion;

    /// <summary>A sheet's texture, and which of its pixels are painted, both from the one decode of its file.</summary>
    private sealed record LoadedSheet(Texture2D Texture, SpritePaintMask PaintMask);

    /// <param name="graphicsDevice">
    /// Nullable so this type can be constructed in headless tests that never call GetTexture --
    /// real callers (UiEngineBootstrapper.Build) always pass a real device and always
    /// reach a real GetTexture call, so the null case only ever exercises the constructor.
    /// </param>
    /// <param name="spritesheetsDirectory">
    /// Directory containing spritesheet files, relative to the exe's output directory.
    /// Resolved against <see cref="AppContext.BaseDirectory"/> rather than the process's
    /// current working directory, same as FontService's fontsDirectory.
    /// </param>
    /// <param name="sprites">The loaded sprite manifest every sprite name is looked up in.</param>
    public SpriteSheetService(GraphicsDevice? graphicsDevice, string spritesheetsDirectory, SpriteManifestResolver sprites)
    {
        _graphicsDevice = graphicsDevice;
        _spritesheetsDirectory = spritesheetsDirectory;
        _decodedSheets = new DecodedSheets(DecodeFile);
        Sprites = sprites;
    }

    /// <summary>The loaded sprite manifest: a sprite's Guid to the cell it draws as.</summary>
    public SpriteManifestResolver Sprites { get; private set; }

    /// <summary>Changes each time ReplaceSprites swaps the manifest or ForgetTextures drops the pictures, so something that kept what either gave it (a resolved sprite, an image drawn from it) knows to make it again.</summary>
    public int SpritesVersion { get; private set; }

    /// <summary>Makes sprites the manifest every sprite is looked up in from now on -- between frames, as an editor's held edits change it; textures already loaded are kept by path.</summary>
    public void ReplaceSprites(SpriteManifestResolver sprites)
    {
        Sprites = sprites;
        SpritesVersion++;
    }

    /// <summary>sheet's texture, loaded the first time any sprite on it is drawn and kept on the sheet; null when its file can't be drawn -- a path leaving the folder, no file, or one that won't decode -- so its sprites draw their glyphs instead.</summary>
    /// <remarks>A sheet object made outside the resolver finds a texture already loaded for its path and smoothness, so no sheet is ever loaded twice; a path that failed is tried again only after ForgetTextures.</remarks>
    public Texture2D? GetTexture(SpriteSheet sheet)
    {
        if (sheet.Texture is { } kept && sheet.TextureVersion == _texturesVersion)
        {
            return kept;
        }

        var loaded = LoadSheet(sheet.RelativePath, sheet.Smooth);
        sheet.Texture = loaded?.Texture;
        sheet.PaintMask = loaded?.PaintMask;
        sheet.TextureVersion = _texturesVersion;
        return sheet.Texture;
    }

    /// <summary>sprite's figure, without its cell's empty margins, shrunk to fit a square of squareSize pixels and drawn at its own size (SmallSprites); null when it needs no shrinking or its sheet can't be read, so it is drawn from its sheet.</summary>
    /// <remarks>Made the first time it is asked for, from the sheet's pixels, read from its file again unless it was decoded a moment ago (DecodedSheets), and kept until ForgetTextures. Its cell's turn, flips and tint are left to whoever draws it.</remarks>
    public Texture2D? GetSmallSprite(SpriteView sprite, int squareSize)
    {
        if (_graphicsDevice is null || GetTexture(sprite.Sheet) is null || sprite.Sheet.PaintMask is not { } paintMask)
        {
            return null;
        }

        var key = (sprite.Sheet, sprite.SourceRectangle, squareSize);
        if (!_smallSprites.TryGetValue(key, out var smallSprite))
        {
            var painted = paintMask.PaintedIn(sprite.SourceRectangle);
            smallSprite = SmallSprites.SizeOf(new Point(painted.Width, painted.Height), squareSize) is { } size
                ? MakeSmallSprite(_graphicsDevice, sprite.Sheet.RelativePath, new Rectangle(sprite.SourceRectangle.X + painted.X, sprite.SourceRectangle.Y + painted.Y, painted.Width, painted.Height), size)
                : null;
            _smallSprites.Add(key, smallSprite);
        }

        return smallSprite;
    }

    /// <summary>The part of topLeft and size, where sprite is drawn, that its opaque pixels cover: the box around the figure without its cell's empty margins. All of it when the sheet can't be read.</summary>
    public Rectangle PaintedArea(SpriteView sprite, Vector2 topLeft, Vector2 size) =>
        _graphicsDevice is not null && GetTexture(sprite.Sheet) is not null && sprite.Sheet.PaintMask is { } paintMask
            ? _opaqueParts.PaintedArea(paintMask, sprite, topLeft, size)
            : SpriteOpaqueParts.AreaOf(new Rectangle(0, 0, 1, 1), new Point(1, 1), SpriteCellTransform.None, topLeft, size);

    /// <summary>Forgets every texture loaded and every path that failed, between frames, so each sheet is read from its file again when next drawn -- after its file changed on disk.</summary>
    public void ForgetTextures()
    {
        foreach (var loaded in _sheetsByPath.Values)
        {
            loaded.Texture.Dispose();
        }

        foreach (var smallSprite in _smallSprites.Values)
        {
            smallSprite?.Dispose();
        }

        _sheetsByPath.Clear();
        _smallSprites.Clear();
        _failedPaths.Clear();
        _opaqueParts.Clear();
        _decodedSheets.Clear();
        _texturesVersion++;
        SpritesVersion++;
    }

    private LoadedSheet? LoadSheet(string relativePath, bool smooth)
    {
        if (_sheetsByPath.TryGetValue((relativePath, smooth), out var loaded))
        {
            return loaded;
        }

        if (_failedPaths.Contains(relativePath))
        {
            return null;
        }

        if (SpriteFormat.SpriteSheetRecord.PathProblemOf(relativePath) is { } pathProblem)
        {
            return Fail(relativePath, pathProblem);
        }

        if (_graphicsDevice is null)
        {
            return null;
        }

        try
        {
            loaded = Upload(_graphicsDevice, DecodeFile(relativePath), smooth);
            _sheetsByPath.Add((relativePath, smooth), loaded);
            return loaded;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return Fail(relativePath, exception.Message);
        }
    }

    private string ResolvedPathOf(string relativePath) => Path.Combine(AppContext.BaseDirectory, _spritesheetsDirectory, relativePath);

    /// <summary>part of the sheet at relativePath at size; null when its file can no longer be read or no longer holds part.</summary>
    private Texture2D? MakeSmallSprite(GraphicsDevice graphicsDevice, string relativePath, Rectangle part, Point size)
    {
        try
        {
            var (sheetPixels, sheetWidth, sheetHeight) = _decodedSheets.Get(relativePath);
            if (!new Rectangle(0, 0, sheetWidth, sheetHeight).Contains(part))
            {
                return null;
            }

            var smallSprite = new Texture2D(graphicsDevice, size.X, size.Y);
            smallSprite.SetData(SmallSprites.Shrink(sheetPixels, sheetWidth, part, size));
            return smallSprite;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>Takes the paint mask from the pixels before they are premultiplied and uploaded. That changes decoded's pixels, so it is never one DecodedSheets keeps.</summary>
    private static LoadedSheet Upload(GraphicsDevice graphicsDevice, DecodedSheet decoded, bool smooth)
    {
        var (pixels, width, height) = decoded;
        var paintMask = new SpritePaintMask(pixels, width, height);
        if (smooth)
        {
            return new LoadedSheet(SmoothTextures.WithMipmaps(graphicsDevice, pixels, width, height), paintMask);
        }

        SmoothTextures.Premultiply(pixels);
        var texture = new Texture2D(graphicsDevice, width, height);
        texture.SetData(pixels);
        return new LoadedSheet(texture, paintMask);
    }

    private DecodedSheet DecodeFile(string relativePath)
    {
        using var stream = File.OpenRead(ResolvedPathOf(relativePath));
        Texture2D.TextureDataFromStreamEXT(stream, out var width, out var height, out var bytes);
        if (bytes is null || width <= 0 || height <= 0)
        {
            throw new InvalidOperationException("The image won't decode.");
        }

        return new DecodedSheet(MemoryMarshal.Cast<byte, Color>(bytes.AsSpan(0, width * height * 4)).ToArray(), width, height);
    }

    private LoadedSheet? Fail(string relativePath, string reason)
    {
        _failedPaths.Add(relativePath);
        Console.Error.WriteLine($"[Sprites] Spritesheet '{relativePath}' can't be drawn, so its sprites draw their glyphs: {reason}");
        return null;
    }
}
