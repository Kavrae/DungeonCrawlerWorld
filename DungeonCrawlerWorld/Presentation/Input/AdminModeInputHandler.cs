using UIEngine.Input;

namespace Presentation.Input;

/// <summary>GameInputActions.ToggleAdminMode flips AdminMode.IsOn -- Debug builds only, compiled out in Release so the hotkey doesn't exist there; it fires even while something takes typed text.</summary>
public sealed class AdminModeInputHandler : IUiInputHandler
{
    public void HandleKeys(FrameKeys keys)
    {
#if DEBUG
        if (keys.TryTake(GameInputActions.ToggleAdminMode))
        {
            AdminMode.IsOn = !AdminMode.IsOn;
        }
#endif
    }
}
