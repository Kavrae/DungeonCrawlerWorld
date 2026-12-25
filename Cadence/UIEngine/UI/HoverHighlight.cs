using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>How a hovered control shows it: one look for buttons, checkboxes and the filter button alike.</summary>
public static class HoverHighlight
{
    private static ElementHighlight Shade => ElementHighlight.Fill(WindowPalette.HoverDark);

    private static ElementHighlight Outline => ElementHighlight.Outline(WindowPalette.HoverBorderColor);

    private static bool HasOutline => WindowPalette.HoverBorderColor.A != 0;

    /// <summary>Adds the highlight of a control that lights as a whole: a shade of WindowPalette.HoverDark, outlined with WindowPalette.HoverBorderColor when that isn't transparent.</summary>
    public static void AddTo(List<ElementHighlight> highlights)
    {
        highlights.Add(Shade);
        if (HasOutline)
        {
            highlights.Add(Outline);
        }
    }

    /// <summary>Draws the same highlight over area, for a control that lights only a part of itself.</summary>
    public static void Draw<TTarget>(TTarget target, Rectangle area)
        where TTarget : ISpriteDrawTarget
    {
        Shade.Draw(target, area, area);
        if (HasOutline)
        {
            Outline.Draw(target, area, area);
        }
    }

    /// <summary>The colour text is drawn in over the highlight: WindowPalette.HoverTextColor, or textColor when that is transparent.</summary>
    public static Color TextColorOver(Color textColor) => WindowPalette.HoverTextColor.A == 0 ? textColor : WindowPalette.HoverTextColor;
}
