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

    /// <summary>Where a sprite stands on the screen, upright, given drawnTiles: the area it draws over in tiles from the top-left of its footprint of footprintTiles (SpritePlacementTiles.DrawnTiles), drawn as footprint.</summary>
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
