using Microsoft.Xna.Framework;
using Presentation.UI;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.Input;

/// <summary>The refusal cursor over the map where a click of the Move button would be refused: Alt held over a blocked tile (MapClickCursorText.IsRefused).</summary>
public sealed class MapClickRefusalInputHandler(MapClickCursorText mapClickCursorText) : IUiInputHandler
{
    public bool IsInputRefusedAt(Element? hoveredElement, Point position) => hoveredElement is MapWindow && mapClickCursorText.IsRefused;
}
