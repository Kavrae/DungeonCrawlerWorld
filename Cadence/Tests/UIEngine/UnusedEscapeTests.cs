using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace Cadence.Tests.UIEngine;

/// <summary>IUiInputHandler.OnEscapeUnused: called once for a fresh Escape that found nothing to cancel or close, and never for one that did.</summary>
[TestClass]
[DoNotParallelize]
public sealed class UnusedEscapeTests
{
    /// <summary>Past the hold that closes every closable window.</summary>
    private const int LongHoldFrames = 40;

    private sealed class RecordingHandler(bool consumesEscape = false) : IUiInputHandler
    {
        public int UnusedCount { get; private set; }

        public Action? OnUnused { get; set; }

        public bool TryConsumeEscape() => consumesEscape;

        public void OnEscapeUnused()
        {
            UnusedCount++;
            OnUnused?.Invoke();
        }
    }

    private sealed class EscapeUsingElement(ElementServices services, bool usesEscape) : Element(services)
    {
        protected override bool OnEscapeAction() => usesEscape;
    }

    private readonly ControlTestHarness _ui = new();

    private UiInputController InputWith(params IUiInputHandler[] handlers) =>
        new(_ui.Layers, ControlTestHarness.ScreenSize, _ui.Pointer, handlers, [], _ui.Dropdowns) { StartTextInput = static () => { }, StopTextInput = static () => { } };

    private static void Press(UiInputController input, int frames = 1)
    {
        for (var frame = 0; frame < frames; frame++)
        {
            input.Update(new KeyboardState(Keys.Escape), new MouseState());
        }

        input.Update(new KeyboardState(), new MouseState());
    }

    private Window AddWindow(bool canUserClose) =>
        _ui.AddRoot<Window>(new Vector2(100, 100), new Vector2(200, 100), chrome: new ElementChromeOptions { ShowTitle = true, CanUserClose = canUserClose });

    [TestMethod]
    public void WithNothingToDo_EachPressIsUnusedOnce_HoweverLongItIsHeld()
    {
        var handler = new RecordingHandler();
        var input = InputWith(handler);

        Press(input, LongHoldFrames);
        Assert.AreEqual(1, handler.UnusedCount);

        Press(input);
        Assert.AreEqual(2, handler.UnusedCount);
    }

    [TestMethod]
    public void AWindowTheUnusedPressOpens_StaysOpenWhileItIsHeld_AndTheNextPressClosesIt()
    {
        Window? opened = null;
        var handler = new RecordingHandler();
        handler.OnUnused = () => _ui.Layers.OpenMenuWindow(opened = AddWindow(canUserClose: true));
        var input = InputWith(handler);

        Press(input, LongHoldFrames);
        Assert.IsTrue(opened!.IsVisible);

        Press(input);
        Assert.IsFalse(opened.IsVisible);
        Assert.AreEqual(1, handler.UnusedCount);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ClosingAWindow_UsesThePress(bool isMenuWindow)
    {
        var window = AddWindow(canUserClose: true);
        if (isMenuWindow)
        {
            _ui.Layers.OpenMenuWindow(window);
        }

        var handler = new RecordingHandler();
        Press(InputWith(handler));

        Assert.IsFalse(window.IsVisible);
        Assert.AreEqual(0, handler.UnusedCount);
    }

    [TestMethod]
    public void AMenuWindowThatCannotBeClosed_KeepsThePress()
    {
        var window = AddWindow(canUserClose: false);
        _ui.Layers.OpenMenuWindow(window);
        var handler = new RecordingHandler();

        Press(InputWith(handler));

        Assert.IsTrue(window.IsVisible);
        Assert.AreEqual(0, handler.UnusedCount);
    }

    [TestMethod]
    [DataRow(true, 0)]
    [DataRow(false, 1)]
    public void AnElementThatSaysItUsedThePress_KeepsIt(bool usesEscape, int expectedUnusedCount)
    {
        _ui.Pool.RegisterFactory(() => new EscapeUsingElement(TestElementServices.For(_ui.Pool, TestFonts.Shared), usesEscape));
        var element = _ui.Pool.CreateElement<EscapeUsingElement>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = new Vector2(50, 50), DisplayMode = ElementDisplayMode.Fixed },
        });
        element.Initialize();
        _ui.Layers.Add(UiLayer.Base, element);
        var handler = new RecordingHandler();

        Press(InputWith(handler));

        Assert.AreEqual(expectedUnusedCount, handler.UnusedCount);
    }

    [TestMethod]
    public void AHandlerThatConsumesThePress_KeepsIt()
    {
        var handler = new RecordingHandler();

        Press(InputWith(new RecordingHandler(consumesEscape: true), handler));

        Assert.AreEqual(0, handler.UnusedCount);
    }

    [TestMethod]
    public void AnOpenContextMenu_KeepsThePress()
    {
        new ContextMenuController(_ui.Dropdowns).Open(new Vector2(50, 50), [new DropdownOption("Test", null, true, static () => { })]);
        Assert.IsTrue(_ui.Dropdowns.IsOpen);
        var handler = new RecordingHandler();

        Press(InputWith(handler));

        Assert.IsFalse(_ui.Dropdowns.IsOpen);
        Assert.AreEqual(0, handler.UnusedCount);
    }
}
