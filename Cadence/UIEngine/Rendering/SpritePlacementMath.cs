using Engine.Math;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.TileMaps;

namespace UIEngine.Rendering;

/// <summary>Where a placed sprite draws on the map, in pixels: SpritePlacementTiles' area in tiles, placed on the screen by the projection it is drawn in.</summary>
/// <remarks>
/// The rules -- sized by its pixels per tile, scaled with its footprint, its pivot on the footprint's ground, shrunk to stay in the
/// reach box -- are the sprite format's (SpritePlacementTiles), shared with the Workshop's placement preview.
/// </remarks>
public static class SpritePlacementMath
{
    /// <summary>Where the sprite draws, in tiles from the footprint's top-left corner.</summary>
    /// <param name="reach">The box of the projection it is drawn in, which a footprint larger than 1x1 is shrunk to fit.</param>
    public static SpriteTileArea DrawnTiles(Vector2Byte footprint, Point sourceSize, SpritePlacement? placement, SpriteReachBox reach) =>
        SpritePlacementTiles.DrawnTiles(footprint.X, footprint.Y, sourceSize.X, sourceSize.Y, placement, reach);

    /// <summary>Where the sprite draws in pixels, given where its footprint is drawn: its drawn tiles held to the projection's reach box and placed on the screen by the projection; without a placement, the footprint's box.</summary>
    public static (Vector2 TopLeft, Vector2 Size) DrawnRectangle(ITileProjection projection, TileFootprintScreen footprintOnScreen, Vector2Byte footprint, Point sourceSize, SpritePlacement? placement) =>
        placement is null
            ? (footprintOnScreen.TopLeft, footprintOnScreen.Size)
            : projection.SpriteBoxOnScreen(footprintOnScreen, new Point(footprint.X, footprint.Y), DrawnTiles(footprint, sourceSize, placement, projection.ReachBox));

    /// <summary>Where the health bar and the charging badge anchor: the top of the drawn sprite, so a tall sprite's head doesn't cover them, but never lower than the footprint's top.</summary>
    public static float CueTop(float drawnTop, float footprintTop) => System.Math.Min(drawnTop, footprintTop);
}
