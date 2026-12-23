using Microsoft.Xna.Framework;

namespace Presentation.UI.ColorPalettes;

/// <summary>What the map shows for the pointer and for what is hidden behind something: the hovered tile's outline, the silhouettes and the item labels.</summary>
internal static class MapPointerPalette
{
    public static readonly Color HoveredOutlineColor = Color.White * 0.55f;

    public static readonly Color PlayerSilhouetteColor = new(130, 200, 255);
    public static readonly Color InspectedSilhouetteColor = GameWindowPalette.Selected;
    public const float SilhouetteOpacity = 0.35f;

    public static readonly Color ItemLabelBackgroundColor = new Color(12, 12, 16) * 0.8f;
    public static readonly Color HoveredItemLabelBackgroundColor = new Color(70, 70, 90) * 0.95f;
    public static readonly Color ItemLabelTextColor = Color.White;
}
