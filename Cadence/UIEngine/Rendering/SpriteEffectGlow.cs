using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UIEngine.TileMaps;

namespace UIEngine.Rendering;

/// <summary>The light SpriteEffectBatch's lit draws read (SpriteGlow): a texture of one texel per tile, premultiplied, placed over a grid of tiles.</summary>
/// <remarks>
/// Transform maps a draw position to texel coordinates, so a tile's centre lands on its texel's centre and linear filtering
/// shades between them. A texel left transparent is a tile with no light; the effect lights nothing whose read point falls on one.
/// </remarks>
public readonly record struct SpriteEffectGlow(Texture2D? Texture, SpriteEffectTileTransform Transform, Vector2 TextureSize)
{
    public static SpriteEffectGlow None => default;

    /// <param name="tileToDraw">Where the grid's tiles are drawn.</param>
    /// <param name="firstTexelTile">The tile, in tileToDraw's coordinates, of the texture's first texel.</param>
    public static SpriteEffectGlow OverTileGrid(Texture2D texture, TileScreenTransform tileToDraw, Point firstTexelTile) =>
        new(texture, SpriteEffectTileTransform.Inverting(tileToDraw, firstTexelTile), new Vector2(texture.Width, texture.Height));
}
