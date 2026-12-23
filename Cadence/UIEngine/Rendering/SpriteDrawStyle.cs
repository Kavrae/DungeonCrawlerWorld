using Microsoft.Xna.Framework;

namespace UIEngine.Rendering;

/// <summary>How the sprite effect shades a draw, beyond its colour.</summary>
public enum SpriteDrawMode : byte
{
    /// <summary>The texel times the draw's colour, as SpriteBatch's default effect draws it.</summary>
    Plain = 0,

    /// <summary>Plain, then grey at the result's luminance: the colours go, the light and dark stay.</summary>
    Desaturate = 1,

    /// <summary>Plain, faded from full a pixel inside the quad's edge to nothing FadeDepthPixels further in: a glow within a rectangle, clear of a 1 px border on its edge.</summary>
    FadeInward = 2,

    /// <summary>Plain, faded from full against a rectangle FadeDepthPixels inside the quad's edge to nothing at that edge, and nothing within the rectangle: a glow around it, drawn on the rectangle grown by the depth.</summary>
    FadeOutward = 3,

    /// <summary>Not the texel: the batch's tile overlay (SpriteEffectTileOverlay) at each pixel -- the tile under it, its wash, fills and ring. Drawn as one quad over the overlay's grid.</summary>
    TileOverlay = 4,

    /// <summary>Plain, its strength reduced by the batch's glow under each pixel and never lit by it: a darkening that light cancels, full where there is none and gone under the brightest. Drawn with SpriteGlow.AtPixel.</summary>
    Shadow = 5,

    /// <summary>The draw's colour wherever the texel is painted, at the texel's alpha: a sprite's flat shape, drawn faintly over what hides it.</summary>
    Silhouette = 6,
}

/// <summary>Where a draw reads the batch's glow texture (SpriteEffectGlow), if at all.</summary>
public enum SpriteGlow : byte
{
    /// <summary>Unlit.</summary>
    None = 0,

    /// <summary>Lit by the glow under each pixel: a floor's full gradient.</summary>
    AtPixel = 1,

    /// <summary>Lit by the glow at one ground point (SpriteDrawStyle.GroundPoint): something standing takes the light of the ground it stands on, whole, and nothing it reaches over changes it.</summary>
    AtGroundPoint = 2,
}

/// <summary>What a draw asks of the sprite effect: carried in each SpriteEffectVertex, ignored by a SpriteBatch.</summary>
/// <param name="GroundPoint">For AtGroundPoint, the point in draw space the glow and light are read at -- the centre of the footprint's front tile.</param>
/// <param name="OutlineOnly">A glyph drawn as its one-pixel black outline -- the layer SpriteEffectBatch.DrawOutlinedString draws under the fill.</param>
/// <param name="FadeDepthPixels">For FadeInward and FadeOutward, how many screen pixels the fade runs over.</param>
/// <param name="LitByLight">Multiplied by the batch's light (SpriteEffectGlow.LightTexture) at the point the glow is read from -- each pixel, or the ground point for AtGroundPoint: darkened where it is dark, greyed where it is only remembered. Only a map's draws set it.</param>
public readonly record struct SpriteDrawStyle(SpriteDrawMode Mode, SpriteGlow Glow = SpriteGlow.None, Vector2 GroundPoint = default, bool OutlineOnly = false, byte FadeDepthPixels = 0, bool LitByLight = false)
{
    public static SpriteDrawStyle Plain => default;

    public static SpriteDrawStyle Desaturated => new(SpriteDrawMode.Desaturate);

    public SpriteDrawStyle WithGlowAtPixel() => this with { Glow = SpriteGlow.AtPixel, GroundPoint = default };

    public SpriteDrawStyle WithGlowAtGroundPoint(Vector2 groundPoint) => this with { Glow = SpriteGlow.AtGroundPoint, GroundPoint = groundPoint };

    public SpriteDrawStyle WithFade(SpriteDrawMode fadeMode, byte depthPixels) => this with { Mode = fadeMode, FadeDepthPixels = depthPixels };

    public SpriteDrawStyle WithLight() => this with { LitByLight = true };

    public SpriteEffectVertexStyle ToVertexStyle() => new((byte)Mode, (byte)Glow, FlagsOf(OutlineOnly, LitByLight), FadeDepthPixels, GroundPoint);

    private static byte FlagsOf(bool outlineOnly, bool litByLight) =>
        (byte)((outlineOnly ? SpriteEffectVertexStyle.OutlineOnlyFlag : 0) | (litByLight ? SpriteEffectVertexStyle.LitByLightFlag : 0));
}
