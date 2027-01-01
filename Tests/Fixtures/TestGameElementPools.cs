using Presentation.UI.Content;
using Presentation.UI.Details;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Fixtures;

/// <summary>Builds an ElementPoolService with the engine's elements (TestElementPoolServiceFactory) and the game's own ones that several windows share, drawing the test master's sprites.</summary>
internal static class TestGameElementPools
{
    /// <param name="createTextWindow">A TextWindow factory in place of the plain one, for a test that captures what it creates.</param>
    /// <param name="createTextBox">A TextBox factory in place of the plain one, for a test whose text boxes open a context menu.</param>
    public static ElementPoolService Create(FontService fontService, Func<ElementPoolService, TextWindow>? createTextWindow = null, Func<ElementPoolService, TextBox>? createTextBox = null)
    {
        var sprites = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        var pool = TestElementPoolServiceFactory.Create(fontService, createTextWindow, createTextBox, sprites);
        var services = TestElementServices.For(pool, fontService);
        pool.RegisterFactory(() => new RarityFrameElement(services, sprites));
        pool.RegisterFactory(() => new HotbarSlotElement(services));
        pool.RegisterFactory(() => new TooltipRowsElement(services));
        return pool;
    }
}
