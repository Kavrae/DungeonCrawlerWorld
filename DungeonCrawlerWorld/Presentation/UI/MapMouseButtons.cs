using UIEngine.Input;

namespace Presentation.UI;

/// <summary>A mouse button the player can choose for the map.</summary>
public enum MapMouseButton : byte
{
    Left,
    Right,
}

/// <summary>What a mouse button does on the map now.</summary>
public enum MapMouseAction : byte
{
    /// <summary>Nothing is armed: walks, attacks and opens, and with Ctrl inspects.</summary>
    Move,

    /// <summary>Uses what is armed.</summary>
    Confirm,

    /// <summary>Cancels what is armed or pending, and with nothing to cancel opens the context menu.</summary>
    CancelOrMenu,
}

/// <summary>Which mouse button does what on the map: the player's Move With and Confirm With settings, and all that follows from them.</summary>
/// <remarks>The modifier keys go with the action, not the button. Windows, the hotbar and drags always use the left button.</remarks>
public sealed class MapMouseButtons
{
    public MapMouseButton MoveButton { get; set; } = MapMouseButton.Left;

    public MapMouseButton ConfirmButton { get; set; } = MapMouseButton.Left;

    /// <summary>The button that drags the camera in Admin Mode: the one that doesn't move.</summary>
    public MapMouseButton PanButton => MoveButton == MapMouseButton.Left ? MapMouseButton.Right : MapMouseButton.Left;

    /// <summary>The map's button binding names; null when the map can't use it.</summary>
    public static MapMouseButton? ButtonOf(InputBinding binding) => binding switch
    {
        { Modifiers: not KeyModifiers.None } => null,
        { Button: MouseButton.Left } => MapMouseButton.Left,
        { Button: MouseButton.Right } => MapMouseButton.Right,
        _ => null,
    };

    public MapMouseAction ActionOf(MapMouseButton button, bool isAnythingArmed)
    {
        if (isAnythingArmed)
        {
            return button == ConfirmButton ? MapMouseAction.Confirm : MapMouseAction.CancelOrMenu;
        }

        return button == MoveButton ? MapMouseAction.Move : MapMouseAction.CancelOrMenu;
    }
}
