using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UIEngine.TileMaps;

namespace UIEngine.Rendering;

/// <summary>The light SpriteEffectBatch's lit draws read (SpriteGlow, SpriteDrawStyle.LitByLight): textures of one texel per tile, placed over a grid of tiles.</summary>
/// <remarks>
/// <para>
/// Transform maps a draw position to texel coordinates, so a tile's centre lands on its texel's centre and linear filtering
/// shades between them. Texture is the glow, premultiplied: a texel left transparent is a tile with no glow, and the effect
/// glows nothing whose read point falls on one.
/// </para>
/// <para>
/// LightTexture, if any, is the same size over the same tiles: what a LitByLight draw is multiplied by. A texel's colour is
/// the light on the tile (black where it is dark) and its alpha how fully the tile's colours show (opaque for a tile seen
/// now, clear for one only remembered, drawn grey). A tile whose texel isn't opaque is read as its own texel alone, so light
/// never filters onto a tile it doesn't reach. With no LightTexture, LitByLight draws are unchanged.
/// </para>
/// <para>
/// Churn, if any, covers the same tiles too: what SpriteDrawMode.Churn draws read. So does Area, for SpriteDrawMode.AreaIndicator.
/// </para>
/// </remarks>
public readonly record struct SpriteEffectGlow(Texture2D? Texture, SpriteEffectTileTransform Transform, Vector2 TextureSize, Texture2D? LightTexture = null, SpriteEffectChurn Churn = default, SpriteEffectArea Area = default)
{
    public static SpriteEffectGlow None => default;

    /// <summary>Whether it covers any tiles: with a glow, or with an area alone.</summary>
    public bool IsPlaced => Texture is not null || Area.Texture is not null;

    /// <param name="tileToDraw">Where the grid's tiles are drawn.</param>
    /// <param name="firstTexelTile">The tile, in tileToDraw's coordinates, of the texture's first texel.</param>
    /// <param name="lightTexture">The light over the same tiles, the same size as texture; null for none.</param>
    public static SpriteEffectGlow OverTileGrid(Texture2D texture, TileScreenTransform tileToDraw, Point firstTexelTile, Texture2D? lightTexture = null) =>
        new(texture, SpriteEffectTileTransform.Inverting(tileToDraw, firstTexelTile), new Vector2(texture.Width, texture.Height), lightTexture);

    /// <summary>Only an area, with no glow to fill it and no light.</summary>
    /// <param name="area">An area with a texture.</param>
    /// <param name="tileToDraw">Where the grid's tiles are drawn.</param>
    /// <param name="firstTexelTile">The tile, in tileToDraw's coordinates, of the area's first texel.</param>
    public static SpriteEffectGlow OfAreaAlone(SpriteEffectArea area, TileScreenTransform tileToDraw, Point firstTexelTile) =>
        new(null, SpriteEffectTileTransform.Inverting(tileToDraw, firstTexelTile), new Vector2(area.Texture!.Width, area.Texture.Height), Area: area);
}
