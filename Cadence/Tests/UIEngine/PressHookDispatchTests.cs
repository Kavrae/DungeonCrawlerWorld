using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>A left press is offered to the element under it as the button goes down; the one that takes it gets every held frame and the release -- driven through a real UiInputController.</summary>
[TestClass]
[DoNotParallelize]
public sealed class PressHookDispatchTests
{
    private static readonly KeyboardState NoKeys = new();
    private static readonly Point PressPosition = new(25, 25);

    private class PressRecordingElement(ElementServices services) : Window(services)
    {
        public List<string> Events { get; } = [];

        public bool TakesPresses { get; set; } = true;

        protected override bool OnContentPressAction(Point mousePosition, KeyModifiers modifiers)
        {
            if (!TakesPresses)
            {
                return false;
            }

            Events.Add($"Press ({mousePosition.X}, {mousePosition.Y}) {modifiers}");
            return true;
        }

        protected override void OnContentPressHeldAction(Point mousePosition, bool isDrag) => Events.Add($"Held ({mousePosition.X}, {mousePosition.Y}){(isDrag ? " drag" : "")}");

        protected override void OnContentPressReleasedAction(Point mousePosition, bool isDrag) => Events.Add($"Released ({mousePosition.X}, {mousePosition.Y})");

        public bool TakesRightPresses { get; set; }

        protected override bool TakesRightPress => TakesRightPresses;

        protected override void OnRightPressAction(Point mousePosition, KeyModifiers modifiers) => Events.Add($"Right press ({mousePosition.X}, {mousePosition.Y}) {modifiers}");

        protected override void OnRightPressHeldAction(Point mousePosition, bool isDrag) => Events.Add($"Right held{(isDrag ? " drag" : "")}");

        protected override void OnRightPressReleasedAction(Point mousePosition, bool isDrag) => Events.Add($"Right released{(isDrag ? " drag" : "")}");

        protected override void OnRightDragStartAction() => Events.Add("Right drag start");

        protected override bool OnRightClickTapAction(Point position)
        {
            Events.Add("Right tap");
            return true;
        }

        protected override bool OnContentClickAction(Point mousePosition)
        {
            Events.Add("Click");
            return true;
        }
    }

    private sealed class DragSourceElement(ElementServices services) : PressRecordingElement(services), IContentDragSource
    {
        public bool TryBeginContentDrag(Point pressPosition, KeyModifiers modifiers, out ContentDragStart start)
        {
            start = new ContentDragStart("payload", new Vector2(10, 10));
            return true;
        }
    }

    private static (UiInputController Controller, TElement Element) Build<TElement>(Func<ElementServices, TElement> create)
        where TElement : Element
    {
        var pool = TestElementPoolServiceFactory.Create(TestFonts.Shared);
        var services = TestElementServices.For(pool, TestFonts.Shared);
        pool.RegisterFactory(() => create(services));
        var element = pool.CreateElement<TElement>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(10, 10), Size = new Vector2(80, 80), DisplayMode = ElementDisplayMode.Fixed },
        });
        element.Initialize();
        var layers = new UiLayerStack();
        layers.Add(UiLayer.DynamicHud, element);
        return (new UiInputController(layers, new Vector2(2000, 2000), new PointerState(), [], []), element);
    }

    private static MouseState Mouse(Point position, ButtonState leftButton = ButtonState.Released) =>
        new(position.X, position.Y, 0, leftButton, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);

    [TestMethod]
    public void APressHeldAndReleased_ReachesTheElement_InOrder_BeforeTheClick()
    {
        var (controller, element) = Build(services => new PressRecordingElement(services));

        controller.Update(NoKeys, Mouse(PressPosition));
        controller.Update(NoKeys, Mouse(PressPosition, ButtonState.Pressed));
        controller.Update(NoKeys, Mouse(new Point(26, 25), ButtonState.Pressed));
        controller.Update(NoKeys, Mouse(new Point(26, 25)));

        CollectionAssert.AreEqual(new[] { "Press (25, 25) None", "Held (26, 25)", "Released (26, 25)", "Click" }, element.Events);
    }

    [TestMethod]
    public void AHeldPress_IsADragFromFourPixels_AndStaysOneAfterComingBack()
    {
        var (controller, element) = Build(services => new PressRecordingElement(services));

        controller.Update(NoKeys, Mouse(PressPosition));
        controller.Update(NoKeys, Mouse(PressPosition, ButtonState.Pressed));
        controller.Update(NoKeys, Mouse(new Point(28, 25), ButtonState.Pressed));
        controller.Update(NoKeys, Mouse(new Point(29, 25), ButtonState.Pressed));
        controller.Update(NoKeys, Mouse(PressPosition, ButtonState.Pressed));

        CollectionAssert.AreEqual(new[] { "Press (25, 25) None", "Held (28, 25)", "Held (29, 25) drag", "Held (25, 25) drag" }, element.Events);
    }

    private static MouseState RightMouse(Point position, ButtonState rightButton) =>
        new(position.X, position.Y, 0, ButtonState.Released, ButtonState.Released, rightButton, ButtonState.Released, ButtonState.Released);

    [TestMethod]
    public void ARightPressTaken_IsHeldAndReleased_WithNoTapOrClick()
    {
        var (controller, element) = Build(services => new PressRecordingElement(services) { TakesRightPresses = true });

        controller.Update(NoKeys, Mouse(PressPosition));
        controller.Update(new KeyboardState(Keys.LeftShift), RightMouse(PressPosition, ButtonState.Pressed));
        controller.Update(NoKeys, RightMouse(PressPosition, ButtonState.Pressed));
        controller.Update(NoKeys, RightMouse(new Point(40, 25), ButtonState.Released));

        CollectionAssert.AreEqual(new[] { "Right press (25, 25) Shift", "Right held", "Right released drag" }, element.Events);
        Assert.IsTrue(element.IsFocused);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ARightPressNotTaken_OrOnADisabledElement_StaysADragOrTap(bool isEnabled)
    {
        var (controller, element) = Build(services => new PressRecordingElement(services) { TakesRightPresses = !isEnabled });
        element.Enabled = isEnabled;

        controller.Update(NoKeys, Mouse(PressPosition));
        controller.Update(NoKeys, RightMouse(PressPosition, ButtonState.Pressed));
        controller.Update(NoKeys, RightMouse(PressPosition, ButtonState.Released));

        CollectionAssert.AreEqual(isEnabled ? new[] { "Right drag start", "Right tap" } : ["Right drag start"], element.Events);
        Assert.IsFalse(element.IsFocused);
    }

    [TestMethod]
    public void APress_CarriesTheKeysHeldAsItWentDown()
    {
        var (controller, element) = Build(services => new PressRecordingElement(services));

        controller.Update(NoKeys, Mouse(PressPosition));
        controller.Update(new KeyboardState(Keys.LeftControl), Mouse(PressPosition, ButtonState.Pressed));

        Assert.AreEqual("Press (25, 25) Control", element.Events.Single());
    }

    [TestMethod]
    public void APressNotTaken_GetsNoHeldFramesOrRelease()
    {
        var (controller, element) = Build(services => new PressRecordingElement(services) { TakesPresses = false });

        controller.Update(NoKeys, Mouse(PressPosition));
        controller.Update(NoKeys, Mouse(PressPosition, ButtonState.Pressed));
        controller.Update(NoKeys, Mouse(PressPosition, ButtonState.Pressed));
        controller.Update(NoKeys, Mouse(PressPosition));

        CollectionAssert.AreEqual(new[] { "Click" }, element.Events);
    }

    [TestMethod]
    public void APressOnADragSource_IsNeverOffered()
    {
        var (controller, element) = Build(services => new DragSourceElement(services));

        controller.Update(NoKeys, Mouse(PressPosition));
        controller.Update(NoKeys, Mouse(PressPosition, ButtonState.Pressed));
        controller.Update(NoKeys, Mouse(new Point(60, 60), ButtonState.Pressed));
        controller.Update(NoKeys, Mouse(new Point(60, 60)));

        Assert.IsFalse(element.Events.Any(entry => entry.StartsWith("Press", StringComparison.Ordinal) || entry.StartsWith("Held", StringComparison.Ordinal) || entry.StartsWith("Released", StringComparison.Ordinal)));
    }
}
