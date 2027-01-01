using Microsoft.Xna.Framework.Input;
using UIEngine.Input;

namespace TestSupport;

/// <summary>One frame's keys as UiInputController hands them to an input handler, without one: asked by no action, unless given some.</summary>
public static class TestKeyboardFrames
{
    private static readonly InputActionMap NoActions = new([]);

    /// <summary>Every one of keys newly pressed, and used by nothing.</summary>
    public static FrameKeys Pressed(params Keys[] keys) => Of(NoActions, new KeyboardState(), new KeyboardState(keys));

    /// <summary>Every one of keys newly pressed, going with text being typed.</summary>
    public static FrameKeys Typed(params Keys[] keys) => AsTyped(Pressed(keys));

    /// <summary>frameKeys with every press marked as going with text being typed.</summary>
    public static FrameKeys AsTyped(FrameKeys frameKeys)
    {
        for (var pressIndex = 0; pressIndex < frameKeys.PressCount; pressIndex++)
        {
            frameKeys.MarkUsed(pressIndex, KeyPressState.Typing);
        }

        return frameKeys;
    }

    public static FrameKeys Of(KeyboardState current, KeyboardState previous) => Of(NoActions, previous, current);

    /// <summary>The last of keyboardStates, after a frame of each one before it, asked by inputActions' actions.</summary>
    public static FrameKeys Of(InputActionMap inputActions, params KeyboardState[] keyboardStates)
    {
        var frameKeys = new FrameKeys(inputActions);
        var previous = new KeyboardState();
        foreach (var current in keyboardStates)
        {
            frameKeys.Begin(current, previous);
            previous = current;
        }

        return frameKeys;
    }
}
