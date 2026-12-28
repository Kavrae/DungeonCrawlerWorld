using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>Draws the flat checkbox of a menu's or a tree's row: a plain outlined box, faded while disabled.</summary>
internal static class FlatCheckboxRenderer
{
    public const float Side = 12f;

    /// <summary>The checkbox's side and the gap after it.</summary>
    public const float Reserve = Side + 6f;

    /// <summary>How far the X's endpoints sit in from the box's edges.</summary>
    private const float CheckMarkInset = 2f;

    private const float CheckMarkThickness = 2f;
    private const float DisabledOpacity = 0.5f;

    /// <summary>Draws the box alone, for a highlight to go over before DrawMark.</summary>
    public static void DrawBox(SpriteEffectBatch batch, Rectangle box, bool isEnabled)
    {
        var opacity = OpacityOf(isEnabled);
        var (top, bottom, left, right) = BorderThickness.GetEdgeRectangles(box, BorderThickness.Uniform(Vector2.One));
        batch.FillRectangle(box, WindowPalette.FlatCheckboxBackground * opacity);
        BorderRenderer.Draw(batch, BorderStyle.Flat, WindowPalette.BorderColor * opacity, top, bottom, left, right);
    }

    /// <summary>Draws the X of a ticked box.</summary>
    public static void DrawMark(SpriteEffectBatch batch, Rectangle box, bool isEnabled) =>
        CrossRenderer.Draw(batch, new Vector2(box.X, box.Y), new Vector2(box.Width, box.Height), CheckMarkInset, CheckMarkThickness, MarkColor(isEnabled));

    public static Color MarkColor(bool isEnabled) => WindowPalette.BodyTextColor * OpacityOf(isEnabled);

    private static float OpacityOf(bool isEnabled) => isEnabled ? 1f : DisabledOpacity;
}
