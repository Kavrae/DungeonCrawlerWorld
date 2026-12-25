using System.Runtime.InteropServices;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace UIEngine.Rendering;

/// <summary>One corner of a quad SpriteEffectBatch draws: SpriteBatch's position, colour and texture coordinate, plus the draw's style for the sprite effect.</summary>
/// <remarks>Its layout is half of a contract whose other half is Shaders/SpriteUber.fx's input; Version is what an effect declares as VertexVersion, so an effect built for another layout is refused (SpriteEffectService).</remarks>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct SpriteEffectVertex : IVertexType
{
    public const float Version = 10f;

    public static readonly VertexDeclaration Declaration = new(
        new VertexElement(0, VertexElementFormat.Vector2, VertexElementUsage.Position, 0),
        new VertexElement(8, VertexElementFormat.Color, VertexElementUsage.Color, 0),
        new VertexElement(12, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 0),
        new VertexElement(20, VertexElementFormat.Color, VertexElementUsage.TextureCoordinate, 1),
        new VertexElement(24, VertexElementFormat.Vector2, VertexElementUsage.TextureCoordinate, 2),
        new VertexElement(32, VertexElementFormat.Short4, VertexElementUsage.TextureCoordinate, 3),
        new VertexElement(40, VertexElementFormat.NormalizedShort4, VertexElementUsage.TextureCoordinate, 4));

    public Vector2 Position;

    /// <summary>Tint times alpha, premultiplied -- what SpriteBatch takes as a draw's colour.</summary>
    public Color Color;

    public Vector2 TextureCoordinate;

    /// <summary>SpriteDrawStyle.ToVertexStyle: the mode, the glow, the flags (a glyph's outline layer, lit by the light), a fade's depth, and the ground point.</summary>
    public SpriteEffectVertexStyle Style;

    /// <summary>The rectangle outside which the effect draws nothing, in draw space.</summary>
    public SpriteEffectClipRectangle Clip;

    /// <summary>The part of the texture the draw may read; set only for a mode that reads away from its own texel.</summary>
    public SpriteEffectSourceBounds SourceBounds;

    readonly VertexDeclaration IVertexType.VertexDeclaration => Declaration;
}

/// <summary>A clip rectangle as SpriteEffectVertex carries it: left and top inclusive, right and bottom exclusive, whole pixels in draw space.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct SpriteEffectClipRectangle(short Left, short Top, short Right, short Bottom)
{
    /// <summary>Wider than any render target: nothing is clipped.</summary>
    public static SpriteEffectClipRectangle None => new(short.MinValue, short.MinValue, short.MaxValue, short.MaxValue);

    public static SpriteEffectClipRectangle From(Rectangle rectangle) =>
        new(ClampToShort(rectangle.Left), ClampToShort(rectangle.Top), ClampToShort(rectangle.Right), ClampToShort(rectangle.Bottom));

    private static short ClampToShort(int value) => (short)Math.Clamp(value, short.MinValue, short.MaxValue);
}

/// <summary>The edges of a sprite's cell in its texture as SpriteEffectVertex carries them: texture coordinates, 0 to 1 over the short's positive range.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct SpriteEffectSourceBounds(short Left, short Top, short Right, short Bottom)
{
    /// <summary>normalizedSource (x, y, width, height as fractions of the texture) drawn in by half a texel, so a filtered read at an edge takes nothing from the next cell.</summary>
    public static SpriteEffectSourceBounds Within(Vector4 normalizedSource, Point textureSize)
    {
        var halfTexel = new Vector2(0.5f / textureSize.X, 0.5f / textureSize.Y);
        return new SpriteEffectSourceBounds(
            ToShort(normalizedSource.X + halfTexel.X),
            ToShort(normalizedSource.Y + halfTexel.Y),
            ToShort(normalizedSource.X + normalizedSource.Z - halfTexel.X),
            ToShort(normalizedSource.Y + normalizedSource.W - halfTexel.Y));
    }

    private static short ToShort(float textureCoordinate) => (short)MathF.Round(Math.Clamp(textureCoordinate, 0f, 1f) * short.MaxValue);
}

/// <summary>A SpriteDrawStyle as SpriteEffectVertex carries it: four bytes the shader reads normalized (a Color element) and the ground point.</summary>
/// <param name="Flags">OutlineOnlyFlag and LitByLightFlag, or'd.</param>
/// <param name="ModeParameter">What Mode measures: a fade's depth in pixels, how far through their cycle SoundWaves are, for Churn the mip level its picture is read at (MipLevelOf), or for Blur its radius and mip level (BlurParameterOf).</param>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly record struct SpriteEffectVertexStyle(byte Mode, byte Glow, byte Flags, byte ModeParameter, Vector2 GroundPoint)
{
    /// <summary>The widest blur ModeParameter has room for beside its mip level.</summary>
    public const byte MaximumBlurRadiusPixels = BlurMipLevelStride - 1;

    /// <summary>What each half mip level adds to a blur's ModeParameter: BlurMipLevelStride in the shader.</summary>
    public const int BlurMipLevelStride = 16;

    /// <summary>How finely a cycle of sound waves is carried: SoundWavePhaseSteps in the shader.</summary>
    public const int SoundWavePhaseSteps = 256;

    /// <summary>How finely a mip level is carried: ChurnMipLevelSteps in the shader.</summary>
    private const int MipLevelSteps = 16;

    /// <summary>A blur of radiusPixels of a source sourcePixels wide drawn drawnPixels wide: the radius, and the half mip levels at which reads half the radius apart miss nothing between them.</summary>
    public static byte BlurParameterOf(byte radiusPixels, float sourcePixels, float drawnPixels, bool hasMipLevels)
    {
        var sourcePixelsPerRead = drawnPixels > 0f ? sourcePixels / drawnPixels * radiusPixels / 2f : 0f;
        var halfMipLevels = hasMipLevels && sourcePixelsPerRead > 1f ? (int)MathF.Round(MathF.Log2(sourcePixelsPerRead) * 2f) : 0;
        return (byte)(radiusPixels + BlurMipLevelStride * Math.Min(halfMipLevels, byte.MaxValue / BlurMipLevelStride));
    }

    /// <summary>The mip level for a source sourcePixels wide drawn drawnPixels wide, in MipLevelSteps to a level: 0 where it isn't shrunk.</summary>
    public static byte MipLevelOf(float sourcePixels, float drawnPixels) =>
        drawnPixels > 0f && sourcePixels > drawnPixels ? (byte)Math.Min(byte.MaxValue, MathF.Round(MathF.Log2(sourcePixels / drawnPixels) * MipLevelSteps)) : (byte)0;

    public const byte OutlineOnlyFlag = 1;

    public const byte LitByLightFlag = 2;
}
