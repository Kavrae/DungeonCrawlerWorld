using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Floors;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using Presentation.UI.Menus;
using Tests.UIEngine;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using Effect = Game.Effects.Effect;

namespace Tests.Presentation;

/// <summary>
/// Covers UiInputController's mouse press/release tracking (Window Chrome Phase A0) and its
/// unified hit-test/raise-to-front/interaction-state-machine (Phase A1), via its internal
/// Update(KeyboardState, MouseState) overload -- the seam that lets a test drive synthetic
/// input without a real Keyboard/Mouse device (see InternalsVisibleTo in Presentation.csproj).
/// UiInputController had zero test coverage before Phase A0.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class UiInputControllerTests
{
    private static readonly KeyboardState NoKeys = new();

    /// <summary>Generous enough that ordinary press/drag tests never hit the screen-bounds clamp -- that clamp gets its own dedicated tests, with a deliberately small screen size.</summary>
    private static readonly Vector2 LargeScreenSize = new(2000, 2000);

    private static MouseState MouseAt(int x, int y, ButtonState leftButton) =>
        new(x, y, 0, leftButton, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private static MouseState MouseAtWithScroll(int x, int y, int scrollWheelValue) =>
        new(x, y, scrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private static MouseState MouseAtWithRightButton(int x, int y, ButtonState rightButton) =>
        new(x, y, 0, ButtonState.Released, ButtonState.Released, rightButton, ButtonState.Released, ButtonState.Released);

    private static ElementPoolService CreateWindowService() => TestElementPoolServiceFactory.Create(TestFonts.Shared);

    /// <summary>
    /// Test-only convenience matching UiInputController's old four-list constructor shape --
    /// builds a fresh UiLayerStack from the four tier lists (copying each element in, not
    /// wrapping the lists themselves) since production code now only ever constructs
    /// UiInputController from a real UiLayerStack (see ShellBootstrapper). Kept here, not as
    /// a shim on UiLayerStack/UiInputController themselves, so test convenience shapes this test
    /// file, not production API surface.
    /// </summary>
    private static ComponentManager NewComponentManager() =>
        BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));

    private static UiInputController CreateController(
        IReadOnlyList<Element> baseElements, IReadOnlyList<Element> staticHudElements, IReadOnlyList<Element> dynamicHudElements, IReadOnlyList<Element> userElements,
        Vector2 screenSize, HotbarController? hotbarController = null, ComponentManager? componentManager = null, IPlayerQuery? playerQuery = null, ItemCatalog? itemCatalog = null, MapViewState? mapViewState = null, EventBus? eventBus = null)
    {
        var layers = new UiLayerStack();
        foreach (var element in baseElements)
        {
            layers.Add(UiLayer.Base, element);
        }
        foreach (var element in staticHudElements)
        {
            layers.Add(UiLayer.StaticHud, element);
        }
        foreach (var element in dynamicHudElements)
        {
            layers.Add(UiLayer.DynamicHud, element);
        }
        foreach (var element in userElements)
        {
            layers.Add(UiLayer.User, element);
        }
        return TestUiInputController.Create(layers, screenSize, componentManager ?? NewComponentManager(), playerQuery ?? TestPlayerQuery.NoPlayer, eventBus ?? new EventBus(), itemCatalog ?? new ItemCatalog(), hotbarController, mapViewState: mapViewState);
    }

    /// <summary>Records HandleRightDragStart/HandleRightDrag calls, so UiInputController's right-button wiring (hit-test on press, total-delta-since-start on every held frame) can be verified end-to-end without a real MapWindow.</summary>
    private sealed class RightDragSpyWindow(ElementServices services) : Window(services)
    {
        public int DragStartCallCount { get; private set; }
        public int DragEndCallCount { get; private set; }
        public int RightClickTapCallCount { get; private set; }
        public Point LastRightClickTapPosition { get; private set; }
        public List<Vector2> DragDeltas { get; } = [];

        protected override void OnRightDragStartAction() => DragStartCallCount++;
        protected override void OnRightDragAction(Vector2 totalPixelDeltaSinceStart) => DragDeltas.Add(totalPixelDeltaSinceStart);
        protected override void OnRightDragEndAction() => DragEndCallCount++;
        protected override bool OnRightClickTapAction(Point position)
        {
            RightClickTapCallCount++;
            LastRightClickTapPosition = position;
            return true;
        }
    }

    private static RightDragSpyWindow CreateRightDragSpyWindow(ElementPoolService windowService, FontService fontService, Vector2 relativePosition)
    {
        windowService.RegisterFactory<RightDragSpyWindow>(() => new RightDragSpyWindow(TestElementServices.For(windowService, fontService)));
        var window = windowService.CreateElement<RightDragSpyWindow>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = relativePosition, Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
        });
        window.Initialize();
        return window;
    }

    private static Window CreateRootWindowWithCloseButton(ElementPoolService windowService, Vector2 relativePosition)
    {
        var window = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = relativePosition, Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Test", CanUserClose = true },
        });
        window.Initialize();
        return window;
    }

    /// <summary>No CanUserClose (so no title buttons to intercept the click) -- lets a press over HeaderRectangle resolve to a Move interaction instead.</summary>
    private static Window CreateMovableWindow(ElementPoolService windowService, Vector2 relativePosition)
    {
        var window = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = relativePosition, Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Movable", CanUserMove = true },
        });
        window.Initialize();
        return window;
    }

    /// <summary>ShowBorder=true (GetResizeEdgesAt requires a border to grab) and an explicit MaximumSize well past the starting size, so growing it in a test isn't silently clamped back down (see BuildWindow's MaximumSize default).</summary>
    private static Window CreateResizableWindow(ElementPoolService windowService, Vector2 relativePosition, Vector2? maximumSize = null, Vector2? minimumSize = null)
    {
        var window = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions
            {
                RelativePosition = relativePosition,
                Size = new Vector2(200, 100),
                MinimumSize = minimumSize ?? Vector2.Zero,
                MaximumSize = maximumSize ?? new Vector2(600, 500),
                DisplayMode = ElementDisplayMode.Fixed,
            },
            Chrome = new ElementChromeOptions { ShowBorder = true, CanUserResize = true },
        });
        window.Initialize();
        return window;
    }

    /// <summary>Fixed-size with a much taller content than the window (see TextWindowScrollingTests for the underlying scroll-bounds math) -- just enough overflow for mouse-wheel dispatch tests to have something to scroll.</summary>
    private static TextWindow CreateScrollableTextWindow(ElementPoolService windowService, Vector2 relativePosition)
    {
        var longText = string.Join(' ', Enumerable.Repeat("word", 200));
        var window = windowService.CreateElement<TextWindow>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = relativePosition, Size = new Vector2(150, 30), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { CanUserScrollVertical = true },
            Text = new TextOptions { Text = longText },
        });
        window.Initialize();
        return window;
    }

    /// <summary>
    /// Records every key routed via IWindowContent.HandleKeyPress and counts calls to
    /// HandleHotkeys -- used to observe UiInputController's routing (RouteKeyPressesToFocusedWindow/
    /// RouteHotkeysToFocusedWindow) without needing a real MapWindow or text-input control.
    /// </summary>
    private sealed class RecordingKeyContent : IElementContent
    {
        public List<Keys> PressedKeys { get; } = [];
        public int HotkeyCallCount { get; private set; }
        public List<char> TypedCharacters { get; } = [];

        public void Initialize(Window hostWindow)
        {
        }

        public void Update(GameTime gameTime)
        {
        }

        public void DrawContent(GameTime gameTime)
        {
        }

        public bool HandleKeyPress(Keys key)
        {
            PressedKeys.Add(key);
            return true;
        }
        public void HandleHotkeys(KeyboardState keyboardState, KeyboardState previousKeyboardState) => HotkeyCallCount++;
        public void HandleTextInput(string text) => TypedCharacters.AddRange(text);
    }

    /// <summary>A plain titled window with a RecordingKeyContent attached, for focus/key-routing tests.</summary>
    private static (Window Window, RecordingKeyContent Content) CreateFocusableWindowWithContent(ElementPoolService windowService, Vector2 relativePosition)
    {
        var window = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = relativePosition, Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Test" },
        });
        var content = new RecordingKeyContent();
        window.SetContent(content);
        window.Initialize();
        return (window, content);
    }

    [TestMethod]
    public void ReleasingTheMouse_ClearsPressedPressable()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var closeButton = window.TitleButtons[0];
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = closeButton.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(closeButton, controller.PressedPressable);

        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.IsNull(controller.PressedPressable);
    }

    [TestMethod]
    public void ReleasingTheMouse_ClearsIsPressedOnTheButton()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var closeButton = window.TitleButtons[0];
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = closeButton.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.IsTrue(closeButton.IsPressed);

        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.IsFalse(closeButton.IsPressed);
    }

    [TestMethod]
    public void PressingAwayFromAnyButton_LeavesPressedPressableNull()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        // Well inside the window's content area, nowhere near its title/close button.
        var contentPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(contentPoint.X, contentPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(contentPoint.X, contentPoint.Y, ButtonState.Pressed));

        Assert.IsNull(controller.PressedPressable);
    }

    /// <summary>
    /// Regression guard: click routing (e.g. Close actually closing the window) must still
    /// work once the pressed-visual and press/release tracking were added -- it now fires on
    /// release rather than press (see Update's release branch), so pressing alone must NOT
    /// close the window; only the release does.
    /// </summary>
    [TestMethod]
    public void PressingThenReleasingCloseButton_ClosesTheWindow()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var closeButton = window.TitleButtons[0];
        var closed = false;
        window.Closed += _ => closed = true;
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = closeButton.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.IsFalse(closed);

        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.IsTrue(closed);
    }

    /// <summary>
    /// The other half of the fire-on-release fix: dragging off the button entirely before
    /// releasing must cancel the click, not fire it against whatever the release position
    /// happens to land on (here, nothing -- well outside the window).
    /// </summary>
    [TestMethod]
    public void PressingCloseButton_ThenReleasingAwayFromTheWindow_DoesNotCloseIt()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var closeButton = window.TitleButtons[0];
        var closed = false;
        window.Closed += _ => closed = true;
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = closeButton.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X + 1000, pressPoint.Y + 1000, ButtonState.Released));

        Assert.IsFalse(closed);
    }

    /// <summary>
    /// Two root windows with non-overlapping bounds -- pressing the earlier one (index 0)
    /// must move it to the end of rootWindows, exactly like Window.RaiseToFront does for a
    /// child within a parent's own list (see UiInputController.RaiseToFront).
    /// </summary>
    [TestMethod]
    public void PressingARootWindow_RaisesItToTheEndOfRootWindows()
    {
        var windowService = CreateWindowService();
        var windowA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var windowB = CreateRootWindowWithCloseButton(windowService, new Vector2(400, 400));
        var layers = new UiLayerStack();
        layers.Add(UiLayer.Base, windowA);
        layers.Add(UiLayer.Base, windowB);
        var controller = TestUiInputController.Create(layers, LargeScreenSize, NewComponentManager(), TestPlayerQuery.NoPlayer, new EventBus(), new ItemCatalog());

        var pressPoint = windowA.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        CollectionAssert.AreEqual(new[] { windowB, windowA }, layers[UiLayer.Base].ToArray());
    }

    /// <summary>
    /// Two root windows sharing identical bounds (so their close buttons land at the same
    /// screen position) -- the hit-test must resolve to whichever is topmost (last in
    /// rootWindows), never the one drawn behind it.
    /// </summary>
    [TestMethod]
    public void PressingOverlappingRootWindows_HitsOnlyTheTopmostOne()
    {
        var windowService = CreateWindowService();
        var back = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var front = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var backClosed = false;
        var frontClosed = false;
        back.Closed += _ => backClosed = true;
        front.Closed += _ => frontClosed = true;
        var controller = CreateController([back, front], [], [], [], LargeScreenSize);

        var pressPoint = front.TitleButtons[0].Rectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.IsTrue(frontClosed);
        Assert.IsFalse(backClosed);
    }

    /// <summary>
    /// A base window and a DynamicHud window sharing identical bounds -- the DynamicHud tier
    /// must win the hit-test regardless of list order, mirroring notifications always floating
    /// above ordinary windows (see the plan's four-tier design).
    /// </summary>
    [TestMethod]
    public void PressingOverlappingWindows_DynamicHudWins_EvenWhenCheckedSecond()
    {
        var windowService = CreateWindowService();
        var baseWindow = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var dynamicHudWindow = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var baseClosed = false;
        var dynamicHudClosed = false;
        baseWindow.Closed += _ => baseClosed = true;
        dynamicHudWindow.Closed += _ => dynamicHudClosed = true;
        var controller = CreateController([baseWindow], [], [dynamicHudWindow], [], LargeScreenSize);

        var pressPoint = dynamicHudWindow.TitleButtons[0].Rectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.IsTrue(dynamicHudClosed);
        Assert.IsFalse(baseClosed);
    }

    /// <summary>Pressing a movable window's title bar (away from any button) starts a Move interaction and snapshots its position/size for the drag.</summary>
    [TestMethod]
    public void PressingATitleBar_OnAMovableWindow_StartsMoveAndCapturesDragStart()
    {
        var windowService = CreateWindowService();
        var window = CreateMovableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(ElementDragInteractionKind.Move, controller.ActiveInteraction.Kind);
        Assert.AreSame(window, controller.ActiveInteraction.Element);
        Assert.AreEqual(window.RelativePosition, controller.DragStartRelativePosition);
        Assert.AreEqual(window.CurrentSize, controller.DragStartSize);
    }

    /// <summary>Moving the mouse while a drag is held recomputes DragDelta -- Phase D wires Resize the same way, via SetBounds.</summary>
    [TestMethod]
    public void HoldingAMoveDrag_UpdatesDragDeltaEachFrame()
    {
        var windowService = CreateWindowService();
        var window = CreateMovableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X + 15, pressPoint.Y + 5, ButtonState.Pressed));

        Assert.AreEqual(new Vector2(15, 5), controller.DragDelta);
    }

    /// <summary>Window Chrome Phase C: holding a Move drag actually repositions the window, dragStartRelativePosition plus the accumulated delta, every held frame.</summary>
    [TestMethod]
    public void HoldingAMoveDrag_MovesTheWindowByTheDragDelta()
    {
        var windowService = CreateWindowService();
        var window = CreateMovableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X + 15, pressPoint.Y + 5, ButtonState.Pressed));

        Assert.AreEqual(new Vector2(65, 65), window.RelativePosition);
    }

    /// <summary>
    /// A window tiled by its parent (Horizontal/Vertical) has its RelativePosition recomputed
    /// on every AddChildWindow/RemoveChildWindow -- dragging it would just be fought by the
    /// next re-tile, so Window.TryHitTestInteraction (via HasFreePosition) must not even offer
    /// a Move interaction for it, regardless of CanUserMove.
    /// </summary>
    [TestMethod]
    public void PressingATitleBar_OnATiledChildWindow_DoesNotStartAMove()
    {
        var windowService = CreateWindowService();
        var parent = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Horizontal },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 100), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.Initialize();

        var child = windowService.CreateElement<Window>(parent, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Tiled", CanUserMove = true },
        });
        parent.AddChild(child);
        var controller = CreateController([parent], [], [], [], LargeScreenSize);

        var pressPoint = child.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.AreNotEqual(ElementDragInteractionKind.Move, controller.ActiveInteraction.Kind);
    }

    /// <summary>Releasing the mouse ends the interaction entirely, not just PressedPressable -- ActiveInteraction must go back to NotHit for the next press to start clean.</summary>
    [TestMethod]
    public void ReleasingAfterAMove_ClearsActiveInteraction()
    {
        var windowService = CreateWindowService();
        var window = CreateMovableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreEqual(ElementDragInteractionKind.Move, controller.ActiveInteraction.Kind);

        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.AreEqual(ElementInteraction.NotHit, controller.ActiveInteraction);
    }

    /// <summary>Window Chrome Phase D: pressing a resizable window's right border edge starts a Resize interaction flagged for that edge.</summary>
    [TestMethod]
    public void PressingARightBorderEdge_OnAResizableWindow_StartsResizeWithRightEdge()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.BorderRightRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(ElementDragInteractionKind.Resize, controller.ActiveInteraction.Kind);
        Assert.AreEqual(ResizeEdges.Right, controller.ActiveInteraction.Edges);
    }

    /// <summary>Dragging the right edge grows the window's width by the drag delta with no position change -- the left edge stays visually fixed.</summary>
    [TestMethod]
    public void HoldingARightEdgeResize_GrowsWidthWithNoPositionChange()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.BorderRightRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X + 40, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(new Vector2(240, 100), window.CurrentSize);
        Assert.AreEqual(new Vector2(50, 60), window.RelativePosition);
    }

    /// <summary>
    /// Dragging the left edge must derive the position shift from the actual size change, not
    /// the raw drag delta, so the window's right edge stays exactly where it started (the
    /// classic "resize from the left" expectation) -- relativePosition.X + size.X (the right
    /// edge, in this root window's own coordinate space) must be unchanged before and after.
    /// </summary>
    [TestMethod]
    public void HoldingALeftEdgeResize_ShrinksWidthAndKeepsTheRightEdgeFixed()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);
        var rightEdgeBeforeDrag = window.RelativePosition.X + window.CurrentSize.X;

        var pressPoint = window.BorderLeftRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X + 40, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(new Vector2(160, 100), window.CurrentSize);
        Assert.AreEqual(new Vector2(90, 60), window.RelativePosition);
        Assert.AreEqual(rightEdgeBeforeDrag, window.RelativePosition.X + window.CurrentSize.X);
    }

    /// <summary>
    /// Dragging the left edge past WindowMaximumSize must clamp the width AND keep deriving the
    /// position shift from the clamped size (not the raw delta) -- otherwise the right edge
    /// would drift once the drag exceeds the maximum, the exact bug the plan called out.
    /// </summary>
    [TestMethod]
    public void HoldingALeftEdgeResize_PastMaximumSize_ClampsWidthAndKeepsTheRightEdgeFixed()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60), maximumSize: new Vector2(250, 500));
        var controller = CreateController([window], [], [], [], LargeScreenSize);
        var rightEdgeBeforeDrag = window.RelativePosition.X + window.CurrentSize.X;

        var pressPoint = window.BorderLeftRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        // Dragging left by 100 would grow the width to 300 (200 + 100), past the 250 maximum.
        controller.Update(NoKeys, MouseAt(pressPoint.X - 100, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(250, window.CurrentSize.X);
        Assert.AreEqual(rightEdgeBeforeDrag, window.RelativePosition.X + window.CurrentSize.X);
    }

    /// <summary>A corner combines two edges in one drag -- bottom-right grows both dimensions independently.</summary>
    [TestMethod]
    public void HoldingABottomRightCornerResize_GrowsBothDimensions()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = new Point(window.Rectangle.Right - 2, window.Rectangle.Bottom - 2);
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreEqual(ResizeEdges.Bottom | ResizeEdges.Right, controller.ActiveInteraction.Edges);

        controller.Update(NoKeys, MouseAt(pressPoint.X + 30, pressPoint.Y + 20, ButtonState.Pressed));

        Assert.AreEqual(new Vector2(230, 120), window.CurrentSize);
    }

    /// <summary>WrapContent/Fill windows compute size from content/parent, not SetSize/SetBounds -- offering a Resize interaction there would start a drag that visibly does nothing.</summary>
    [TestMethod]
    public void PressingABorderEdge_OnANonFixedResizableWindow_DoesNotStartResize()
    {
        var windowService = CreateWindowService();
        var window = windowService.CreateElement<TextWindow>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(50, 60), MaximumSize = new Vector2(400, 300), DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions { ShowBorder = true, CanUserResize = true },
            Text = new TextOptions { Text = "Hello" },
        });
        window.Initialize();
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.BorderRightRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.AreNotEqual(ElementDragInteractionKind.Resize, controller.ActiveInteraction.Kind);
    }

    /// <summary>A tiled child's size is recomputed on the next AddChildWindow/RemoveChildWindow -- same HasFreePosition gate as Move, applied to Resize too.</summary>
    [TestMethod]
    public void PressingABorderEdge_OnATiledChildWindow_DoesNotStartResize()
    {
        var windowService = CreateWindowService();
        var parent = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Horizontal },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 100), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.Initialize();

        var child = windowService.CreateElement<Window>(parent, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(200, 100), MaximumSize = new Vector2(600, 500), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, CanUserResize = true },
        });
        parent.AddChild(child);
        var controller = CreateController([parent], [], [], [], LargeScreenSize);

        var pressPoint = child.BorderRightRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.AreNotEqual(ElementDragInteractionKind.Resize, controller.ActiveInteraction.Kind);
    }

    /// <summary>New requirement: dragging must not move a root window off-screen -- it should stop at the screen's right/bottom edge instead of continuing to follow the mouse.</summary>
    [TestMethod]
    public void HoldingAMoveDrag_StopsAtTheScreensRightAndBottomEdges()
    {
        var windowService = CreateWindowService();
        var window = CreateMovableWindow(windowService, new Vector2(50, 60));
        var smallScreen = new Vector2(300, 200);
        var controller = CreateController([window], [], [], [], smallScreen);

        var pressPoint = window.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X + 1000, pressPoint.Y + 1000, ButtonState.Pressed));

        // 200x100 window on a 300x200 screen: furthest it can go is (100, 100).
        Assert.AreEqual(new Vector2(100, 100), window.RelativePosition);
    }

    /// <summary>The other side of the same requirement -- dragging toward/past the top-left must stop at (0, 0), not go negative.</summary>
    [TestMethod]
    public void HoldingAMoveDrag_StopsAtTheScreensTopAndLeftEdges()
    {
        var windowService = CreateWindowService();
        var window = CreateMovableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X - 1000, pressPoint.Y - 1000, ButtonState.Pressed));

        Assert.AreEqual(Vector2.Zero, window.RelativePosition);
    }

    /// <summary>
    /// A child window must stay within its parent's content rectangle, not just the screen --
    /// the same clamp, just against a different bound (GetPositionBounds).
    /// </summary>
    [TestMethod]
    public void HoldingAMoveDrag_OnAChildWindow_StopsAtTheParentsContentEdges()
    {
        var windowService = CreateWindowService();
        var parent = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Floating },
            Layout = new ElementLayoutOptions { Size = new Vector2(300, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.Initialize();
        var child = windowService.CreateElement<Window>(parent, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(10, 10), Size = new Vector2(50, 50), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Child", CanUserMove = true },
        });
        parent.AddChild(child);
        var controller = CreateController([parent], [], [], [], LargeScreenSize);

        var pressPoint = child.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X + 1000, pressPoint.Y + 1000, ButtonState.Pressed));

        Assert.AreEqual(parent.ContentSize - child.CurrentSize, child.RelativePosition);
    }

    private static (Window Parent, Window Child) CreateParentWithChild(ElementPoolService windowService, Vector2 parentPosition)
    {
        var parent = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Floating },
            Layout = new ElementLayoutOptions { RelativePosition = parentPosition, Size = new Vector2(300, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.Initialize();
        var child = windowService.CreateElement<Window>(parent, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(10, 10), Size = new Vector2(50, 50), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.AddChild(child);
        return (parent, child);
    }

    [TestMethod]
    public void PointerOverAChild_MarksItAndItsAncestors_AndMovingOffClearsBoth()
    {
        var windowService = CreateWindowService();
        var (parent, child) = CreateParentWithChild(windowService, Vector2.Zero);
        var controller = CreateController([parent], [], [], [], LargeScreenSize);

        var overChild = child.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(overChild.X, overChild.Y, ButtonState.Released));
        Assert.IsTrue(child.IsPointerOver);
        Assert.IsTrue(parent.IsPointerOver);

        controller.Update(NoKeys, MouseAt(250, 150, ButtonState.Released));
        Assert.IsFalse(child.IsPointerOver);
        Assert.IsTrue(parent.IsPointerOver);

        controller.Update(NoKeys, MouseAt(1500, 1500, ButtonState.Released));
        Assert.IsFalse(parent.IsPointerOver);
    }

    [TestMethod]
    public void PointerOverAnElementUnderAnotherWindow_IsNotOverIt()
    {
        var windowService = CreateWindowService();
        var (parent, child) = CreateParentWithChild(windowService, Vector2.Zero);
        var coveringWindow = CreateMovableWindow(windowService, Vector2.Zero);
        var controller = CreateController([], [], [parent, coveringWindow], [], LargeScreenSize);

        var overChild = child.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(overChild.X, overChild.Y, ButtonState.Released));

        Assert.IsTrue(coveringWindow.IsPointerOver);
        Assert.IsFalse(child.IsPointerOver);
        Assert.IsFalse(parent.IsPointerOver);
    }

    [TestMethod]
    public void AChildAddedUnderAStillPointer_IsOverIt_WithoutTheMouseMoving()
    {
        var windowService = CreateWindowService();
        var (parent, child) = CreateParentWithChild(windowService, Vector2.Zero);
        var controller = CreateController([parent], [], [], [], LargeScreenSize);
        var point = new Point(150, 120);
        controller.Update(NoKeys, MouseAt(point.X, point.Y, ButtonState.Released));
        Assert.IsTrue(parent.IsPointerOver);

        var addedChild = windowService.CreateElement<Window>(parent, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(100, 80), Size = new Vector2(100, 100), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.AddChild(addedChild);
        controller.Update(NoKeys, MouseAt(point.X, point.Y, ButtonState.Released));

        Assert.IsTrue(addedChild.Rectangle.Contains(point), "Sanity check: the new child sits under the pointer.");
        Assert.IsTrue(addedChild.IsPointerOver);
        Assert.IsFalse(child.IsPointerOver);
    }

    [TestMethod]
    public void AnElementClosedWhileHovered_IsNotOverWhenItsPoolHandsItOutAgain()
    {
        var windowService = CreateWindowService();
        var (parent, child) = CreateParentWithChild(windowService, Vector2.Zero);
        var controller = CreateController([parent], [], [], [], LargeScreenSize);
        var overChild = child.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(overChild.X, overChild.Y, ButtonState.Released));
        Assert.IsTrue(child.IsPointerOver);

        windowService.CloseElement(child);
        var reused = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(1000, 1000), Size = new Vector2(50, 50), DisplayMode = ElementDisplayMode.Fixed },
        });

        Assert.AreSame(child, reused, "Sanity check: the pool hands the closed window back.");
        Assert.IsFalse(reused.IsPointerOver);
    }

    /// <summary>
    /// Resizing from the left edge past the screen's left boundary must stop the left edge at
    /// x=0 rather than letting it go negative -- and (mirroring Phase D's own clamp-drift
    /// requirement) must shrink the size to compensate rather than just clamping position and
    /// leaving the right edge to drift.
    /// </summary>
    [TestMethod]
    public void HoldingALeftEdgeResize_StopsAtTheScreensLeftEdge()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60), maximumSize: new Vector2(1000, 1000));
        var smallScreen = new Vector2(300, 200);
        var controller = CreateController([window], [], [], [], smallScreen);
        var rightEdgeBeforeDrag = window.RelativePosition.X + window.CurrentSize.X;

        var pressPoint = window.BorderLeftRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X - 1000, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(0, window.RelativePosition.X);
        Assert.AreEqual(rightEdgeBeforeDrag, window.RelativePosition.X + window.CurrentSize.X);
    }

    /// <summary>Growing the right edge past the screen's right boundary must shrink to fit rather than pushing the window (or its right edge) off-screen.</summary>
    [TestMethod]
    public void HoldingARightEdgeResize_StopsAtTheScreensRightEdge()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60), maximumSize: new Vector2(1000, 1000));
        var smallScreen = new Vector2(300, 200);
        var controller = CreateController([window], [], [], [], smallScreen);

        var pressPoint = window.BorderRightRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(pressPoint.X + 1000, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(300, window.RelativePosition.X + window.CurrentSize.X);
    }

    /// <summary>
    /// New requirement: resize handles must be comfortably wider than the (often 1px) visual
    /// border -- a point a few pixels off the exact edge, which the old border-rectangle-based
    /// hit-test would have missed entirely, must still start a resize.
    /// </summary>
    [TestMethod]
    public void PressingSeveralPixelsFromTheRightEdge_StillStartsAResize()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        // 5px in from the right edge, vertically centered (well clear of the corner zones).
        var pressPoint = new Point(window.Rectangle.Right - 5, window.Rectangle.Y + (int)(window.CurrentSize.Y / 2));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(ElementDragInteractionKind.Resize, controller.ActiveInteraction.Kind);
        Assert.AreEqual(ResizeEdges.Right, controller.ActiveInteraction.Edges);
    }

    /// <summary>New requirement: hovering (no press) over a resize handle sets the matching directional OS cursor.</summary>
    [TestMethod]
    public void HoveringOverARightBorderEdge_SetsTheSizeWECursor()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var hoverPoint = window.BorderRightRectangle.Center;
        controller.Update(NoKeys, MouseAt(hoverPoint.X, hoverPoint.Y, ButtonState.Released));

        Assert.AreEqual(MouseCursor.SizeWE, controller.CurrentCursor);
    }

    [TestMethod]
    public void HoveringOverATopBorderEdge_SetsTheSizeNSCursor()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var hoverPoint = window.BorderTopRectangle.Center;
        controller.Update(NoKeys, MouseAt(hoverPoint.X, hoverPoint.Y, ButtonState.Released));

        Assert.AreEqual(MouseCursor.SizeNS, controller.CurrentCursor);
    }

    [TestMethod]
    public void HoveringOverATopLeftCorner_SetsTheSizeNWSECursor()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var hoverPoint = new Point(window.Rectangle.X + 2, window.Rectangle.Y + 2);
        controller.Update(NoKeys, MouseAt(hoverPoint.X, hoverPoint.Y, ButtonState.Released));

        Assert.AreEqual(MouseCursor.SizeNWSE, controller.CurrentCursor);
    }

    [TestMethod]
    public void HoveringOverATopRightCorner_SetsTheSizeNESWCursor()
    {
        var windowService = CreateWindowService();
        var window = CreateResizableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var hoverPoint = new Point(window.Rectangle.Right - 2, window.Rectangle.Y + 2);
        controller.Update(NoKeys, MouseAt(hoverPoint.X, hoverPoint.Y, ButtonState.Released));

        Assert.AreEqual(MouseCursor.SizeNESW, controller.CurrentCursor);
    }

    [TestMethod]
    public void HoveringOverAMovableWindowsTitleBar_SetsTheSizeAllCursor()
    {
        var windowService = CreateWindowService();
        var window = CreateMovableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var hoverPoint = window.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(hoverPoint.X, hoverPoint.Y, ButtonState.Released));

        Assert.AreEqual(MouseCursor.SizeAll, controller.CurrentCursor);
    }

    [TestMethod]
    public void HoveringOverPlainContent_SetsTheArrowCursor()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var hoverPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(hoverPoint.X, hoverPoint.Y, ButtonState.Released));

        Assert.AreEqual(MouseCursor.Arrow, controller.CurrentCursor);
    }

    /// <summary>
    /// While a resize drag is held, the cursor must reflect the drag in progress regardless of
    /// where the mouse has since wandered (e.g. dragged inward off the border into content) --
    /// not flicker back to Arrow just because the raw hover position no longer overlaps the
    /// handle geometry.
    /// </summary>
    [TestMethod]
    public void HoldingAResizeDrag_KeepsTheResizeCursorEvenIfTheMouseMovesOffTheHandle()
    {
        var windowService = CreateWindowService();
        // A tight MaximumSize means the right edge stops following the mouse once it's fully
        // grown -- letting the drag continue well past that point puts the mouse somewhere
        // that no longer overlaps WindowRectangle at all, which is exactly what's needed to
        // tell "always show the active drag's cursor" apart from "hover-test every frame"
        // (dragging the right edge itself, without this clamp, always leaves the border
        // sitting right under the mouse, since the edge tracks it 1:1 -- that would make the
        // two behaviors indistinguishable).
        var window = CreateResizableWindow(windowService, new Vector2(50, 60), maximumSize: new Vector2(250, 500));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.BorderRightRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreEqual(MouseCursor.SizeWE, controller.CurrentCursor);

        controller.Update(NoKeys, MouseAt(pressPoint.X + 500, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(MouseCursor.SizeWE, controller.CurrentCursor);
    }

    [TestMethod]
    public void MouseWheel_OverAScrollableWindow_ScrollsItsContent()
    {
        var windowService = CreateWindowService();
        var window = CreateScrollableTextWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var hoverPoint = window.ContentRectangle.Center;
        // -120 = one notch "down" (the FNA/XNA convention -- see UiInputController.UpdateMouseWheelScroll), which should scroll forward into the content (ScrollOffset increases), matching every other app's convention.
        controller.Update(NoKeys, MouseAtWithScroll(hoverPoint.X, hoverPoint.Y, -120));

        Assert.IsGreaterThan(0, window.ScrollOffset.Y);
    }

    /// <summary>Regression guard: hovering a window that never opted into scrolling (CanUserScrollVertical/Horizontal both false) must not scroll it, even with an active wheel delta.</summary>
    [TestMethod]
    public void MouseWheel_OverANonScrollableWindow_DoesNothing()
    {
        var windowService = CreateWindowService();
        var window = CreateMovableWindow(windowService, new Vector2(50, 60));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var hoverPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAtWithScroll(hoverPoint.X, hoverPoint.Y, -120));

        Assert.AreEqual(Vector2.Zero, window.ScrollOffset);
    }

    /// <summary>
    /// The reported bug: hovering a non-scrollable child inside a scrollable parent (e.g. an
    /// inspector's per-component box inside its scrollable inspection container) must scroll the
    /// parent, not silently do nothing -- see UpdateMouseWheelScroll's ancestor walk-up.
    /// </summary>
    [TestMethod]
    public void MouseWheel_OverANonScrollableChildOfAScrollableParent_ScrollsTheParentInstead()
    {
        var windowService = CreateWindowService();
        var parent = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(50, 60), Size = new Vector2(300, 40), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { CanUserScrollVertical = true },
        });
        parent.Initialize();

        for (var index = 0; index < 3; index++)
        {
            var child = windowService.CreateElement<TextWindow>(parent, new ElementOptions
            {
                Layout = new ElementLayoutOptions { MaximumSize = new Vector2(parent.ContentSize.X, 1000), DisplayMode = ElementDisplayMode.WrapContent },
                Text = new TextOptions { Text = $"Child {index}" },
            });
            parent.AddChild(child);
        }

        Assert.IsGreaterThan(0, parent.MaxScrollOffset.Y, "Sanity check: the parent must actually have room to scroll.");
        var firstChild = (TextWindow)parent.ChildElements[0];
        Assert.IsFalse(firstChild.CanUserScrollVertical || firstChild.CanUserScrollHorizontal, "Sanity check: the child itself must not be scrollable -- that's the whole point of this test.");

        var controller = CreateController([parent], [], [], [], LargeScreenSize);
        var hoverPoint = firstChild.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAtWithScroll(hoverPoint.X, hoverPoint.Y, -120));

        Assert.IsGreaterThan(0, parent.ScrollOffset.Y);
        Assert.AreEqual(Vector2.Zero, firstChild.ScrollOffset);
    }

    /// <summary>
    /// Right-press hit-tests (like a left-click) to find the drag's target and fires
    /// HandleRightDragStart on it exactly once; every held frame afterward reports the total
    /// pixel delta since the drag started (not a per-frame increment) via HandleRightDrag.
    /// This is the actual UiInputController-to-Window wiring a real MapWindow depends on for
    /// camera panning -- MapWindowTests only covers OnRightDragAction's own math in isolation.
    /// </summary>
    [TestMethod]
    public void RightMouseDrag_ReportsTotalDeltaSinceStart_ToTheWindowUnderTheCursor()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var window = CreateRightDragSpyWindow(windowService, fontService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(1, window.DragStartCallCount);
        Assert.HasCount(0, window.DragDeltas, "HandleRightDragStart carries no delta -- only fires once the mouse actually moves.");

        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X - 10, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X - 25, pressPoint.Y, ButtonState.Pressed));

        CollectionAssert.AreEqual(new[] { new Vector2(-10, 0), new Vector2(-25, 0) }, window.DragDeltas,
            "Each call reports the total delta since the drag started, not this frame's increment.");
    }

    /// <summary>Releasing must end the drag -- a fresh press afterward starts a new one, anchored at wherever it begins, not the previous drag's start position.</summary>
    [TestMethod]
    public void RightMouseDrag_ReleasingThenPressingAgain_StartsAFreshDrag()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var window = CreateRightDragSpyWindow(windowService, fontService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X - 40, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X - 40, pressPoint.Y, ButtonState.Released));

        // The press transition itself only fires HandleRightDragStart (mirroring the
        // left-button pattern) -- a held frame afterward is what reports a delta.
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X + 5, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X + 15, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(2, window.DragStartCallCount);
        Assert.AreEqual(new Vector2(10, 0), window.DragDeltas[^1], "The new drag's delta must be measured from its own start position (pressPoint.X + 5), not the previous drag's.");
    }

    /// <summary>Releasing must fire HandleRightDragEnd exactly once on the window the drag started over -- MapWindow uses this to settle its smooth-scroll offset onto the tile grid.</summary>
    [TestMethod]
    public void RightMouseDrag_Releasing_FiresDragEndOnce()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var window = CreateRightDragSpyWindow(windowService, fontService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X - 10, pressPoint.Y, ButtonState.Pressed));
        Assert.AreEqual(0, window.DragEndCallCount, "Must not fire while the drag is still held.");

        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X - 10, pressPoint.Y, ButtonState.Released));

        Assert.AreEqual(1, window.DragEndCallCount);
    }

    /// <summary>A release with no movement at all (press and release at the same point, no held frame in between) is a tap -- HandleRightClickTap fires instead of HandleRightDragEnd, since this gesture never panned anything.</summary>
    [TestMethod]
    public void RightMouseClick_NoMovement_FiresRightClickTapInsteadOfDragEnd()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var window = CreateRightDragSpyWindow(windowService, fontService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.AreEqual(1, window.RightClickTapCallCount);
        Assert.AreEqual(0, window.DragEndCallCount, "A tap must not also fire the drag-end hook.");
    }

    [TestMethod]
    public void RightClickTextBoxThenClickContextMenuOption_InvokesTheOption()
    {
        var fontService = TestFonts.Shared;
        ContextMenuController contextMenuController = null!;
        var windowService = TestElementPoolServiceFactory.Create(fontService, createTextBox: pool => new TextBox(TestElementServices.For(pool, fontService), null, contextMenuController));
        var layers = new UiLayerStack();

        contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, layers);

        var textBox = windowService.CreateElement<TextBox>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(50, 50), Size = new Vector2(200, 30), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
        });
        textBox.Initialize();
        layers.Add(UiLayer.DynamicHud, textBox);

        var controller = TestUiInputController.Create(layers, LargeScreenSize, NewComponentManager(), TestPlayerQuery.NoPlayer, new EventBus(), new ItemCatalog(), contextMenuController: contextMenuController);

        var textBoxCenter = textBox.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(textBoxCenter.X, textBoxCenter.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(textBoxCenter.X, textBoxCenter.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(textBoxCenter.X, textBoxCenter.Y, ButtonState.Released));

        // Selection made after focusing (a left-click, like MoveCaretTo generally, always
        // collapses any existing selection) -- matches the real order of events.
        textBox.HandleTextInput("h");
        textBox.HandleTextInput("i");
        textBox.HandleHotkeys(new KeyboardState(Keys.LeftControl, Keys.A), new KeyboardState());

        controller.Update(NoKeys, MouseAtWithRightButton(textBoxCenter.X, textBoxCenter.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(textBoxCenter.X, textBoxCenter.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(textBoxCenter.X, textBoxCenter.Y, ButtonState.Released));

        Assert.IsTrue(contextMenuController.IsOpen, "Right-click-tap over a focused TextBox should open its Cut/Copy/Paste/Select All menu.");

        var cutButton = (Button)contextMenuController.Menu.ChildElements[0];
        Assert.IsTrue(cutButton.Enabled, "Cut -- selection was made via Ctrl+A above.");
        var buttonCenter = cutButton.Rectangle.Center;

        controller.Update(NoKeys, MouseAt(buttonCenter.X, buttonCenter.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(buttonCenter.X, buttonCenter.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(buttonCenter.X, buttonCenter.Y, ButtonState.Released));

        Assert.AreEqual(string.Empty, textBox.OriginalText, "Cut should have removed the selected \"hi\".");
        Assert.IsFalse(contextMenuController.IsOpen, "Selecting an option should close the menu.");
    }

    /// <summary>Choosing an option that opens a submenu opens it beside the menu at once, the menu staying as it was -- and the submenu's own options then run as usual, closing both.</summary>
    [TestMethod]
    public void ClickSubmenuOption_ThenClickItsOption_InvokesTheSubmenuOption()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var layers = new UiLayerStack();
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, layers);
        var controller = TestUiInputController.Create(layers, LargeScreenSize, NewComponentManager(), TestPlayerQuery.NoPlayer, new EventBus(), new ItemCatalog(), contextMenuController: contextMenuController);

        var picked = 0;
        List<DropdownOption> submenu = [DropdownOption.Header("Kinds"), new DropdownOption("Pick", null, true, () => picked++)];
        contextMenuController.Open(new Vector2(100, 100), [new DropdownOption("Other", null, true, () => { }), DropdownOption.Opening("More", submenu)]);

        void Click(Element element)
        {
            var center = element.Rectangle.Center;
            controller.Update(NoKeys, MouseAt(center.X, center.Y, ButtonState.Released));
            controller.Update(NoKeys, MouseAt(center.X, center.Y, ButtonState.Pressed));
            controller.Update(NoKeys, MouseAt(center.X, center.Y, ButtonState.Released));
        }

        Click(contextMenuController.Menu.ChildElements[1]);
        Assert.HasCount(2, contextMenuController.Dropdowns.OpenMenus, "Choosing a submenu opens it beside the menu.");
        Assert.HasCount(2, contextMenuController.Menu.ChildElements, "The menu itself is unchanged.");
        var submenuMenu = contextMenuController.Dropdowns.OpenMenus[1];
        Assert.HasCount(submenu.Count, submenuMenu.ChildElements);
        Assert.AreEqual(0, picked);

        Click(submenuMenu.ChildElements[1]);
        Assert.AreEqual(1, picked);
        Assert.IsFalse(contextMenuController.IsOpen, "An ordinary option closes the menu and its submenu.");
        Assert.IsFalse(submenuMenu.IsVisible);
    }

    [TestMethod]
    public void SubmenuOption_WithNothingInIt_IsDisabled() =>
        Assert.IsFalse(DropdownOption.Opening("Empty", []).Enabled);

    /// <summary>Same as above, but the TextBox lives inside an open menu window (e.g. the Inventory folder's own search box) -- the exact scenario TODO.md's Context menu entry calls out as the second consumer.</summary>
    [TestMethod]
    public void RightClickTextBoxInsideMenuWindowThenClickContextMenuOption_InvokesTheOption()
    {
        var fontService = TestFonts.Shared;
        ContextMenuController contextMenuController = null!;
        var windowService = TestElementPoolServiceFactory.Create(fontService, createTextBox: pool => new TextBox(TestElementServices.For(pool, fontService), null, contextMenuController));
        var layers = new UiLayerStack();

        contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, layers);

        var parentWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(400, 300), DisplayMode = ElementDisplayMode.Fixed },
        });
        parentWindow.Initialize();
        layers.Add(UiLayer.DynamicHud, parentWindow);
        layers.OpenMenuWindow(parentWindow); // Simulates Inventory's own "same Menu Mode" wiring.

        var textBox = windowService.CreateElement<TextBox>(parentWindow, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(50, 50), Size = new Vector2(200, 30), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
        });
        parentWindow.AddChild(textBox);

        var controller = TestUiInputController.Create(layers, LargeScreenSize, NewComponentManager(), TestPlayerQuery.NoPlayer, new EventBus(), new ItemCatalog(), contextMenuController: contextMenuController);

        var textBoxCenter = textBox.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(textBoxCenter.X, textBoxCenter.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(textBoxCenter.X, textBoxCenter.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(textBoxCenter.X, textBoxCenter.Y, ButtonState.Released));

        textBox.HandleTextInput("h");
        textBox.HandleTextInput("i");
        textBox.HandleHotkeys(new KeyboardState(Keys.LeftControl, Keys.A), new KeyboardState());

        controller.Update(NoKeys, MouseAtWithRightButton(textBoxCenter.X, textBoxCenter.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(textBoxCenter.X, textBoxCenter.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(textBoxCenter.X, textBoxCenter.Y, ButtonState.Released));

        Assert.IsTrue(contextMenuController.IsOpen, "Right-click-tap over a focused TextBox inside an open menu window should still open its context menu.");

        var cutButton = (Button)contextMenuController.Menu.ChildElements[0];
        Assert.IsTrue(cutButton.Enabled);
        var buttonCenter = cutButton.Rectangle.Center;

        controller.Update(NoKeys, MouseAt(buttonCenter.X, buttonCenter.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(buttonCenter.X, buttonCenter.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(buttonCenter.X, buttonCenter.Y, ButtonState.Released));

        Assert.AreEqual(string.Empty, textBox.OriginalText, "Cut should have removed the selected \"hi\" even with menu mode active.");
    }

    /// <summary>A release after only jitter-sized movement (below the tap-vs-drag pixel threshold) still reads as a tap, not a drag -- ordinary click imprecision shouldn't cancel an armed ability's own drag-pan behavior, nor should it be mistaken for an intentional pan.</summary>
    [TestMethod]
    public void RightMouseClick_MovementBelowTapThreshold_StillFiresRightClickTap()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var window = CreateRightDragSpyWindow(windowService, fontService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X + 2, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X + 2, pressPoint.Y, ButtonState.Released));

        Assert.AreEqual(1, window.RightClickTapCallCount);
        Assert.AreEqual(0, window.DragEndCallCount);
    }

    /// <summary>A release after movement past the tap threshold is a real drag -- HandleRightDragEnd fires, not HandleRightClickTap, so an intentional camera pan keeps behaving exactly as before this distinction existed.</summary>
    [TestMethod]
    public void RightMouseDrag_MovementPastTapThreshold_FiresDragEndNotRightClickTap()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var window = CreateRightDragSpyWindow(windowService, fontService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X - 40, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X - 40, pressPoint.Y, ButtonState.Released));

        Assert.AreEqual(1, window.DragEndCallCount);
        Assert.AreEqual(0, window.RightClickTapCallCount);
    }

    /// <summary>A drag that wanders back near its start before releasing still counts as a drag, not a tap -- the threshold check latches once exceeded rather than re-measuring only the final displacement.</summary>
    [TestMethod]
    public void RightMouseDrag_WandersPastThresholdThenBackToStart_StillFiresDragEndNotRightClickTap()
    {
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var window = CreateRightDragSpyWindow(windowService, fontService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X - 40, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.AreEqual(1, window.DragEndCallCount);
        Assert.AreEqual(0, window.RightClickTapCallCount);
    }

    /// <summary>Right-dragging over empty space (nothing hit) must not throw -- it simply has nowhere to forward to until released.</summary>
    [TestMethod]
    public void RightMouseDrag_OverEmptySpace_DoesNotThrow()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        controller.Update(NoKeys, MouseAtWithRightButton(1900, 1900, ButtonState.Released));
        controller.Update(NoKeys, MouseAtWithRightButton(1900, 1900, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAtWithRightButton(1850, 1900, ButtonState.Pressed));
    }

    /// <summary>Focus + keyboard navigation: clicking a window focuses it (anchored to the same raise-to-front gesture) and unfocuses whatever held focus before.</summary>
    [TestMethod]
    public void ClickingAWindow_FocusesIt_AndUnfocusesThePreviouslyFocusedWindow()
    {
        var windowService = CreateWindowService();
        var windowA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var windowB = CreateRootWindowWithCloseButton(windowService, new Vector2(400, 400));
        var controller = CreateController([windowA, windowB], [], [], [], LargeScreenSize);

        var pressPointA = windowA.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPointA.X, pressPointA.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPointA.X, pressPointA.Y, ButtonState.Pressed));

        Assert.AreSame(windowA, controller.FocusedElement);
        Assert.IsTrue(windowA.IsFocused);
        Assert.IsFalse(windowB.IsFocused);

        var pressPointB = windowB.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPointB.X, pressPointB.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPointB.X, pressPointB.Y, ButtonState.Pressed));

        Assert.AreSame(windowB, controller.FocusedElement);
        Assert.IsTrue(windowB.IsFocused);
        Assert.IsFalse(windowA.IsFocused);
    }

    /// <summary>Pressing where nothing is hit (see the mouse-press branch's own Window-is-null guard) must blur whatever was previously focused -- SetFocus(null) falls back to _defaultFocusElement, unset here, so FocusedElement goes all the way to null. Confirmed bug this covers: a focused TextBox (e.g. the Inventory tab search box) stayed focused/selected forever once clicked, since nothing ever cleared it on a later click elsewhere.</summary>
    [TestMethod]
    public void ClickingEmptySpace_ClearsFocus()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(window, controller.FocusedElement);

        controller.Update(NoKeys, MouseAt(1900, 1900, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(1900, 1900, ButtonState.Pressed));

        Assert.IsNull(controller.FocusedElement);
        Assert.IsFalse(window.IsFocused);
    }

    /// <summary>
    /// Closing the focused window must clear the controller's own reference to it -- otherwise
    /// a later pooled-and-reused Window instance (see WindowService.CloseWindow) would be
    /// wrongly treated as still focused. Verified via the Closed-subscription cleanup: once
    /// cleared, focusing a second window must not throw and must become the sole focused window.
    /// </summary>
    [TestMethod]
    public void ClosingTheFocusedWindow_ClearsTheControllersFocusedWindow()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(window, controller.FocusedElement);

        window.Close();

        Assert.IsNull(controller.FocusedElement);
    }

    /// <summary>A key newly pressed with a window focused reaches that window's content, not an unfocused sibling's -- the generic routing pipeline Text Input will eventually build on.</summary>
    [TestMethod]
    public void PressingAKey_RoutesOnlyToTheFocusedWindowsContent()
    {
        var windowService = CreateWindowService();
        var (focused, focusedContent) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var (other, otherContent) = CreateFocusableWindowWithContent(windowService, new Vector2(400, 400));
        var controller = CreateController([focused, other], [], [], [], LargeScreenSize);

        var pressPoint = focused.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        controller.Update(new KeyboardState(Keys.A), MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        CollectionAssert.AreEqual(new[] { Keys.A }, focusedContent.PressedKeys);
        Assert.HasCount(0, otherContent.PressedKeys);
    }

    /// <summary>
    /// UiInputController knows nothing about what any window's hotkeys actually are -- it
    /// only routes the whole keyboard state to whichever window is focused, once per Update
    /// (see RouteHotkeysToFocusedWindow). A plain window stands in for a real MapWindow here;
    /// MapWindow's own WASD/zoom/PageUp/PageDown/Space are covered at the unit level in
    /// MapWindowTests.
    /// </summary>
    [TestMethod]
    public void HotkeysAreRoutedToTheFocusedWindow()
    {
        var windowService = CreateWindowService();
        var (focused, focusedContent) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var controller = CreateController([focused], [], [], [], LargeScreenSize);

        var pressPoint = focused.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(focused, controller.FocusedElement);

        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.IsGreaterThan(0, focusedContent.HotkeyCallCount);
    }

    /// <summary>
    /// Regression guard for the reported bug: before routing was generic, a window's hotkeys
    /// fired regardless of what was actually focused, so typing into a focused text window
    /// could spuriously trigger another window's controls. Now hotkeys only ever reach
    /// whichever window is actually focused.
    /// </summary>
    [TestMethod]
    public void HotkeysAreNotRoutedToAnUnfocusedWindow()
    {
        var windowService = CreateWindowService();
        var (focused, focusedContent) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var (other, otherContent) = CreateFocusableWindowWithContent(windowService, new Vector2(400, 400));
        var controller = CreateController([focused, other], [], [], [], LargeScreenSize);

        var pressPoint = focused.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(focused, controller.FocusedElement);

        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.IsGreaterThan(0, focusedContent.HotkeyCallCount);
        Assert.AreEqual(0, otherContent.HotkeyCallCount);
    }

    /// <summary>Nothing focused yet (e.g. before the composition root's initial FocusWindow call) means no window's hotkeys fire -- there's no "default owner" once focus is a real concept.</summary>
    [TestMethod]
    public void HotkeysAreNotRoutedWhenNothingIsFocused()
    {
        var windowService = CreateWindowService();
        var (window, content) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));

        Assert.AreEqual(0, content.HotkeyCallCount);
    }

    /// <summary>
    /// First mouse-side coverage of UiLayerStack's menu mode (see IMPLEMENTATION-NOTES.md's
    /// "Pause modality" section) -- a plain, non-menu, non-exempt window becomes completely
    /// unreachable while a menu window is open, but the menu window itself stays clickable
    /// (ruling out "hit-testing is just broken" as a false-positive explanation for the block).
    /// Builds its own UiLayerStack/UiInputController directly (not via CreateController) since
    /// it needs to call OpenMenuWindow, which CreateController doesn't expose.
    /// </summary>
    [TestMethod]
    public void TryHitTestInteraction_MenuModeActive_BlocksClickOnNonMenuWindow()
    {
        var windowService = CreateWindowService();
        var (blockedWindow, _) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var (menuWindow, _) = CreateFocusableWindowWithContent(windowService, new Vector2(400, 400));
        var layers = new UiLayerStack();
        layers.Add(UiLayer.Base, blockedWindow);
        layers.Add(UiLayer.DynamicHud, menuWindow);
        layers.OpenMenuWindow(menuWindow);
        var controller = TestUiInputController.Create(layers, LargeScreenSize, NewComponentManager(), TestPlayerQuery.NoPlayer, new EventBus(), new ItemCatalog());

        var blockedPoint = blockedWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(blockedPoint.X, blockedPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(blockedPoint.X, blockedPoint.Y, ButtonState.Pressed));
        Assert.IsNull(controller.FocusedElement, "A non-menu, non-exempt window must be unreachable while menu mode is active.");

        var menuPoint = menuWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(menuPoint.X, menuPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(menuPoint.X, menuPoint.Y, ButtonState.Pressed));
        Assert.AreSame(menuWindow, controller.FocusedElement, "Sanity check: the open menu window itself must still be reachable.");
    }

    /// <summary>Confirms UiLayerStack's own documented design: menu mode is menu-vs-everything-else, not menu-window-vs-menu-window -- two simultaneously-open menu windows (e.g. Inventory and Ability Scores) both stay independently clickable.</summary>
    [TestMethod]
    public void TryHitTestInteraction_MenuModeActive_BothOpenMenuWindowsStayClickable()
    {
        var windowService = CreateWindowService();
        var (menuWindowA, _) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var (menuWindowB, _) = CreateFocusableWindowWithContent(windowService, new Vector2(400, 400));
        var layers = new UiLayerStack();
        layers.Add(UiLayer.DynamicHud, menuWindowA);
        layers.Add(UiLayer.DynamicHud, menuWindowB);
        layers.OpenMenuWindow(menuWindowA);
        layers.OpenMenuWindow(menuWindowB);
        var controller = TestUiInputController.Create(layers, LargeScreenSize, NewComponentManager(), TestPlayerQuery.NoPlayer, new EventBus(), new ItemCatalog());

        var pointA = menuWindowA.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pointA.X, pointA.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pointA.X, pointA.Y, ButtonState.Pressed));
        Assert.AreSame(menuWindowA, controller.FocusedElement);

        var pointB = menuWindowB.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pointB.X, pointB.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pointB.X, pointB.Y, ButtonState.Pressed));
        Assert.AreSame(menuWindowB, controller.FocusedElement, "Both open menu windows must stay independently clickable.");
    }

    /// <summary>A MarkMenuModeExempt element (e.g. the hotbar, an inventory folder tile) stays reachable even while menu mode blocks everything else -- confirmed added before menu mode activates, so it's exempt rather than itself a menu window (Add would otherwise auto-promote it, see UiLayerStackTests).</summary>
    [TestMethod]
    public void TryHitTestInteraction_MenuModeActive_StillResolvesClickOnExemptElement()
    {
        var windowService = CreateWindowService();
        var (exemptWindow, _) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var (menuWindow, _) = CreateFocusableWindowWithContent(windowService, new Vector2(400, 400));
        var layers = new UiLayerStack();
        layers.Add(UiLayer.StaticHud, exemptWindow);
        layers.MarkMenuModeExempt(exemptWindow);
        layers.Add(UiLayer.DynamicHud, menuWindow);
        layers.OpenMenuWindow(menuWindow);
        var controller = TestUiInputController.Create(layers, LargeScreenSize, NewComponentManager(), TestPlayerQuery.NoPlayer, new EventBus(), new ItemCatalog());

        var pressPoint = exemptWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.AreSame(exemptWindow, controller.FocusedElement, "A MarkMenuModeExempt element must stay reachable while menu mode blocks everything else.");
    }

    /// <summary>Keyboard-side counterpart to TryHitTestInteraction_MenuModeActive_BlocksClickOnNonMenuWindow -- RouteHotkeysToFocusedElement must stop routing to a focused window the instant menu mode blocks it, even though it was validly focused a moment before menu mode activated.</summary>
    [TestMethod]
    public void RouteHotkeysToFocusedElement_MenuModeActive_SkipsBlockedFocusedWindow()
    {
        var windowService = CreateWindowService();
        var (focused, focusedContent) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var (menuWindow, _) = CreateFocusableWindowWithContent(windowService, new Vector2(400, 400));
        var layers = new UiLayerStack();
        layers.Add(UiLayer.Base, focused);
        layers.Add(UiLayer.DynamicHud, menuWindow);
        var controller = TestUiInputController.Create(layers, LargeScreenSize, NewComponentManager(), TestPlayerQuery.NoPlayer, new EventBus(), new ItemCatalog());

        var pressPoint = focused.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(focused, controller.FocusedElement, "Sanity check: focus must land on the window before menu mode blocks it.");

        layers.OpenMenuWindow(menuWindow);
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.AreEqual(0, focusedContent.HotkeyCallCount, "A focused window that's not a menu window or exempt must not receive hotkeys once menu mode blocks it.");
    }

    /// <summary>
    /// A typed character (simulated via OnTextInput -- the internal seam a real
    /// TextInputEXT.TextInput subscription feeds in production, see the UiInputController
    /// constructor) reaches only the focused window's content, mirroring HandleKeyPress/
    /// HandleHotkeys routing.
    /// </summary>
    [TestMethod]
    public void TypedCharacters_RouteOnlyToTheFocusedWindowsContent()
    {
        var windowService = CreateWindowService();
        var (focused, focusedContent) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var (other, otherContent) = CreateFocusableWindowWithContent(windowService, new Vector2(400, 400));
        var controller = CreateController([focused, other], [], [], [], LargeScreenSize);

        var pressPoint = focused.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        controller.OnTextInput('a');
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        CollectionAssert.AreEqual(new[] { 'a' }, focusedContent.TypedCharacters);
        Assert.HasCount(0, otherContent.TypedCharacters);
    }

    /// <summary>Characters typed before anything is focused are buffered, not lost or misrouted -- once a window is focused, the next Update drains whatever had accumulated.</summary>
    [TestMethod]
    public void TypedCharacters_BufferedBeforeAnyUpdate_AreNotLostOnceFocused()
    {
        var windowService = CreateWindowService();
        var (focused, focusedContent) = CreateFocusableWindowWithContent(windowService, new Vector2(0, 0));
        var controller = CreateController([focused], [], [], [], LargeScreenSize);
        controller.FocusElement(focused);

        controller.OnTextInput('h');
        controller.OnTextInput('i');
        controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));

        CollectionAssert.AreEqual(new[] { 'h', 'i' }, focusedContent.TypedCharacters);
    }

    /// <summary>
    /// A window with a focusable TextBox child is never itself the terminal focus target for a
    /// plain (non-drag) click -- focusing it redirects into its first TextBox instead, per
    /// UiInputController.SetFocus's NextFocusableDescendant redirect.
    /// </summary>
    [TestMethod]
    public void ClickingAWindowWithATextBoxChild_FocusesTheTextBoxInstead()
    {
        var windowService = CreateWindowService();
        var container = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Form", CanUserMove = true },
        });
        container.Initialize();
        var textBox = windowService.CreateElement<TextBox>(container, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(180, 50), DisplayMode = ElementDisplayMode.Fixed },
        });
        container.AddChild(textBox);
        var controller = CreateController([container], [], [], [], LargeScreenSize);

        // Click the container's own content area, below/outside the TextBox child's own
        // Rectangle (180x50 at the top) -- content-agnostic (falls through to
        // ElementInteraction.Click(container), Kind.None), so it can't be mistaken for directly
        // clicking the TextBox child itself, nor for a Move/Resize drag -- see the next test for
        // why Move specifically no longer triggers this redirect.
        var contentPoint = new Point((int)container.ContentRectangle.Right - 5, (int)container.ContentRectangle.Bottom - 5);
        controller.Update(NoKeys, MouseAt(contentPoint.X, contentPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(contentPoint.X, contentPoint.Y, ButtonState.Pressed));

        Assert.AreSame(textBox, controller.FocusedElement);
        Assert.IsTrue(textBox.IsFocused);
        Assert.IsFalse(container.IsFocused);
    }

    /// <summary>
    /// Dragging a window by its title bar (a Move interaction, not a plain click) deliberately
    /// does NOT redirect focus into a TextBox child -- withdrawn from HandleMousePress's focus
    /// resolution in favor of a real, explicit control-selection feature later (see the medium
    /// priority Presentation TODO on a comprehensive control-selection feature). Confirmed bug
    /// this covers: dragging the Inventory window by its title bar silently stole keyboard focus
    /// into its search box, the same way a resize drag did (see the sibling Resize-focused test
    /// coverage this mirrors).
    /// </summary>
    [TestMethod]
    public void DraggingAWindowsTitleBar_DoesNotFocusItsTextBoxChild()
    {
        var windowService = CreateWindowService();
        var container = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Form", CanUserMove = true },
        });
        container.Initialize();
        var textBox = windowService.CreateElement<TextBox>(container, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(180, 50), DisplayMode = ElementDisplayMode.Fixed },
        });
        container.AddChild(textBox);
        var controller = CreateController([container], [], [], [], LargeScreenSize);

        var titlePoint = container.HeaderRectangle.Center;
        controller.Update(NoKeys, MouseAt(titlePoint.X, titlePoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(titlePoint.X, titlePoint.Y, ButtonState.Pressed));

        Assert.IsNull(controller.FocusedElement);
        Assert.IsFalse(textBox.IsFocused);
        Assert.IsFalse(container.IsFocused);
    }

    /// <summary>Enter on a TextBox with a sibling TextBox asks UiInputController (via FocusRequested) to move focus to it -- the same mechanism a click or Tab would use.</summary>
    [TestMethod]
    public void SubmittingATextBox_MovesFocusToTheNextTextBoxSibling()
    {
        var windowService = CreateWindowService();
        var container = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(200, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        container.Initialize();
        var firstTextBox = windowService.CreateElement<TextBox>(container, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(180, 50), DisplayMode = ElementDisplayMode.Fixed },
        });
        container.AddChild(firstTextBox);
        var secondTextBox = windowService.CreateElement<TextBox>(container, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 60), Size = new Vector2(180, 50), DisplayMode = ElementDisplayMode.Fixed },
        });
        container.AddChild(secondTextBox);
        var controller = CreateController([container], [], [], [], LargeScreenSize);
        controller.FocusElement(firstTextBox);

        controller.Update(new KeyboardState(Keys.Enter), MouseAt(0, 0, ButtonState.Released));

        Assert.AreSame(secondTextBox, controller.FocusedElement);
    }

    /// <summary>Tab advances focus to the next root window, wrapping past the last one back to the first -- rootWindows only, in list order.</summary>
    [TestMethod]
    public void PressingTab_CyclesFocusThroughRootWindows_Wrapping()
    {
        var windowService = CreateWindowService();
        var windowA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var windowB = CreateRootWindowWithCloseButton(windowService, new Vector2(400, 400));
        var rootWindows = new List<Element> { windowA, windowB };
        var controller = CreateController(rootWindows, [], [], [], LargeScreenSize);

        controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));
        controller.Update(new KeyboardState(Keys.Tab), MouseAt(0, 0, ButtonState.Released));
        Assert.AreSame(windowA, controller.FocusedElement);

        controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));
        controller.Update(new KeyboardState(Keys.Tab), MouseAt(0, 0, ButtonState.Released));
        Assert.AreSame(windowB, controller.FocusedElement);

        controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));
        controller.Update(new KeyboardState(Keys.Tab), MouseAt(0, 0, ButtonState.Released));
        Assert.AreSame(windowA, controller.FocusedElement);
    }

    /// <summary>
    /// Regression guard: Tab used to also raise the newly-focused window to front, exactly
    /// like a click would -- but reordering rootWindows on every Tab press corrupted the index
    /// this method itself relies on for the *next* press (see CycleFocus's own remarks), so
    /// Tab no longer touches z-order at all. Confirms the list stays untouched by a Tab press.
    /// </summary>
    [TestMethod]
    public void PressingTab_DoesNotReorderRootWindows()
    {
        var windowService = CreateWindowService();
        var windowA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var windowB = CreateRootWindowWithCloseButton(windowService, new Vector2(400, 400));
        var layers = new UiLayerStack();
        layers.Add(UiLayer.Base, windowA);
        layers.Add(UiLayer.Base, windowB);
        var controller = TestUiInputController.Create(layers, LargeScreenSize, NewComponentManager(), TestPlayerQuery.NoPlayer, new EventBus(), new ItemCatalog());

        controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));
        controller.Update(new KeyboardState(Keys.Tab), MouseAt(0, 0, ButtonState.Released));

        CollectionAssert.AreEqual(new[] { windowA, windowB }, layers[UiLayer.Base].ToArray());
    }

    /// <summary>Shift+Tab cycles the other direction.</summary>
    [TestMethod]
    public void PressingShiftTab_CyclesFocusBackward()
    {
        var windowService = CreateWindowService();
        var windowA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var windowB = CreateRootWindowWithCloseButton(windowService, new Vector2(400, 400));
        var rootWindows = new List<Element> { windowA, windowB };
        var controller = CreateController(rootWindows, [], [], [], LargeScreenSize);

        controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));
        controller.Update(new KeyboardState(Keys.Tab, Keys.LeftShift), MouseAt(0, 0, ButtonState.Released));

        Assert.AreSame(windowB, controller.FocusedElement);
    }

    /// <summary>
    /// Regression test for the reported bug: with three root windows, repeated Shift+Tab used
    /// to oscillate between only two of them (the direction -1 step, combined with Tab's old
    /// raise-to-front side effect, meant the third window was never reachable again after the
    /// first press moved past it) -- Tab (direction +1) happened to visit all three by
    /// coincidence, but Shift+Tab did not. Both directions must visit all three, repeating in a
    /// stable cycle.
    /// </summary>
    [TestMethod]
    public void PressingShiftTabRepeatedly_CyclesThroughAllThreeRootWindows()
    {
        var windowService = CreateWindowService();
        var windowA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var windowB = CreateRootWindowWithCloseButton(windowService, new Vector2(400, 0));
        var windowC = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 400));
        var rootWindows = new List<Element> { windowA, windowB, windowC };
        var controller = CreateController(rootWindows, [], [], [], LargeScreenSize);

        var visited = new List<Element>();
        for (var i = 0; i < 6; i++)
        {
            controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));
            controller.Update(new KeyboardState(Keys.Tab, Keys.LeftShift), MouseAt(0, 0, ButtonState.Released));
            visited.Add(controller.FocusedElement!);
        }

        // Backward from unfocused starts at the last window (C), then keeps stepping backward,
        // wrapping: C, B, A, C, B, A.
        CollectionAssert.AreEqual(new[] { windowC, windowB, windowA, windowC, windowB, windowA }, visited);
    }

    /// <summary>A window with CanUserFocus = false (e.g. the debug stats window) is a concrete opt-out: it never becomes the focused element itself, but clicking it still blurs whatever *was* focused (SetFocus(null) falls back to _defaultFocusElement, unset here) -- "click away to blur" applies to any non-focusable target, not just empty space. See ClickingEmptySpace_ClearsFocus for the same behavior with no target at all.</summary>
    [TestMethod]
    public void ClickingANonFocusableWindow_ClearsFocus()
    {
        var windowService = CreateWindowService();
        var focusable = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var nonFocusable = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(400, 400), Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { CanUserFocus = false },
        });
        nonFocusable.Initialize();
        var controller = CreateController([focusable, nonFocusable], [], [], [], LargeScreenSize);

        var pressPointFocusable = focusable.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPointFocusable.X, pressPointFocusable.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPointFocusable.X, pressPointFocusable.Y, ButtonState.Pressed));
        Assert.AreSame(focusable, controller.FocusedElement);

        var pressPointNonFocusable = nonFocusable.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPointNonFocusable.X, pressPointNonFocusable.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPointNonFocusable.X, pressPointNonFocusable.Y, ButtonState.Pressed));

        Assert.IsNull(controller.FocusedElement);
        Assert.IsFalse(focusable.IsFocused);
        Assert.IsFalse(nonFocusable.IsFocused);
    }

    /// <summary>A CanUserFocus = false window (e.g. the debug stats window) is skipped entirely by Tab -- it's never a stop in the cycle.</summary>
    [TestMethod]
    public void PressingTab_SkipsNonFocusableRootWindows()
    {
        var windowService = CreateWindowService();
        var windowA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var nonFocusable = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(400, 0), Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { CanUserFocus = false },
        });
        nonFocusable.Initialize();
        var windowB = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 400));
        var rootWindows = new List<Element> { windowA, nonFocusable, windowB };
        var controller = CreateController(rootWindows, [], [], [], LargeScreenSize);

        controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));
        controller.Update(new KeyboardState(Keys.Tab), MouseAt(0, 0, ButtonState.Released));
        Assert.AreSame(windowA, controller.FocusedElement);

        controller.Update(NoKeys, MouseAt(0, 0, ButtonState.Released));
        controller.Update(new KeyboardState(Keys.Tab), MouseAt(0, 0, ButtonState.Released));

        Assert.AreSame(windowB, controller.FocusedElement);
        Assert.IsFalse(nonFocusable.IsFocused);
    }

    private static (Window Parent, Window ChildA, Window ChildB) CreateParentWithTwoCloseableChildren(ElementPoolService windowService)
    {
        var parent = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(300, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.Initialize();

        var childA = windowService.CreateElement<Window>(parent, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(300, 50), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "A", CanUserClose = true },
        });
        parent.AddChild(childA);

        var childB = windowService.CreateElement<Window>(parent, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(300, 50), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "B", CanUserClose = true },
        });
        parent.AddChild(childB);

        return (parent, childA, childB);
    }

    /// <summary>
    /// Regression test for the reported behavior: closing the focused window must not just
    /// leave focus on nothing when a genuine sibling exists -- e.g. closing the topmost active
    /// notification popup should hand focus to the next one, not clear it. Always-on-top tier
    /// siblings specifically, mirroring NotificationCenter's stack of popups.
    /// </summary>
    [TestMethod]
    public void ClosingTheFocusedAlwaysOnTopWindow_RedirectsFocusToTheRemainingSibling()
    {
        var windowService = CreateWindowService();
        var notificationA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var notificationB = CreateRootWindowWithCloseButton(windowService, new Vector2(300, 0));
        var controller = CreateController([], [], [notificationA, notificationB], [], LargeScreenSize);

        var pressPoint = notificationA.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(notificationA, controller.FocusedElement);

        notificationA.Close();

        Assert.AreSame(notificationB, controller.FocusedElement);
    }

    /// <summary>A single Escape tap closes only the frontmost (last in the list -- see UiInputController's own "topmost (last-raised) first" tier-ordering doc comment) closeable DynamicHUD window, leaving the rest open.</summary>
    [TestMethod]
    public void HandleEscape_SingleTap_ClosesOnlyTheTopmostClosableDynamicHudWindow()
    {
        var windowService = CreateWindowService();
        var back = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var front = CreateRootWindowWithCloseButton(windowService, new Vector2(300, 0));
        var controller = CreateController([], [], [back, front], [], LargeScreenSize);

        controller.Update(new KeyboardState(Keys.Escape), MouseAt(0, 0, ButtonState.Released));

        Assert.IsFalse(front.IsVisible, "The topmost (last-added) window must close.");
        Assert.IsTrue(back.IsVisible, "A single tap must not touch anything else.");
    }

    /// <summary>Non-closeable DynamicHUD elements (Folder icons, the Armed Hotkey Summary -- CanUserClose false, or not even a Window) are never targeted -- Escape skips past one to find the next real closeable window underneath it.</summary>
    [TestMethod]
    public void HandleEscape_TopmostElementIsNotCloseable_SkipsItAndClosesTheNextOneDown()
    {
        var windowService = CreateWindowService();
        var closeable = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var chrome = CreateMovableWindow(windowService, new Vector2(300, 0)); // CanUserClose defaults false.
        var controller = CreateController([], [], [closeable, chrome], [], LargeScreenSize);

        controller.Update(new KeyboardState(Keys.Escape), MouseAt(0, 0, ButtonState.Released));

        Assert.IsFalse(closeable.IsVisible);
        Assert.IsTrue(chrome.IsVisible, "Non-closeable chrome must never be closed by Escape.");
    }

    /// <summary>Holding Escape past EscapeHoldCloseAllFrames closes every closeable DynamicHUD window at once, not just the topmost -- the escape hatch for a player buried under several popups at once.</summary>
    [TestMethod]
    public void HandleEscape_HeldPastThreshold_ClosesEveryClosableDynamicHudWindow()
    {
        var windowService = CreateWindowService();
        var back = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var front = CreateRootWindowWithCloseButton(windowService, new Vector2(300, 0));
        var controller = CreateController([], [], [back, front], [], LargeScreenSize);

        // 40 frames (~0.67s at 60fps) is comfortably past the 0.5s hold threshold.
        for (var frame = 0; frame < 40; frame++)
        {
            controller.Update(new KeyboardState(Keys.Escape), MouseAt(0, 0, ButtonState.Released));
        }

        Assert.IsFalse(front.IsVisible);
        Assert.IsFalse(back.IsVisible);
    }

    [TestMethod]
    public void HandleEscape_HeldPastThreshold_ClosesWindowsThatStayOpenThroughInput()
    {
        var windowService = CreateWindowService();
        var back = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        back.StaysOpenWhenInputClearsWindows = true;
        var front = CreateRootWindowWithCloseButton(windowService, new Vector2(300, 0));
        var controller = CreateController([], [], [back, front], [], LargeScreenSize);

        for (var frame = 0; frame < 40; frame++)
        {
            controller.Update(new KeyboardState(Keys.Escape), MouseAt(0, 0, ButtonState.Released));
        }

        Assert.IsFalse(front.IsVisible);
        Assert.IsFalse(back.IsVisible);
    }

    [TestMethod]
    public void HandleEscape_SingleTap_ClosesATopmostWindowThatStaysOpenThroughInput()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        window.StaysOpenWhenInputClearsWindows = true;
        var controller = CreateController([], [], [window], [], LargeScreenSize);

        controller.Update(new KeyboardState(Keys.Escape), MouseAt(0, 0, ButtonState.Released));

        Assert.IsFalse(window.IsVisible);
    }

    private static (Window Popup, Window Child) CreatePopupWithFocusableChild(ElementPoolService windowService, Vector2 relativePosition)
    {
        var popup = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = relativePosition, Size = new Vector2(300, 200), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Popup", CanUserClose = true },
        });
        popup.Initialize();

        var child = windowService.CreateElement<Window>(popup, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(280, 150), DisplayMode = ElementDisplayMode.Fixed },
        });
        popup.AddChild(child);

        return (popup, child);
    }

    /// <summary>
    /// Regression test for the reported bug: closing the quest-composer popup while its
    /// TextBox child holds focus left focus stranded on the (now closed/hidden) TextBox
    /// instead of falling back to the map window -- popup.Close() only ever fires Closed on
    /// popup itself, never on the still-focused child, so a redirect wired to just the exact
    /// focused window's own Closed event never saw it happen at all. UiInputController now
    /// subscribes Closed across the focused window's whole ancestor chain (see
    /// _focusedWindowAncestorChain), not just the focused window itself.
    /// </summary>
    [TestMethod]
    public void ClosingAWindowWhoseFocusedChildIsNotItself_StillRedirectsFocusAwayFromTheChild()
    {
        var windowService = CreateWindowService();
        var (popup, child) = CreatePopupWithFocusableChild(windowService, new Vector2(0, 0));
        var mapWindowStandIn = CreateRootWindowWithCloseButton(windowService, new Vector2(400, 0));
        var controller = CreateController([popup, mapWindowStandIn], [], [], [], LargeScreenSize);
        controller.SetDefaultFocusElement(mapWindowStandIn);

        var pressPoint = child.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(child, controller.FocusedElement);

        popup.Close();

        Assert.AreSame(mapWindowStandIn, controller.FocusedElement);
    }

    /// <summary>Same redirect, generalized to sibling child windows under a shared parent (e.g. a future multi-pane form), not just the always-on-top notification stack.</summary>
    [TestMethod]
    public void ClosingTheFocusedChildWindow_RedirectsFocusToItsSiblingChild()
    {
        var windowService = CreateWindowService();
        var (parent, childA, childB) = CreateParentWithTwoCloseableChildren(windowService);
        var controller = CreateController([parent], [], [], [], LargeScreenSize);

        var pressPoint = childA.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(childA, controller.FocusedElement);

        childA.Close();

        Assert.AreSame(childB, controller.FocusedElement);
    }

    /// <summary>Same trigger, but via minimizing (WindowMinimizeRestoreBehavior's real WindowDisplayMode.Minimized toggle) instead of closing -- a minimized window reads as "no longer active" the same way a closed one does.</summary>
    [TestMethod]
    public void MinimizingTheFocusedWindow_RedirectsFocusToTheRemainingSibling()
    {
        var windowService = CreateWindowService();
        var notificationA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var notificationB = CreateRootWindowWithCloseButton(windowService, new Vector2(300, 0));
        var controller = CreateController([], [], [notificationA, notificationB], [], LargeScreenSize);

        var pressPoint = notificationA.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(notificationA, controller.FocusedElement);

        notificationA.SetDisplayMode(ElementDisplayMode.Minimized);

        Assert.AreSame(notificationB, controller.FocusedElement);
    }

    /// <summary>Regression guard: DisplayModeChanged fires on every mode change, not just transitions into Minimized -- an unrelated mode change (e.g. Fixed to Fill) must not spuriously redirect focus away.</summary>
    [TestMethod]
    public void ChangingTheFocusedWindowsDisplayModeToSomethingOtherThanMinimized_DoesNotRedirectFocus()
    {
        var windowService = CreateWindowService();
        var window = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var controller = CreateController([window], [], [], [], LargeScreenSize);

        var pressPoint = window.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(window, controller.FocusedElement);

        window.SetDisplayMode(ElementDisplayMode.Fill);

        Assert.AreSame(window, controller.FocusedElement);
    }

    /// <summary>
    /// Regression test for task 2: closing the quest-composer popup (a root window) must not
    /// grab some unrelated root panel (e.g. the selection window) as a substitute -- root-tier
    /// windows are fixed, distinct panels, not an interchangeable stack -- it must fall all the
    /// way through to the configured default focus window (the map window in production), same
    /// as if nothing else were open at all.
    /// </summary>
    [TestMethod]
    public void ClosingAFocusedRootWindow_FallsBackToTheDefaultFocusWindow_NotAnUnrelatedRootSibling()
    {
        var windowService = CreateWindowService();
        var popup = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var unrelatedRootWindow = CreateRootWindowWithCloseButton(windowService, new Vector2(300, 0));
        var mapWindowStandIn = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 300));
        var controller = CreateController([popup, unrelatedRootWindow, mapWindowStandIn], [], [], [], LargeScreenSize);
        controller.SetDefaultFocusElement(mapWindowStandIn);

        var pressPoint = popup.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(popup, controller.FocusedElement);

        popup.Close();

        Assert.AreSame(mapWindowStandIn, controller.FocusedElement);
    }

    /// <summary>
    /// Regression test mirroring NotificationCenter's summary bar: a CanUserFocus = false
    /// sibling (e.g. a click-only HUD element sharing the always-on-top tier with real
    /// notification popups) must never be picked as the "next" window on redirect -- it should
    /// be skipped just like Tab cycling already skips it, falling through to the default focus
    /// window instead.
    /// </summary>
    [TestMethod]
    public void ClosingTheFocusedWindow_SkipsANonFocusableSiblingAndFallsBackToDefault()
    {
        var windowService = CreateWindowService();
        var summaryBarStandIn = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 300), Size = new Vector2(200, 30), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { CanUserFocus = false },
        });
        summaryBarStandIn.Initialize();
        var notification = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var mapWindowStandIn = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 400));
        var controller = CreateController([], [], [summaryBarStandIn, notification], [], LargeScreenSize);
        controller.SetDefaultFocusElement(mapWindowStandIn);

        var pressPoint = notification.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(notification, controller.FocusedElement);

        notification.Close();

        Assert.AreSame(mapWindowStandIn, controller.FocusedElement);
    }

    private static TextBox CreateFocusableTextBox(ElementPoolService windowService, Vector2 relativePosition)
    {
        var textBox = windowService.CreateElement<TextBox>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = relativePosition, Size = new Vector2(200, 60), DisplayMode = ElementDisplayMode.Fixed },
        });
        textBox.Initialize();
        return textBox;
    }

    /// <summary>
    /// Regression test: SDL text-input mode (which gates OS IME composition popups, and on
    /// touch/mobile SDL backends the on-screen keyboard) must track TextBox focus rather than
    /// run for the whole app session -- started only once an actual TextBox gains focus, and
    /// stopped again once focus moves to anything that isn't one. Substitutes call-recording
    /// fakes for StartTextInput/StopTextInput (see UiInputController) rather than asserting
    /// on TextInputEXT.IsTextInputActive() directly -- that reads real SDL state, which isn't
    /// reliably observable with no actual SDL window backing this headless test environment.
    /// </summary>
    [TestMethod]
    public void FocusMovingToAndAwayFromATextBox_TogglesSdlTextInputMode()
    {
        var windowService = CreateWindowService();
        var textBox = CreateFocusableTextBox(windowService, new Vector2(0, 0));
        var plainWindow = CreateRootWindowWithCloseButton(windowService, new Vector2(400, 0));
        var controller = CreateController([textBox, plainWindow], [], [], [], LargeScreenSize);
        var startCount = 0;
        var stopCount = 0;
        controller.StartTextInput = () => startCount++;
        controller.StopTextInput = () => stopCount++;

        var textBoxPressPoint = textBox.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(textBoxPressPoint.X, textBoxPressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(textBoxPressPoint.X, textBoxPressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(textBox, controller.FocusedElement);
        Assert.AreEqual(1, startCount);
        Assert.AreEqual(0, stopCount);

        var plainWindowPressPoint = plainWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(plainWindowPressPoint.X, plainWindowPressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(plainWindowPressPoint.X, plainWindowPressPoint.Y, ButtonState.Pressed));
        Assert.AreSame(plainWindow, controller.FocusedElement);
        Assert.AreEqual(1, startCount);
        Assert.AreEqual(1, stopCount);
    }

    /// <summary>Regression guard: tabbing/clicking between two ordinary (non-TextBox) windows must not toggle text-input mode at all -- only an actual TextBox &lt;-&gt; non-TextBox edge should.</summary>
    [TestMethod]
    public void FocusMovingBetweenTwoNonTextBoxWindows_NeverTogglesSdlTextInputMode()
    {
        var windowService = CreateWindowService();
        var windowA = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 0));
        var windowB = CreateRootWindowWithCloseButton(windowService, new Vector2(400, 0));
        var controller = CreateController([windowA, windowB], [], [], [], LargeScreenSize);
        var startCount = 0;
        var stopCount = 0;
        controller.StartTextInput = () => startCount++;
        controller.StopTextInput = () => stopCount++;

        var pressPointA = windowA.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPointA.X, pressPointA.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPointA.X, pressPointA.Y, ButtonState.Pressed));
        var pressPointB = windowB.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPointB.X, pressPointB.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPointB.X, pressPointB.Y, ButtonState.Pressed));

        Assert.AreEqual(0, startCount);
        Assert.AreEqual(0, stopCount);
    }

    /// <summary>
    /// Builds an InventoryItemStackCell (a drag source) and a HotbarContent-hosting Window (a
    /// drag source/drop target) sharing one ComponentManager/ItemCatalog/player entity, the
    /// pieces UiInputController's content-drag path needs -- see its own doc comment. The cell
    /// is placed far from the hotbar window so a press-then-release pair between them always
    /// exceeds ContentDragTapThresholdPixels.
    /// </summary>
    /// <summary>The hotbar slot whose element is at position, if any.</summary>
    private static HotkeySlot? SlotAt(HotbarContent hotbar, Point position)
    {
        foreach (var slot in Enum.GetValues<HotkeySlot>())
        {
            if (hotbar.GetSlotBounds(slot).Contains(position))
            {
                return slot;
            }
        }

        return null;
    }

    private static (InventoryItemStackCell Cell, Window HotbarWindow, HotbarContent Hotbar, ComponentManager ComponentManager, Guid ItemId) BuildDragAndDropHarness()
    {
        const int playerEntityId = 1;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: playerEntityId);
        var itemId = Guid.NewGuid();
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(itemId, "Test Item", null, "t", Color.White, Tags: [], Effects: []));
        var stackInstanceId = InventoryActions.AddItem(componentManager, playerEntityId, itemId, quantity: 1);

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver)));

        var cell = windowService.CreateElement<InventoryItemStackCell>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(24, 24), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, CanUserFocus = false },
        });
        cell.Configure(playerEntityId, itemId, stackInstanceId, null, "t", Color.White, quantity: 1, canTrade: true, cellSize: new Vector2(24, 24));
        cell.Initialize();

        var hotbar = new HotbarContent(
            world, new MapViewState(), new HotkeyBindingView(componentManager), new InventoryView(componentManager, itemCatalog, world), TestActionStateViews.Over(componentManager, itemCatalog: itemCatalog), new HotkeyBindingCommands(componentManager, itemCatalog, new EventBus(), TestActionStateViews.EntityActions(componentManager)), itemCatalog,
            fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), new Vector2(1920, 1080), simulationClock: new SimulationClock(), menuCommands: new MenuCommandCatalog());
        var hotbarWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(500, 0), Size = hotbar.Size, DisplayMode = ElementDisplayMode.Fixed },
        });
        hotbarWindow.SetContent(hotbar);
        hotbarWindow.Initialize();

        return (cell, hotbarWindow, hotbar, componentManager, itemId);
    }

    /// <summary>Same shape as BuildDragAndDropHarness, but the item stack (and the cell dragging it) belongs to a second, non-player entity -- for asserting that a hotbar bind is refused when the drag didn't originate from the player's own inventory.</summary>
    private static (InventoryItemStackCell Cell, Window HotbarWindow, HotbarContent Hotbar, ComponentManager ComponentManager, Game.World.World World, Guid ItemId) BuildNonPlayerOriginDragToHotbarHarness()
    {
        const int playerEntityId = 1;
        const int corpseEntityId = 2;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: playerEntityId);
        var itemId = Guid.NewGuid();
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(itemId, "Test Item", null, "t", Color.White, Tags: [], Effects: []));
        var stackInstanceId = InventoryActions.AddItem(componentManager, corpseEntityId, itemId, quantity: 1);

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver)));

        var cell = windowService.CreateElement<InventoryItemStackCell>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(24, 24), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, CanUserFocus = false },
        });
        cell.Configure(corpseEntityId, itemId, stackInstanceId, null, "t", Color.White, quantity: 1, canTrade: true, cellSize: new Vector2(24, 24));
        cell.Initialize();

        var hotbar = new HotbarContent(
            world, new MapViewState(), new HotkeyBindingView(componentManager), new InventoryView(componentManager, itemCatalog, world), TestActionStateViews.Over(componentManager, itemCatalog: itemCatalog), new HotkeyBindingCommands(componentManager, itemCatalog, new EventBus(), TestActionStateViews.EntityActions(componentManager)), itemCatalog,
            fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), new Vector2(1920, 1080), simulationClock: new SimulationClock(), menuCommands: new MenuCommandCatalog());
        var hotbarWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(500, 0), Size = hotbar.Size, DisplayMode = ElementDisplayMode.Fixed },
        });
        hotbarWindow.SetContent(hotbar);
        hotbarWindow.Initialize();

        return (cell, hotbarWindow, hotbar, componentManager, world, itemId);
    }

    [TestMethod]
    public void Drag_FromACorpsesInventoryCellToHotbarSlot_TakesAndBindsTheItem()
    {
        var (cell, hotbarWindow, hotbar, componentManager, world, _) = BuildNonPlayerOriginDragToHotbarHarness();
        var controller = CreateController([cell], [hotbarWindow], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        var dropPoint = new Point((int)hotbarWindow.ContentAbsolutePosition.X + 1, (int)hotbarWindow.ContentAbsolutePosition.Y + (int)(hotbar.Size.Y / 2f));
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ItemHotkeyBindingComponent>(), world.PlayerEntityId, HotkeySlot.Base1, out var boundStackInstanceId));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), world.PlayerEntityId, boundStackInstanceId, out _));
    }

    [TestMethod]
    public void Drag_FromACorpsesInventoryCell_TurnsOnHotbarDragHighlight_OnceHeld()
    {
        var (cell, hotbarWindow, hotbar, componentManager, world, _) = BuildNonPlayerOriginDragToHotbarHarness();
        var controller = CreateController([cell], [hotbarWindow], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.IsFalse(hotbar.IsAcceptingDrag);

        for (var frame = 0; frame < 20; frame++)
        {
            controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        }

        Assert.IsTrue(hotbar.IsAcceptingDrag);
    }

    [TestMethod]
    public void Drag_FromInventoryCellToHotbarSlot_BindsTheItem()
    {
        var (cell, hotbarWindow, hotbar, componentManager, itemId) = BuildDragAndDropHarness();
        var controller = CreateController([cell], [hotbarWindow], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: new TestPlayerQuery(1));

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        // Base is vertically centered against Expansion's current height, not flush at the top --
        // the window's own vertical center always falls inside Base1's row.
        var dropPoint = new Point((int)hotbarWindow.ContentAbsolutePosition.X + 1, (int)hotbarWindow.ContentAbsolutePosition.Y + (int)(hotbar.Size.Y / 2f));
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        Assert.IsTrue(InventoryQueries.TryGetStack(componentManager.GetMultiPool<InventoryItemStackComponent>(), 1, itemId, out var stack));
        Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ItemHotkeyBindingComponent>(), 1, HotkeySlot.Base1, out var boundStackInstanceId));
        Assert.AreEqual(stack.StackInstanceId, boundStackInstanceId);
    }

    /// <summary>Binding is a reference, not a transfer -- InventoryItemStackComponent's own Quantity must be untouched by the drag.</summary>
    [TestMethod]
    public void Drag_FromInventoryCellToHotbarSlot_DoesNotRemoveTheItemFromInventory()
    {
        var (cell, hotbarWindow, hotbar, componentManager, itemId) = BuildDragAndDropHarness();
        var controller = CreateController([cell], [hotbarWindow], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: new TestPlayerQuery(1));

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        var dropPoint = new Point((int)hotbarWindow.ContentAbsolutePosition.X + 1, (int)hotbarWindow.ContentAbsolutePosition.Y + (int)(hotbar.Size.Y / 2f));
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        Assert.IsTrue(InventoryQueries.TryGetStack(componentManager.GetMultiPool<InventoryItemStackComponent>(), 1, itemId, out var stack));
        Assert.AreEqual(1, stack.Quantity);
    }

    [TestMethod]
    public void Drag_FromInventoryCellReleasedAwayFromTheHotbar_BindsNothing()
    {
        var (cell, hotbarWindow, _, componentManager, _) = BuildDragAndDropHarness();
        var controller = CreateController([cell], [hotbarWindow], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: new TestPlayerQuery(1));

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(1000, 1000, ButtonState.Released));

        Assert.IsFalse(ItemHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ItemHotkeyBindingComponent>(), 1, HotkeySlot.Slot1, out _));
    }

    [TestMethod]
    public void Drag_FromABoundHotbarSlotToAwayFromTheHotbar_UnbindsIt()
    {
        var (_, hotbarWindow, hotbar, componentManager, itemId) = BuildDragAndDropHarness();
        InventoryQueries.TryGetStack(componentManager.GetMultiPool<InventoryItemStackComponent>(), 1, itemId, out var boundStack);
        hotbar.BindItem(HotkeySlot.Base1, boundStack.StackInstanceId);
        var controller = CreateController([], [hotbarWindow], [], [], LargeScreenSize);

        // Base is vertically centered against Expansion's current height, not flush at the top --
        // the window's own vertical center always falls inside Base1's row.
        var pressPoint = new Point((int)hotbarWindow.ContentAbsolutePosition.X + 1, (int)hotbarWindow.ContentAbsolutePosition.Y + (int)(hotbar.Size.Y / 2f));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(1000, 1000, ButtonState.Released));

        Assert.IsFalse(ItemHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ItemHotkeyBindingComponent>(), 1, HotkeySlot.Base1, out _));
    }

    /// <summary>Dragging a bound slot onto a different hotbar slot moves the binding rather than duplicating it.</summary>
    [TestMethod]
    public void Drag_FromABoundHotbarSlotToADifferentSlot_MovesTheBinding()
    {
        var (_, hotbarWindow, hotbar, componentManager, itemId) = BuildDragAndDropHarness();
        InventoryQueries.TryGetStack(componentManager.GetMultiPool<InventoryItemStackComponent>(), 1, itemId, out var boundStack);
        hotbar.BindItem(HotkeySlot.Base1, boundStack.StackInstanceId);
        var controller = CreateController([], [hotbarWindow], [], [], LargeScreenSize);

        // Base is vertically centered against Expansion's current height, not flush at the top --
        // the window's own vertical center always falls inside Base1's row.
        var baseRowY = (int)hotbarWindow.ContentAbsolutePosition.Y + (int)(hotbar.Size.Y / 2f);
        Assert.AreEqual(HotkeySlot.Base1, SlotAt(hotbar, new Point((int)hotbarWindow.ContentAbsolutePosition.X + 1, baseRowY)));

        var pressPoint = new Point((int)hotbarWindow.ContentAbsolutePosition.X + 1, baseRowY);
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        // Far enough along the hotbar's own width to land in a different slot -- exact slot
        // doesn't matter, only that it's not Base1. Half a slot in from the right edge (the last
        // Expansion column, row 0 -- flush at the content origin's Y) rather than the very last
        // pixel of the bar, which is fragile against float-to-int rounding across many slots/gaps.
        var dropPoint = new Point((int)hotbarWindow.ContentAbsolutePosition.X + (int)(hotbar.Size.X - HotbarContent.SlotSize.X / 2f), (int)hotbarWindow.ContentAbsolutePosition.Y + 1);
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        Assert.IsFalse(ItemHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ItemHotkeyBindingComponent>(), 1, HotkeySlot.Base1, out _), "The origin slot must no longer be bound once the item has moved elsewhere.");
        var dropSlot = SlotAt(hotbar, dropPoint)!.Value;
        Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ItemHotkeyBindingComponent>(), 1, dropSlot, out var boundItemId));
        Assert.AreEqual(boundStack.StackInstanceId, boundItemId);
    }

    /// <summary>A plain click (press and release at the same spot, well under the tap threshold) on an already-bound slot must not unbind it -- only an actual drag should.</summary>
    [TestMethod]
    public void ClickingABoundHotbarSlot_WithoutDragging_LeavesTheBindingUnchanged()
    {
        var (_, hotbarWindow, hotbar, componentManager, itemId) = BuildDragAndDropHarness();
        InventoryQueries.TryGetStack(componentManager.GetMultiPool<InventoryItemStackComponent>(), 1, itemId, out var boundStack);
        hotbar.BindItem(HotkeySlot.Base1, boundStack.StackInstanceId);
        var controller = CreateController([], [hotbarWindow], [], [], LargeScreenSize);

        // Base is vertically centered against Expansion's current height, not flush at the top --
        // the window's own vertical center always falls inside Base1's row.
        var point = new Point((int)hotbarWindow.ContentAbsolutePosition.X + 1, (int)hotbarWindow.ContentAbsolutePosition.Y + (int)(hotbar.Size.Y / 2f));
        controller.Update(NoKeys, MouseAt(point.X, point.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(point.X, point.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(point.X, point.Y, ButtonState.Released));

        Assert.IsTrue(ItemHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ItemHotkeyBindingComponent>(), 1, HotkeySlot.Base1, out var boundItemId));
        Assert.AreEqual(boundStack.StackInstanceId, boundItemId);
    }

    /// <summary>
    /// The highlight is deliberately delayed by the same ContentDragGhostDelayFrames as the drag
    /// ghost itself (see ContentDragGhostVisible) -- a plain press-then-release tap on a bound
    /// hotbar slot used to flash every slot gold for a frame before the release could resolve it
    /// as "not actually a drag" (confirmed live), so the highlight now waits for the same
    /// held-long-enough signal the ghost already uses instead of firing unconditionally on press.
    /// </summary>
    [TestMethod]
    public void Drag_FromInventoryCell_TurnsOnHotbarDragHighlight_UntilReleased()
    {
        var (cell, hotbarWindow, hotbar, componentManager, _) = BuildDragAndDropHarness();
        var controller = CreateController([cell], [hotbarWindow], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: new TestPlayerQuery(1));
        Assert.IsFalse(hotbar.IsAcceptingDrag);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        Assert.IsFalse(hotbar.IsAcceptingDrag, "Not yet -- a fresh press hasn't been held long enough to distinguish a drag from a tap.");

        for (var frame = 0; frame < 20; frame++)
        {
            controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        }

        Assert.IsTrue(hotbar.IsAcceptingDrag, "Held well past the ghost-visibility delay -- should read as a real drag by now.");

        controller.Update(NoKeys, MouseAt(1000, 1000, ButtonState.Released));
        Assert.IsFalse(hotbar.IsAcceptingDrag);
    }

    /// <summary>
    /// Builds two real InventoryGridContent-hosting windows (not a hand-built standalone cell,
    /// like BuildDragAndDropHarness's hotbar harness above -- this needs InventoryItemStackCell's
    /// own EntityId, which only InventoryGridContent.RebuildCells actually sets) for two distinct
    /// entities, one item stack granted to SourceEntityId, positioned far enough apart that any
    /// press-then-release pair between them exceeds ContentDragTapThresholdPixels.
    /// </summary>
    private static (Window SourceGridWindow, Window DestinationGridWindow, InventoryItemStackCell Cell, ComponentManager ComponentManager, Guid ItemId, int SourceEntityId, int DestinationEntityId, ItemSelection Selection) BuildInventoryToInventoryDragHarness()
    {
        const int sourceEntityId = 1;
        const int destinationEntityId = 2;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));

        var itemId = Guid.NewGuid();
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(itemId, "Test Item", null, "t", Color.White, Tags: [], Effects: []));
        InventoryActions.AddItem(componentManager, sourceEntityId, itemId, quantity: 1);

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));
        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)));
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());
        var mapViewState = new MapViewState();

        Window BuildGridWindow(int entityId, Vector2 position)
        {
            var window = windowService.CreateElement<Window>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(200, 200), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true, CanUserFocus = false },
            });
            window.SetContent(new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world), windowService, contextMenuController, entityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, mapViewState, static (_, _) => { }, static _ => { }));
            window.Initialize();
            return window;
        }

        var sourceGridWindow = BuildGridWindow(sourceEntityId, new Vector2(0, 0));
        var destinationGridWindow = BuildGridWindow(destinationEntityId, new Vector2(500, 0));
        var cell = sourceGridWindow.ChildElements.OfType<InventoryItemStackCell>().Single();

        return (sourceGridWindow, destinationGridWindow, cell, componentManager, itemId, sourceEntityId, destinationEntityId, mapViewState.ItemSelection);
    }

    /// <summary>A corpse's grid and the player's, each holding one stack of the same item.</summary>
    private static (Window CorpseGridWindow, Window PlayerGridWindow, ComponentManager ComponentManager, Game.World.World World, Guid ItemId, uint CorpseStackInstanceId, uint PlayerStackInstanceId) BuildLootDragHarness()
    {
        const int playerEntityId = 1;
        const int corpseEntityId = 2;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
        var itemId = Guid.NewGuid();
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(itemId, "Test Item", null, "t", Color.White, Tags: [], Effects: []));
        var playerStackInstanceId = InventoryActions.AddItem(componentManager, playerEntityId, itemId, quantity: 3);
        var corpseStackInstanceId = InventoryActions.AddItem(componentManager, corpseEntityId, itemId, quantity: 2);

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));
        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: playerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());
        var mapViewState = new MapViewState();

        Window BuildGridWindow(int entityId, Vector2 position)
        {
            var window = windowService.CreateElement<Window>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(200, 200), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true, CanUserFocus = false },
            });
            window.SetContent(new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world), windowService, contextMenuController, entityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, mapViewState, static (_, _) => { }, static _ => { }));
            window.Initialize();
            return window;
        }

        return (BuildGridWindow(corpseEntityId, new Vector2(0, 0)), BuildGridWindow(playerEntityId, new Vector2(500, 0)), componentManager, world, itemId, corpseStackInstanceId, playerStackInstanceId);
    }

    private static void DragCellOnto(UiInputController controller, Window originGridWindow, Window destinationGridWindow)
    {
        var pressPoint = originGridWindow.ChildElements.OfType<InventoryItemStackCell>().Single().ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        var dropPoint = destinationGridWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));
    }

    [TestMethod]
    public void Drag_FromACorpsesGridOntoThePlayers_MergesIntoThePlayersStack()
    {
        var (corpseGridWindow, playerGridWindow, componentManager, world, itemId, _, playerStackInstanceId) = BuildLootDragHarness();
        var controller = CreateController([corpseGridWindow, playerGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world);

        DragCellOnto(controller, corpseGridWindow, playerGridWindow);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, stacks.CountForEntity(world.PlayerEntityId));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(stacks, world.PlayerEntityId, playerStackInstanceId, out var playerStack));
        Assert.AreEqual(5, playerStack.Quantity);
    }

    [TestMethod]
    [DataRow(true, false, 1)]
    [DataRow(false, true, 3)]
    public void Drag_ReadsCtrlAtThePressOnly(bool isCtrlHeldAtThePress, bool isCtrlHeldAtTheRelease, int expectedMoved)
    {
        var (corpseGridWindow, playerGridWindow, componentManager, world, itemId, corpseStackInstanceId, _) = BuildLootDragHarness();
        var controller = CreateController([corpseGridWindow, playerGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world);
        var ctrl = new KeyboardState(Keys.LeftControl);
        var pressPoint = playerGridWindow.ChildElements.OfType<InventoryItemStackCell>().Single().ContentRectangle.Center;
        var dropPoint = corpseGridWindow.ContentRectangle.Center;

        controller.Update(isCtrlHeldAtThePress ? ctrl : NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(isCtrlHeldAtThePress ? ctrl : NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(isCtrlHeldAtTheRelease ? ctrl : NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Pressed));
        controller.Update(isCtrlHeldAtTheRelease ? ctrl : NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(componentManager.GetMultiPool<InventoryItemStackComponent>(), 2, corpseStackInstanceId, out var corpseStack));
        Assert.AreEqual(2 + expectedMoved, corpseStack.Quantity);
    }

    [TestMethod]
    public void Drag_FromThePlayersGridOntoACorpses_MergesIntoTheCorpsesStack()
    {
        var (corpseGridWindow, playerGridWindow, componentManager, world, itemId, _, _) = BuildLootDragHarness();
        var controller = CreateController([corpseGridWindow, playerGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world);

        DragCellOnto(controller, playerGridWindow, corpseGridWindow);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(0, stacks.CountForEntity(world.PlayerEntityId));
        AssertOneStackOf(5, stacks, entityId: 2, itemId);
    }

    [TestMethod]
    public void Drag_FromInventoryCellToAnotherEntitysGrid_TransfersTheStack()
    {
        var (sourceGridWindow, destinationGridWindow, cell, componentManager, itemId, sourceEntityId, destinationEntityId, _) = BuildInventoryToInventoryDragHarness();
        var controller = CreateController([sourceGridWindow, destinationGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        var dropPoint = destinationGridWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(0, stacks.CountForEntity(sourceEntityId));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, destinationEntityId, itemId, out _));
    }

    /// <summary>
    /// Regression test for a confirmed live bug: dragging an item cell to another grid ALSO fired
    /// the origin cell's own ordinary Clicked handler on release (e.g. opening/toggling Item
    /// Details for the dragged item) purely because _activeInteraction.Element still referred to
    /// the pressed cell, with nothing suppressing the click just because a genuine drag-and-drop
    /// happened. A real drag (release past ContentDragTapThresholdPixels away) must not also select
    /// the origin cell's stack.
    /// </summary>
    [TestMethod]
    public void Drag_FromInventoryCellToAnotherEntitysGrid_DoesNotAlsoSelectItsStack()
    {
        var (sourceGridWindow, destinationGridWindow, cell, componentManager, _, _, _, selection) = BuildInventoryToInventoryDragHarness();
        var controller = CreateController([sourceGridWindow, destinationGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        var dropPoint = destinationGridWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        Assert.AreEqual(0, selection.Count, "A genuine drag-and-drop must not also fire the origin cell's own click.");
    }

    [TestMethod]
    public void EscapeDuringADragToAnotherEntitysGrid_LeavesTheStackWhereItWas()
    {
        var (sourceGridWindow, destinationGridWindow, cell, componentManager, itemId, sourceEntityId, destinationEntityId, selection) = BuildInventoryToInventoryDragHarness();
        var controller = CreateController([sourceGridWindow, destinationGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);
        var pressPoint = cell.ContentRectangle.Center;
        var dropPoint = destinationGridWindow.ContentRectangle.Center;

        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Pressed));
        controller.Update(new KeyboardState(Keys.Escape), MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, sourceEntityId, itemId, out _));
        Assert.AreEqual(0, stacks.CountForEntity(destinationEntityId));
        Assert.AreEqual(0, selection.Count);
    }

    [TestMethod]
    public void EscapeThatCancelsADrag_ClosesNoWindowHoweverLongItIsHeld_AndTheNextHoldDoes()
    {
        var (sourceGridWindow, destinationGridWindow, cell, componentManager, _, _, _, _) = BuildInventoryToInventoryDragHarness();
        var windowService = CreateWindowService();
        var back = CreateRootWindowWithCloseButton(windowService, new Vector2(0, 700));
        var front = CreateRootWindowWithCloseButton(windowService, new Vector2(300, 700));
        var controller = CreateController([sourceGridWindow, destinationGridWindow], [], [back, front], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);
        var pressPoint = cell.ContentRectangle.Center;
        var dropPoint = destinationGridWindow.ContentRectangle.Center;
        void HoldEscape(ButtonState leftButton)
        {
            for (var frame = 0; frame < 40; frame++)
            {
                controller.Update(new KeyboardState(Keys.Escape), MouseAt(dropPoint.X, dropPoint.Y, leftButton));
            }
        }

        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Pressed));
        HoldEscape(ButtonState.Pressed);
        Assert.IsTrue(back.IsVisible);
        Assert.IsTrue(front.IsVisible);

        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));
        HoldEscape(ButtonState.Released);
        Assert.IsFalse(back.IsVisible);
        Assert.IsFalse(front.IsVisible);
    }

    [TestMethod]
    public void Drag_FromInventoryCellOutAndBackToWhereItStarted_NeitherClicksNorMovesTheStack()
    {
        var (sourceGridWindow, _, cell, componentManager, itemId, sourceEntityId, _, selection) = BuildInventoryToInventoryDragHarness();
        var controller = CreateController([sourceGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(pressPoint.X + 30, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(pressPoint.X + 1, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(pressPoint.X + 1, pressPoint.Y, ButtonState.Released));

        Assert.AreEqual(0, selection.Count);
        Assert.IsTrue(InventoryQueries.TryGetStack(componentManager.GetMultiPool<InventoryItemStackComponent>(), sourceEntityId, itemId, out _));
    }

    [TestMethod]
    public void Drag_FromInventoryCellPastTheThresholdOnlyAtRelease_DropsWithoutClicking()
    {
        var (sourceGridWindow, destinationGridWindow, cell, componentManager, itemId, sourceEntityId, destinationEntityId, selection) = BuildInventoryToInventoryDragHarness();
        var controller = CreateController([sourceGridWindow, destinationGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(pressPoint.X + 2, pressPoint.Y, ButtonState.Pressed));

        var dropPoint = destinationGridWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        Assert.AreEqual(0, selection.Count);
        Assert.AreEqual(0, componentManager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(sourceEntityId));
        Assert.IsTrue(InventoryQueries.TryGetStack(componentManager.GetMultiPool<InventoryItemStackComponent>(), destinationEntityId, itemId, out _));
    }

    [TestMethod]
    public void HoveringAnInventoryCellUnderAnotherWindow_NeitherHighlightsItNorCountsItAsHovered()
    {
        var (sourceGridWindow, _, cell, componentManager, _, _, _, _) = BuildInventoryToInventoryDragHarness();
        var coveringWindow = CreateMovableWindow(CreateWindowService(), Vector2.Zero);
        coveringWindow.SetBounds(Vector2.Zero, new Vector2(300, 300));
        var controller = CreateController([], [], [sourceGridWindow, coveringWindow], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);

        var point = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(point.X, point.Y, ButtonState.Released));
        sourceGridWindow.Update(new GameTime());

        Assert.IsTrue(coveringWindow.IsPointerOver);
        Assert.IsFalse(cell.IsPointerOver);
    }

    /// <summary>Sanity counterpart to the regression test above -- a plain click (press and release at the same position, well under ContentDragTapThresholdPixels) must select its stack.</summary>
    [TestMethod]
    public void Click_OnInventoryCellWithNoMovement_SelectsItsStack()
    {
        var (sourceGridWindow, _, cell, componentManager, itemId, sourceEntityId, _, selection) = BuildInventoryToInventoryDragHarness();
        var controller = CreateController([sourceGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));

        Assert.AreEqual(1, selection.Count);
        Assert.AreEqual(sourceEntityId, selection.EntityId);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, sourceEntityId, itemId, out _), "A plain click must never move the stack.");
    }

    [TestMethod]
    public void Drag_FromInventoryCellBackOntoItsOwnGrid_LeavesTheStackWhereItWas()
    {
        var (sourceGridWindow, _, cell, componentManager, itemId, sourceEntityId, _, _) = BuildInventoryToInventoryDragHarness();
        var controller = CreateController([sourceGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        // Still within the same source grid window, far enough from the press point to exceed
        // ContentDragTapThresholdPixels and actually resolve as a drag, not a plain click.
        var dropPoint = new Point((int)sourceGridWindow.ContentAbsolutePosition.X + 150, (int)sourceGridWindow.ContentAbsolutePosition.Y + 150);
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, stacks.CountForEntity(sourceEntityId));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, sourceEntityId, itemId, out _));
    }

    /// <summary>
    /// Same shape as BuildInventoryToInventoryDragHarness, but sourceEntityId is world.PlayerEntityId
    /// and destinationEntityId carries a ShopComponent -- for exercising the shop-aware branches of
    /// ItemPickupRule.AllowsDragStart (what can be picked up at all) and ResolveContentDrag
    /// (routes through ShopActions.TrySellToShop/TryBuyFromShop instead of a plain transfer).
    /// mapViewState.OpenShopEntityId is set to shopEntityId, mirroring what ShopWindowController.
    /// OpenShop does for real. potionItemId carries GameTags.ItemConsumablePotion (tradeable with an allowedTags:
    /// [GameTags.ItemConsumablePotion] shop); toolItemId does not (never tradeable with that same shop).
    /// </summary>
    private static (Window PlayerGridWindow, Window ShopGridWindow, ComponentManager ComponentManager, MapViewState MapViewState, ItemCatalog ItemCatalog, Guid PotionItemId, Guid ToolItemId, int PlayerEntityId, int ShopEntityId) BuildShopDragHarness()
    {
        const int playerEntityId = 1;
        const int shopEntityId = 2;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));

        var potionItemId = Guid.NewGuid();
        var toolItemId = Guid.NewGuid();
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(potionItemId, "Test Potion", null, "p", Color.White, Tags: [Game.Tags.GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10));
        itemCatalog.Register(new ItemDefinition(toolItemId, "Test Tool", null, "t", Color.White, Tags: [], Effects: [], GoldValue: 10));
        InventoryActions.AddItem(componentManager, playerEntityId, potionItemId, quantity: 1);
        InventoryActions.AddItem(componentManager, playerEntityId, toolItemId, quantity: 1);

        componentManager.Merge(shopEntityId, new Game.Modules.Shops.Components.ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([Game.Tags.GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        // PreferredStockLevel 0 keeps a single-unit sale starting from the shop's own 0 stock inside
        // ShopStockPricing's Normal band (see its own doc comment on the preferredStockLevel-0 edge
        // case) -- otherwise the default fallback preferred level would read this as Understocked
        // and mark the price up, which isn't what this harness's flat-price assertions are about.
        componentManager.GetMultiPool<Game.Modules.Shops.Components.ShopStockPreferenceComponent>().Add(shopEntityId, new Game.Modules.Shops.Components.ShopStockPreferenceComponent(potionItemId, preferredStockLevel: 0));
        componentManager.Merge(shopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 1000, credits: 0));
        componentManager.Merge(playerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 0, credits: 0));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<ShopItemStackCell>(() => new ShopItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));
        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: playerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());
        var mapViewState = new MapViewState { OpenShopEntityId = shopEntityId };

        Window BuildGridWindow(int entityId, Vector2 position)
        {
            var window = windowService.CreateElement<Window>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(200, 200), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true, CanUserFocus = false },
            });
            window.SetContent(new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world), windowService, contextMenuController, entityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, mapViewState, static (_, _) => { }, static _ => { }));
            window.Initialize();
            return window;
        }

        var playerGridWindow = BuildGridWindow(playerEntityId, new Vector2(0, 0));
        var shopGridWindow = BuildGridWindow(shopEntityId, new Vector2(500, 0));

        ((InventoryGridContent)playerGridWindow.DropTarget!).Update(new GameTime());
        ((InventoryGridContent)shopGridWindow.DropTarget!).Update(new GameTime());

        return (playerGridWindow, shopGridWindow, componentManager, mapViewState, itemCatalog, potionItemId, toolItemId, playerEntityId, shopEntityId);
    }

    [TestMethod]
    public void Drag_IneligibleShopCell_IsRefusedByTheShop_ButSplitsAndBindsToTheHotbar()
    {
        var (playerGridWindow, shopGridWindow, componentManager, mapViewState, itemCatalog, _, toolItemId, playerEntityId, shopEntityId) = BuildShopDragHarness();
        InventoryActions.AddItem(componentManager, playerEntityId, toolItemId, quantity: 3);
        ((InventoryGridContent)playerGridWindow.DropTarget!).Update(new GameTime());
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: playerEntityId);
        var fontService = TestFonts.Shared;
        var hotbar = new HotbarContent(
            world, mapViewState, new HotkeyBindingView(componentManager), new InventoryView(componentManager, itemCatalog, world), TestActionStateViews.Over(componentManager, itemCatalog: itemCatalog),
            new HotkeyBindingCommands(componentManager, itemCatalog, new EventBus(), TestActionStateViews.EntityActions(componentManager)), itemCatalog,
            fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), LargeScreenSize, simulationClock: new Engine.ECS.Systems.SimulationClock(), menuCommands: new MenuCommandCatalog());
        var hotbarWindow = CreateWindowService().CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 600), Size = hotbar.Size, DisplayMode = ElementDisplayMode.Fixed },
        });
        hotbarWindow.SetContent(hotbar);
        hotbarWindow.Initialize();
        var controller = CreateController([playerGridWindow, shopGridWindow], [hotbarWindow], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();

        InventoryItemStackCell ToolCell() => playerGridWindow.ChildElements.OfType<InventoryItemStackCell>().First(cell => cell.ItemDefinitionId == toolItemId);
        void DragToolTo(Point dropPoint, KeyboardState keys)
        {
            var pressPoint = ToolCell().ContentRectangle.Center;
            controller.Update(keys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
            controller.Update(keys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));
            controller.Update(keys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Pressed));
            controller.Update(keys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));
        }

        Assert.AreEqual(0, ToolCell().DealableQuantity, "Still greyed.");
        var stackInstanceId = ToolCell().StackInstanceId;

        DragToolTo(shopGridWindow.ContentRectangle.Center, NoKeys);
        Assert.AreEqual(2, stacks.CountForEntity(playerEntityId));
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, shopEntityId, toolItemId, out _));

        var slotCentre = hotbar.GetSlotBounds(HotkeySlot.Slot1).Center;
        DragToolTo(slotCentre, NoKeys);
        Assert.IsTrue(new HotkeyBindingView(componentManager).TryGetBoundItem(playerEntityId, HotkeySlot.Slot1, out var bound));
        Assert.AreEqual(stackInstanceId, bound);

        DragToolTo(new Point(playerGridWindow.ContentRectangle.Right - 10, playerGridWindow.ContentRectangle.Bottom - 10), new KeyboardState(Keys.LeftControl));
        Assert.AreEqual(3, stacks.CountForEntity(playerEntityId), "Half was split off.");
    }

    [TestMethod]
    public void Drag_EligibleItemFromPlayerToShop_SellsAtTheShopsPrice()
    {
        var (playerGridWindow, shopGridWindow, componentManager, mapViewState, itemCatalog, potionItemId, _, playerEntityId, shopEntityId) = BuildShopDragHarness();
        var controller = CreateController([playerGridWindow, shopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: null, itemCatalog: itemCatalog, mapViewState: mapViewState);

        var potionCell = playerGridWindow.ChildElements.OfType<InventoryItemStackCell>().Single(c => c.ItemDefinitionId == potionItemId);
        Assert.IsNull(potionCell.DealableQuantity, "Sanity check: a Potion-tagged item must read shop-eligible against a Potion-only shop -- the shop can always afford to buy since it starts with 1000 Gold.");

        var pressPoint = potionCell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        var dropPoint = shopGridWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, playerEntityId, potionItemId, out _));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, shopEntityId, potionItemId, out _));

        var currencies = componentManager.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>();
        Assert.AreEqual(9, currencies.GetReadonly(playerEntityId).Gold, "10 GoldValue * 0.90 SellMultiplier = 9 Gold paid to the player.");
        Assert.AreEqual(991, currencies.GetReadonly(shopEntityId).Gold, "The shop's own 1000 starting Gold, minus the 9 it just paid out.");
    }

    [TestMethod]
    public void Drag_FromAShopModeCell_GhostSourceSizeStaysSquare()
    {
        var (playerGridWindow, shopGridWindow, componentManager, mapViewState, itemCatalog, potionItemId, _, _, _) = BuildShopDragHarness();
        var controller = CreateController([playerGridWindow, shopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: null, itemCatalog: itemCatalog, mapViewState: mapViewState);

        var potionCell = playerGridWindow.ChildElements.OfType<InventoryItemStackCell>().Single(c => c.ItemDefinitionId == potionItemId);
        Assert.IsGreaterThan(InventoryGridContent.CellSize.X, potionCell.CurrentSize.X, "Sanity check: the cell itself really is the wide shop-mode shape, not a plain square one.");

        var pressPoint = potionCell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        Assert.AreEqual(potionCell.ContentSize.Y, controller.ContentDragSourceSize.X, "The drag ghost must stay a square the size of the card's icon, not stretch to the card's width.");
        Assert.AreEqual(potionCell.ContentSize.Y, controller.ContentDragSourceSize.Y);
    }

    /// <summary>
    /// Four grid windows -- real player inventory, real shop, and the trade window's own two
    /// reserved trade-offer entities (see MapViewState.ReservedEntityIds.TradeOfferPlayerEntityId/
    /// TradeOfferShopEntityId) -- for exercising UiInputController.ResolveTradeAwareItemDrag's
    /// own eligibility rules. Both trade
    /// columns start already holding one unit of potionItemId, as if a prior "add to trade" drag
    /// had already staged it there, so the remove-from-trade/direct-sell/direct-buy tests below
    /// have something to move back out; the real player/shop grids start with none at all, so a
    /// test needing one there calls SeedPotion itself right before dragging -- letting the base
    /// harness pre-seed those too would skew ShopStockPricing's stock-band math for the direct-
    /// sell/direct-buy price assertions (an extra unit already sitting on the shop shifts which
    /// band a sale/purchase prices against). Both the player and the shop start with 1000 Gold --
    /// comfortably affording a sale in either direction, so no direct
    /// deal is refused for Gold, and ItemPickupRule.AllowsDragStart's own "can't drag what you
    /// can't trade" gate never spuriously blocks a drag this harness needs to actually start.
    /// world (an IPlayerQuery, PlayerEntityId == playerEntityId) is returned as playerQuery -- the
    /// composed direct-sell/direct-buy branches need a real IPlayerQuery to resolve the trade-
    /// player column back to an actual player entity id, unlike BuildShopDragHarness's tests,
    /// which never wire one at all.
    /// </summary>
    private static (Window PlayerGridWindow, Window ShopGridWindow, Window TradePlayerGridWindow, Window TradeShopGridWindow, ComponentManager ComponentManager, MapViewState MapViewState, ItemCatalog ItemCatalog, IPlayerQuery World, Guid PotionItemId, int PlayerEntityId, int ShopEntityId, int TradePlayerEntityId, int TradeShopEntityId) BuildTradeDragHarness()
    {
        const int playerEntityId = 1;
        const int shopEntityId = 2;
        const int tradePlayerEntityId = 3;
        const int tradeShopEntityId = 4;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));

        var potionItemId = Guid.NewGuid();
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(potionItemId, "Test Potion", null, "p", Color.White, Tags: [Game.Tags.GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10));

        InventoryActions.AddItem(componentManager, tradePlayerEntityId, potionItemId, quantity: 1);
        InventoryActions.AddItem(componentManager, tradeShopEntityId, potionItemId, quantity: 1);

        componentManager.Merge(shopEntityId, new Game.Modules.Shops.Components.ShopComponent(acceptedItems: Engine.Tags.GameplayTagQuery.Any([Game.Tags.GameTags.ItemConsumablePotion]), buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.GetMultiPool<Game.Modules.Shops.Components.ShopStockPreferenceComponent>().Add(shopEntityId, new Game.Modules.Shops.Components.ShopStockPreferenceComponent(potionItemId, preferredStockLevel: 0));
        componentManager.Merge(shopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 1000, credits: 0));
        componentManager.Merge(playerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 1000, credits: 0));
        componentManager.Merge(tradePlayerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 0, credits: 0));
        componentManager.Merge(tradeShopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 0, credits: 0));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<ShopItemStackCell>(() => new ShopItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<TradeItemStackCell>(() => new TradeItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<EmptyTradeSlotCell>(() => new EmptyTradeSlotCell(TestElementServices.For(windowService, fontService)));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));
        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: playerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());
        var mapViewState = new MapViewState { OpenShopEntityId = shopEntityId, ReservedEntityIds = new ReservedEntityIds(tradePlayerEntityId, tradeShopEntityId) };

        Window BuildGridWindow(int entityId, Vector2 position, bool? tradeGridIsShopSide)
        {
            var window = windowService.CreateElement<Window>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(200, 200), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true, CanUserFocus = false },
            });
            window.SetContent(new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world), windowService, contextMenuController, entityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, mapViewState, static (_, _) => { }, static _ => { }, tradeGridIsShopSide));
            window.Initialize();
            return window;
        }

        var playerGridWindow = BuildGridWindow(playerEntityId, new Vector2(0, 0), tradeGridIsShopSide: null);
        var shopGridWindow = BuildGridWindow(shopEntityId, new Vector2(500, 0), tradeGridIsShopSide: null);
        var tradePlayerGridWindow = BuildGridWindow(tradePlayerEntityId, new Vector2(1000, 0), tradeGridIsShopSide: false);
        var tradeShopGridWindow = BuildGridWindow(tradeShopEntityId, new Vector2(1500, 0), tradeGridIsShopSide: true);

        ((InventoryGridContent)playerGridWindow.DropTarget!).Update(new GameTime());
        ((InventoryGridContent)shopGridWindow.DropTarget!).Update(new GameTime());
        ((InventoryGridContent)tradePlayerGridWindow.DropTarget!).Update(new GameTime());
        ((InventoryGridContent)tradeShopGridWindow.DropTarget!).Update(new GameTime());

        return (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId);
    }

    /// <summary>Adds one potionItemId unit directly to entityId's own inventory, then refreshes gridWindow's InventoryGridContent so the new cell actually exists before a test presses it -- RebuildCells only runs from Update, not as a side effect of InventoryActions.AddItem itself.</summary>
    private static void SeedPotion(Window gridWindow, ComponentManager componentManager, int entityId, Guid potionItemId)
    {
        InventoryActions.AddItem(componentManager, entityId, potionItemId, quantity: 1);
        ((InventoryGridContent)gridWindow.DropTarget!).Update(new GameTime());
    }

    /// <summary>Drags whatever single potionItemId cell exists in fromWindow onto toWindow's own content area, mirroring the press/drag/release sequence every other content-drag test in this file already uses.</summary>
    private static void DragPotionCell(UiInputController controller, Window fromWindow, Window toWindow)
    {
        var cell = fromWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        var dropPoint = toWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));
    }

    private static void HoldPotionCellOver(UiInputController controller, Window fromWindow, Window overWindow)
    {
        var cell = fromWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        var hoverPoint = overWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(hoverPoint.X, hoverPoint.Y, ButtonState.Pressed));
    }

    [TestMethod]
    public void HoldingAPlayerItemOverTheShopsTradeColumn_ShowsTheRefusalCursor()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, _, _, _) = BuildTradeDragHarness();
        SeedPotion(playerGridWindow, componentManager, playerEntityId, potionItemId);
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        HoldPotionCellOver(controller, playerGridWindow, tradeShopGridWindow);

        Assert.AreEqual(MouseCursor.No, controller.CurrentCursor);
    }

    [TestMethod]
    public void HoldingAShopItemOverThePlayersTradeColumn_ShowsTheRefusalCursor()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, _, shopEntityId, _, _) = BuildTradeDragHarness();
        SeedPotion(shopGridWindow, componentManager, shopEntityId, potionItemId);
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        HoldPotionCellOver(controller, shopGridWindow, tradePlayerGridWindow);

        Assert.AreEqual(MouseCursor.No, controller.CurrentCursor);
    }

    [TestMethod]
    public void HoldingOneTradeColumnsItemOverTheOther_ShowsTheRefusalCursor()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, _, _, _, _, _) = BuildTradeDragHarness();
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        HoldPotionCellOver(controller, tradePlayerGridWindow, tradeShopGridWindow);

        Assert.AreEqual(MouseCursor.No, controller.CurrentCursor);
    }

    [TestMethod]
    public void HoldingAPlayerItemOverThePlayersTradeColumn_DoesNotRefuse()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, _, _, _) = BuildTradeDragHarness();
        SeedPotion(playerGridWindow, componentManager, playerEntityId, potionItemId);
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        HoldPotionCellOver(controller, playerGridWindow, tradePlayerGridWindow);

        Assert.AreNotEqual(MouseCursor.No, controller.CurrentCursor);
    }

    [TestMethod]
    public void Drag_PlayerInventoryToTradePlayerColumn_AddsToTradeAsAPlainTransfer()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeDragHarness();
        SeedPotion(playerGridWindow, componentManager, playerEntityId, potionItemId);
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        DragPotionCell(controller, playerGridWindow, tradePlayerGridWindow);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, playerEntityId, potionItemId, out _));
        AssertOneStackOf(2, stacks, tradePlayerEntityId, potionItemId);
        Assert.AreEqual(1000, componentManager.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>().GetReadonly(playerEntityId).Gold, "No real transaction -- just staging a stack, no Gold should move.");
    }

    [TestMethod]
    public void Drag_TradePlayerColumnToPlayerInventory_RemovesFromTradeAsAPlainTransfer()
    {
        var (playerGridWindow, _, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, _, tradePlayerEntityId, _) = BuildTradeDragHarness();
        var controller = CreateController([playerGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        DragPotionCell(controller, tradePlayerGridWindow, playerGridWindow);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, tradePlayerEntityId, potionItemId, out _));
        Assert.AreEqual(1, CountStacksOfItem(stacks, playerEntityId, potionItemId));
        Assert.AreEqual(1000, componentManager.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>().GetReadonly(playerEntityId).Gold, "No real transaction -- just unstaging a stack, no Gold should move.");
    }

    [TestMethod]
    public void Drag_ShopGridToTradeShopColumn_AddsToTradeWithoutCharging()
    {
        var (_, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, _, shopEntityId, _, tradeShopEntityId) = BuildTradeDragHarness();
        SeedPotion(shopGridWindow, componentManager, shopEntityId, potionItemId);
        var controller = CreateController([shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        DragPotionCell(controller, shopGridWindow, tradeShopGridWindow);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, shopEntityId, potionItemId, out _));
        AssertOneStackOf(2, stacks, tradeShopEntityId, potionItemId);
        Assert.AreEqual(1000, componentManager.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>().GetReadonly(shopEntityId).Gold, "Offering stock for trade isn't a sale -- the shop's own starting Gold must be untouched.");
    }

    [TestMethod]
    public void Drag_TradeShopColumnToShopGrid_RemovesFromTradeWithoutCharging()
    {
        var (_, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, _, shopEntityId, _, tradeShopEntityId) = BuildTradeDragHarness();
        var controller = CreateController([shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        DragPotionCell(controller, tradeShopGridWindow, shopGridWindow);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, tradeShopEntityId, potionItemId, out _));
        Assert.AreEqual(1, CountStacksOfItem(stacks, shopEntityId, potionItemId));
        Assert.AreEqual(1000, componentManager.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>().GetReadonly(shopEntityId).Gold, "Withdrawing an unsold offer isn't a purchase -- the shop's own starting Gold must be untouched.");
    }

    [TestMethod]
    public void Drag_TradePlayerColumnToShopGrid_DirectlySellsAtTheShopsPrice()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, _) = BuildTradeDragHarness();
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        DragPotionCell(controller, tradePlayerGridWindow, shopGridWindow);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, tradePlayerEntityId, potionItemId, out _), "The stack must have left the trade column entirely -- not merely bounced back into it after a successful sale.");
        Assert.AreEqual(1, CountStacksOfItem(stacks, shopEntityId, potionItemId));

        var currencies = componentManager.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>();
        Assert.AreEqual(1009, currencies.GetReadonly(playerEntityId).Gold, "1000 starting Gold plus 9 (10 GoldValue * 0.90 SellMultiplier), paid to the real player, not the trade-offer entity.");
        Assert.AreEqual(0, currencies.GetReadonly(tradePlayerEntityId).Gold, "The trade-offer entity's own Gold must stay untouched -- the sale pays the real player, not it.");
    }

    [TestMethod]
    public void Drag_TradeShopColumnToPlayerInventory_DirectlyBuysAtTheShopsPrice()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, shopEntityId, _, tradeShopEntityId) = BuildTradeDragHarness();
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        DragPotionCell(controller, tradeShopGridWindow, playerGridWindow);

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, tradeShopEntityId, potionItemId, out _), "The stack must have left the trade column entirely -- not merely bounced back into it after a successful purchase.");
        Assert.AreEqual(1, CountStacksOfItem(stacks, playerEntityId, potionItemId));

        // Not the flat 11 (10 GoldValue * 1.10 BuyMultiplier) -- the composed direct-buy's own
        // step 1 has already returned the stack to the real shop's inventory by the time
        // ShopStockPricing prices the purchase (the same "still physically on the shop entity at
        // pricing time" timing an ordinary Shop grid -> Player Inventory drag already has), so the
        // shop's own current stock reads 1, not 0 -- and with preferredStockLevel 0 (see
        // BuildTradeDragHarness's own ShopStockPreferenceComponent setup), any stock at all
        // already reads as overstocked relative to preferred, pricing this purchase cheaper than
        // the flat rate.
        var currencies = componentManager.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>();
        Assert.AreEqual(994, currencies.GetReadonly(playerEntityId).Gold, "1000 starting Gold minus 6 -- see this test's own comment above for why it isn't the flat 11.");
        Assert.AreEqual(0, currencies.GetReadonly(tradeShopEntityId).Gold, "The trade-offer entity's own Gold must stay untouched -- the purchase is paid by the real player.");
    }

    /// <summary>
    /// A shop item the player can't currently afford (right tag, but insufficient Gold) reads
    /// DealableQuantity 0 (greyed out) and refuses a direct buy, exactly as before -- but must
    /// still be draggable into the trade window to stage (InventoryItemStackCell.CanStageInTrade,
    /// tag match only, ignores affordability). Confirmed live requirement: an unaffordable item can
    /// still be offered up for trade (e.g. bartered against other items/Gold), it just can't be
    /// bought outright yet.
    /// </summary>
    [TestMethod]
    public void Drag_UnaffordableShopItem_CanStillBeStagedInTrade_ButNotDirectlyBought()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, shopEntityId, _, tradeShopEntityId) = BuildTradeDragHarness();
        // Gold set to 0 *before* SeedPotion -- SeedPotion's own Update() call recomputes shop
        // eligibility against whatever Gold the player has at that moment, so this must land first.
        componentManager.Merge(playerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 0, credits: 0));
        SeedPotion(shopGridWindow, componentManager, shopEntityId, potionItemId);
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        var shopCell = shopGridWindow.ChildElements.OfType<InventoryItemStackCell>().Single();
        Assert.AreEqual(0, shopCell.DealableQuantity, "Sanity check: 0 Gold can't afford this item, so it must read shop-ineligible/greyed-out.");
        Assert.IsTrue(shopCell.CanStageInTrade, "Sanity check: the item's own tag still matches the shop, so it must remain stageable despite being unaffordable.");

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();

        // A direct buy (Shop grid -> Player Inventory) the player can't afford must still fail --
        // no Gold, no state changed, unaffected by CanStageInTrade.
        DragPotionCell(controller, shopGridWindow, playerGridWindow);
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, shopEntityId, potionItemId, out _), "A direct buy the player can't afford must leave the stack on the shop.");
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, playerEntityId, potionItemId, out _));

        // Staging it into the trade window (Shop grid -> Trade: shop column) must still succeed --
        // no money changes hands yet, so affordability doesn't matter for this gesture.
        DragPotionCell(controller, shopGridWindow, tradeShopGridWindow);
        Assert.IsFalse(InventoryQueries.TryGetStack(stacks, shopEntityId, potionItemId, out _));
        AssertOneStackOf(2, stacks, tradeShopEntityId, potionItemId);
    }

    /// <summary>
    /// Bug repro: a multi-unit stack staged in the trade-shop column priced its own hover
    /// total/cell price as if only 1 unit existed to buy, because InventoryGridContent derived
    /// "the shop's current stock" from the real shop entity alone -- which reads 0 once the whole
    /// stack has physically moved off it into the trade-offer entity (see
    /// ShopDeals.ShopStockOf). Fixed by adding back whatever
    /// the trade-shop column itself currently holds of the same item when computing that stock.
    /// This asserts against ShopItemStackCell.TotalPrice (TradeItemStackCell's own inherited,
    /// SetPrice-populated total) rather than the tooltip's hover rows, since the tooltip's own rows
    /// aren't publicly readable -- both read through the exact same InventoryGridContent.
    /// PriceOf/ShopDeals.ShopStockOf path the bug lived in.
    /// </summary>
    [TestMethod]
    public void TradeShopColumnCell_MultiUnitStack_PricesTheWholeStackNotJustOneUnit()
    {
        var (_, shopGridWindow, _, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, _, shopEntityId, _, tradeShopEntityId) = BuildTradeDragHarness();

        // Bump the trade-shop column's already-staged 1-unit stack (see BuildTradeDragHarness's own
        // doc comment) up to 5, as if the player had staged a whole 5-unit stack pulled from the
        // shop -- the reported repro's own "5 scrolls of torch" scenario.
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        using (var stack = stacks.WriteByDenseIndex(stacks.GetFirstDenseIndex(tradeShopEntityId)))
        {
            stack.Value.Quantity = 5;
        }

        ((InventoryGridContent)tradeShopGridWindow.DropTarget!).Update(new GameTime());

        var cell = (TradeItemStackCell)tradeShopGridWindow.ChildElements.OfType<InventoryItemStackCell>().Single();

        var shop = componentManager.GetPackedPool<Game.Modules.Shops.Components.ShopComponent>().GetReadonly(shopEntityId);
        itemCatalog.TryGet(potionItemId, out var definition);
        // preferredStockLevel 0 (BuildTradeDragHarness's own setup) -- effective stock 5 (nothing
        // left on the real shop, all 5 staged) is what the shop's current stock truly still is.
        var correctTotal = ShopStockPricing.ComputeBulkBuyPrice(currentStock: 5, preferredStockLevel: 0, shop, definition!, quantity: 5);
        var buggedTotal = ShopStockPricing.ComputeBulkBuyPrice(currentStock: 0, preferredStockLevel: 0, shop, definition!, quantity: 1);

        Assert.AreEqual(correctTotal, cell.TotalPrice);
        Assert.AreNotEqual(buggedTotal, correctTotal, "Sanity check the bugged and correct totals actually differ here, or this test wouldn't catch a regression.");
    }

    /// <summary>Every entity's own potionItemId stack count, snapshotted so a disallowed-drag test can assert nothing moved anywhere at all (not even bounced through some other entity along the way).</summary>
    private static Dictionary<int, int> SnapshotStackCounts(MultiComponentPool<InventoryItemStackComponent> stacks, Guid itemDefinitionId, params int[] entityIds) =>
        entityIds.ToDictionary(id => id, id => CountStacksOfItem(stacks, id, itemDefinitionId));

    private static void AssertOneStackOf(int expectedQuantity, MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, Guid itemDefinitionId)
    {
        Assert.AreEqual(1, CountStacksOfItem(stacks, entityId, itemDefinitionId));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, entityId, itemDefinitionId, out var stack));
        Assert.AreEqual(expectedQuantity, stack.Quantity);
    }

    private static int CountStacksOfItem(MultiComponentPool<InventoryItemStackComponent> stacks, int entityId, Guid itemDefinitionId)
    {
        var matches = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(stacks, entityId, matches);
        return matches.Count(stack => stack.ItemDefinitionId == itemDefinitionId);
    }

    private static void AssertNoTradeStackMoved(UiInputController controller, Window fromWindow, Window toWindow, ComponentManager componentManager, Guid potionItemId, int playerEntityId, int shopEntityId, int tradePlayerEntityId, int tradeShopEntityId)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var countsBefore = SnapshotStackCounts(stacks, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId);

        DragPotionCell(controller, fromWindow, toWindow);

        foreach (var (entityId, countBefore) in countsBefore)
        {
            Assert.AreEqual(countBefore, CountStacksOfItem(stacks, entityId, potionItemId), $"Entity {entityId}'s own stack count must be unchanged -- this drag is not one of the allowed combinations.");
        }
    }

    [TestMethod]
    public void Drag_TradePlayerColumnToTradeShopColumn_IsNotAllowed()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeDragHarness();
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        AssertNoTradeStackMoved(controller, tradePlayerGridWindow, tradeShopGridWindow, componentManager, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId);
    }

    [TestMethod]
    public void Drag_TradeShopColumnToTradePlayerColumn_IsNotAllowed()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeDragHarness();
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        AssertNoTradeStackMoved(controller, tradeShopGridWindow, tradePlayerGridWindow, componentManager, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId);
    }

    [TestMethod]
    public void Drag_ShopGridToTradePlayerColumn_IsNotAllowed()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeDragHarness();
        SeedPotion(shopGridWindow, componentManager, shopEntityId, potionItemId);
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        AssertNoTradeStackMoved(controller, shopGridWindow, tradePlayerGridWindow, componentManager, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId);
    }

    [TestMethod]
    public void Drag_PlayerInventoryToTradeShopColumn_IsNotAllowed()
    {
        var (playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow, componentManager, mapViewState, itemCatalog, world, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeDragHarness();
        SeedPotion(playerGridWindow, componentManager, playerEntityId, potionItemId);
        var controller = CreateController([playerGridWindow, shopGridWindow, tradePlayerGridWindow, tradeShopGridWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, itemCatalog: itemCatalog, mapViewState: mapViewState);

        AssertNoTradeStackMoved(controller, playerGridWindow, tradeShopGridWindow, componentManager, potionItemId, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId);
    }

    /// <summary>
    /// Four CurrencyRowContent windows -- real player, real shop, and the trade window's own two
    /// reserved trade-offer entities -- for exercising UiInputController.ResolveTradeAwareCurrencyDrag.
    /// Unlike BuildTradeDragHarness, every entity starts with its own Gold already set by each test
    /// (no shared default), since a currency drag always moves the *whole* balance
    /// (CurrencyActions.TryTransfer's own 3-arg overload) and different tests want different
    /// starting amounts on different sides.
    /// </summary>
    private static (Window PlayerCurrencyWindow, Window ShopCurrencyWindow, Window TradePlayerCurrencyWindow, Window TradeShopCurrencyWindow, ComponentManager ComponentManager, MapViewState MapViewState, IPlayerQuery World, int PlayerEntityId, int ShopEntityId, int TradePlayerEntityId, int TradeShopEntityId) BuildTradeCurrencyDragHarness()
    {
        const int playerEntityId = 1;
        const int shopEntityId = 2;
        const int tradePlayerEntityId = 3;
        const int tradeShopEntityId = 4;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));

        componentManager.Merge(shopEntityId, new Game.Modules.Shops.Components.ShopComponent(acceptedItems: null, buyMultiplier: 1.10f, sellMultiplier: 0.90f));
        componentManager.Merge(playerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 0, credits: 0));
        componentManager.Merge(shopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 0, credits: 0));
        componentManager.Merge(tradePlayerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 0, credits: 0));
        componentManager.Merge(tradeShopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 0, credits: 0));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<CurrencyElement>(() => new CurrencyElement(TestElementServices.For(windowService, fontService), spriteSheetService));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: playerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());
        var mapViewState = new MapViewState { OpenShopEntityId = shopEntityId, ReservedEntityIds = new ReservedEntityIds(tradePlayerEntityId, tradeShopEntityId) };

        Window BuildCurrencyWindow(int entityId, Vector2 position)
        {
            var content = new CurrencyRowContent(entityId, TestInventoryServices.Over(componentManager, new ItemCatalog(), world, new EventBus()), world, contextMenuController, windowService, static () => null, new MapViewState());
            var window = windowService.CreateElement<Window>(null, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { RelativePosition = position, Size = new Vector2(100, CurrencyRowContent.Height), DisplayMode = ElementDisplayMode.Fixed },
            });
            window.ContentPadding = Vector2.Zero;
            window.SetContent(content);
            window.Initialize();
            return window;
        }

        var playerWindow = BuildCurrencyWindow(playerEntityId, new Vector2(0, 0));
        var shopWindow = BuildCurrencyWindow(shopEntityId, new Vector2(500, 0));
        var tradePlayerWindow = BuildCurrencyWindow(tradePlayerEntityId, new Vector2(1000, 0));
        var tradeShopWindow = BuildCurrencyWindow(tradeShopEntityId, new Vector2(1500, 0));

        return (playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow, componentManager, mapViewState, world, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId);
    }

    /// <summary>Drags fromWindow's own Gold CurrencyElement onto toWindow's content area, mirroring the press/drag/release sequence every other content-drag test in this file already uses.</summary>
    private static void DragGoldElement(UiInputController controller, Window fromWindow, Window toWindow)
    {
        var goldElement = fromWindow.ChildElements.OfType<CurrencyElement>().Single(e => e.Type == CurrencyType.Gold);
        var pressPoint = goldElement.Rectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        var dropPoint = toWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));
    }

    private static int ReadGold(ComponentManager componentManager, int entityId) =>
        componentManager.GetPackedPool<Game.Modules.Currency.Components.CurrencyComponent>().GetReadonly(entityId).Gold;

    [TestMethod]
    public void Drag_PlayerGoldToTradePlayerColumn_StagesTheWholeBalance()
    {
        var (playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow, componentManager, mapViewState, world, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeCurrencyDragHarness();
        componentManager.Merge(playerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 100, credits: 0));
        var controller = CreateController([playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, mapViewState: mapViewState);

        DragGoldElement(controller, playerWindow, tradePlayerWindow);

        Assert.AreEqual(0, ReadGold(componentManager, playerEntityId));
        Assert.AreEqual(100, ReadGold(componentManager, tradePlayerEntityId));
    }

    [TestMethod]
    public void Drag_TradePlayerColumnGoldToPlayer_UnstagesTheWholeBalance()
    {
        var (playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow, componentManager, mapViewState, world, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeCurrencyDragHarness();
        componentManager.Merge(playerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 100, credits: 0));
        componentManager.Merge(tradePlayerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 50, credits: 0));
        var controller = CreateController([playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, mapViewState: mapViewState);

        DragGoldElement(controller, tradePlayerWindow, playerWindow);

        Assert.AreEqual(0, ReadGold(componentManager, tradePlayerEntityId));
        Assert.AreEqual(150, ReadGold(componentManager, playerEntityId));
    }

    [TestMethod]
    public void Drag_TradeShopColumnGoldToShop_UnstagesTheWholeBalance()
    {
        var (playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow, componentManager, mapViewState, world, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeCurrencyDragHarness();
        componentManager.Merge(shopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 1000, credits: 0));
        componentManager.Merge(tradeShopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 50, credits: 0));
        var controller = CreateController([playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, mapViewState: mapViewState);

        DragGoldElement(controller, tradeShopWindow, shopWindow);

        Assert.AreEqual(0, ReadGold(componentManager, tradeShopEntityId));
        Assert.AreEqual(1050, ReadGold(componentManager, shopEntityId));
    }

    [TestMethod]
    public void Drag_TradePlayerColumnGoldToTradeShopColumn_IsNotAllowed()
    {
        var (playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow, componentManager, mapViewState, world, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeCurrencyDragHarness();
        componentManager.Merge(tradePlayerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 50, credits: 0));
        var controller = CreateController([playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, mapViewState: mapViewState);

        DragGoldElement(controller, tradePlayerWindow, tradeShopWindow);

        Assert.AreEqual(50, ReadGold(componentManager, tradePlayerEntityId), "Not one of the allowed combinations -- nothing must move.");
        Assert.AreEqual(0, ReadGold(componentManager, tradeShopEntityId));
    }

    [TestMethod]
    public void Drag_PlayerGoldToTradeShopColumn_IsNotAllowed()
    {
        var (playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow, componentManager, mapViewState, world, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeCurrencyDragHarness();
        componentManager.Merge(playerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 100, credits: 0));
        var controller = CreateController([playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, mapViewState: mapViewState);

        DragGoldElement(controller, playerWindow, tradeShopWindow);

        Assert.AreEqual(100, ReadGold(componentManager, playerEntityId), "Not one of the allowed combinations -- nothing must move.");
        Assert.AreEqual(0, ReadGold(componentManager, tradeShopEntityId));
    }

    [TestMethod]
    public void Drag_ShopGoldToTradeShopColumn_StagesTheWholeBalance()
    {
        var (playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow, componentManager, mapViewState, world, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeCurrencyDragHarness();
        componentManager.Merge(shopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 1000, credits: 0));
        var controller = CreateController([playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, mapViewState: mapViewState);

        DragGoldElement(controller, shopWindow, tradeShopWindow);

        Assert.AreEqual(0, ReadGold(componentManager, shopEntityId));
        Assert.AreEqual(1000, ReadGold(componentManager, tradeShopEntityId));
    }

    /// <summary>Dragging the player's own Gold straight onto the shop's currency row announces a deal giving Gold for nothing, as the currency row's Give does.</summary>
    [TestMethod]
    public void Drag_PlayerGoldDirectlyToShop_AnnouncesAGiftDeal()
    {
        var (playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow, componentManager, mapViewState, world, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeCurrencyDragHarness();
        componentManager.Merge(playerEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 75, credits: 0));
        var eventBus = new EventBus();
        ShopDealCompletedEvent? published = null;
        eventBus.Subscribe<ShopDealCompletedEvent>(e => published = e);
        var controller = CreateController([playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, mapViewState: mapViewState, eventBus: eventBus);

        DragGoldElement(controller, playerWindow, shopWindow);

        Assert.AreEqual(0, ReadGold(componentManager, playerEntityId));
        Assert.AreEqual(75, ReadGold(componentManager, shopEntityId));
        Assert.IsNotNull(published);
        Assert.AreEqual(playerEntityId, published!.Value.PlayerEntityId);
        Assert.AreEqual(shopEntityId, published.Value.ShopEntityId);
        Assert.AreEqual(75, published.Value.PlayerOfferGold);
    }

    /// <summary>
    /// A shop's own Gold must still never be directly Takeable by the player -- ItemPickupRule.AllowsDragStart
    /// now lets a shop-origin currency drag start at all (see its own doc comment), purely so it can
    /// reach the trade-shop column, but dropping it anywhere else (here, straight onto the player's
    /// own currency row, bypassing the trade window entirely) must still fail with no state changed.
    /// </summary>
    [TestMethod]
    public void Drag_ShopGoldDirectlyToPlayer_IsStillNotAllowed()
    {
        var (playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow, componentManager, mapViewState, world, playerEntityId, shopEntityId, tradePlayerEntityId, tradeShopEntityId) = BuildTradeCurrencyDragHarness();
        componentManager.Merge(shopEntityId, new Game.Modules.Currency.Components.CurrencyComponent(gold: 1000, credits: 0));
        var controller = CreateController([playerWindow, shopWindow, tradePlayerWindow, tradeShopWindow], [], [], [], LargeScreenSize, componentManager: componentManager, playerQuery: world, mapViewState: mapViewState);

        DragGoldElement(controller, shopWindow, playerWindow);

        Assert.AreEqual(1000, ReadGold(componentManager, shopEntityId), "A direct Take must never succeed, regardless of ItemPickupRule.AllowsDragStart now letting the drag itself start.");
        Assert.AreEqual(0, ReadGold(componentManager, playerEntityId));
    }

    /// <summary>
    /// Same transfer as Drag_FromInventoryCellToAnotherEntitysGrid_TransfersTheStack, but the
    /// destination is a real InventoryManagementWindow (TabbedContent -> per-tab body window ->
    /// InventoryTabContent -> its own nested grid window) instead of a bare Window hosting
    /// InventoryGridContent directly -- reproducing the actual player-inventory structure, in case
    /// FindDropTargetEntityId's ParentElement walk behaves differently against that deeper nesting.
    /// </summary>
    [TestMethod]
    public void Drag_FromNonPlayerEntitysGridToRealInventoryManagementWindow_TransfersTheStack()
    {
        const int sourceEntityId = 2;
        const int destinationEntityId = 1;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));

        var itemId = Guid.NewGuid();
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(itemId, "Test Item", null, "t", Color.White, Tags: [], Effects: []));
        InventoryActions.AddItem(componentManager, sourceEntityId, itemId, quantity: 1);

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<GridControl>(() => new GridControl(TestElementServices.For(windowService, fontService)));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));
        windowService.RegisterFactory<CurrencyElement>(() => new CurrencyElement(TestElementServices.For(windowService, fontService), spriteSheetService));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)));
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());
        var mapViewState = new MapViewState();

        windowService.RegisterFactory<InventoryManagementWindow>(() => new InventoryManagementWindow(TestElementServices.For(windowService, fontService), TestInventoryServices.Over(componentManager, itemCatalog, world, new EventBus()), world, contextMenuController, mapViewState));

        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var sourceGridWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(200, 200), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, CanUserFocus = false },
        });
        sourceGridWindow.SetContent(new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world), windowService, contextMenuController, sourceEntityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, mapViewState, static (_, _) => { }, static _ => { }));
        sourceGridWindow.Initialize();
        var cell = sourceGridWindow.ChildElements.OfType<InventoryItemStackCell>().Single();

        var destinationWindow = windowService.CreateElement<InventoryManagementWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(500, 0), Size = new Vector2(300, 300), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, CanUserFocus = false },
        });
        destinationWindow.Configure(destinationEntityId, static () => null, static (_, _) => { }, static _ => { });
        destinationWindow.Initialize();

        var controller = CreateController([], [], [sourceGridWindow, destinationWindow], [], LargeScreenSize, componentManager: componentManager, playerQuery: null);

        var pressPoint = cell.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        var dropPoint = destinationWindow.ContentRectangle.Center;
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(0, stacks.CountForEntity(sourceEntityId));
        Assert.IsTrue(InventoryQueries.TryGetStack(stacks, destinationEntityId, itemId, out _));
    }

    /// <summary>Actions must be draggable between hotbar slots the same way items already are -- mirrors Drag_FromABoundHotbarSlotToADifferentSlot_MovesTheBinding for the action-bound-slot source instead of an item one.</summary>
    [TestMethod]
    public void Drag_FromABoundActionHotbarSlotToADifferentSlot_MovesTheBinding()
    {
        var (hotbarWindow, hotbar, componentManager, actionId) = BuildActionDragAndDropHarness();
        hotbar.BindAction(HotkeySlot.Base1, actionId);
        var controller = CreateController([], [hotbarWindow], [], [], LargeScreenSize);

        // Base is vertically centered against Expansion's current height, not flush at the top --
        // the window's own vertical center always falls inside Base1's row.
        var baseRowY = (int)hotbarWindow.ContentAbsolutePosition.Y + (int)(hotbar.Size.Y / 2f);
        var pressPoint = new Point((int)hotbarWindow.ContentAbsolutePosition.X + 1, baseRowY);
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        // Far enough along the hotbar's own width to land in a different slot -- exact slot
        // doesn't matter, only that it's not Base1.
        var dropPoint = new Point((int)hotbarWindow.ContentAbsolutePosition.X + (int)(hotbar.Size.X - HotbarContent.SlotSize.X / 2f), (int)hotbarWindow.ContentAbsolutePosition.Y + 1);
        controller.Update(NoKeys, MouseAt(dropPoint.X, dropPoint.Y, ButtonState.Released));

        Assert.IsFalse(ActionHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ActionHotkeyBindingComponent>(), 1, HotkeySlot.Base1, out _), "The origin slot must no longer be bound once the action has moved elsewhere.");
        var dropSlot = SlotAt(hotbar, dropPoint)!.Value;
        Assert.IsTrue(ActionHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ActionHotkeyBindingComponent>(), 1, dropSlot, out var boundActionId));
        Assert.AreEqual(actionId, boundActionId);
    }

    [TestMethod]
    public void Drag_FromABoundActionHotbarSlotToAwayFromTheHotbar_UnbindsIt()
    {
        var (hotbarWindow, hotbar, componentManager, actionId) = BuildActionDragAndDropHarness();
        hotbar.BindAction(HotkeySlot.Base1, actionId);
        var controller = CreateController([], [hotbarWindow], [], [], LargeScreenSize);

        var pressPoint = new Point((int)hotbarWindow.ContentAbsolutePosition.X + 1, (int)hotbarWindow.ContentAbsolutePosition.Y + (int)(hotbar.Size.Y / 2f));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(pressPoint.X, pressPoint.Y, ButtonState.Pressed));

        controller.Update(NoKeys, MouseAt(1000, 1000, ButtonState.Released));

        Assert.IsFalse(ActionHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ActionHotkeyBindingComponent>(), 1, HotkeySlot.Base1, out _));
    }

    /// <summary>Hotbar-only counterpart to BuildDragAndDropHarness -- no InventoryItemStackCell needed, but the hotbar's own ActionCatalog needs a real registered action to bind/drag.</summary>
    private static (Window HotbarWindow, HotbarContent Hotbar, ComponentManager ComponentManager, Guid ActionId) BuildActionDragAndDropHarness()
    {
        const int playerEntityId = 1;

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: playerEntityId);
        var actionId = Guid.NewGuid();
        var actionCatalog = new ActionCatalog();
        actionCatalog.Register(new ActionDefinition(actionId, "Test Action", null, "t", Color.White, [], Effects: [Effect.None],
            Activator: new DirectAction(new TargetingSpec(TargetShape.SingleTarget, MaximumRange: 1), new ActionTiming(ActionTimingCategory.Immediate, ActionLockFrames: 30, CooldownFrames: null))));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);

        var hotbar = new HotbarContent(
            world, new MapViewState(), new HotkeyBindingView(componentManager), new InventoryView(componentManager, new ItemCatalog(), world), TestActionStateViews.Over(componentManager, actionCatalog), new HotkeyBindingCommands(componentManager, new ItemCatalog(), new EventBus(), TestActionStateViews.EntityActions(componentManager, actionCatalog)), new ItemCatalog(),
            fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), new Vector2(1920, 1080), simulationClock: new SimulationClock(), menuCommands: new MenuCommandCatalog());
        var hotbarWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(500, 0), Size = hotbar.Size, DisplayMode = ElementDisplayMode.Fixed },
        });
        hotbarWindow.SetContent(hotbar);
        hotbarWindow.Initialize();

        return (hotbarWindow, hotbar, componentManager, actionId);
    }
}