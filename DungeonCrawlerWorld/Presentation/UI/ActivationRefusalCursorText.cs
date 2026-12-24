using UIEngine.UI.Content;

namespace Presentation.UI;

/// <summary>Says at the cursor why ActionTargetingController refused an activation: "Denied while Paused", a dodge with no way to go, a map layer that can't be moved to or reached, or a wall with nothing beside it to aim at.</summary>
/// <remarks>Arming is allowed while paused, so the pause text answers only a confirm, a toggle switched, a dodge or something put down.</remarks>
public sealed class ActivationRefusalCursorText
{
    public ActivationRefusalCursorText(CursorTextContent cursorText, ActionTargetingController actionTargeting)
    {
        actionTargeting.ActivationDeniedWhilePaused += () => cursorText.Show(ActionTargetingController.DeniedWhilePausedText);
        actionTargeting.DodgeRefused += () => cursorText.Show(ActionTargetingController.DodgeRefusedText);
        actionTargeting.AimRefused += text => cursorText.Show(text);
    }
}
