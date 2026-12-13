using Microsoft.Xna.Framework.Graphics;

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
    private readonly Dictionary<string, Texture2D> _texturesByPath = new(StringComparer.Ordinal);
    private readonly HashSet<string> _failedPaths = new(StringComparer.Ordinal);
    private int _texturesVersion;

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
        ArgumentException.ThrowIfNullOrWhiteSpace(spritesheetsDirectory);

        _graphicsDevice = graphicsDevice;
        _spritesheetsDirectory = spritesheetsDirectory;
        Sprites = sprites;
    }

    /// <summary>The loaded sprite manifest: a sprite's Guid to the cell it draws as.</summary>
    public SpriteManifestResolver Sprites { get; private set; }

    /// <summary>Changes each time ReplaceSprites swaps the manifest, so something that kept what the old one resolved knows to resolve again.</summary>
    public int SpritesVersion { get; private set; }

    /// <summary>Makes sprites the manifest every sprite is looked up in from now on -- between frames, as an editor's held edits change it; textures already loaded are kept by path.</summary>
    public void ReplaceSprites(SpriteManifestResolver sprites)
    {
        Sprites = sprites;
        SpritesVersion++;
    }

    /// <summary>sheet's texture, loaded the first time any sprite on it is drawn and kept on the sheet; null when its file can't be drawn -- a path leaving the folder, no file, or one that won't decode -- so its sprites draw their glyphs instead.</summary>
    /// <remarks>A sheet object made outside the resolver finds a texture already loaded for its path, so no sheet is ever loaded twice; a path that failed is tried again only after ForgetTextures.</remarks>
    public Texture2D? GetTexture(SpriteSheet sheet)
    {
        if (sheet.Texture is { } kept && sheet.TextureVersion == _texturesVersion)
        {
            return kept;
        }

        sheet.Texture = LoadTexture(sheet.RelativePath);
        sheet.TextureVersion = _texturesVersion;
        return sheet.Texture;
    }

    /// <summary>Forgets every texture loaded and every path that failed, between frames, so each sheet is read from its file again when next drawn -- after its file changed on disk.</summary>
    public void ForgetTextures()
    {
        foreach (var texture in _texturesByPath.Values)
        {
            texture.Dispose();
        }

        _texturesByPath.Clear();
        _failedPaths.Clear();
        _texturesVersion++;
    }

    private Texture2D? LoadTexture(string relativePath)
    {
        if (_texturesByPath.TryGetValue(relativePath, out var loaded))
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

        var resolvedPath = Path.Combine(AppContext.BaseDirectory, _spritesheetsDirectory, relativePath);
        FileStream stream;
        try
        {
            stream = File.OpenRead(resolvedPath);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Fail(relativePath, exception.Message);
        }

        using (stream)
        {
            ArgumentNullException.ThrowIfNull(_graphicsDevice);
            try
            {
                var texture = Texture2D.FromStream(_graphicsDevice, stream);
                _texturesByPath.Add(relativePath, texture);
                return texture;
            }
            catch (Exception exception) when (exception is InvalidOperationException or ArgumentException)
            {
                return Fail(relativePath, exception.Message);
            }
        }
    }

    private Texture2D? Fail(string relativePath, string reason)
    {
        _failedPaths.Add(relativePath);
        Console.Error.WriteLine($"[Sprites] Spritesheet '{relativePath}' can't be drawn, so its sprites draw their glyphs: {reason}");
        return null;
    }
}
