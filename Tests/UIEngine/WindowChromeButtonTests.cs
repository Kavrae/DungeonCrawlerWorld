using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.UIEngine;

/// <summary>
/// Confirms the standard title-button layout: minimize/restore (whichever currently applies)
/// to the left, close to the right, both grouped on the title bar's right side -- and that
/// minimize/restore is a single toggling button, not two buttons that could both show at once.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class WindowChromeButtonTests
{
    private static ElementPoolService CreateWindowService() => TestElementPoolServiceFactory.Create(TestFonts.Shared);

    private static Window CreateWindowWithCloseAndMinimize(ElementPoolService windowService)
    {
        var window = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            // A non-trivial TitleText matters here: minimizing shrinks the title bar to fit
            // just its text, and an empty title would shrink it down to less than a single
            // button's own width -- a separate edge case this test isn't about.
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "Test Window", CanUserClose = true, CanUserMinimize = true },
        });
        window.Initialize();
        return window;
    }

    [TestMethod]
    public void Initialize_CloseAndMinimize_CreatesExactlyOneButtonEach()
    {
        var window = CreateWindowWithCloseAndMinimize(CreateWindowService());

        // One minimize/restore toggle button plus one close button -- never two separate
        // minimize and restore buttons visible at once.
        Assert.HasCount(2, window.TitleButtons);
    }

    [TestMethod]
    public void Initialize_CloseAndMinimize_MinimizeRestoreIsLeftOfClose()
    {
        var window = CreateWindowWithCloseAndMinimize(CreateWindowService());

        // Close is attached first (see Window.Initialize), so it lands rightmost per
        // AddTitleButton's right-to-left insertion order; minimize/restore lands to its left.
        var closeButton = window.TitleButtons[0];
        var minimizeRestoreButton = window.TitleButtons[1];
        Assert.IsLessThan(closeButton.RelativePosition.X, minimizeRestoreButton.RelativePosition.X);
    }

    [TestMethod]
    public void Initialize_OnlyMinimize_NoCloseButton_MinimizeRestoreStillOnRightSide()
    {
        var windowService = CreateWindowService();
        var window = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, CanUserMinimize = true },
        });
        window.Initialize();

        Assert.HasCount(1, window.TitleButtons);
        // Right-aligned per AddTitleButton's "first item" branch.
        Assert.AreEqual(window.HeaderSize.X - window.TitleButtons[0].CurrentSize.X - 3, window.TitleButtons[0].RelativePosition.X);
    }

    [TestMethod]
    public void TitleButtonText_CentresItsOwnInk()
    {
        var window = CreateWindowWithCloseAndMinimize(CreateWindowService());

        var closeLabel = window.TitleButtons[0].ChildElements.OfType<Label>().Single();
        Assert.AreEqual(LabelVerticalCentering.TextInk, closeLabel.VerticalCentering);
    }

    [TestMethod]
    public void RestoredWindow_MinimizeRestoreButton_StartsAsMinimizeGlyph()
    {
        var window = CreateWindowWithCloseAndMinimize(CreateWindowService());

        var minimizeRestoreButton = window.TitleButtons[1];
        Assert.AreEqual("—", ButtonContent.GlyphOf(minimizeRestoreButton));
    }

    /// <summary>
    /// Regression test: minimize and restore used to be two separately-attached buttons, both
    /// always present regardless of the window's current display mode -- a restored window
    /// showed a (non-functional-looking, since minimize was already the valid action) restore
    /// button alongside minimize, and vice versa once minimized. Now there is exactly one
    /// button whose action and glyph match whichever of the two is currently valid.
    /// </summary>
    [TestMethod]
    public void ClickingMinimizeRestoreButton_TogglesWindowDisplayModeAndGlyph()
    {
        var window = CreateWindowWithCloseAndMinimize(CreateWindowService());
        var minimizeRestoreButton = window.TitleButtons[1];

        // Re-queried before each click rather than captured once: minimizing shrinks the
        // title bar to fit just its text, which legitimately moves the button on screen.
        window.HandleClick(minimizeRestoreButton.Rectangle.Center);

        Assert.AreEqual(ElementDisplayMode.Minimized, window.DisplayMode);
        Assert.AreEqual("O", ButtonContent.GlyphOf(minimizeRestoreButton));
        Assert.HasCount(2, window.TitleButtons);

        window.HandleClick(minimizeRestoreButton.Rectangle.Center);

        Assert.AreEqual(ElementDisplayMode.Fixed, window.DisplayMode);
        Assert.AreEqual("—", ButtonContent.GlyphOf(minimizeRestoreButton));
    }

    /// <summary>
    /// Regression test: a title button's cached relative position used to only ever be
    /// computed once, when it was attached (against the window's full static-mode title
    /// width). Minimizing shrinks the title bar down to fit just its text, so without
    /// re-tiling buttons against the new width, the restore button would drift outside the
    /// now-much-narrower title bar -- clickable nowhere on screen, exactly when it's needed
    /// to get the window back.
    /// </summary>
    [TestMethod]
    public void MinimizedWindow_TitleButtonPosition_StaysWithinShrunkTitleBar()
    {
        var window = CreateWindowWithCloseAndMinimize(CreateWindowService());
        var minimizeRestoreButton = window.TitleButtons[1];

        window.SetDisplayMode(ElementDisplayMode.Minimized);

        Assert.IsTrue(window.HeaderRectangle.Contains(minimizeRestoreButton.Rectangle.Center));
    }

    /// <summary>
    /// Regression test: RecalculateMinimizedWindowSize used to size the minimized title bar
    /// to fit only the title text, with no allowance for the title buttons sitting on top of
    /// it. A short title could shrink the title bar narrower than the close + minimize/
    /// restore buttons' combined width, and RepositionTitleButtons (which only knows about
    /// _title.Size.X, not text width) would then tile them overlapping each other -- visually
    /// reading as a stray artifact between the two buttons.
    /// </summary>
    [TestMethod]
    public void MinimizedWindow_ShortTitle_ButtonsDoNotOverlap()
    {
        var windowService = CreateWindowService();
        var window = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            // A single-character title is short enough that, pre-fix, the minimized title bar
            // would be narrower than the two buttons combined.
            Chrome = new ElementChromeOptions { ShowTitle = true, TitleText = "X", CanUserClose = true, CanUserMinimize = true },
        });
        window.Initialize();

        window.SetDisplayMode(ElementDisplayMode.Minimized);

        var closeButton = window.TitleButtons[0];
        var minimizeRestoreButton = window.TitleButtons[1];
        Assert.IsFalse(closeButton.Rectangle.Intersects(minimizeRestoreButton.Rectangle));
    }

    private static Window CreateWindowWithBorder(ElementPoolService windowService, bool showBorder, Vector2? borderSize)
    {
        var window = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(200, 100), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions
            {
                ShowTitle = true,
                TitleText = "Test Window",
                CanUserClose = true,
                CanUserMinimize = true,
                ShowBorder = showBorder,
                BorderSize = borderSize,
            },
        });
        window.Initialize();
        return window;
    }

    private static void AssertTitleButtonsCentredInTitleBar(Window window)
    {
        var headerTop = window.HeaderAbsolutePosition.Y;
        var headerBottom = headerTop + window.HeaderSize.Y;
        var headerLeft = window.HeaderAbsolutePosition.X;
        var headerRight = headerLeft + window.HeaderSize.X;

        foreach (var button in window.TitleButtons)
        {
            var buttonTop = button.AbsolutePosition.Y;
            var buttonBottom = buttonTop + button.CurrentSize.Y;
            var spaceAbove = buttonTop - headerTop;
            var spaceBelow = headerBottom - buttonBottom;

            Assert.IsLessThanOrEqualTo(1f, System.MathF.Abs(spaceAbove - spaceBelow));
            Assert.AreEqual(System.MathF.Floor(buttonTop), buttonTop);
            Assert.IsGreaterThanOrEqualTo(headerTop, buttonTop);
            Assert.IsLessThanOrEqualTo(headerBottom, buttonBottom);
            Assert.IsGreaterThanOrEqualTo(headerLeft, button.AbsolutePosition.X);
            Assert.IsLessThanOrEqualTo(headerRight, button.AbsolutePosition.X + button.CurrentSize.X);
        }
    }

    [TestMethod]
    [DataRow(false, 0f)]
    [DataRow(true, -1f)]
    [DataRow(true, 7f)]
    public void TitleButtons_HaveEqualSpaceAboveAndBelow_ThroughMoveResizeMinimizeAndRestore(bool showBorder, float borderThickness)
    {
        var borderSize = borderThickness < 0f ? (Vector2?)null : new Vector2(borderThickness);
        var window = CreateWindowWithBorder(CreateWindowService(), showBorder, borderSize);

        AssertTitleButtonsCentredInTitleBar(window);

        window.SetRelativePosition(new Vector2(37, 53));
        AssertTitleButtonsCentredInTitleBar(window);

        window.SetSize(new Vector2(260, 140));
        AssertTitleButtonsCentredInTitleBar(window);

        window.SetDisplayMode(ElementDisplayMode.Minimized);
        AssertTitleButtonsCentredInTitleBar(window);

        window.SetDisplayMode(ElementDisplayMode.Fixed);
        AssertTitleButtonsCentredInTitleBar(window);
    }

    [TestMethod]
    [DataRow(false, 0f)]
    [DataRow(true, -1f)]
    [DataRow(true, 7f)]
    public void MinimizedTitleBar_IsAsTallAsTheOpenOne(bool showBorder, float borderThickness)
    {
        var borderSize = borderThickness < 0f ? (Vector2?)null : new Vector2(borderThickness);
        var window = CreateWindowWithBorder(CreateWindowService(), showBorder, borderSize);
        var openHeaderHeight = window.HeaderSize.Y;
        var openHeaderTop = window.HeaderAbsolutePosition.Y;

        window.SetDisplayMode(ElementDisplayMode.Minimized);

        Assert.AreEqual(openHeaderHeight, window.HeaderSize.Y);
        Assert.AreEqual(openHeaderTop, window.HeaderAbsolutePosition.Y);
        Assert.AreEqual(window.HeaderAbsolutePosition.Y + window.HeaderSize.Y + (window.HeaderAbsolutePosition.Y - window.AbsolutePosition.Y), window.AbsolutePosition.Y + window.CurrentSize.Y);
    }

    [TestMethod]
    public void ThickBorder_ClickOnTitleButtonCentre_PressesIt()
    {
        var window = CreateWindowWithBorder(CreateWindowService(), showBorder: true, borderSize: new Vector2(7f));
        var minimizeRestoreButton = window.TitleButtons[1];

        window.HandleClick(minimizeRestoreButton.Rectangle.Center);

        Assert.AreEqual(ElementDisplayMode.Minimized, window.DisplayMode);
    }

    /// <summary>
    /// Regression test: WindowService pools and reuses Window instances (CloseWindow pushes
    /// back to the pool instead of destroying), and WindowMinimizeRestoreBehavior.Attach used
    /// to subscribe to window.DisplayModeChanged with an anonymous lambda that never detached --
    /// each reuse cycle added another stale subscription pinning a discarded button. If that
    /// leak were still present, toggling display mode on the reused window would update the
    /// old, orphaned button too (harmless here since nothing reads it) but more importantly the
    /// old handler closing over a disposed-of button would still be invoked; asserting the
    /// current button's glyph stays correct after several close/reopen cycles confirms the
    /// fix is wired (no stale handler throwing or corrupting shared state).
    /// </summary>
    [TestMethod]
    public void PooledWindowReuse_MinimizeRestoreSubscription_DoesNotAccumulate()
    {
        var windowService = CreateWindowService();

        for (var cycle = 0; cycle < 3; cycle++)
        {
            var window = CreateWindowWithCloseAndMinimize(windowService);
            var minimizeRestoreButton = window.TitleButtons[1];

            window.SetDisplayMode(ElementDisplayMode.Minimized);
            Assert.AreEqual("O", ButtonContent.GlyphOf(minimizeRestoreButton));

            window.Close();
        }

        var finalWindow = CreateWindowWithCloseAndMinimize(windowService);
        var finalButton = finalWindow.TitleButtons[1];

        finalWindow.SetDisplayMode(ElementDisplayMode.Minimized);

        Assert.AreEqual("O", ButtonContent.GlyphOf(finalButton));
    }
}