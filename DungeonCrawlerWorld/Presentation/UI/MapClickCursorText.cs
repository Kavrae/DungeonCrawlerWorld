using UIEngine.UI;
using UIEngine.UI.Content;

namespace Presentation.UI;

/// <summary>The cursor text for what a left click on the map would do: "Inspect", "Force Move", "Open", "Loot", "Trade" or the default attack's name, or why it is refused (MapWindow.HoveredClick).</summary>
/// <remarks>
/// Updated once a frame after the windows, so it reads this frame's word. Shows nothing while a menu or details popup is
/// open: the next press only closes it and never reaches the map.
/// </remarks>
public sealed class MapClickCursorText(CursorTextContent cursorText, MapWindow mapWindow, UiLayerStack layers)
{
    private string? _shownText;

    /// <summary>Whether a click there now is refused, for the refusal cursor (MapClickRefusalInputHandler).</summary>
    public bool IsRefused { get; private set; }

    public void Update()
    {
        var click = layers.TopmostLightDismiss is null ? mapWindow.HoveredClick : default;
        IsRefused = click.IsRefused;
        var text = click.Text;
        if (text == _shownText)
        {
            return;
        }

        _shownText = text;
        if (text is null)
        {
            cursorText.HidePersistent(this);
            return;
        }

        cursorText.ShowPersistent(this, text);
    }
}
