using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using UIEngine.TileMaps;

namespace UIEngine.Rendering;

/// <summary>What SpriteEffectBatch's TileOverlay draws read: a texture of TexelsPerTile texels per tile, a row per row of tiles, placed over a grid of tiles.</summary>
/// <remarks>
/// <para>
/// A tile's texels, left to right: a flat wash over the whole tile; up to FillsPerTile fills, each covering the tile from its
/// bottom up to a fraction of its height; a ring, faded inward from the tile's edge; and the fractions -- the fills' in red and
/// green, the ring's depth in pixels in blue. Colours are premultiplied, and the effect lays them over each other in that
/// order. A tile with nothing is transparent.
/// </para>
/// <para>
/// Transform maps a draw position to tile coordinates, so the texture's first tile spans [0, 1) on both axes; TilePixels is a
/// tile's size on screen along each axis, which a ring's depth is measured in. Rise is the way a fill rises: xy the direction in tile coordinates that runs down the screen, scaled so a point's dot with it is 0 at the tile's top and 1 at its bottom (the bottom edge in 3/4, the south corner in isometric), and z the tile's height on screen, which the rise is measured in.
/// </para>
/// </remarks>
public readonly record struct SpriteEffectTileOverlay(Texture2D? Texture, SpriteEffectTileTransform Transform, Vector2 TilePixels, Vector3 Rise, Vector2 TextureSize)
{
    public const int TexelsPerTile = 5;
    public const int WashTexel = 0;
    public const int FirstFillTexel = 1;
    public const int FillsPerTile = 2;
    public const int RingTexel = FirstFillTexel + FillsPerTile;
    public const int FractionsTexel = 4;

    public static SpriteEffectTileOverlay None => default;

    /// <param name="tileToDraw">Where the grid's tiles are drawn.</param>
    /// <param name="firstTile">The tile, in tileToDraw's coordinates, of the texture's first tile.</param>
    public static SpriteEffectTileOverlay OverTileGrid(Texture2D texture, TileScreenTransform tileToDraw, Point firstTile) =>
        new(texture, SpriteEffectTileTransform.Inverting(tileToDraw, firstTile), new Vector2(tileToDraw.XAxis.Length(), tileToDraw.YAxis.Length()), RiseOf(tileToDraw), new Vector2(texture.Width, texture.Height));

    /// <summary>The way a fill rises over a tile drawn by tileToDraw: see Rise.</summary>
    public static Vector3 RiseOf(TileScreenTransform tileToDraw)
    {
        var down = new Vector2(Math.Abs(tileToDraw.XAxis.Y), Math.Abs(tileToDraw.YAxis.Y));
        var height = down.X + down.Y;
        return height > 0f ? new Vector3(down / height, height) : new Vector3(0f, 1f, 1f);
    }

    /// <summary>A fill's fraction of its tile as the fractions texel holds it.</summary>
    public static byte FractionByte(float fraction) => (byte)MathF.Round(Math.Clamp(fraction, 0f, 1f) * byte.MaxValue);
}
