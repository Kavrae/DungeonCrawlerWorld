namespace SpriteFormat;

/// <summary>How far, in tiles, a placed sprite draws past a 1x1 footprint on each side, and whether that keeps it inside Box.</summary>
/// <remarks>
/// Everything an entity or structure draws must stay inside the reach box of the projection it is drawn in (SpriteReachBox): at most
/// its rows above the anchor tile, its columns to either side, and its rows below. The map's walks overscan by exactly that much, so
/// the box is a rule content follows, not a number that grows to fit content. A wall's top is drawn raisedRows above the wall's tile
/// (on top of its face), so its rows above count from the wall's tile while "below" still means below the tile it sits on. Worked in
/// units of half a source pixel so the box's edges compare exactly.
/// </remarks>
public readonly record struct SpriteReach(double RowsAbove, double ColumnsLeft, double ColumnsRight, double RowsBelow, int RaisedRows, bool IsWithinReachBox, SpriteReachBox Box)
{
    public static SpriteReach Of(int sourceWidth, int sourceHeight, SpritePlacement placement, SpriteReachBox box, int raisedRows = 0)
    {
        var halfPixelsPerTile = 2 * placement.PixelsPerTile;
        var left = placement.PixelsPerTile - 2 * placement.PivotX;
        var right = left + 2 * sourceWidth;
        var ownTileBottom = halfPixelsPerTile - raisedRows * halfPixelsPerTile;
        var top = ownTileBottom - 2 * placement.PivotY;
        var bottom = top + 2 * sourceHeight;

        var isWithinReachBox =
            left >= -box.ColumnsBeside * halfPixelsPerTile &&
            right <= (1 + box.ColumnsBeside) * halfPixelsPerTile &&
            top >= -box.RowsAbove * halfPixelsPerTile &&
            bottom <= ownTileBottom + box.RowsBelow * halfPixelsPerTile;

        return new SpriteReach(
            Math.Max(0, -top) / (double)halfPixelsPerTile,
            Math.Max(0, -left) / (double)halfPixelsPerTile,
            Math.Max(0, right - halfPixelsPerTile) / (double)halfPixelsPerTile,
            Math.Max(0, bottom - ownTileBottom) / (double)halfPixelsPerTile,
            raisedRows,
            isWithinReachBox,
            box);
    }

    /// <summary>A sprite stretched to fill exactly its 1x1 tile, raisedRows above the anchor.</summary>
    public static SpriteReach OfStretched(SpriteReachBox box, int raisedRows = 0) =>
        new(raisedRows, 0, 0, 0, raisedRows, raisedRows <= box.RowsAbove, box);

    /// <summary>How many rows above its 1x1 tile a sprite placed by placement reaches, whatever box it is held to.</summary>
    public static double RowsAboveOf(SpritePlacement placement) =>
        Math.Max(0, placement.PivotY - placement.PixelsPerTile) / (double)placement.PixelsPerTile;

    /// <param name="partName">Which part of the entry this is ("top"), or null for the entry's own cells.</param>
    public string DescribeOutsideReachBox(string entryName, string? partName = null)
    {
        var subject = partName is null ? $"Sprite manifest entry '{entryName}'" : $"Sprite manifest entry '{entryName}' ({partName}, on a {RaisedRows}-row face)";
        var allowedBelow = Box.RowsBelow == 0 ? "none" : Box.RowsBelow.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"{subject} reaches {Tiles(RowsAbove)} rows above, {Tiles(ColumnsLeft)} columns left, " +
            $"{Tiles(ColumnsRight)} columns right and {Tiles(RowsBelow)} rows below its tile at a 1x1 footprint; " +
            $"at most {Box.RowsAbove} rows above, {Box.ColumnsBeside} columns to either side and {allowedBelow} below are allowed.";
    }

    private static string Tiles(double tiles) => tiles.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}
