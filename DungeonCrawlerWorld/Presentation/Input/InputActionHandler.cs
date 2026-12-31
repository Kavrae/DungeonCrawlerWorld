using UIEngine.Input;

namespace Presentation.Input;

/// <summary>An input action that does one thing when pressed, wherever focus is.</summary>
/// <remarks>Not gated on menu mode, like Tab and Escape. Never fires on a press something else used.</remarks>
public sealed class InputActionHandler(InputAction action, Action onPressed) : IUiInputHandler
{
    public void HandleKeys(FrameKeys keys)
    {
        if (keys.TryTake(action))
        {
            onPressed();
        }
    }
}
