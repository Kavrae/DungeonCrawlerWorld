using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.UI;

/// <summary>Left Alt tapped on its own switches the targeting mode (TargetingModeSwitch); held for a left press, it is the press's Force Move modifier and switches nothing.</summary>
/// <remarks>The switch comes as the key is let go, once no press has happened while it was held. Ignored while something takes typed text, as a hotkey is.</remarks>
public sealed class TargetingModeKeyInputHandler(TargetingModeSwitch targetingModeSwitch) : IUiInputHandler
{
    private bool _isTapPending;

    public void HandleKeys(KeyboardState current, KeyboardState previous, bool isTakingTypedText)
    {
        if (isTakingTypedText)
        {
            _isTapPending = false;
            return;
        }

        if (Element.WasKeyPressed(current, previous, Keys.LeftAlt))
        {
            _isTapPending = true;
            return;
        }

        if (_isTapPending && current.IsKeyUp(Keys.LeftAlt) && previous.IsKeyDown(Keys.LeftAlt))
        {
            _isTapPending = false;
            targetingModeSwitch.Switch();
        }
    }

    public void OnPress(Element? pressedElement, Point position) => _isTapPending = false;
}
