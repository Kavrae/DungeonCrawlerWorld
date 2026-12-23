using Presentation.UI.Details;
using Microsoft.Xna.Framework;
using Presentation.UI.Content;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.UIEngine;

/// <summary>Builds an ElementPoolService with Window/Button/Label/IconElement/Dropdown/Toggle/TextWindow/TextBox factories registered (Label and IconElement because buttons and toggles show their content through them, Toggle because a menu's checkbox rows are toggles) -- replaces what ElementPoolService's own constructor used to do, before that moved to ElementFactoryRegistry. Button is included here (not left for individual tests to register) since any test that creates a CanUserClose/CanUserMinimize window pulls one in via CloseBehavior/MinimizeRestoreBehavior; Dropdown likewise, since any test that constructs a DropdownController pulls one in via its own Initialize; HotbarSlotElement, since any test that hosts a HotbarContent pulls its slots in.</summary>
internal static class TestElementPoolServiceFactory
{
    /// <summary>Stand-in screen size for anything that would otherwise need a real GraphicsDevice.Viewport.Bounds -- unavailable headlessly. Matches PlayerHealthBarContentTests' own ScreenBounds constant.</summary>
    private static readonly Rectangle ScreenBounds = new(0, 0, 1920, 1080);

    /// <param name="createTextWindow">A TextWindow factory in place of the plain one, for a test that captures what it creates.</param>
    /// <param name="createTextBox">A TextBox factory in place of the plain one, for a test whose text boxes open a context menu.</param>
    public static ElementPoolService Create(FontService fontService, Func<ElementPoolService, TextWindow>? createTextWindow = null, Func<ElementPoolService, TextBox>? createTextBox = null)
    {
        var pool = new ElementPoolService();
        var services = TestElementServices.For(pool, fontService);
        pool.RegisterFactory(() => new Window(services));
        pool.RegisterFactory(() => new Button(services));
        pool.RegisterFactory(() => new Label(services));
        pool.RegisterFactory(() => new IconElement(services, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver)));
        pool.RegisterFactory(() => new Dropdown(services));
        pool.RegisterFactory(() => new Toggle(services));
        pool.RegisterFactory(() => createTextWindow?.Invoke(pool) ?? new TextWindow(services));
        pool.RegisterFactory(() => createTextBox?.Invoke(pool) ?? new TextBox(services));
        pool.RegisterFactory(() => new RarityFrameElement(services, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver)));
        pool.RegisterFactory(() => new HotbarSlotElement(services));
        pool.RegisterFactory(() => new TooltipRowsElement(services));
        return pool;
    }

    /// <summary>Constructs and initializes a ContextMenuController over a DropdownController with ScreenBoundsOverrideForTests already set, since UiRenderService.GraphicsDevice is never wired up headlessly -- see DropdownController's own doc comment on that property. Takes the caller's own UiLayerStack (rather than always minting a fresh one) so a test can still share it with other elements that need the same layer stack, e.g. a TextBox opening this same controller's menu.</summary>
    public static ContextMenuController CreateContextMenuController(ElementPoolService elementPoolService, UiLayerStack layers)
    {
        return new ContextMenuController(CreateDropdownController(elementPoolService, layers));
    }

    /// <summary>A DropdownController initialized into layers, clamped to a stand-in screen.</summary>
    public static DropdownController CreateDropdownController(ElementPoolService elementPoolService, UiLayerStack layers)
    {
        var dropdownController = new DropdownController(elementPoolService, TestElementServices.RenderFor(elementPoolService)) { ScreenBoundsOverrideForTests = ScreenBounds };
        dropdownController.Initialize(layers);
        return dropdownController;
    }
}
