using Microsoft.Xna.Framework.Input;

namespace UIEngine.Input;

/// <summary>What has become of a key or mouse button pressed this frame.</summary>
internal enum KeyPressState
{
    /// <summary>Nothing has used it.</summary>
    Free,

    /// <summary>Nothing has used it, but it goes with the text being typed into the focused element or an open list.</summary>
    Typing,

    /// <summary>Something used it, so nothing after that acts on it.</summary>
    Taken,
}

/// <summary>The keyboard this frame, and the keys newly pressed in it, each with whether something has used it yet; the middle and side mouse buttons are pressed and held as keys are.</summary>
/// <remarks>
/// One instance is kept and refilled, so nothing keeps it past the call it was given in. A frame whose keyboard is the same as the
/// last reads no keys: GetPressedKeys allocates. A mouse button is found only by asking for an action, and types nothing. The left
/// and right buttons are never among them: they point at what they press.
/// </remarks>
public sealed class FrameKeys
{
    /// <summary>The mouse buttons an action can have.</summary>
    private static readonly MouseButton[] ActionButtons = [MouseButton.Middle, MouseButton.Side1, MouseButton.Side2];

    private readonly List<(InputPress Press, KeyPressState State)> _presses = [];

    /// <summary>The keys and buttons still down whose press something used or typed.</summary>
    private readonly List<InputPress> _usedPressesStillDown = [];

    /// <summary>The modifiers each key and button still down was pressed with.</summary>
    private readonly Dictionary<InputPress, KeyModifiers> _pressModifiers = [];

    private readonly InputActionMap _inputActions;
    private MouseState _mouse;

    internal FrameKeys(InputActionMap inputActions) => _inputActions = inputActions;

    /// <summary>The whole keyboard, used keys included.</summary>
    public KeyboardState State { get; private set; }

    /// <summary>The whole keyboard the frame before.</summary>
    public KeyboardState PreviousState { get; private set; }

    /// <summary>The modifier keys held this frame.</summary>
    public KeyModifiers Modifiers { get; private set; }

    /// <summary>Takes key when it was pressed this frame and nothing has used it, so that nothing after this acts on it; false when there is no such press.</summary>
    /// <param name="key">The key.</param>
    /// <param name="whileTyping">Whether a press that goes with text being typed is taken too: for a hotkey that types nothing, such as F5 or Ctrl+S.</param>
    /// <param name="modifiers">The modifiers that must be held, exactly; null for any.</param>
    public bool TryTake(Keys key, bool whileTyping = false, KeyModifiers? modifiers = null) => TryTakeAt(FindAvailable(key, whileTyping, modifiers));

    /// <summary>Whether TryTake would take key: for a handler that uses it only when it finds something to act on.</summary>
    public bool CanTake(Keys key, bool whileTyping = false, KeyModifiers? modifiers = null) => FindAvailable(key, whileTyping, modifiers) >= 0;

    /// <summary>Takes the press of action's key or button when there was one this frame and nothing has used it (InputActionMap.Matches), so that nothing after this acts on it.</summary>
    public bool TryTake(InputAction action) => TryTakeAt(FindAvailable(action));

    /// <summary>Whether TryTake would take action's press.</summary>
    public bool CanTake(InputAction action) => FindAvailable(action) >= 0;

    /// <summary>Whether action's key or button is down, nothing used its press, and the press was action's.</summary>
    /// <remarks>The modifiers are those held as it was pressed: letting go of one, or adding one, neither starts nor ends a hold.</remarks>
    public bool IsHeld(InputAction action)
    {
        var press = _inputActions.BindingOf(action).Press;
        return IsHeld(press) && _inputActions.Matches(action, press, _pressModifiers.GetValueOrDefault(press));
    }

    private bool WorksWhileTyping(InputAction action) => action.WorksWhileTyping && TypesNothing(_inputActions.BindingOf(action));

    private static bool TypesNothing(InputBinding binding) =>
        binding.Key is >= Keys.F1 and <= Keys.F24 || (binding.Modifiers & (KeyModifiers.Control | KeyModifiers.Alt)) == KeyModifiers.Control;

    private bool TryTakeAt(int pressIndex)
    {
        if (pressIndex < 0)
        {
            return false;
        }

        MarkUsed(pressIndex, KeyPressState.Taken);
        return true;
    }

    private int FindAvailable(InputAction action)
    {
        var press = _inputActions.BindingOf(action).Press;
        var pressIndex = FindAvailable(press, WorksWhileTyping(action), modifiers: null);
        return pressIndex >= 0 && _inputActions.Matches(action, press, Modifiers) ? pressIndex : -1;
    }

    private int FindAvailable(InputPress wantedPress, bool whileTyping, KeyModifiers? modifiers)
    {
        if (modifiers is { } requiredModifiers && requiredModifiers != Modifiers)
        {
            return -1;
        }

        for (var pressIndex = 0; pressIndex < _presses.Count; pressIndex++)
        {
            var (press, state) = _presses[pressIndex];
            if (press == wantedPress)
            {
                return state == KeyPressState.Free || (whileTyping && state == KeyPressState.Typing) ? pressIndex : -1;
            }
        }

        return -1;
    }

    /// <summary>Whether key is down and nothing used its press. One that was used or typed isn't held for anything else until it is released and pressed again.</summary>
    public bool IsHeld(Keys key) => IsHeld((InputPress)key);

    private bool IsHeld(InputPress press) => IsDown(press) && !_usedPressesStillDown.Contains(press);

    private bool IsDown(InputPress press) => press switch
    {
        { Key: { } key } => State.IsKeyDown(key),
        { Button: { } button } => IsDown(_mouse, button),
        _ => false,
    };

    /// <summary>Whether one of ActionButtons is down; false for the other buttons.</summary>
    private static bool IsDown(MouseState mouse, MouseButton button) => button switch
    {
        MouseButton.Middle => mouse.MiddleButton,
        MouseButton.Side1 => mouse.XButton1,
        MouseButton.Side2 => mouse.XButton2,
        _ => ButtonState.Released,
    } == ButtonState.Pressed;

    internal int PressCount => _presses.Count;

    internal void Begin(KeyboardState current, KeyboardState previous, MouseState currentMouse = default, MouseState previousMouse = default)
    {
        _presses.Clear();
        State = current;
        PreviousState = previous;
        _mouse = currentMouse;
        Modifiers = current.HeldModifiers();

        for (var index = _usedPressesStillDown.Count - 1; index >= 0; index--)
        {
            if (!IsDown(_usedPressesStillDown[index]))
            {
                _usedPressesStillDown.RemoveAt(index);
            }
        }

        foreach (var press in _pressModifiers.Keys)
        {
            if (!IsDown(press))
            {
                _pressModifiers.Remove(press);
            }
        }

        if (current != previous)
        {
            foreach (var key in current.GetPressedKeys())
            {
                if (previous.IsKeyUp(key))
                {
                    AddPress(key);
                }
            }
        }

        foreach (var button in ActionButtons)
        {
            if (IsDown(currentMouse, button) && !IsDown(previousMouse, button))
            {
                AddPress(button);
            }
        }
    }

    private void AddPress(InputPress press)
    {
        _pressModifiers[press] = Modifiers;
        _presses.Add((press, KeyPressState.Free));
    }

    internal InputPress PressAt(int pressIndex) => _presses[pressIndex].Press;

    internal KeyPressState StateAt(int pressIndex) => _presses[pressIndex].State;

    /// <summary>Marks a press Typing or Taken.</summary>
    internal void MarkUsed(int pressIndex, KeyPressState state)
    {
        var press = _presses[pressIndex].Press;
        _presses[pressIndex] = (press, state);
        if (!_usedPressesStillDown.Contains(press))
        {
            _usedPressesStillDown.Add(press);
        }
    }
}
