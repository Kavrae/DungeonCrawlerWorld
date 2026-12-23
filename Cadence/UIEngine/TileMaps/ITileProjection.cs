using Engine.Tiles;
using Microsoft.Xna.Framework;
using SpriteFormat;
using UIEngine.Rendering;

namespace UIEngine.TileMaps;

/// <summary>How a square tile grid is laid out on the screen: everything about a map's drawing and picking that differs between views.</summary>
/// <remarks>Every answer is in the terms of a TileScreenTransform the caller holds, so one projection serves any scale, scroll and drag. Nothing else may branch on which view is shown.</remarks>
public interface ITileProjection
{
    /// <summary>How far a placed sprite may draw past its tile in this view.</summary>
    SpriteReachBox ReachBox { get; }

    /// <summary>How this view places sprites -- its reach box and its placement frame -- for a check of content that has no projection (SpriteManifest.Load).</summary>
    SpritePlacementRules PlacementRules { get; }

    /// <summary>The scales, in pixels a tile, that put every tile corner on a whole pixel are the multiples of this: what a zoom steps between, so tiles meet cleanly.</summary>
    int WholePixelScaleStep { get; }

    /// <summary>Tile to screen at tileScale pixels a tile, with tile corner (0, 0) at the screen's origin.</summary>
    TileScreenTransform TransformFor(float tileScale);

    /// <summary>The footprint of size tiles whose top-left tile is position, as transform draws it.</summary>
    TileFootprintScreen FootprintOnScreen(TileScreenTransform transform, Point position, Point size);

    /// <summary>Fills region with every tile any part of which a view of viewSize pixels shows through transform, widened by overscan.</summary>
    /// <remarks>For a transform whose origin is a tile's corner, it also holds every tile shown once everything is moved back by less than one tile along each grid axis: a drag's sub-tile offset, which an image of the region is blitted with.</remarks>
    void FillVisibleRegion(TileScreenTransform transform, Vector2 viewSize, TileOverscan overscan, TileRegion region);

    /// <summary>The band tile is drawn in: bands are drawn in increasing order, each over the ones before it.</summary>
    int DrawBandOf(Point tile);

    /// <summary>The tile of a footprint something standing on it is drawn from: the one in its last band.</summary>
    Point AnchorTileOf(Point position, Point size);

    /// <summary>How near the viewer something standing on ground is, counted in bands: a single tile's is its DrawBandOf. Of two things standing, the one with the greater depth is drawn over the other.</summary>
    /// <remarks>Fractions let what is mid-step, or stands on part of a tile, change places with its neighbours only as it passes them.</remarks>
    float DepthOf(TileGround ground);

    /// <summary>Whether what stands on front can hide what stands on behind: it is on the viewer's side of it, not merely beside it.</summary>
    bool IsInFrontOf(TileGround front, TileGround behind);

    /// <summary>Whether something upright fills the box of the ground it stands on, hiding it, so a sprite with no placement of its own is stretched over its footprint; false where it stands on its ground with the ground showing around its feet.</summary>
    bool UprightSpritesFillTheirGround { get; }

    /// <summary>Which of a wall's pictures this view draws.</summary>
    TileWallStyle WallStyle { get; }

    /// <summary>How this view measures a sprite placed on a footprint of footprintTiles: the units SpriteBoxOnScreen reads, where the pivot lands, how far a sprite's pixels reach and the room the reach box leaves.</summary>
    SpritePlacementFrame PlacementFrameFor(Point footprintTiles);

    /// <summary>Where a sprite stands on the screen, upright, given drawnTiles: the area it draws over in its footprint's placement frame (PlacementFrameFor, SpritePlacementTiles.DrawnTiles), drawn as footprint.</summary>
    (Vector2 TopLeft, Vector2 Size) SpriteBoxOnScreen(TileFootprintScreen footprint, Point footprintTiles, SpriteTileArea drawnTiles);

    /// <summary>Cell (column, row) of tile split into divisions by divisions, as a footprint of its own: where one of several things smaller than a tile stands on it, lit along the tile's row.</summary>
    TileFootprintScreen SubdivisionOnScreen(TileFootprintScreen tile, int divisions, Point cell);

    /// <summary>Fills the ground footprint covers with color: only its own tiles, so the fills of footprints that share no tile never overlap.</summary>
    void FillGround<TTarget>(TTarget target, TileFootprintScreen footprint, Color color, SpriteDrawStyle style)
        where TTarget : ISpriteDrawTarget;

    /// <summary>The grid step that moves something toward direction on the screen.</summary>
    Point GridStepFor(ScreenDirection direction);

    /// <summary>The smallest and largest scroll tile a view of viewSize pixels at tileScale may take over a map of bounds.</summary>
    (Point Minimum, Point Maximum) ScrollLimitsFor(MapBounds bounds, Vector2 viewSize, float tileScale);
}
