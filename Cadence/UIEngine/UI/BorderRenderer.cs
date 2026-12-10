using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>
/// Draws a border's four edges (see BorderThickness.GetEdgeRectangles for the geometry),
/// either as one flat color or as a light/dark bevel -- shared by Window and Button so both
/// get the same Outset/Inset look instead of each hand-rolling its own shading.
/// </summary>
public static class BorderRenderer
{
    private static Color LightBevelColor => WindowPalette.BevelLightColor;
    private static Color DarkBevelColor => WindowPalette.BevelDarkColor;
    private static readonly Color ContrastInnerColor = Color.LightGray;
    private static readonly Color ContrastOuterColor = Color.Black;

    /// <summary>flatColor only affects BorderStyle.Flat -- Outset/Inset/FlatContrast always use their own fixed color pairs, an independent two-color shading effect rather than a single overridable color. alphaMultiplier defaults to fully opaque -- HotbarContent's disabled-slot treatment is the one caller that passes a lower value, to fade a FlatContrast slot border along with everything else on that slot.</summary>
    public static void Draw<TTarget>(TTarget spriteBatch, BorderStyle style, Color flatColor, Rectangle top, Rectangle bottom, Rectangle left, Rectangle right, float alphaMultiplier = 1f)
        where TTarget : ISpriteDrawTarget
    {
        switch (style)
        {
            case BorderStyle.Flat:
                DrawFlat(spriteBatch, flatColor, top, bottom, left, right, alphaMultiplier);
                break;

            case BorderStyle.FlatContrast:
                DrawFlatContrast(spriteBatch, top, bottom, left, right, alphaMultiplier);
                break;

            case BorderStyle.Inset:
                DrawInset(spriteBatch, top, bottom, left, right, alphaMultiplier);
                break;

            case BorderStyle.Outset:
                DrawOutset(spriteBatch, top, bottom, left, right, alphaMultiplier);
                break;
        }
    }

    private static void DrawFlat<TTarget>(TTarget spriteBatch, Color flatColor, Rectangle top, Rectangle bottom, Rectangle left, Rectangle right, float alphaMultiplier)
        where TTarget : ISpriteDrawTarget
    {
        var borderColor = flatColor * alphaMultiplier;
        spriteBatch.FillRectangle(top, borderColor);
        spriteBatch.FillRectangle(bottom, borderColor);
        spriteBatch.FillRectangle(left, borderColor);
        spriteBatch.FillRectangle(right, borderColor);
    }

    /// <summary>Raised look: light catches the top-left as if lit from above, dark shadows the bottom-right.</summary>
    private static void DrawOutset<TTarget>(TTarget spriteBatch, Rectangle top, Rectangle bottom, Rectangle left, Rectangle right, float alphaMultiplier)
        where TTarget : ISpriteDrawTarget
    {
        var light = LightBevelColor * alphaMultiplier;
        var dark = DarkBevelColor * alphaMultiplier;
        spriteBatch.FillRectangle(top, light);
        spriteBatch.FillRectangle(left, light);
        spriteBatch.FillRectangle(bottom, dark);
        spriteBatch.FillRectangle(right, dark);
    }

    /// <summary>Pressed look: same lighting as Outset, reversed -- top-left now in shadow, bottom-right catching light.</summary>
    private static void DrawInset<TTarget>(TTarget spriteBatch, Rectangle top, Rectangle bottom, Rectangle left, Rectangle right, float alphaMultiplier)
        where TTarget : ISpriteDrawTarget
    {
        var dark = DarkBevelColor * alphaMultiplier;
        var light = LightBevelColor * alphaMultiplier;
        spriteBatch.FillRectangle(top, dark);
        spriteBatch.FillRectangle(left, dark);
        spriteBatch.FillRectangle(bottom, light);
        spriteBatch.FillRectangle(right, light);
    }

    /// <summary>
    /// A black ring around a light-grey ring -- each edge rect (drawn inward from the outer
    /// bounds, see BorderThickness.GetEdgeRectangles) splits in half along its thin axis: the
    /// half nearer the outside of bounds is black, the half nearer the content is light grey.
    /// Assumes an even thickness (2px is this style's whole point) -- an odd thickness still
    /// renders, just with the inner half getting the extra pixel rather than throwing.
    /// </summary>
    private static void DrawFlatContrast<TTarget>(TTarget spriteBatch, Rectangle top, Rectangle bottom, Rectangle left, Rectangle right, float alphaMultiplier)
        where TTarget : ISpriteDrawTarget
    {
        var outer = ContrastOuterColor * alphaMultiplier;
        var inner = ContrastInnerColor * alphaMultiplier;

        var topOuterHeight = top.Height / 2;
        spriteBatch.FillRectangle(new Rectangle(top.X, top.Y, top.Width, topOuterHeight), outer);
        spriteBatch.FillRectangle(new Rectangle(top.X, top.Y + topOuterHeight, top.Width, top.Height - topOuterHeight), inner);

        var bottomInnerHeight = bottom.Height / 2;
        spriteBatch.FillRectangle(new Rectangle(bottom.X, bottom.Y, bottom.Width, bottomInnerHeight), inner);
        spriteBatch.FillRectangle(new Rectangle(bottom.X, bottom.Y + bottomInnerHeight, bottom.Width, bottom.Height - bottomInnerHeight), outer);

        var leftOuterWidth = left.Width / 2;
        spriteBatch.FillRectangle(new Rectangle(left.X, left.Y, leftOuterWidth, left.Height), outer);
        spriteBatch.FillRectangle(new Rectangle(left.X + leftOuterWidth, left.Y, left.Width - leftOuterWidth, left.Height), inner);

        var rightInnerWidth = right.Width / 2;
        spriteBatch.FillRectangle(new Rectangle(right.X, right.Y, rightInnerWidth, right.Height), inner);
        spriteBatch.FillRectangle(new Rectangle(right.X + rightInnerWidth, right.Y, right.Width - rightInnerWidth, right.Height), outer);
    }
}