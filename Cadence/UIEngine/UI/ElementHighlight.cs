using Microsoft.Xna.Framework;
using UIEngine.Rendering;

namespace UIEngine.UI;

/// <summary>One mark an element draws over its fill or its content to show its state -- a hover shade, a selected outline, an armed glow.</summary>
/// <remarks>
/// Asked for at every draw (Element.AddHighlightsUnderContent, AddHighlightsOverContent) and never held, so none outlives the state it shows.
/// A fill, an outline and an inward glow lie inside the element's border, which stays crisp; an outward glow starts at its outer edge.
/// </remarks>
public readonly record struct ElementHighlight
{
    private enum HighlightShape : byte
    {
        Fill,
        Outline,
        Glow,
    }

    private HighlightShape Shape { get; init; }

    private GlowMode GlowMode { get; init; }

    private float GlowStrength { get; init; }

    private Color Color { get; init; }

    /// <summary>A flat wash of color.</summary>
    public static ElementHighlight Fill(Color color) => new() { Shape = HighlightShape.Fill, Color = color };

    /// <summary>A one pixel outline.</summary>
    public static ElementHighlight Outline(Color color) => new() { Shape = HighlightShape.Outline, Color = color };

    /// <summary>A steady glow, as GlowRenderer draws it.</summary>
    /// <param name="strength">What the glow's alpha is multiplied by.</param>
    public static ElementHighlight Glow(Color color, GlowMode mode, float strength = 1f) => new() { Shape = HighlightShape.Glow, Color = color, GlowMode = mode, GlowStrength = strength };

    /// <param name="areaInsideBorder">The element inside its border.</param>
    /// <param name="outerBounds">The whole element, its border included.</param>
    public void Draw<TTarget>(TTarget target, Rectangle areaInsideBorder, Rectangle outerBounds)
        where TTarget : ISpriteDrawTarget
    {
        switch (Shape)
        {
            case HighlightShape.Fill:
                target.FillRectangle(areaInsideBorder, Color);
                break;

            case HighlightShape.Outline:
                var (top, bottom, left, right) = BorderThickness.GetEdgeRectangles(areaInsideBorder, BorderThickness.Uniform(Vector2.One));
                BorderRenderer.Draw(target, BorderStyle.Flat, Color, top, bottom, left, right);
                break;

            case HighlightShape.Glow when GlowMode == GlowMode.InteriorAndExteriorFade:
                GlowRenderer.Draw(target, outerBounds, Color, GlowMode.ExteriorFade, GlowStrength);
                GlowRenderer.Draw(target, areaInsideBorder, Color, GlowMode.InteriorFade, GlowStrength);
                break;

            case HighlightShape.Glow:
                GlowRenderer.Draw(target, GlowMode == GlowMode.ExteriorFade ? outerBounds : areaInsideBorder, Color, GlowMode, GlowStrength);
                break;
        }
    }
}
