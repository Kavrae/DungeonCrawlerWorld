using Microsoft.Xna.Framework;

namespace UIEngine.Rendering;

/// <summary>How the sprite effect shades a draw, beyond its colour.</summary>
public enum SpriteDrawMode : byte
{
    /// <summary>The texel times the draw's colour, as SpriteBatch's default effect draws it.</summary>
    Plain = 0,

    /// <summary>Plain, then grey at the result's luminance: the colours go, the light and dark stay.</summary>
    Desaturate = 1,

    /// <summary>Plain, faded from full a pixel inside the quad's edge to nothing ModeParameter pixels further in: a glow within a rectangle, clear of a 1 px border on its edge.</summary>
    FadeInward = 2,

    /// <summary>Plain, faded from full against a rectangle ModeParameter pixels inside the quad's edge to nothing at that edge, and nothing within the rectangle: a glow around it, drawn on the rectangle grown by the depth.</summary>
    FadeOutward = 3,

    /// <summary>Not the texel: the batch's tile overlay (SpriteEffectTileOverlay) at each pixel -- the tile under it, its wash, fills and ring. Drawn as one quad over the overlay's grid.</summary>
    TileOverlay = 4,

    /// <summary>Plain, its strength reduced by the batch's glow under each pixel and never lit by it: a darkening that light cancels, full where there is none and gone under the brightest. Drawn with SpriteGlow.AtPixel.</summary>
    Shadow = 5,

    /// <summary>The draw's colour wherever the texel is painted, at the texel's alpha, and only where the SilhouetteMask draws just before it are: the part of a sprite's flat shape that something hides.</summary>
    Silhouette = 6,

    /// <summary>A floor's picture broken into moving clods with dark earth between them, wherever the batch's churn (SpriteEffectGlow.Churn) says the tile under it is churned, and nothing elsewhere. Drawn over the floor itself, with the same picture on the same tile and SpriteGlow.AtPixel.</summary>
    Churn = 7,

    /// <summary>The draw's colour in rings spreading from the quad's middle and fading toward its edge, ellipses on a quad that isn't square: drawn with FillRectangle, once for each source of a sound (WithSoundWaves).</summary>
    SoundWaves = 8,

    /// <summary>Plain, blurred over ModeParameter pixels each way; the draw spreads that far past its own edges (WithBlur). Not for outlined text, whose outline would blur over its fill.</summary>
    Blur = 9,

    /// <summary>Not the texel: the batch's areas (SpriteEffectGlow.Area) at each pixel -- the glow under it in the light, and over it, unlit, each area's line, gradient and ring. Drawn with FillRectangle as one quad over the tiles they cover.</summary>
    AreaIndicator = 10,

    /// <summary>Shows nothing: marks where the texel is painted, for the Silhouette draws after it. The first after any other draw starts a new mask.</summary>
    SilhouetteMask = 11,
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

    /// <summary>Unlit by the glow, but LitByLight reads the light at GroundPoint as AtGroundPoint does: something standing that auras don't colour.</summary>
    LightOnlyAtGroundPoint = 3,
}

/// <summary>What a draw asks of the sprite effect: carried in each SpriteEffectVertex, ignored by a SpriteBatch.</summary>
/// <param name="GroundPoint">For AtGroundPoint and LightOnlyAtGroundPoint, the point in draw space the glow and light are read at -- the centre of the footprint's front tile.</param>
/// <param name="OutlineOnly">A glyph drawn as its one-pixel black outline -- the layer SpriteEffectBatch.DrawOutlinedString draws under the fill.</param>
/// <param name="ModeParameter">What Mode measures: for FadeInward and FadeOutward, how many screen pixels the fade runs over; for SoundWaves, how far through a cycle they are, in 256ths; for Blur, its radius in screen pixels.</param>
/// <param name="LitByLight">Multiplied by the batch's light (SpriteEffectGlow.LightTexture) at the point the glow is read from -- each pixel, or the ground point for AtGroundPoint and LightOnlyAtGroundPoint: darkened where it is dark, greyed where it is only remembered. Only a map's draws set it.</param>
public readonly record struct SpriteDrawStyle(SpriteDrawMode Mode, SpriteGlow Glow = SpriteGlow.None, Vector2 GroundPoint = default, bool OutlineOnly = false, byte ModeParameter = 0, bool LitByLight = false)
{
    public static SpriteDrawStyle Plain => default;

    public static SpriteDrawStyle Desaturated => new(SpriteDrawMode.Desaturate);

    public SpriteDrawStyle WithGlowAtPixel() => this with { Glow = SpriteGlow.AtPixel, GroundPoint = default };

    public SpriteDrawStyle WithGlowAtGroundPoint(Vector2 groundPoint) => this with { Glow = SpriteGlow.AtGroundPoint, GroundPoint = groundPoint };

    public SpriteDrawStyle WithFade(SpriteDrawMode fadeMode, byte depthPixels) => this with { Mode = fadeMode, ModeParameter = depthPixels };

    /// <summary>Blurred over radiusPixels each way, SpriteEffectVertexStyle.MaximumBlurRadiusPixels at most.</summary>
    public SpriteDrawStyle WithBlur(byte radiusPixels) => this with { Mode = SpriteDrawMode.Blur, ModeParameter = Math.Min(radiusPixels, SpriteEffectVertexStyle.MaximumBlurRadiusPixels) };

    /// <summary>Rings of sound phase of the way through their cycle; a phase one more or less is the same.</summary>
    public SpriteDrawStyle WithSoundWaves(float phase) =>
        this with { Mode = SpriteDrawMode.SoundWaves, ModeParameter = (byte)(int)((phase - MathF.Floor(phase)) * SpriteEffectVertexStyle.SoundWavePhaseSteps) };

    public SpriteDrawStyle WithLight() => this with { LitByLight = true };

    public SpriteEffectVertexStyle ToVertexStyle() => new((byte)Mode, (byte)Glow, FlagsOf(OutlineOnly, LitByLight), ModeParameter, GroundPoint);

    private static byte FlagsOf(bool outlineOnly, bool litByLight) =>
        (byte)((outlineOnly ? SpriteEffectVertexStyle.OutlineOnlyFlag : 0) | (litByLight ? SpriteEffectVertexStyle.LitByLightFlag : 0));
}
