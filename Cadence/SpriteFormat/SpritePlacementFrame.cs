namespace SpriteFormat;

/// <summary>How a projection measures a placed sprite on one footprint: the units areas are in, where the pivot lands, how far a sprite's pixels reach, and the room its reach box leaves.</summary>
/// <remarks>
/// Every area is in the projection's own units (ITileProjection.SpriteBoxOnScreen places them): the 3/4 view counts tiles from the
/// footprint's top-left, the isometric view tile widths across and tile heights down from the footprint's south corner. So one rule,
/// SpritePlacementTiles.DrawnTiles, sizes, scales and shrinks a sprite in any view.
/// </remarks>
/// <param name="Footprint">The footprint's own box: what a sprite with no placement fills.</param>
/// <param name="PivotX">Where the sprite's pivot lands, across.</param>
/// <param name="PivotY">Where the sprite's pivot lands, down.</param>
/// <param name="ScaleX">How many units across a sprite's PixelsPerTile source pixels span on this footprint.</param>
/// <param name="ScaleY">How many units down a sprite's PixelsPerTile source pixels span on this footprint.</param>
/// <param name="Room">The reach box around the footprint: what a sprite on a footprint larger than 1x1 is shrunk to stay inside.</param>
/// <param name="ShrinksToFit">Whether a sprite past Room is shrunk about its pivot: only on a footprint larger than 1x1, since an entry must already fit at 1x1.</param>
public readonly record struct SpritePlacementFrame(SpriteTileArea Footprint, float PivotX, float PivotY, float ScaleX, float ScaleY, SpriteTileArea Room, bool ShrinksToFit)
{
    /// <summary>Whether the footprint itself stays inside the reach box: the largest footprint a projection draws must.</summary>
    public bool HoldsItsFootprint =>
        Footprint.Left >= Room.Left && Footprint.Top >= Room.Top && Footprint.Right <= Room.Right && Footprint.Bottom <= Room.Bottom;

    /// <summary>The 3/4 view's frame: tiles from the footprint's top-left, the pivot on its bottom-centre, each axis scaled by the footprint's tiles along it, and the box anchored at its bottom-left tile.</summary>
    /// <param name="raisedRows">How many rows above the footprint's bottom the sprite sits: a wall's top, drawn on its face.</param>
    public static SpritePlacementFrame ThreeQuarter(int footprintColumns, int footprintRows, SpriteReachBox reach, int raisedRows = 0)
    {
        var pivotY = (float)(footprintRows - raisedRows);
        return new SpritePlacementFrame(
            new SpriteTileArea(0, -raisedRows, footprintColumns, footprintRows - raisedRows),
            footprintColumns / 2f,
            pivotY,
            footprintColumns,
            footprintRows,
            new SpriteTileArea(-reach.ColumnsBeside, footprintRows - 1 - reach.RowsAbove, 1 + reach.ColumnsBeside, pivotY + reach.RowsBelow),
            footprintColumns > 1 || footprintRows > 1);
    }

    /// <summary>The isometric view's frame: tile widths across and tile heights down from the footprint's south corner, the pivot on the footprint's centre (so a sprite's feet stand in the middle of its diamond), scaled uniformly by the footprint's width on screen in tiles ((columns + rows) / 2), and the box around the corner.</summary>
    public static SpritePlacementFrame Isometric(int footprintColumns, int footprintRows, SpriteReachBox reach)
    {
        var screenWidthInTiles = (footprintColumns + footprintRows) / 2f;
        return new SpritePlacementFrame(
            new SpriteTileArea(-footprintColumns / 2f, -screenWidthInTiles, footprintRows / 2f, 0f),
            (footprintRows - footprintColumns) / 4f,
            -screenWidthInTiles / 2f,
            screenWidthInTiles,
            2f * screenWidthInTiles,
            new SpriteTileArea(-reach.ColumnsBeside, -reach.RowsAbove, reach.ColumnsBeside, reach.RowsBelow),
            footprintColumns > 1 || footprintRows > 1);
    }
}
