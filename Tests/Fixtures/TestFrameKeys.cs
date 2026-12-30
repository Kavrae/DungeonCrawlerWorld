using Microsoft.Xna.Framework.Input;
using UIEngine.Input;

namespace Tests.Fixtures;

/// <summary>One frame's keys as UiInputController hands them to an input handler, without one.</summary>
internal static class TestFrameKeys
{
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

    public static FrameKeys Of(KeyboardState current, KeyboardState previous)
    {
        var frameKeys = new FrameKeys();
        frameKeys.Begin(current, previous);
        return frameKeys;
    }
}
