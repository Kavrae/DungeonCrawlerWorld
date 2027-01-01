using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace TestSupport;

/// <summary>Presses keys on an element as the input controller does while it holds focus, without one.</summary>
public static class ElementKeyPresses
{
    /// <summary>Presses each of keys on element with the modifiers among them held.</summary>
    public static void PressKeys(this Element element, params Keys[] keys)
    {
        var modifiers = new KeyboardState(keys).HeldModifiers();
        foreach (var key in keys)
        {
            element.HandleKeyPress(key, modifiers);
        }
    }

    /// <summary>One frame of the keyboard: each key newly down in current is pressed, then the held keys are told. Returns the frame's keys, for the input handlers.</summary>
    public static FrameKeys KeyboardFrame(this Element element, KeyboardState current, KeyboardState previous, InputActionMap? inputActions = null)
    {
        var keys = TestKeyboardFrames.Of(inputActions ?? new InputActionMap([]), previous, current);
        for (var pressIndex = 0; pressIndex < keys.PressCount; pressIndex++)
        {
            if (keys.PressAt(pressIndex).Key is { } key && element.HandleKeyPress(key, keys.Modifiers))
            {
                keys.MarkUsed(pressIndex, KeyPressState.Taken);
            }
        }

        element.HandleKeysHeld(keys);
        return keys;
    }
}
