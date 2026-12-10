using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>How a hovered control shows it: one look for buttons, checkboxes and the filter button alike.</summary>
public static class HoverHighlight
{
    /// <summary>Shades area with WindowPalette.HoverDark and outlines it with WindowPalette.HoverBorderColor, when that isn't transparent.</summary>
    public static void Draw<TTarget>(TTarget target, Rectangle area)
        where TTarget : ISpriteDrawTarget
    {
        target.FillRectangle(area, WindowPalette.HoverDark);
        if (WindowPalette.HoverBorderColor.A == 0)
        {
            return;
        }

        var (top, bottom, left, right) = BorderThickness.GetEdgeRectangles(area, BorderThickness.Uniform(Vector2.One));
        BorderRenderer.Draw(target, BorderStyle.Flat, WindowPalette.HoverBorderColor, top, bottom, left, right);
    }

    /// <summary>The colour text is drawn in over the highlight: WindowPalette.HoverTextColor, or textColor when that is transparent.</summary>
    public static Color TextColorOver(Color textColor) => WindowPalette.HoverTextColor.A == 0 ? textColor : WindowPalette.HoverTextColor;
}
