using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.UI;

namespace Workshop;

/// <summary>Runs a shell command on its hotkey, wherever focus is.</summary>
/// <remarks>
/// Held back while a menu window is open -- a question over everything, whose answer the command could change the
/// meaning of -- and, for a command that leaves its hotkey to a text box (WorkshopCommand.IsLeftToTextBox), while one is typed in.
/// </remarks>
internal sealed class WorkshopCommandInputHandler(WorkshopCommand command, UiLayerStack layers, IWorkshopStatus status) : IUiInputHandler
{
    private readonly KeyPressInputHandler _hotkey = new(command.Hotkey, () => command.Run(status), firesWhileTyping: true, command.Modifiers);

    public void HandleKeys(KeyboardState current, KeyboardState previous, bool isTakingTypedText)
    {
        if (layers.IsMenuModeActive || (isTakingTypedText && command.IsLeftToTextBox?.Invoke() == true))
        {
            return;
        }

        _hotkey.HandleKeys(current, previous, isTakingTypedText);
    }
}
