using UIEngine.Fonts;
using UIEngine.Rendering;

namespace UIEngine.UI;

/// <summary>The services every element is built with: fonts, the colours text names, the sprites its icons are, the element pool and the render service.</summary>
/// <remarks>One per host, handed to every element constructor. A non-element takes only the services it uses, never this bundle.</remarks>
public sealed class ElementServices(FontService fontService, TextColorPalette textColors, SpriteSheetService spriteSheetService, ElementPoolService elementPoolService, UiRenderService renderService)
{
    public FontService FontService { get; } = fontService;

    public TextColorPalette TextColors { get; } = textColors;

    /// <summary>Where an icon in text (TextStyle.Icon) finds its sprite.</summary>
    public SpriteSheetService SpriteSheetService { get; } = spriteSheetService;

    public ElementPoolService ElementPoolService { get; } = elementPoolService;

    public UiRenderService RenderService { get; } = renderService;
}
