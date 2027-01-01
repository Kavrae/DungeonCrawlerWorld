using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Cadence.Tests.UIEngine;

/// <summary>Tooltips are drawn over everything, are never hit, and hold nothing but what they show -- the pointer tests through a real UiInputController.</summary>
[TestClass]
[DoNotParallelize]
public sealed class TooltipLayerTests
{
    private ElementPoolService _pool = null!;
    private UiLayerStack _layers = null!;
    private DropdownController _dropdowns = null!;
    private TooltipController _tooltipController = null!;
    private UiInputController _input = null!;
    private Tooltip _tooltip = null!;

    [TestInitialize]
    public void Initialize()
    {
        _pool = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        _pool.RegisterFactory(() => new Tooltip(TestElementServices.For(_pool, TestFonts.Shared)));
        _layers = new UiLayerStack();
        _dropdowns = TestElementPoolServiceFactory.CreateDropdownController(_pool, _layers);
        _tooltipController = new TooltipController { ScreenBoundsOverrideForTests = ControlTestHarness.ScreenBounds };
        _tooltipController.Initialize(_pool, _layers);
        _tooltip = _layers[UiLayer.Tooltip].OfType<Tooltip>().Single();
        _input = new UiInputController(_layers, ControlTestHarness.ScreenSize, new PointerState(), [], [], _dropdowns, _tooltipController) { StartTextInput = static () => { }, StopTextInput = static () => { } };
    }

    [TestMethod]
    public void Tooltips_AreDrawnOverEveryOtherLayer()
    {
        Assert.AreEqual(UiLayer.Tooltip, UiLayerStack.LayersAscending()[^1]);
    }

    /// <summary>A tooltip is drawn below and right of the cursor, so one for a menu's first row covers the rows under it.</summary>
    [TestMethod]
    [DataRow(false, DisplayName = "Nothing paused behind it")]
    [DataRow(true, DisplayName = "In menu mode")]
    public void AMenuRowUnderAnotherRowsTooltip_IsStillHoveredAndClicked(bool isInMenuMode)
    {
        if (isInMenuMode)
        {
            OpenMenuWindow();
        }

        var chosen = string.Empty;
        _dropdowns.OpenAt(new Vector2(300, 200),
        [
            new DropdownOption("First", null, Enabled: true, () => chosen = "First") { TooltipText = "A tooltip long enough to cover the rows below,\non several lines,\nso the next rows are under it." },
            new DropdownOption("Second", null, Enabled: true, () => chosen = "Second"),
            new DropdownOption("Third", null, Enabled: true, () => chosen = "Third"),
        ]);
        var firstRow = _dropdowns.Menu.OptionRows[0]!;
        var thirdRow = _dropdowns.Menu.OptionRows[2]!;
        for (var frame = 0; frame < HoverDelays.FramesFor(HoverActionDelay.Immediate); frame++)
        {
            Update(firstRow.Rectangle.Center, ButtonState.Released);
        }

        Assert.IsTrue(_tooltip.IsVisible);
        var underTooltip = Rectangle.Intersect(thirdRow.Rectangle, _tooltip.Rectangle);
        Assert.IsFalse(underTooltip.IsEmpty, "The tooltip must cover part of the row, or this tests nothing.");

        Update(underTooltip.Center, ButtonState.Released);
        Assert.IsTrue(thirdRow.IsPointerOver);
        Assert.IsFalse(_tooltip.IsPointerOver);

        // Shown again, so the click itself is made through it.
        _tooltip.IsVisible = true;
        Update(underTooltip.Center, ButtonState.Pressed);
        _tooltip.IsVisible = true;
        Update(underTooltip.Center, ButtonState.Released);

        Assert.AreEqual("Third", chosen);
    }

    [TestMethod]
    public void AnOpenMenu_HidesATooltipThatIsntForIt_WhichIsShownAgainOnceItCloses()
    {
        _tooltipController.Show(this, new Rectangle(300, 250, 40, 40), PopupAnchor.North, Vector2.Zero, new Vector2(300, 300), "Shown once");
        Assert.IsTrue(_tooltip.IsVisible);

        _dropdowns.OpenAt(new Vector2(300, 200), [new DropdownOption("Option", null, Enabled: true, () => { })]);
        Update(new Point(1500, 900), ButtonState.Released);
        Assert.IsFalse(_tooltip.IsVisible);

        _tooltipController.Show(this, new Rectangle(300, 250, 40, 40), PopupAnchor.North, Vector2.Zero, new Vector2(300, 300), "Shown again");
        Assert.IsFalse(_tooltip.IsVisible, "Shown while the menu is open, it waits for the menu to close.");

        _dropdowns.Close();
        Update(new Point(1500, 900), ButtonState.Released);

        Assert.IsTrue(_tooltip.IsVisible);
        Assert.AreEqual("Shown again", _tooltip.OriginalText);
    }

    [TestMethod]
    public void ATooltipHiddenByItsOwnerWhileAMenuIsOpen_IsNotShownAgain()
    {
        _tooltipController.Show(this, new Rectangle(300, 250, 40, 40), PopupAnchor.North, Vector2.Zero, new Vector2(300, 300), "Text");
        _dropdowns.OpenAt(new Vector2(300, 200), [new DropdownOption("Option", null, Enabled: true, () => { })]);
        Update(new Point(1500, 900), ButtonState.Released);

        _tooltipController.Hide(this);
        _dropdowns.Close();
        Update(new Point(1500, 900), ButtonState.Released);

        Assert.IsFalse(_tooltip.IsVisible);
    }

    [TestMethod]
    public void AControlsTooltip_IsHiddenWhileItsListIsOpen()
    {
        var first = AddButtonTo(out var window, "First");
        var second = AddButton(window, "Second", 60);
        _input.FocusElement(first);
        Update(new Point(1500, 900), ButtonState.Released);
        _input.Update(new KeyboardState(Keys.Tab), new MouseState(1500, 900, 0, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));
        RestAt(new Point(1500, 900));
        Assert.AreSame(second, _input.FocusedElement);
        Assert.IsTrue(_tooltip.IsVisible, "Tab shows the tooltip of the control it reaches.");

        _dropdowns.OpenBelow(second, [new DropdownOption("Option", null, Enabled: true, () => { })]);
        RestAt(new Point(1500, 900));

        Assert.IsFalse(_tooltip.IsVisible);
    }

    /// <summary>Otherwise it would hold menu mode open, or stop Escape closing the real menu window.</summary>
    [TestMethod]
    public void ATooltipAddedInMenuMode_IsNotAMenuWindow()
    {
        var menuWindow = OpenMenuWindow();
        var tooltip = CreateReadOnlyWindow();

        _layers.Add(UiLayer.Tooltip, tooltip);

        Assert.IsFalse(_layers.IsMenuWindow(tooltip));
        Assert.AreSame(menuWindow, _layers.TopmostMenuWindow);

        _layers.Remove(UiLayer.Tooltip, tooltip);
        _layers.CloseMenuWindow(menuWindow);

        Assert.IsFalse(_layers.IsMenuModeActive);
    }

    private void RestAt(Point position)
    {
        for (var frame = 0; frame < HoverDelays.FramesFor(HoverActionDelay.Immediate); frame++)
        {
            Update(position, ButtonState.Released);
        }
    }

    private Button AddButtonTo(out Window window, string tooltipText)
    {
        window = CreateWindow(new ElementChromeOptions());
        _layers.Add(UiLayer.DynamicHud, window);
        return AddButton(window, tooltipText, 0);
    }

    private Button AddButton(Window window, string tooltipText, int left)
    {
        var button = _pool.CreateElement<Button>(window, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(left, 0), Size = new Vector2(50, 24), DisplayMode = ElementDisplayMode.Fixed },
        });
        button.TooltipText = tooltipText;
        window.AddChild(button);
        return button;
    }

    private Window OpenMenuWindow()
    {
        var menuWindow = CreateWindow(new ElementChromeOptions());
        _layers.Add(UiLayer.DynamicHud, menuWindow);
        _layers.OpenMenuWindow(menuWindow);
        return menuWindow;
    }

    private void Update(Point position, ButtonState leftButton) =>
        _input.Update(new KeyboardState(), new MouseState(position.X, position.Y, 0, leftButton, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released));

    private Window CreateWindow(ElementChromeOptions chrome, bool canContainChildren = true)
    {
        var window = _pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = canContainChildren },
            Layout = new ElementLayoutOptions { Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = chrome,
        });
        window.Initialize();
        return window;
    }

    private Window CreateReadOnlyWindow() => CreateWindow(new ElementChromeOptions { ShowTitle = true, CanUserFocus = false });

    [TestMethod]
    public void AWindowOnlyToBeRead_CanBeATooltip()
    {
        var window = CreateReadOnlyWindow();

        _layers.Add(UiLayer.Tooltip, window);

        Assert.IsTrue(_layers.Contains(UiLayer.Tooltip, window));
    }

    [TestMethod]
    public void AControl_IsRefusedAsATooltip()
    {
        AssertRefused(_pool.CreateElement<Button>(null, new ElementOptions { Chrome = new ElementChromeOptions { CanUserFocus = false } }));
        AssertRefused(_pool.CreateElement<TextBox>(null, new ElementOptions { Chrome = new ElementChromeOptions { CanUserFocus = false } }));
        AssertRefused(_pool.CreateElement<Dropdown>(null, new ElementOptions { Chrome = new ElementChromeOptions { CanUserFocus = false } }));
    }

    [TestMethod]
    public void AWindowHoldingMoreThanItShows_IsRefusedAsATooltip()
    {
        AssertRefused(WindowWith(static (pool, window) => window.AddChild(pool.CreateElement<Label>(window, new ElementOptions()))));
        AssertRefused(WindowWith(static (_, window) => window.AddTitleButton(Window.BuildTitleButton(window, "?"))));
        AssertRefused(WindowWith(static (_, window) => window.TooltipText = "A tooltip's tooltip"));
        AssertRefused(WindowWith(static (_, window) => window.OnRightClicked = static _ => { }));

        Window WindowWith(Action<ElementPoolService, Window> add)
        {
            var window = CreateReadOnlyWindow();
            add(_pool, window);
            return window;
        }
    }

    [TestMethod]
    public void AWindowTheUserCanChange_IsRefusedAsATooltip()
    {
        AssertRefused(CreateWindow(new ElementChromeOptions { CanUserFocus = true }));
        AssertRefused(CreateWindow(new ElementChromeOptions { CanUserFocus = false, CanUserMove = true }));
        AssertRefused(CreateWindow(new ElementChromeOptions { CanUserFocus = false, CanUserResize = true }));
        AssertRefused(CreateWindow(new ElementChromeOptions { CanUserFocus = false, CanUserClose = true }));
        AssertRefused(CreateWindow(new ElementChromeOptions { CanUserFocus = false, CanUserMinimize = true }));
    }

    private void AssertRefused(Element element)
    {
        Assert.ThrowsExactly<ArgumentException>(() => _layers.Add(UiLayer.Tooltip, element));
        Assert.IsFalse(_layers.Contains(UiLayer.Tooltip, element));

        // Nothing refused as a tooltip is held to the rule: it is an ordinary element.
        element.TooltipText = "Allowed";
    }

    [TestMethod]
    public void ATooltip_RefusesMoreThanItShows_UntilItLeavesTheLayer()
    {
        var window = CreateReadOnlyWindow();
        _layers.Add(UiLayer.Tooltip, window);

        Assert.ThrowsExactly<InvalidOperationException>(() => window.AddChild(_pool.CreateElement<Label>(window, new ElementOptions())));
        Assert.ThrowsExactly<InvalidOperationException>(() => window.AddTitleButton(Window.BuildTitleButton(window, "?")));
        Assert.ThrowsExactly<InvalidOperationException>(() => window.TooltipText = "A tooltip's tooltip");
        Assert.ThrowsExactly<InvalidOperationException>(() => window.OnRightClicked = static _ => { });
        Assert.IsEmpty(window.ChildElements);
        Assert.IsEmpty(window.TitleButtons);

        _layers.Remove(UiLayer.Tooltip, window);
        window.TooltipText = "Allowed";

        Assert.AreEqual("Allowed", window.TooltipText?.Text);
    }
}
