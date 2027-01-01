using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace Cadence.Tests.UIEngine;

[TestClass]
[DoNotParallelize]
public sealed class ElementTooltipTests
{
    private static readonly Vector2 ScreenSize = new(1920, 1080);

    private ElementPoolService _pool = null!;
    private UiLayerStack _layers = null!;
    private UiInputController _input = null!;
    private Tooltip _tooltip = null!;

    [TestInitialize]
    public void Initialize()
    {
        _pool = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        _pool.RegisterFactory(() => new Tooltip(TestElementServices.For(_pool)));
        _layers = new UiLayerStack();
        var tooltipController = new TooltipController { ScreenBoundsOverrideForTests = new Rectangle(0, 0, (int)ScreenSize.X, (int)ScreenSize.Y) };
        tooltipController.Initialize(_pool, _layers);
        _tooltip = _layers[UiLayer.Tooltip].OfType<Tooltip>().Single();
        _input = new UiInputController(_layers, ScreenSize, new PointerState(), [], [], tooltipController: tooltipController);
    }

    [TestMethod]
    public void RestingOnAButtonWithTooltipText_ShowsItOnlyOnceTheDelayHasPassed()
    {
        var button = AddButton("Inventory");

        Hover(button.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate) - 1);
        Assert.IsFalse(_tooltip.IsVisible);

        Hover(button.Rectangle.Center, 1);
        Assert.IsTrue(_tooltip.IsVisible);
        Assert.AreEqual("Inventory", _tooltip.OriginalText);
    }

    [TestMethod]
    public void EveryTooltip_HasAWhiteOuterGlow_SoItStandsApartFromAWindowOfItsOwnColours()
    {
        Assert.IsTrue(_tooltip.IsGlowing);
        Assert.AreEqual(WindowPalette.TooltipGlow, _tooltip.GlowColor);
        Assert.AreEqual(GlowMode.ExteriorFade, _tooltip.GlowMode);
    }

    [TestMethod]
    public void AnElementsTooltipTitle_ShowsAboveItsText_AndAnElementWithoutOneShowsNoTitle()
    {
        var titled = AddButton("Opens your bag.");
        titled.TooltipTitle = "Inventory";

        Hover(titled.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));

        Assert.AreEqual("Inventory", _tooltip.TitleText.Text);
        Assert.AreEqual("Opens your bag.", _tooltip.OriginalText);

        titled.TooltipTitle = null;
        Hover(new Point(1000, 1000), 1);
        Hover(titled.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));

        Assert.AreEqual(string.Empty, _tooltip.TitleText.Text);
    }

    [TestMethod]
    public void LeavingTheButton_HidesTheTooltip()
    {
        var button = AddButton("Inventory");
        Hover(button.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));

        Hover(new Point(1000, 1000), 1);

        Assert.IsFalse(_tooltip.IsVisible);
    }

    [TestMethod]
    public void PressingTheButton_HidesTheTooltipAndRestartsTheWait()
    {
        var button = AddButton("Inventory");
        var center = button.Rectangle.Center;
        Hover(center, HoverDelays.FramesFor(HoverActionDelay.Immediate));

        _input.Update(new KeyboardState(), new MouseState(center.X, center.Y, 0, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
        Assert.IsFalse(_tooltip.IsVisible);

        Hover(center, 1);
        Assert.IsFalse(_tooltip.IsVisible);
    }

    [TestMethod]
    public void AButtonWithNoTooltipText_ShowsNothing()
    {
        var button = AddButton(null);

        Hover(button.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate) * 2);

        Assert.IsFalse(_tooltip.IsVisible);
    }

    [TestMethod]
    public void ATitleButtonWithTooltipText_ShowsIt()
    {
        var window = _pool.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 100), Size = new Vector2(300, 200), MaximumSize = ScreenSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, CanUserClose = true },
        });
        window.Initialize();
        _layers.Add(UiLayer.DynamicHud, window);
        var closeButton = window.TitleButtons[0];

        Hover(closeButton.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));

        Assert.IsTrue(_tooltip.IsVisible);
        Assert.AreEqual("Close", _tooltip.OriginalText);
    }

    [TestMethod]
    public void TheMinimizeTitleButton_NamesWhatItWillDoInEitherState()
    {
        var window = _pool.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 100), Size = new Vector2(300, 200), MaximumSize = ScreenSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, ShowTitleWhenMinimized = true, CanUserMinimize = true },
        });
        window.Initialize();
        _layers.Add(UiLayer.DynamicHud, window);
        var minimizeButton = window.TitleButtons[0];

        Hover(minimizeButton.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));
        Assert.AreEqual("Minimize", _tooltip.OriginalText);

        window.SetDisplayMode(ElementDisplayMode.Minimized);
        Hover(minimizeButton.Rectangle.Center, 1);
        Assert.AreEqual("Restore", _tooltip.OriginalText);
    }

    [TestMethod]
    public void AChildInsideAButton_ShowsItsOwnTooltip_AndTheRestOfTheButtonShowsTheButtons()
    {
        var button = AddButton("Inventory");
        var keyLabel = button.ShowKeyLabel("I");
        keyLabel.TooltipText = "Key: I";

        Hover(keyLabel.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));
        Assert.AreEqual("Key: I", _tooltip.OriginalText);

        Hover(new Point(button.Rectangle.Right - 3, button.Rectangle.Bottom - 3), HoverDelays.FramesFor(HoverActionDelay.Immediate) + 1);
        Assert.AreEqual("Inventory", _tooltip.OriginalText);
    }

    [TestMethod]
    public void ArrowToARadioOption_ShowsItsTooltip_UntilThePointerIsUsed()
    {
        _pool.RegisterFactory(() => new RadioButton(TestElementServices.For(_pool)));
        _pool.RegisterFactory(() => new RadioGroup(TestElementServices.For(_pool)));
        var group = _pool.CreateElement<RadioGroup>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 100), Size = new Vector2(200, RadioGroup.HeightFor(2)), DisplayMode = ElementDisplayMode.Fixed },
        });
        group.Configure([new RadioOption("First", "About the first"), new RadioOption("Second", "About the second")], 0, Color.Black, Color.Gold, Color.Gray);
        group.Initialize();
        _layers.Add(UiLayer.DynamicHud, group);
        _input.FocusElement(group.OptionButton(0));
        Hover(new Point(1000, 1000), 1);

        _input.Update(new KeyboardState(Keys.Down), new MouseState(1000, 1000, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
        Hover(new Point(1000, 1000), HoverDelays.FramesFor(HoverActionDelay.Immediate));
        Assert.IsTrue(_tooltip.IsVisible);
        Assert.AreEqual("About the second", _tooltip.OriginalText);

        var controlWithNoTooltip = AddButton(null, new Vector2(500, 100));
        Hover(controlWithNoTooltip.Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate) * 2);
        Assert.IsFalse(_tooltip.IsVisible);

        Hover(group.OptionButton(0).ChildElements.OfType<Label>().Single().Rectangle.Center, HoverDelays.FramesFor(HoverActionDelay.Immediate));
        Assert.AreEqual("About the first", _tooltip.OriginalText);
    }

    private Button AddButton(string? tooltipText, Vector2? position = null)
    {
        var button = _pool.CreateElement<Button>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = position ?? new Vector2(100, 100), Size = new Vector2(40, 40), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
        });
        button.Initialize();
        button.TooltipText = tooltipText;
        _layers.Add(UiLayer.DynamicHud, button);
        return button;
    }

    private void Hover(Point position, int frames)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            _input.Update(new KeyboardState(), new MouseState(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
        }
    }
}
