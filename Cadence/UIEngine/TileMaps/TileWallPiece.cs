using Microsoft.Xna.Framework;
using SpriteFormat;

namespace UIEngine.TileMaps;

/// <summary>One slab or pillar of a wall drawn as slabs (TileWallStyle.SlabsOnOpenSides): the ground it stands on, inside its wall's tile, and the open tile it faces.</summary>
/// <param name="Slot">Which piece of the wall's Edges set it is (SpriteLinks).</param>
/// <param name="Facing">The open tile it faces.</param>
/// <param name="IsNearSide">Whether it stands between the viewer and the tile it faces, where a view may draw it cut low.</param>
/// <param name="Depth">Where it comes among what stands (ITileProjection.DepthOf its ground).</param>
public readonly record struct TileWallPiece(int WallX, int WallY, int Slot, TileGround Ground, Point Facing, bool IsNearSide, float Depth)
{
    public static TileWallPiece Of(ITileProjection projection, int wallX, int wallY, SpriteEdgeSlab slab)
    {
        var ground = new TileGround(new Vector2(wallX + slab.Left, wallY + slab.Top), new Vector2(slab.Width, slab.Height));
        return new TileWallPiece(
            wallX,
            wallY,
            slab.Slot,
            ground,
            new Point(wallX + slab.FacingColumn, wallY + slab.FacingRow),
            IsNearSide: !SpriteLinks.IsTallEdgeSlot(slab.Slot),
            projection.DepthOf(ground));
    }

    /// <summary>The point of the map its picture's pivot stands on: the corner of its ground nearest the viewer.</summary>
    public Vector2 PivotTile => Ground.BottomRight;

    /// <summary>What a piece covers on the screen: as tall as its picture, whose top is at pictureTop, and as wide as the ground it stands on, since the picture is mostly clear beside it.</summary>
    /// <param name="groundOnScreen">The screen box around its ground (TileScreenTransform.BoundsOf).</param>
    public static Rectangle CoverOf((Vector2 TopLeft, Vector2 BottomRight) groundOnScreen, float pictureTop) => new(
        (int)groundOnScreen.TopLeft.X,
        (int)pictureTop,
        (int)(groundOnScreen.BottomRight.X - groundOnScreen.TopLeft.X),
        (int)(groundOnScreen.BottomRight.Y - pictureTop));
}
