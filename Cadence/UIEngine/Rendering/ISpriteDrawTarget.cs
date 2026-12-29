using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace UIEngine.Rendering;

/// <summary>Where a sprite, a rectangle or a string is drawn: SpriteEffectBatch, or a test's recording target.</summary>
/// <remarks>The drawing helpers take it as a generic argument constrained to this interface, so a struct target is never boxed; SpriteDrawTargetExtensions adds SpriteBatch's call shapes to any of them.</remarks>
public interface ISpriteDrawTarget
{
    void Draw(Texture2D texture, Rectangle destination, Rectangle? source, Color color, SpriteDrawStyle style);

    /// <param name="origin">In source pixels, as SpriteBatch takes it: what position names and rotation turns about.</param>
    void Draw(Texture2D texture, Vector2 position, Rectangle? source, Color color, float rotation, Vector2 origin, Vector2 scale, SpriteEffects effects, SpriteDrawStyle style);

    /// <summary>Fills destination with color: a rectangle of one solid colour, shaded by style.</summary>
    /// <remarks>The target brings its own white texel, so nothing that draws a rectangle carries a texture for it.</remarks>
    void FillRectangle(Rectangle destination, Color color, SpriteDrawStyle style);

    /// <summary>Fills a size-by-size rectangle turned by rotation about normalizedOrigin, which sits at position -- a line at an angle.</summary>
    /// <param name="normalizedOrigin">The point of the rectangle position names and rotation turns about, as a fraction of its size.</param>
    void FillRectangle(Vector2 position, Vector2 size, float rotation, Vector2 normalizedOrigin, Color color, SpriteDrawStyle style);

    /// <summary>Fills the diamond whose corners are the midpoints of the box at topLeft of size: an isometric tile's ground.</summary>
    /// <remarks>A pixel is filled when its centre is inside, so diamonds sharing an edge never fill the same pixel. The target brings its own diamond, as it does its white texel.</remarks>
    void FillDiamond(Vector2 topLeft, Vector2 size, Color color, SpriteDrawStyle style);

    /// <summary>Fills a disc of radius about centre, its edge blended into what is behind it, so a small one still looks round.</summary>
    /// <remarks>One quad, so a see-through colour comes out even. The target brings its own disc, as it does its white texel.</remarks>
    void FillDisc(Vector2 centre, float radius, Color color, SpriteDrawStyle style);

    /// <summary>position moved to where its point lands on a whole pixel of the screen.</summary>
    /// <remarks>For what is drawn as several strings: moved once, and each placed whole pixels from there, they keep their places beside each other.</remarks>
    Vector2 SnapToWholePixel(Vector2 position);

    /// <summary>Whether anything drawn between top and bottom could show; a target that clips says no where its clip hides all of it.</summary>
    /// <remarks>For what draws many lines of text, which costs a walk over every glyph even where none is queued.</remarks>
    bool CouldShowBetween(float top, float bottom) => true;

    /// <param name="glyphSynthesis">What is done to each glyph's place and shape; None leaves them as the font has them.</param>
    void DrawString(SpriteFontBase font, string text, Vector2 position, Color color, SpriteDrawStyle style, GlyphSynthesis glyphSynthesis);

    /// <summary>text in fillColor with a one-pixel black outline, fill and outline faded together by alphaMultiplier -- ContrastTextRenderer's look, drawn however the target draws it best.</summary>
    /// <param name="position">Already a whole pixel (ContrastTextRenderer rounds it).</param>
    void DrawOutlinedString(SpriteFontBase font, string text, Vector2 position, Color fillColor, float alphaMultiplier, SpriteDrawStyle style);
}
