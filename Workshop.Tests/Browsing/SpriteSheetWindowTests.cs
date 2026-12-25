using Builders.Sprites;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using Workshop.Palettes;
using Workshop.Sprites;

namespace Workshop.Tests.Browsing;

/// <summary>The Sprites tab's sheet pane, as the element pool hands it out.</summary>
[TestClass]
[DoNotParallelize]
public sealed class SpriteSheetWindowTests
{
    private static readonly SpriteSheets Sheets = TestSpriteSheets.Of("sheet.png");

    [TestMethod]
    public void ThePaneHandedOutAgain_AfterItWasClosed_BuildsItsSheetAgain()
    {
        var render = new UiRenderService();
        var pool = new ElementPoolService();
        var layers = new UiLayerStack();
        var services = new ElementServices(TestFonts.Shared, TestTextColors.Empty, TestSpriteServices.Empty, pool, render);
        var drawer = new SpriteCellDrawer(new SpriteSheetService(null, "Spritesheets", SpriteManifestResolver.Load(Path.Combine(AppContext.BaseDirectory, "Definitions", "Master", SpriteManifest.FileName), global::Presentation.MapRendering.GameMapView.PlacementRules)), () => Sheets, static _ => false, global::Presentation.MapRendering.GameMapView.Projection, gameTileWidth: 64f);
        pool.RegisterFactory(() => new Window(services));
        pool.RegisterFactory(() => new TextWindow(services));
        pool.RegisterFactory(() => new Label(services));
        pool.RegisterFactory(() => new Button(services));
        pool.RegisterFactory(() => new NumericField(services));
        pool.RegisterFactory(() => new Dropdown(services));
        var dropdowns = new DropdownController(pool, render) { ScreenBoundsOverrideForTests = new Rectangle(0, 0, 1600, 900) };
        dropdowns.Initialize(layers);
        pool.RegisterFactory(() => new DropdownField(services, dropdowns));
        pool.RegisterFactory(() => new SpriteSheetView(services));
        pool.RegisterFactory(() => new SpriteSheetWindow(services, drawer));
        var entry = new SpriteManifestEntry("Crate", [TestSpriteSheets.Cell("sheet.png", 1, 0)]) { Id = Guid.NewGuid() };

        var first = Open(pool, entry);
        Assert.IsTrue(first.ChildElements.OfType<SpriteSheetView>().Any());
        pool.CloseElement(first);

        var second = Open(pool, entry);
        Assert.AreSame(first, second, "The pool hands the same pane out again.");
        Assert.IsTrue(second.ChildElements.OfType<SpriteSheetView>().Any(), "Its sheet is built again, not left as it was closed.");
    }

    [TestMethod]
    public void ASheetViewHandedOutAgain_HasTheStandardBackground()
    {
        var pool = new ElementPoolService();
        var services = new ElementServices(TestFonts.Shared, TestTextColors.Empty, TestSpriteServices.Empty, pool, new UiRenderService());
        pool.RegisterFactory(() => new SpriteSheetView(services));

        var first = pool.CreateElement<SpriteSheetView>(null, new ElementOptions());
        Assert.AreEqual(SpritesTabPalette.ViewBackground, first.ContentColor);
        first.SetContentColor(Color.Magenta);
        pool.CloseElement(first);

        var second = pool.CreateElement<SpriteSheetView>(null, new ElementOptions());
        Assert.AreSame(first, second);
        Assert.AreEqual(SpritesTabPalette.ViewBackground, second.ContentColor);
    }

    private static SpriteSheetWindow Open(ElementPoolService pool, SpriteManifestEntry entry)
    {
        var window = pool.CreateElement<SpriteSheetWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { MaximumSize = new Vector2(600, 800), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Sheet", ShowBorder = true },
        });
        window.Configure(entry, 560f);
        window.Initialize();
        return window;
    }
}
