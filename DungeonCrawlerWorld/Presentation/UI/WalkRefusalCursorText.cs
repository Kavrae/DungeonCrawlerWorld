using UIEngine.UI.Content;

namespace Presentation.UI;

/// <summary>Says at the cursor why a walk was refused (PlayerMovementController.WalkRefused): "Denied while Paused", a windup under way, or a waiting use walked out of its reach.</summary>
public sealed class WalkRefusalCursorText
{
    public WalkRefusalCursorText(CursorTextContent cursorText, PlayerMovementController playerMovement) =>
        playerMovement.WalkRefused += text => cursorText.Show(text);
}
