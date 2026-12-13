using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI;

namespace UIEngine.Bootstrap;

/// <summary>
/// Constructs the window framework's services: fonts, the sprite effect and its batch, the render service everything is
/// drawn through, label drawing, the sprite manifest and its sheets, and the element pool. Deliberately not a copy of Engine's module/dependency-validating Bootstrapper -- the service set is
/// small and fixed, so it doesn't need that machinery. UiEngineContext.RegisterFrameworkElementFactories registers
/// UIEngine's own controls; a host's own types register with ElementPoolService.RegisterFactory, not a second module system.
/// </summary>
public static class UiEngineBootstrapper
{
    /// <param name="spriteManifest">The sprites every sprite Guid is looked up in, loaded and checked by the host (SpriteManifest.Load: the master table, or every content layer's), each record that fails left out and listed (SpriteManifestResolver.ManifestProblems).</param>
    /// <param name="effectsDirectory">Content effects, relative to the exe's output directory (SpriteEffectService); need not exist. A refused override of the sprite effect is reported to Console.Error.</param>
    /// <param name="fontFamilyFiles">The fonts everything is drawn in, within fontsDirectory.</param>
    /// <param name="textColorsByName">The colours formatted text can name; a name it lacks is reported to Console.Error.</param>
    public static UiEngineContext Build(GraphicsDevice graphicsDevice, string fontsDirectory, FontFamilyFiles fontFamilyFiles, IReadOnlyDictionary<string, Color> textColorsByName, string spritesheetsDirectory, SpriteFormat.SpriteManifest spriteManifest, string effectsDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fontsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(spritesheetsDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(effectsDirectory);

        var fontService = new FontService(fontsDirectory, fontFamilyFiles);
        var textColors = new TextColorPalette(textColorsByName, Console.Error);
        var spriteEffectService = new SpriteEffectService(graphicsDevice, effectsDirectory, Console.Error);
        var spriteEffectBatch = new SpriteEffectBatch(graphicsDevice, spriteEffectService.SpriteEffect);
        var sprites = new SpriteManifestResolver(spriteManifest);
        var spriteSheetService = new SpriteSheetService(graphicsDevice, spritesheetsDirectory, sprites);
        var renderService = new UiRenderService();
        var elementPoolService = new ElementPoolService();

        return new UiEngineContext(fontService, textColors, spriteEffectService, spriteEffectBatch, renderService, spriteSheetService, elementPoolService);
    }
}