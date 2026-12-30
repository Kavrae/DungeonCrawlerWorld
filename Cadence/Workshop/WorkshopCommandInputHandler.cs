using UIEngine.Input;
using UIEngine.UI;

namespace Workshop;

/// <summary>Runs a shell command on its hotkey, wherever focus is.</summary>
/// <remarks>
/// Held back while a menu window is open -- a question over everything, whose answer the command could change the
/// meaning of -- and, for a command that waits for one (WorkshopCommand.WaitsForOpenList), while an open list takes typed
/// text: a text box under its context menu isn't offered its own undo. Otherwise a text box with its own use for the key takes
/// it first: a search box undoes its own typing.
/// </remarks>
internal sealed class WorkshopCommandInputHandler(WorkshopCommand command, UiLayerStack layers, DropdownController dropdowns, IWorkshopStatus status) : IUiInputHandler
{
    private readonly KeyPressInputHandler _hotkey = new(command.Hotkey, () => command.Run(status), firesWhileTyping: true, command.Modifiers);

    public void HandleKeys(FrameKeys keys)
    {
        if (!layers.IsMenuModeActive && !(command.WaitsForOpenList && dropdowns.TakesTypedText))
        {
            _hotkey.HandleKeys(keys);
        }
    }
}
