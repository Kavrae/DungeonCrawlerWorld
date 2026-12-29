using Engine.ECS.Components;
using Engine.ECS.Systems;
using Game.Modules.AbilityScores;
using Game.Views;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI.AbilityScores;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Tests.Presentation;

/// <summary>The Ability Scores window's hover popup, through the real input controller.</summary>
[TestClass]
[DoNotParallelize]
public sealed class AbilityScoreWindowTests
{
    private const int PlayerEntityId = 1;

    private ElementPoolService _pool = null!;
    private UiLayerStack _layers = null!;
    private TooltipController _tooltipController = null!;
    private UiInputController _input = null!;

    [TestInitialize]
    public void Initialize()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(20, 10));
        foreach (var type in Enum.GetValues<AbilityScoreType>())
        {
            AbilityScoreEffects.Grant(componentManager, PlayerEntityId, type, 5);
        }

        _pool = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        var services = TestElementServices.For(_pool, TestFonts.Shared);
        _pool.RegisterFactory(() => new Tooltip(services));
        _pool.RegisterFactory(() => new TextDivider(services));
        _pool.RegisterFactory(() => new AbilityScoreColumnHeader(services));
        _pool.RegisterFactory(() => new AbilityScoreModifierRow(services));
        _pool.RegisterFactory(() => new AbilityScoreWindow(services, new AbilityScoreView(componentManager), new StatModifierView(componentManager), TestActionSources.Naming(), new SimulationClock()));
        _layers = new UiLayerStack();
        _tooltipController = new TooltipController { ScreenBoundsOverrideForTests = ControlTestHarness.ScreenBounds };
        _tooltipController.Initialize(_pool, _layers);
        _input = new UiInputController(_layers, ControlTestHarness.ScreenSize, new PointerState(), [], []) { StartTextInput = static () => { }, StopTextInput = static () => { } };
    }

    private AbilityScoreWindow OpenWindow()
    {
        var window = _pool.CreateElement<AbilityScoreWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(20, 20), Size = new Vector2(600, 300), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { CanUserClose = true },
        });
        window.Configure(PlayerEntityId, _tooltipController);
        window.Closed += _ =>
        {
            _tooltipController.Hide(window);
            _layers.Remove(UiLayer.DynamicHud, window);
        };
        window.Initialize();
        _layers.Add(UiLayer.DynamicHud, window);
        return window;
    }

    private void HoverFor(AbilityScoreWindow window, Point position, int frameCount)
    {
        for (var frame = 0; frame < frameCount; frame++)
        {
            _input.Update(default, new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
            window.Update(new GameTime());
        }
    }

    private static AbilityScoreColumnHeader MiddleHeader(AbilityScoreWindow window)
    {
        var headers = window.ChildElements.OfType<AbilityScoreColumnHeader>().ToArray();
        return headers[headers.Length / 2];
    }

    /// <summary>Hovers the middle header, the one the last-in, first-out pool hands back to its own column.</summary>
    [TestMethod]
    public void ReopeningTheWindowUnderAStillPointer_WaitsTheWholeDelayAgain()
    {
        var tooltip = _layers[UiLayer.Tooltip].OfType<Tooltip>().Single();
        var window = OpenWindow();
        var header = MiddleHeader(window);
        var overHeader = header.Rectangle.Center;
        HoverFor(window, overHeader, HoverDelays.FramesFor(HoverActionDelay.Immediate));
        Assert.IsTrue(tooltip.IsVisible);

        window.Close();
        Assert.IsFalse(tooltip.IsVisible);
        window = OpenWindow();
        Assert.AreSame(header, MiddleHeader(window), "Sanity check: the reopened window hovers the same pooled header.");

        HoverFor(window, overHeader, HoverDelays.FramesFor(HoverActionDelay.Immediate) - 1);
        Assert.IsFalse(tooltip.IsVisible);
        HoverFor(window, overHeader, 1);
        Assert.IsTrue(tooltip.IsVisible);
    }
}
