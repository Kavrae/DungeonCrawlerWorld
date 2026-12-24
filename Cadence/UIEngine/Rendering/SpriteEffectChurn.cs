using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace UIEngine.Rendering;

/// <summary>How churned the ground is, tile by tile, for SpriteDrawMode.Churn draws: a texture over the same tiles as the glow it is set with.</summary>
/// <param name="Texture">One texel per tile, its alpha how churned the tile is. Null for none, and a Churn draw then draws nothing.</param>
/// <param name="FirstTile">The map tile of the first texel, so the broken ground stays on its tiles as the grid moves over the map.</param>
/// <param name="Phase">How far through its cycle the churning is, 0 to 1; the cycle joins up, so 1 looks as 0 does.</param>
public readonly record struct SpriteEffectChurn(Texture2D? Texture, Point FirstTile, float Phase)
{
    /// <summary>How many tiles the pattern of clods runs before it repeats: ChurnPeriodTiles in the shader.</summary>
    public const int PeriodTiles = 64;

    public static SpriteEffectChurn None => default;

    /// <summary>FirstTile within one repeat of the pattern, small enough for the shader to work with exactly wherever on the map it is.</summary>
    public Vector2 WrappedFirstTile => new(Wrap(FirstTile.X), Wrap(FirstTile.Y));

    private static int Wrap(int tile) => (tile % PeriodTiles + PeriodTiles) % PeriodTiles;
}
