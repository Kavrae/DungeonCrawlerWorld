using Microsoft.Xna.Framework.Input;

namespace UIEngine.Input;

/// <summary>A key that does one thing when pressed, wherever focus is -- a window's toggle hotkey, a mode switch.</summary>
/// <remarks>
/// Not gated on menu mode, like Tab and Escape. Never fires on a press something else used, such as Space on a focused
/// button, nor on one that goes with text being typed (into a text box, or a list searched by typing) unless
/// firesWhileTyping. With no modifiers given it fires whatever modifiers are held;
/// with modifiers given (None included) it fires only when exactly those are held, so F5 and Ctrl+F5 can be two hotkeys.
/// </remarks>
public sealed class KeyPressInputHandler(Keys key, Action onPressed, bool firesWhileTyping = false, KeyModifiers? modifiers = null) : IUiInputHandler
{
    public void HandleKeys(FrameKeys keys)
    {
        if (keys.TryTake(key, firesWhileTyping, modifiers))
        {
            onPressed();
        }
    }
}
