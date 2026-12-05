using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Tests.UIEngine;

/// <summary>Recording an element's placement and putting it back (ElementPlacement), and placing it for a while (TemporaryPlacement).</summary>
[TestClass]
[DoNotParallelize]
public sealed class ElementPlacementTests
{
    private static readonly KeyboardState NoKeys = new();
    private static readonly Vector2 ScreenSize = new(1600, 900);

    private static ElementPoolService CreatePool() => TestElementPoolServiceFactory.Create(TestFonts.Shared);

    private static Window CreateRoot(ElementPoolService pool, Vector2 position, Vector2 size, Vector2? minimumSize = null, Vector2? maximumSize = null)
    {
        var window = pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, MinimumSize = minimumSize, MaximumSize = maximumSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowTitle = true, ShowTitleWhenMinimized = true, TitleText = "Placed", ShowBorder = true, CanUserMove = true, CanUserResize = true },
        });
        window.Initialize();
        return window;
    }

    private static MouseState MouseAt(Point position, ButtonState leftButton) =>
        new(position.X, position.Y, 0, leftButton, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    private static void Drag(UiInputController controller, Point from, Point to)
    {
        controller.Update(NoKeys, MouseAt(from, ButtonState.Released));
        controller.Update(NoKeys, MouseAt(from, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(to, ButtonState.Pressed));
        controller.Update(NoKeys, MouseAt(to, ButtonState.Released));
    }

    private static UiInputController ControllerOver(Window window)
    {
        var layers = new UiLayerStack();
        layers.Add(UiLayer.Base, window);
        return new UiInputController(layers, ScreenSize, new PointerState(), [], []);
    }

    [TestMethod]
    public void CaptureAndRestore_RoundTripsEveryField()
    {
        var pool = CreatePool();
        var window = CreateRoot(pool, new Vector2(100, 120), new Vector2(300, 200), minimumSize: new Vector2(250, 150), maximumSize: new Vector2(800, 600));
        window.CanUserResize = false;
        var captured = window.CapturePlacement();

        window.SetMinimumSize(Vector2.Zero);
        window.SetMaximumSize(new Vector2(400, 400));
        window.SetBounds(new Vector2(10, 10), new Vector2(120, 90));
        window.CanUserMove = false;
        window.CanUserResize = true;
        window.RestorePlacement(captured);

        Assert.AreEqual(captured, window.CapturePlacement());
        Assert.AreEqual(new Vector2(100, 120), window.RelativePosition);
        Assert.AreEqual(new Vector2(300, 200), window.CurrentSize);
        Assert.IsTrue(window.CanUserMove);
        Assert.IsFalse(window.CanUserResize);
    }

    [TestMethod]
    public void AMinimizedWindow_WithNoAuthoredMaximum_IsRestoredMinimized_AndStillRestoresToItsSize()
    {
        var pool = CreatePool();
        var window = CreateRoot(pool, new Vector2(50, 60), new Vector2(300, 200));
        window.SetDisplayMode(ElementDisplayMode.Minimized);
        var captured = window.CapturePlacement();
        Assert.IsNull(captured.AuthoredMaximumSize);

        using (window.PlaceTemporarily(new Vector2(400, 400), new Vector2(200, 100), locksUserPlacement: false))
        {
            Assert.AreEqual(ElementDisplayMode.Fixed, window.DisplayMode);
        }

        Assert.AreEqual(captured, window.CapturePlacement());
        Assert.AreEqual(ElementDisplayMode.Minimized, window.DisplayMode);
        window.ToggleMinimized();
        Assert.AreEqual(new Vector2(300, 200), window.CurrentSize);
    }

    [TestMethod]
    public void ATemporaryPlacement_GoesBelowTheMinimum_AndRestoresIt()
    {
        var pool = CreatePool();
        var window = CreateRoot(pool, new Vector2(100, 100), new Vector2(600, 450), minimumSize: new Vector2(600, 450));

        var placement = window.PlaceTemporarily(new Vector2(20, 30), new Vector2(600, 230), locksUserPlacement: true);
        Assert.AreEqual(new Vector2(600, 230), window.CurrentSize);
        Assert.AreEqual(new Vector2(20, 30), window.RelativePosition);

        placement.Dispose();
        Assert.AreEqual(new Vector2(600, 450), window.MinimumSize);
        Assert.AreEqual(new Vector2(600, 450), window.CurrentSize);
        Assert.AreEqual(new Vector2(100, 100), window.RelativePosition);
    }

    [TestMethod]
    public void MoveAndResize_AreRefusedWhileLocked_AndAllowedAfter()
    {
        var pool = CreatePool();
        var window = CreateRoot(pool, new Vector2(100, 100), new Vector2(300, 200));
        var controller = ControllerOver(window);
        var placement = window.PlaceTemporarily(new Vector2(200, 200), new Vector2(300, 150), locksUserPlacement: true);

        Drag(controller, window.HeaderRectangle.Center, window.HeaderRectangle.Center + new Point(80, 40));
        Assert.AreEqual(new Vector2(200, 200), window.RelativePosition);
        var corner = new Point(window.Rectangle.Right - 2, window.Rectangle.Bottom - 2);
        Drag(controller, corner, corner + new Point(60, 60));
        Assert.AreEqual(new Vector2(300, 150), window.CurrentSize);

        placement.Dispose();
        Drag(controller, window.HeaderRectangle.Center, window.HeaderRectangle.Center + new Point(80, 40));
        Assert.AreEqual(new Vector2(180, 140), window.RelativePosition);
    }

    [TestMethod]
    public void MoveTo_ThenDispose_RestoresTheOriginal_NotTheIntermediate()
    {
        var pool = CreatePool();
        var window = CreateRoot(pool, new Vector2(100, 100), new Vector2(300, 200));

        var placement = window.PlaceTemporarily(new Vector2(10, 10), new Vector2(200, 100), locksUserPlacement: true);
        placement.MoveTo(new Vector2(500, 500), new Vector2(250, 120));
        Assert.AreEqual(new Vector2(500, 500), window.RelativePosition);
        Assert.AreEqual(new Vector2(250, 120), window.CurrentSize);

        placement.Dispose();
        Assert.AreEqual(new Vector2(100, 100), window.RelativePosition);
        Assert.AreEqual(new Vector2(300, 200), window.CurrentSize);
        Assert.IsTrue(window.CanUserMove);
        Assert.IsTrue(window.CanUserResize);
    }

    [TestMethod]
    public void EachChange_FiresMovedAndResizedOnce_AndAScrollingParentsRangeFollows()
    {
        var pool = CreatePool();
        var parent = pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 300), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { CanUserScrollVertical = true },
        });
        parent.Initialize();
        var child = pool.CreateElement<Window>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, 0), Size = new Vector2(100, 100), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.AddChild(child);
        Assert.AreEqual(0f, parent.MaxScrollOffset.Y);

        var moves = 0;
        var resizes = 0;
        child.Moved += _ => moves++;
        child.Resized += _ => resizes++;

        var placement = child.PlaceTemporarily(new Vector2(0, 500), new Vector2(100, 150), locksUserPlacement: false);
        Assert.AreEqual(1, moves);
        Assert.AreEqual(1, resizes);
        Assert.IsGreaterThan(0f, parent.MaxScrollOffset.Y);

        placement.Dispose();
        Assert.AreEqual(2, moves);
        Assert.AreEqual(2, resizes);
        Assert.AreEqual(0f, parent.MaxScrollOffset.Y);
    }

    [TestMethod]
    public void ASecondTemporaryPlacement_OnTheSameElement_Throws()
    {
        var pool = CreatePool();
        var window = CreateRoot(pool, new Vector2(100, 100), new Vector2(300, 200));
        using var first = window.PlaceTemporarily(new Vector2(0, 0), new Vector2(200, 100), locksUserPlacement: true);

        Assert.ThrowsExactly<InvalidOperationException>(() => window.PlaceTemporarily(new Vector2(10, 10), new Vector2(200, 100), locksUserPlacement: true));
    }

    [TestMethod]
    public void ClosingTheElement_EndsTheHandle_AndDisposeWritesNothing()
    {
        var pool = CreatePool();
        var window = CreateRoot(pool, new Vector2(100, 100), new Vector2(300, 200));
        var placement = window.PlaceTemporarily(new Vector2(0, 0), new Vector2(200, 100), locksUserPlacement: true);

        window.Close();
        Assert.IsFalse(placement.IsActive);
        var reused = CreateRoot(pool, new Vector2(700, 300), new Vector2(150, 150));

        placement.Dispose();
        Assert.AreEqual(new Vector2(700, 300), reused.RelativePosition);
        Assert.AreEqual(new Vector2(150, 150), reused.CurrentSize);
        using var placedAgain = reused.PlaceTemporarily(new Vector2(0, 0), new Vector2(100, 100), locksUserPlacement: true);
    }

    [TestMethod]
    public void AChildClosedWithItsParent_EndsItsHandleToo()
    {
        var pool = CreatePool();
        var parent = CreateRoot(pool, new Vector2(0, 0), new Vector2(500, 500));
        var child = pool.CreateElement<Window>(parent, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(100, 100), DisplayMode = ElementDisplayMode.Fixed },
        });
        parent.AddChild(child);
        var placement = child.PlaceTemporarily(new Vector2(10, 10), new Vector2(50, 50), locksUserPlacement: false);

        parent.Close();

        Assert.IsFalse(placement.IsActive);
    }

    [TestMethod]
    public void ATiledChildsPosition_IsRestored_ButTilingDecidesWhereItIs()
    {
        var pool = CreatePool();
        var column = pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 600), DisplayMode = ElementDisplayMode.Fixed },
        });
        column.Initialize();
        var first = pool.CreateElement<Window>(column, new ElementOptions { Layout = new ElementLayoutOptions { Size = new Vector2(300, 100), DisplayMode = ElementDisplayMode.Fixed } });
        column.AddChild(first);
        var second = pool.CreateElement<Window>(column, new ElementOptions { Layout = new ElementLayoutOptions { Size = new Vector2(300, 100), DisplayMode = ElementDisplayMode.Fixed } });
        column.AddChild(second);
        var tiledPosition = second.RelativePosition;

        using (first.PlaceTemporarily(new Vector2(200, 200), new Vector2(300, 40), locksUserPlacement: false))
        {
            Assert.AreEqual(tiledPosition.Y - 60f, second.RelativePosition.Y, "The sibling after it closes up: tiling places them.");
        }

        Assert.AreEqual(tiledPosition, second.RelativePosition);
    }

    [TestMethod]
    public void APlacementThatScrolls_ShowsAScrollbarWhileItsContentOverflows_AndRestoringScrollsBackToTheTop()
    {
        var pool = CreatePool();
        var window = CreateRoot(pool, new Vector2(100, 100), new Vector2(300, 400));
        var child = pool.CreateElement<Window>(window, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = window.ContentSize, DisplayMode = ElementDisplayMode.Fixed },
        });
        window.AddChild(child);
        var before = window.CapturePlacement();
        Assert.IsFalse(window.CanUserScrollVertical);

        var placement = window.PlaceTemporarily(new Vector2(10, 10), new Vector2(300, 200), locksUserPlacement: true, scrollsVertically: true);

        Assert.IsTrue(window.CanUserScrollVertical);
        Assert.IsTrue(window.ShowVerticalScrollbar);
        Assert.IsGreaterThan(0f, window.MaxScrollOffset.Y);
        window.ScrollBy(new Vector2(0, 50));
        Assert.AreEqual(50f, window.ScrollOffset.Y);

        placement.Dispose();

        Assert.AreEqual(before, window.CapturePlacement());
        Assert.IsFalse(window.ShowVerticalScrollbar);
        Assert.AreEqual(Vector2.Zero, window.ScrollOffset);
    }

    [TestMethod]
    public void IsTemporarilyPlaced_HoldsFromPlacementUntilItEnds()
    {
        var pool = CreatePool();
        var window = CreateRoot(pool, new Vector2(100, 100), new Vector2(300, 400));
        Assert.IsFalse(window.IsTemporarilyPlaced);

        var placement = window.PlaceTemporarily(new Vector2(10, 10), new Vector2(300, 200), locksUserPlacement: true);
        Assert.IsTrue(window.IsTemporarilyPlaced);

        placement.Dispose();
        Assert.IsFalse(window.IsTemporarilyPlaced);
    }
}
