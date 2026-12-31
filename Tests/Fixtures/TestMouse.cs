using Microsoft.Xna.Framework.Input;
using UIEngine.Input;

namespace Tests.Fixtures;

internal static class TestMouse
{
    /// <summary>The mouse where at is, with only button down.</summary>
    public static MouseState Holding(MouseButton button, MouseState at = default)
    {
        return new MouseState(at.X, at.Y, at.ScrollWheelValue, StateOf(MouseButton.Left), StateOf(MouseButton.Middle), StateOf(MouseButton.Right), StateOf(MouseButton.Side1), StateOf(MouseButton.Side2));

        ButtonState StateOf(MouseButton each) => each == button ? ButtonState.Pressed : ButtonState.Released;
    }
}
