using Microsoft.Xna.Framework.Input;

namespace UIEngine.Input;

/// <summary>What has become of a key pressed this frame.</summary>
internal enum KeyPressState
{
    /// <summary>Nothing has used it.</summary>
    Free,

    /// <summary>Nothing has used it, but it goes with the text being typed into the focused element or an open list.</summary>
    Typing,

    /// <summary>Something used it, so nothing after that acts on it.</summary>
    Taken,
}

/// <summary>The keyboard this frame, and the keys newly pressed in it, each with whether something has used it yet.</summary>
/// <remarks>One instance is kept and refilled, so nothing keeps it past the call it was given in. A frame whose keyboard is the same as the last reads no keys: GetPressedKeys allocates.</remarks>
public sealed class FrameKeys
{
    private readonly List<(Keys Key, KeyPressState State)> _presses = [];

    /// <summary>The keys still down whose press something used or typed.</summary>
    private readonly List<Keys> _usedKeysStillDown = [];

    internal FrameKeys() { }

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
    public bool TryTake(Keys key, bool whileTyping = false, KeyModifiers? modifiers = null)
    {
        var pressIndex = FindAvailable(key, whileTyping, modifiers);
        if (pressIndex < 0)
        {
            return false;
        }

        MarkUsed(pressIndex, KeyPressState.Taken);
        return true;
    }

    /// <summary>Whether TryTake would take key: for a handler that uses it only when it finds something to act on.</summary>
    public bool CanTake(Keys key, bool whileTyping = false, KeyModifiers? modifiers = null) => FindAvailable(key, whileTyping, modifiers) >= 0;

    private int FindAvailable(Keys key, bool whileTyping, KeyModifiers? modifiers)
    {
        if (modifiers is { } requiredModifiers && requiredModifiers != Modifiers)
        {
            return -1;
        }

        for (var pressIndex = 0; pressIndex < _presses.Count; pressIndex++)
        {
            var press = _presses[pressIndex];
            if (press.Key == key)
            {
                return press.State == KeyPressState.Free || (whileTyping && press.State == KeyPressState.Typing) ? pressIndex : -1;
            }
        }

        return -1;
    }

    /// <summary>Whether key is down and nothing used its press. One that was used or typed isn't held for anything else until it is released and pressed again.</summary>
    public bool IsHeld(Keys key) => State.IsKeyDown(key) && !_usedKeysStillDown.Contains(key);

    internal int PressCount => _presses.Count;

    internal void Begin(KeyboardState current, KeyboardState previous)
    {
        _presses.Clear();
        State = current;
        PreviousState = previous;
        Modifiers = current.HeldModifiers();
        if (current == previous)
        {
            return;
        }

        for (var index = _usedKeysStillDown.Count - 1; index >= 0; index--)
        {
            if (current.IsKeyUp(_usedKeysStillDown[index]))
            {
                _usedKeysStillDown.RemoveAt(index);
            }
        }

        foreach (var key in current.GetPressedKeys())
        {
            if (previous.IsKeyUp(key))
            {
                _presses.Add((key, KeyPressState.Free));
            }
        }
    }

    internal Keys KeyAt(int pressIndex) => _presses[pressIndex].Key;

    internal KeyPressState StateAt(int pressIndex) => _presses[pressIndex].State;

    /// <summary>Marks a press Typing or Taken.</summary>
    internal void MarkUsed(int pressIndex, KeyPressState state)
    {
        var key = _presses[pressIndex].Key;
        _presses[pressIndex] = (key, state);
        if (!_usedKeysStillDown.Contains(key))
        {
            _usedKeysStillDown.Add(key);
        }
    }
}
