using Engine.Settings;
using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>Where the user leaves a window is saved as they let go of it, and is where it opens next (PlacedWindows, Element.PlacedByUser).</summary>
[TestClass]
[DoNotParallelize]
public sealed class PlacedWindowsTests
{
    private static readonly UserSetting<WindowPlacement> Setting = UserSetting.Of("WindowPlacement", "Test", default(WindowPlacement));
    private static readonly UserSetting<WindowPlacement> OtherSetting = UserSetting.Of("WindowPlacement", "Other", default(WindowPlacement));
    private static readonly Vector2 DefaultPosition = new(100, 120);
    private static readonly Vector2 DefaultSize = new(400, 300);

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"PlacedWindowsTests-{Guid.NewGuid():N}");

    private string FilePath => Path.Combine(_directory, "ui.json");

    [TestCleanup]
    public void DeleteDirectory()
    {
        if (Directory.Exists(_directory))
        {
            TestDirectory.TryDelete(_directory);
        }
    }

    private UserSettingsStore OpenStore() => UserSettingsStore.Open(FilePath, [Setting], static report => Assert.Fail(report));

    private static PlacedWindows Over(UserSettingsStore store) => new(store, ControlTestHarness.ScreenSize);

    private static Window OpenWindow(ControlTestHarness harness, PlacedWindows placedWindows)
    {
        var (position, size) = placedWindows.BoundsFor(Setting, DefaultSize, static _ => DefaultPosition);
        return harness.AddRoot<Window>(
            position,
            size,
            window => placedWindows.Follow(window, Setting, DefaultSize, static _ => DefaultPosition),
            new ElementChromeOptions { ShowTitle = true, TitleText = "Placed", ShowBorder = true, CanUserMove = true, CanUserResize = true });
    }

    private static void DragHeader(ControlTestHarness harness, Window window, Point by)
    {
        var from = window.HeaderRectangle.Center;
        harness.Drag(from, from + by);
    }

    private static Point RightEdge(Window window) => new(window.Rectangle.Right - 1, window.Rectangle.Center.Y);

    private static Point LeftEdge(Window window) => new(window.Rectangle.Left, window.Rectangle.Center.Y);

    [TestMethod]
    public void AMove_SavesThePositionAlone()
    {
        var harness = new ControlTestHarness();
        var store = OpenStore();
        var window = OpenWindow(harness, Over(store));

        DragHeader(harness, window, new Point(80, 40));

        Assert.AreEqual(new WindowPlacement(new Point(180, 160), null), store.Get(Setting));
    }

    [TestMethod]
    public void AResizeByTheRightEdge_SavesTheSizeAlone_AndByTheLeftEdge_ThePositionToo()
    {
        var harness = new ControlTestHarness();
        var store = OpenStore();
        var window = OpenWindow(harness, Over(store));

        harness.Drag(RightEdge(window), RightEdge(window) + new Point(50, 0));
        Assert.AreEqual(new WindowPlacement(null, new Point(450, 300)), store.Get(Setting));

        harness.Drag(LeftEdge(window), LeftEdge(window) - new Point(30, 0));
        Assert.AreEqual(new WindowPlacement(new Point(70, 120), new Point(480, 300)), store.Get(Setting));
    }

    [TestMethod]
    public void NothingIsSavedUntilTheDragEnds_AndThenOnce()
    {
        var harness = new ControlTestHarness();
        var store = OpenStore();
        var window = OpenWindow(harness, Over(store));
        var announcements = 0;
        window.PlacedByUser += (_, _) => announcements++;
        var header = window.HeaderRectangle.Center;

        harness.Hold(header);
        harness.MoveHeld(header + new Point(20, 0));
        harness.MoveHeld(header + new Point(60, 0));
        Assert.AreEqual(default, store.Get(Setting));

        harness.Release();
        Assert.AreEqual(1, announcements);
        Assert.AreEqual(new Point(160, 120), store.Get(Setting).Position);
    }

    [TestMethod]
    public void AClick_ADragBackToTheStart_AndAChangeMadeByCode_SaveNothing()
    {
        var harness = new ControlTestHarness();
        var store = OpenStore();
        var window = OpenWindow(harness, Over(store));
        var header = window.HeaderRectangle.Center;

        harness.Click(header);
        harness.Hold(header);
        harness.MoveHeld(header + new Point(90, 0));
        harness.MoveHeld(header);
        harness.Release();
        window.SetBounds(new Vector2(5, 5), new Vector2(200, 200));
        window.PlaceTemporarily(new Vector2(20, 20), new Vector2(250, 150), locksUserPlacement: true).Dispose();
        window.Close();

        Assert.AreEqual(default, store.Get(Setting));
        Assert.IsFalse(File.Exists(FilePath));
    }

    [TestMethod]
    public void AWindowClosedMidDrag_SavesNothing_ThoughThePoolHandsItOutAgain()
    {
        var harness = new ControlTestHarness();
        var store = OpenStore();
        var placedWindows = Over(store);
        var window = OpenWindow(harness, placedWindows);
        var header = window.HeaderRectangle.Center;
        harness.Hold(header);
        harness.MoveHeld(header + new Point(60, 0));

        harness.Layers.Remove(UiLayer.DynamicHud, window);
        window.Close();
        var reopened = OpenWindow(harness, placedWindows);
        Assert.AreSame(window, reopened, "Precondition: the pool hands the same instance out again.");
        harness.MoveHeld(header + new Point(120, 0));
        harness.Release();

        Assert.AreEqual(default, store.Get(Setting));
        Assert.AreEqual(DefaultPosition, reopened.RelativePosition);
    }

    [TestMethod]
    public void AWindowFollowedForItsPosition_SavesNoSize()
    {
        var harness = new ControlTestHarness();
        var store = OpenStore();
        var placedWindows = Over(store);
        var window = OpenWindow(harness, placedWindows);
        placedWindows.FollowPosition(window, Setting, static _ => DefaultPosition);

        harness.Drag(RightEdge(window), RightEdge(window) + new Point(50, 0));
        Assert.AreEqual(default, store.Get(Setting));

        harness.Drag(LeftEdge(window), LeftEdge(window) - new Point(30, 0));
        Assert.AreEqual(new WindowPlacement(new Point(70, 120), null), store.Get(Setting));
        Assert.AreEqual(new Vector2(70, 120), placedWindows.PositionFor(Setting, DefaultSize, static _ => DefaultPosition));
    }

    [TestMethod]
    public void AWindowFollowedForAnotherSetting_SavesToThatOneAlone_UntilItCloses()
    {
        var harness = new ControlTestHarness();
        var store = UserSettingsStore.Open(FilePath, [Setting, OtherSetting], static report => Assert.Fail(report));
        var placedWindows = Over(store);
        var window = OpenWindow(harness, placedWindows);
        placedWindows.Follow(window, OtherSetting, DefaultSize, static _ => DefaultPosition);

        DragHeader(harness, window, new Point(80, 40));
        Assert.AreEqual(default, store.Get(Setting));
        Assert.AreEqual(new Point(180, 160), store.Get(OtherSetting).Position);

        harness.Layers.Remove(UiLayer.DynamicHud, window);
        window.Close();
        var reopened = OpenWindow(harness, placedWindows);
        Assert.AreSame(window, reopened, "Precondition: the pool hands the same instance out again.");
        DragHeader(harness, reopened, new Point(10, 0));
        Assert.AreEqual(new Point(110, 120), store.Get(Setting).Position);
        Assert.AreEqual(new Point(180, 160), store.Get(OtherSetting).Position);
    }

    private static PressableElement OpenMenuAtReset(ControlTestHarness harness, Window window)
    {
        harness.MoveTo(window.HeaderRectangle.Center);
        harness.HoldRight(window.HeaderRectangle.Center);
        harness.Release();
        return harness.Dropdowns.Menu.ChildElements.OfType<Button>().Single(row => MenuRows.LabelOf(row) == "Reset Placement");
    }

    [TestMethod]
    public void ResetPlacement_PutsTheWindowBackAtItsDefault_AndForgetsThatWindowsPlaceAlone()
    {
        var harness = new ControlTestHarness();
        var store = UserSettingsStore.Open(FilePath, [Setting, OtherSetting], static report => Assert.Fail(report));
        var otherPlacement = new WindowPlacement(new Point(7, 8), null);
        store.Set(OtherSetting, otherPlacement);
        var placedWindows = Over(store);
        var window = OpenWindow(harness, placedWindows);
        DynamicHudContextMenus.WireWindowMenu(window, new ContextMenuController(harness.Dropdowns), harness.Layers, placedWindows);

        Assert.IsFalse(OpenMenuAtReset(harness, window).Enabled, "Nothing is saved yet.");
        harness.Dropdowns.Close();

        DragHeader(harness, window, new Point(80, 40));
        harness.Drag(RightEdge(window), RightEdge(window) + new Point(50, 0));
        var resetRow = OpenMenuAtReset(harness, window);
        Assert.IsTrue(resetRow.Enabled);
        harness.Click(resetRow);

        Assert.AreEqual(DefaultPosition, window.RelativePosition);
        Assert.AreEqual(DefaultSize, window.CurrentSize);
        Assert.IsFalse(OpenMenuAtReset(harness, window).Enabled, "Nothing is saved any more.");
        var nextStore = UserSettingsStore.Open(FilePath, [Setting, OtherSetting], static report => Assert.Fail(report));
        Assert.IsFalse(nextStore.IsSet(Setting));
        Assert.AreEqual(otherPlacement, nextStore.Get(OtherSetting));
    }

    [TestMethod]
    public void Reset_AsksForTheDefaultPositionAgain_AndKeepsASizeThatIsNotSaved()
    {
        var harness = new ControlTestHarness();
        var store = OpenStore();
        var placedWindows = Over(store);
        var window = OpenWindow(harness, placedWindows);
        var defaultPosition = DefaultPosition;
        placedWindows.FollowPosition(window, Setting, _ => defaultPosition);
        DragHeader(harness, window, new Point(80, 40));
        harness.Drag(RightEdge(window), RightEdge(window) + new Point(50, 0));
        var size = window.CurrentSize;

        defaultPosition = new Vector2(300, 200);
        placedWindows.Reset(window);

        Assert.AreEqual(new Vector2(300, 200), window.RelativePosition);
        Assert.AreEqual(size, window.CurrentSize);
    }

    [TestMethod]
    public void AWindowPlacedTemporarily_CannotBeReset_UntilItIsPutBack()
    {
        var harness = new ControlTestHarness();
        var store = OpenStore();
        var placedWindows = Over(store);
        var window = OpenWindow(harness, placedWindows);
        DragHeader(harness, window, new Point(80, 40));
        var saved = store.Get(Setting);

        var temporaryPlacement = window.PlaceTemporarily(new Vector2(20, 20), new Vector2(250, 150), locksUserPlacement: true);
        Assert.IsFalse(placedWindows.CanReset(window));
        placedWindows.Reset(window);
        Assert.AreEqual(new Vector2(20, 20), window.RelativePosition);
        Assert.AreEqual(saved, store.Get(Setting));

        temporaryPlacement.Dispose();
        Assert.IsTrue(placedWindows.CanReset(window));
    }

    [TestMethod]
    public void TheNextStart_OpensTheWindowWhereItWasLeft()
    {
        var harness = new ControlTestHarness();
        var window = OpenWindow(harness, Over(OpenStore()));
        DragHeader(harness, window, new Point(200, 100));
        harness.Drag(RightEdge(window), RightEdge(window) + new Point(70, 0));
        var (position, size) = (window.RelativePosition, window.CurrentSize);

        var next = OpenWindow(new ControlTestHarness(), Over(OpenStore()));

        Assert.AreEqual(position, next.RelativePosition);
        Assert.AreEqual(size, next.CurrentSize);
    }

    [TestMethod]
    public void TheDefaultPosition_IsAskedForWithTheSavedSize_AndNotAtAllOnceMoved()
    {
        var store = OpenStore();
        store.Set(Setting, new WindowPlacement(null, new Point(500, 350)));
        Vector2? askedWith = null;

        var bounds = Over(store).BoundsFor(Setting, DefaultSize, size =>
        {
            askedWith = size;
            return DefaultPosition;
        });
        Assert.AreEqual(new Vector2(500, 350), askedWith);
        Assert.AreEqual((DefaultPosition, new Vector2(500, 350)), bounds);

        store.Set(Setting, new WindowPlacement(new Point(7, 8), null));
        var moved = Over(store).BoundsFor(Setting, DefaultSize, static _ => throw new AssertFailedException("The saved position wins."));
        Assert.AreEqual((new Vector2(7, 8), DefaultSize), moved);
    }

    [TestMethod]
    public void APlaceThatNoLongerFits_OpensWhollyOnTheScreen_AndStaysSavedAsItWas()
    {
        var store = OpenStore();
        var saved = new WindowPlacement(new Point(1800, -40), new Point(3000, 400));
        store.Set(Setting, saved);

        var (position, size) = new PlacedWindows(store, new Vector2(800, 600)).BoundsFor(Setting, DefaultSize, static _ => DefaultPosition);

        Assert.AreEqual(new Vector2(800, 400), size);
        Assert.AreEqual(Vector2.Zero, position);
        Assert.AreEqual(saved, store.Get(Setting));
    }

    [TestMethod]
    public void ASavedSize_OpensNoSmallerThanTheWindowsMinimum_OrTheSmallestRestoredOne()
    {
        var store = OpenStore();
        store.Set(Setting, new WindowPlacement(null, new Point(1, 1)));
        var placedWindows = Over(store);

        Assert.AreEqual(DefaultSize, placedWindows.BoundsFor(Setting, DefaultSize, static _ => DefaultPosition, minimumSize: DefaultSize).Size);
        Assert.AreEqual(PlacedWindows.SmallestRestoredSize, placedWindows.BoundsFor(Setting, DefaultSize, static _ => DefaultPosition).Size);
    }
}
