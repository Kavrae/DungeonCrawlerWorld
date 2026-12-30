using Microsoft.Xna.Framework.Input;
using UIEngine.Input;

namespace Presentation.Input;

/// <summary>F12 flips AdminMode.IsOn -- Debug builds only, compiled out in Release so the hotkey doesn't exist there; it fires even while something takes typed text.</summary>
public sealed class AdminModeInputHandler : IUiInputHandler
{
    public void HandleKeys(FrameKeys keys)
    {
#if DEBUG
        if (keys.TryTake(Keys.F12, whileTyping: true))
        {
            AdminMode.IsOn = !AdminMode.IsOn;
        }
#endif
    }
}
