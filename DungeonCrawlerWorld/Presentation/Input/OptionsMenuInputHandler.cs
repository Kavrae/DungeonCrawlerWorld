using Presentation.UI.Options;
using UIEngine.Input;

namespace Presentation.Input;

/// <summary>Escape for the options menu: opens it when there was nothing to cancel or close, and closes the window beside it before the menu itself.</summary>
public sealed class OptionsMenuInputHandler(OptionsMenuController optionsMenu) : IUiInputHandler
{
    public bool TryConsumeEscape() => optionsMenu.TryCloseWindowBehindMenu();

    public void OnEscapeUnused() => optionsMenu.OpenMenu();
}
