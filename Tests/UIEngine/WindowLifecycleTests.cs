using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class WindowLifecycleTests
{
    private static Window CreateWindowAt(ElementPoolService windowService, Vector2 position) =>
        windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(100, 100), DisplayMode = ElementDisplayMode.Fixed },
        });

    private static (UiLayerStack Layers, WindowLifecycle<Window> Lifecycle, ElementPoolService WindowService) CreateOpenLifecycle()
    {
        var layers = new UiLayerStack();
        var windowService = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        var lifecycle = new WindowLifecycle<Window>(() => CreateWindowAt(windowService, new Vector2(0, 0)), () => false, layers, () => { });
        lifecycle.Open();
        return (layers, lifecycle, windowService);
    }

    private static Window AddAbove(UiLayerStack layers, ElementPoolService windowService, Vector2 position)
    {
        var above = CreateWindowAt(windowService, position);
        above.Initialize();
        layers.Add(UiLayer.DynamicHud, above);
        layers.MeasureAndArrangeRoots();
        return above;
    }

    [TestMethod]
    public void Toggle_WhileFrontmost_ClosesTheWindow()
    {
        var (layers, lifecycle, _) = CreateOpenLifecycle();
        layers.MeasureAndArrangeRoots();

        lifecycle.Toggle();

        Assert.IsNull(lifecycle.Window);
    }

    [TestMethod]
    public void Toggle_WhileAnotherWindowCoversPartOfIt_BringsItToTheFront()
    {
        var (layers, lifecycle, windowService) = CreateOpenLifecycle();
        var window = lifecycle.Window!;
        var above = AddAbove(layers, windowService, new Vector2(50, 50));

        lifecycle.Toggle();

        Assert.AreSame(window, lifecycle.Window);
        CollectionAssert.AreEqual(new Element[] { above, window }, layers[UiLayer.DynamicHud].ToArray());
    }

    [TestMethod]
    public void Toggle_WhileALaterWindowLiesBesideIt_ClosesTheWindow()
    {
        var (layers, lifecycle, windowService) = CreateOpenLifecycle();
        AddAbove(layers, windowService, new Vector2(300, 0));

        lifecycle.Toggle();

        Assert.IsNull(lifecycle.Window);
    }
}
