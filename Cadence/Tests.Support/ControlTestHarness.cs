using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace TestSupport;

/// <summary>A layer stack, the shared dropdown, every editor control's factory and a UiInputController over them -- input goes in as frames of keyboard and mouse state, and each frame updates every layer as the host does.</summary>
/// <remarks>Marked as the fonts it uses are, because CAD0004 doesn't follow a call into another assembly.</remarks>
[SerialTestResource("Fonts")]
public sealed class ControlTestHarness
{
    public static readonly Vector2 ScreenSize = new(1920, 1080);

    private KeyboardState _keyboard;
    private MouseState _mouse;

    /// <param name="pool">The pool to build on, for a game's tests, whose own elements are in it; the engine's elements alone when left out.</param>
    public ControlTestHarness(ElementPoolService? pool = null)
    {
        var fontService = TestFonts.Shared;
        Pool = pool ?? TestElementPoolServiceFactory.Create(fontService);
        Layers = new UiLayerStack();
        Dropdowns = TestElementPoolServiceFactory.CreateDropdownController(Pool, Layers);
        var contextMenus = new ContextMenuController(Dropdowns);
        Pool.RegisterFactory(() => new NumericField(TestElementServices.For(Pool, fontService), null, contextMenus));
        Pool.RegisterFactory(() => new ColorField(TestElementServices.For(Pool, fontService), null, contextMenus));
        Pool.RegisterFactory(() => new DropdownField(TestElementServices.For(Pool, fontService), Dropdowns));
        Pool.RegisterFactory(() => new ListView(TestElementServices.For(Pool, fontService)));
        Pool.RegisterFactory(() => new ListEditor(TestElementServices.For(Pool, fontService)));
        Pool.RegisterFactory(() => new global::UIEngine.UI.Selection.RowSelectionHandle(TestElementServices.For(Pool, fontService)));
        Pool.RegisterFactory(() => new SplitPane(TestElementServices.For(Pool, fontService)));
        Pool.RegisterFactory(() => new ModalDialog(TestElementServices.For(Pool, fontService)));
        Pool.RegisterFactory(() => new NumberEntryPopup(TestElementServices.For(Pool, fontService)));
        Pool.RegisterFactory(() => new global::UIEngine.UI.Filtering.ListFilterButton(TestElementServices.For(Pool, fontService), Dropdowns));
        Pool.RegisterFactory(() => new global::UIEngine.UI.Filtering.ListFilterChips(TestElementServices.For(Pool, fontService)));
        Pool.RegisterFactory(() => new global::UIEngine.UI.Folders.ListFolderHeader(TestElementServices.For(Pool, fontService)));
        Pointer = new PointerState();
        Input = new UiInputController(Layers, ScreenSize, Pointer, [], [], Dropdowns) { StartTextInput = static () => { }, StopTextInput = static () => { } };
    }

    public ElementPoolService Pool { get; }

    public UiLayerStack Layers { get; }

    public DropdownController Dropdowns { get; }

    public UiInputController Input { get; }

    /// <summary>What the input controller publishes each frame for content drawn at the cursor.</summary>
    public PointerState Pointer { get; }

    public static Rectangle ScreenBounds => new(0, 0, (int)ScreenSize.X, (int)ScreenSize.Y);

    /// <summary>Creates a root control of type T at position, sized size, configured before Initialize, in DynamicHud.</summary>
    public T AddRoot<T>(Vector2 position, Vector2 size, Action<T>? configure = null, ElementChromeOptions? chrome = null)
        where T : Element
    {
        var element = Pool.CreateElement<T>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, MaximumSize = ScreenSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = chrome ?? new ElementChromeOptions { ShowBorder = true },
        });
        configure?.Invoke(element);
        element.Initialize();
        Layers.Add(UiLayer.DynamicHud, element);
        return element;
    }

    /// <summary>One frame: the input, then every layer's update.</summary>
    public void Frame()
    {
        Input.Update(_keyboard, _mouse);
        foreach (var layer in UiLayerStack.LayersAscending())
        {
            foreach (var element in Layers[layer].ToArray())
            {
                element.Update(new GameTime());
            }
        }
    }

    public void MoveTo(Point position)
    {
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
    }

    public void Click(Point position)
    {
        MoveTo(position);
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
    }

    public void Click(Element element) => Click(element.Rectangle.Center);

    /// <summary>Clicks at position with heldKeys down from before the press until after the release (Ctrl+click, Shift+click).</summary>
    public void Click(Point position, params Keys[] heldKeys)
    {
        MoveTo(position);
        _keyboard = new KeyboardState(heldKeys);
        Frame();
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
        _keyboard = new KeyboardState();
        Frame();
    }

    /// <summary>Moves to position and holds the left button down there.</summary>
    public void Hold(Point position)
    {
        MoveTo(position);
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
    }

    /// <summary>Moves to position with the left button still down.</summary>
    public void MoveHeld(Point position)
    {
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
    }

    /// <summary>Moves to position with the right button down.</summary>
    public void HoldRight(Point position)
    {
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Pressed, ButtonState.Released, ButtonState.Released);
        Frame();
    }

    /// <summary>Releases the held button where the pointer is.</summary>
    public void Release()
    {
        _mouse = new MouseState(_mouse.X, _mouse.Y, _mouse.ScrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
    }

    /// <summary>Releases the held button at position, on the same frame as the pointer reaches it.</summary>
    public void ReleaseAt(Point position)
    {
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
    }

    /// <summary>Presses at from, moves to to, and releases there.</summary>
    public void Drag(Point from, Point to)
    {
        MoveTo(from);
        _mouse = new MouseState(from.X, from.Y, _mouse.ScrollWheelValue, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
        _mouse = new MouseState(to.X, to.Y, _mouse.ScrollWheelValue, ButtonState.Pressed, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
        _mouse = new MouseState(to.X, to.Y, _mouse.ScrollWheelValue, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
    }

    /// <summary>Turns the wheel at position by notches (positive away from the user).</summary>
    public void Wheel(Point position, int notches)
    {
        MoveTo(position);
        _mouse = new MouseState(position.X, position.Y, _mouse.ScrollWheelValue + notches * 120, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released, ButtonState.Released);
        Frame();
    }

    /// <summary>Presses the middle button or a side button where the pointer is, with heldKeys down, then releases them.</summary>
    public void PressButton(MouseButton button, params Keys[] heldKeys)
    {
        _keyboard = new KeyboardState(heldKeys);
        _mouse = TestMouse.Holding(button, _mouse);
        Frame();
        _keyboard = new KeyboardState();
        Release();
    }

    /// <summary>Presses keys together for a frame, then releases them.</summary>
    public void Press(params Keys[] keys)
    {
        _keyboard = new KeyboardState(keys);
        Frame();
        _keyboard = new KeyboardState();
        Frame();
    }

    public void Type(string text)
    {
        foreach (var character in text)
        {
            Input.OnTextInput(character);
        }

        Frame();
    }
}
