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
    /// <summary>Where the sprite draws in pixels, given where its footprint is drawn: its drawn tiles held to the projection's reach box and placed on the screen by the projection; without a placement, the footprint's box.</summary>
    public static (Vector2 TopLeft, Vector2 Size) DrawnRectangle(ITileProjection projection, TileFootprintScreen footprintOnScreen, Vector2Byte footprint, Point sourceSize, SpritePlacement? placement) =>
        placement is null
            ? (footprintOnScreen.TopLeft, footprintOnScreen.Size)
            : projection.SpriteBoxOnScreen(footprintOnScreen, new Point(footprint.X, footprint.Y), SpritePlacementTiles.DrawnTiles(projection.PlacementFrameFor(new Point(footprint.X, footprint.Y)), sourceSize.X, sourceSize.Y, placement));

    /// <summary>Where a sprite whose pivot stands at pivotOnScreen draws, tileWidth pixels being one tile: for a piece standing on part of a tile rather than on a footprint.</summary>
    public static (Vector2 TopLeft, Vector2 Size) RectangleOnPivot(Vector2 pivotOnScreen, Point sourceSize, SpritePlacement placement, float tileWidth)
    {
        var pixelScale = tileWidth / placement.PixelsPerTile;
        return (pivotOnScreen - new Vector2(placement.PivotX, placement.PivotY) * pixelScale, new Vector2(sourceSize.X, sourceSize.Y) * pixelScale);
    }

    /// <summary>The placement an upright sprite (a creature, a fixture) is drawn by: its own, or, where what is upright doesn't fill its ground (ITileProjection.UprightSpritesFillTheirGround), one tile wide at its own aspect, its bottom-centre on its pivot.</summary>
    public static SpritePlacement? UprightPlacement(ITileProjection projection, Point sourceSize, SpritePlacement? placement) =>
        placement ?? (projection.UprightSpritesFillTheirGround || sourceSize.X <= 0 ? null : new SpritePlacement(sourceSize.X, sourceSize.X / 2, sourceSize.Y));
}
