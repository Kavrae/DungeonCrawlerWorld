using UIEngine.UI.Content;

namespace Presentation.UI;

/// <summary>Says at the cursor why ActionTargetingController refused an activation: "Denied while Paused", or a dodge with no way to go.</summary>
/// <remarks>Arming is allowed while paused, so the pause text answers only a confirm, a toggle switched, a dodge or something put down.</remarks>
public sealed class ActivationRefusalCursorText
{
    public ActivationRefusalCursorText(CursorTextContent cursorText, ActionTargetingController actionTargeting)
    {
        actionTargeting.ActivationDeniedWhilePaused += () => cursorText.Show(ActionTargetingController.DeniedWhilePausedText);
        actionTargeting.DodgeRefused += () => cursorText.Show(ActionTargetingController.DodgeRefusedText);
    }
}
