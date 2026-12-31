using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using UIEngine.Input;

namespace Tests.Fixtures;

/// <summary>One frame's keys as UiInputController hands them to an input handler, without one: asked by the game's actions on their default keys, unless given others.</summary>
internal static class TestFrameKeys
{
    /// <summary>The game's actions, each on its default key.</summary>
    public static InputActionMap DefaultGameActions { get; } = new(GameInputActions.All);

    public static FrameKeys None => Pressed();

    /// <summary>Every one of keys newly pressed, and used by nothing.</summary>
    public static FrameKeys Pressed(params Keys[] keys) => Of(new KeyboardState(keys), new KeyboardState());

    /// <summary>Every one of keys newly pressed, going with text being typed.</summary>
    public static FrameKeys Typed(params Keys[] keys)
    {
        var frameKeys = Pressed(keys);
        for (var pressIndex = 0; pressIndex < frameKeys.PressCount; pressIndex++)
        {
            frameKeys.MarkUsed(pressIndex, KeyPressState.Typing);
        }

        return frameKeys;
    }

    public static FrameKeys Of(KeyboardState current, KeyboardState previous) => Of(DefaultGameActions, previous, current);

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
