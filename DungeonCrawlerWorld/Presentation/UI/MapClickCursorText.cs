using UIEngine.UI;
using UIEngine.UI.Content;

namespace Presentation.UI;

/// <summary>The cursor text for what a click of the Move button on the map would do: "Inspect", "Force Move", "Open", "Loot", "Trade" or the default attack's name, or why it is refused (MapWindow.HoveredClick).</summary>
/// <remarks>
/// Updated once a frame after the windows, so it reads this frame's word. Shows nothing while a menu or details popup is
/// open: the next press only closes it and never reaches the map. Also says why Page Up or Page Down showed no other layer.
/// </remarks>
public sealed class MapClickCursorText
{
    private readonly CursorTextContent _cursorText;
    private readonly MapWindow _mapWindow;
    private readonly UiLayerStack _layers;
    private string? _shownText;

    public MapClickCursorText(CursorTextContent cursorText, MapWindow mapWindow, UiLayerStack layers)
    {
        _cursorText = cursorText;
        _mapWindow = mapWindow;
        _layers = layers;
        mapWindow.LayerViewRefused += () => cursorText.Show(MapWindow.LayerNotSensedText);
    }

    /// <summary>Whether a click there now is refused, for the refusal cursor (MapClickRefusalInputHandler).</summary>
    public bool IsRefused { get; private set; }

    public void Update()
    {
        var click = _layers.TopmostLightDismiss is null ? _mapWindow.HoveredClick : default;
        IsRefused = click.IsRefused;
        var text = click.Text;
        if (text == _shownText)
        {
            return;
        }

        _shownText = text;
        if (text is null)
        {
            _cursorText.HidePersistent(this);
            return;
        }

        _cursorText.ShowPersistent(this, text);
    }
}
