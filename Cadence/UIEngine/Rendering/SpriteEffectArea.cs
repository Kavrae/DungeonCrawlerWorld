using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace UIEngine.Rendering;

/// <summary>The areas marked on the ground, tile by tile, for SpriteDrawMode.AreaIndicator draws: a texture over the same tiles as the glow it is set with, and each look's colour.</summary>
/// <remarks>
/// An area has one of three looks, told apart without their colours too: solid (a solid line, rings moving outward), dashed (a
/// dashed line, rings moving inward) and thin (a thin line alone). Areas sharing a look share one outline.
/// IsHatched turns the dashed look into a hatched one: a solid line and diagonal stripes, its rings moving outward.
/// </remarks>
/// <param name="Texture">One texel per tile (TexelOf). Null for none, and an AreaIndicator draw then draws nothing.</param>
/// <param name="RingPhase">How far through its cycle the ring is, 0 to 1: it crosses the edge's tiles in the first half and rests for the second. 0 for no ring.</param>
/// <param name="IsHatched">Whether DashedColor's areas are hatched rather than dashed.</param>
public readonly record struct SpriteEffectArea(Texture2D? Texture, Color SolidColor, Color DashedColor, Color ThinColor, float RingPhase, bool IsHatched = false)
{
    /// <summary>The deepest a texel can say a tile is: AreaDepthLevels in the shader.</summary>
    public const int MaximumDepth = 3;

    private const int ByteStepPerTile = byte.MaxValue / MaximumDepth;

    public static SpriteEffectArea None => default;

    /// <summary>A tile's texel.</summary>
    /// <param name="solidDepth">How many tiles deep it is inside solid areas: 0 outside them, 1 beside a tile that is outside, MaximumDepth at most.</param>
    /// <param name="isDrawn">Whether the indicator shows on the tile at all.</param>
    public static Color TexelOf(int solidDepth, int dashedDepth, int thinDepth, bool isDrawn) =>
        new(solidDepth * ByteStepPerTile, dashedDepth * ByteStepPerTile, thinDepth * ByteStepPerTile, isDrawn ? byte.MaxValue : 0);
}
