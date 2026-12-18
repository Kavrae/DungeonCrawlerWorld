using UIEngine.UI.Content;

namespace Presentation.UI;

/// <summary>Says at the cursor why a walk was refused (PlayerMovementController.WalkRefused): "Denied while Paused", or a windup under way.</summary>
public sealed class WalkRefusalCursorText
{
    public WalkRefusalCursorText(CursorTextContent cursorText, PlayerMovementController playerMovement) =>
        playerMovement.WalkRefused += text => cursorText.Show(text);
}
