namespace SpriteFormat;

/// <summary>How far, in tiles, a placed sprite draws past a 1x1 footprint on each side, and whether that keeps it inside Box.</summary>
/// <remarks>
/// Everything an entity or structure draws must stay inside the reach box of the projection it is drawn in (SpriteReachBox): the
/// map's walks overscan by exactly that much, so the box is a rule content follows, not a number that grows to fit content. It is
/// measured through the projection's own placement frame (SpritePlacementRules), so the check and the drawing agree in any view:
/// in 3/4 in tiles past the tile, in isometric in tile widths beside and tile heights above the diamond. A wall's top is drawn
/// raisedRows above the wall's tile (on top of its face), so its rows above count from the wall's tile while "below" still means
/// below the tile it sits on.
/// </remarks>
/// <param name="View">The view the reach was measured in, which decides how much Box allows past the tile on each side.</param>
public readonly record struct SpriteReach(double RowsAbove, double ColumnsLeft, double ColumnsRight, double RowsBelow, int RaisedRows, bool IsWithinReachBox, SpriteReachBox Box, SpritePlacementView View)
{
    /// <summary>How far past the box's edge a sprite may lie and still be inside: a float's rounding, far under a source pixel.</summary>
    private const float EdgeTolerance = 0.0001f;

    /// <param name="placement">Null stretches the sprite over its tile.</param>
    public static SpriteReach Of(int sourceWidth, int sourceHeight, SpritePlacement? placement, SpritePlacementRules rules, int raisedRows = 0)
    {
        var frame = rules.FrameFor(1, 1, raisedRows);
        var tile = rules.FrameFor(1, 1).Footprint;
        var area = SpritePlacementTiles.DrawnTiles(frame, sourceWidth, sourceHeight, placement);
        var room = frame.Room;

        var isWithinReachBox =
            area.Left >= room.Left - EdgeTolerance &&
            area.Right <= room.Right + EdgeTolerance &&
            area.Top >= room.Top - EdgeTolerance &&
            area.Bottom <= room.Bottom + EdgeTolerance;

        return new SpriteReach(
            Math.Max(0, tile.Top - area.Top),
            Math.Max(0, tile.Left - area.Left),
            Math.Max(0, area.Right - tile.Right),
            Math.Max(0, area.Bottom - frame.PivotY),
            raisedRows,
            isWithinReachBox,
            rules.ReachBox,
            rules.View);
    }

    /// <summary>A sprite stretched to fill exactly its 1x1 tile, raisedRows above the anchor.</summary>
    public static SpriteReach OfStretched(SpritePlacementRules rules, int raisedRows = 0) =>
        Of(0, 0, placement: null, rules, raisedRows);

    /// <summary>How many rows of its own tile width above its tile a wall's face placed by placement reaches: what its top is raised over (TileWallStyle.FacesAndTops).</summary>
    public static double RowsAboveOf(SpritePlacement placement) =>
        Math.Max(0, placement.PivotY - placement.PixelsPerTile) / (double)placement.PixelsPerTile;

    /// <param name="partName">Which part of the entry this is ("top"), or null for the entry's own cells.</param>
    public string DescribeOutsideReachBox(string entryName, string? partName = null)
    {
        var rules = new SpritePlacementRules(Box, View);
        var frame = rules.FrameFor(1, 1);
        var tile = frame.Footprint;
        var allowedBelow = frame.Room.Bottom - frame.PivotY;
        var subject = partName is null ? $"Sprite manifest entry '{entryName}'" : $"Sprite manifest entry '{entryName}' ({partName}, on a {RaisedRows}-row face)";
        return $"{subject} reaches {Tiles(RowsAbove)} rows above, {Tiles(ColumnsLeft)} columns left, " +
            $"{Tiles(ColumnsRight)} columns right and {Tiles(RowsBelow)} rows below its tile at a 1x1 footprint; " +
            $"at most {Tiles(tile.Top - frame.Room.Top)} rows above, {Tiles(tile.Left - frame.Room.Left)} columns to either side and {(allowedBelow <= 0 ? "none" : Tiles(allowedBelow))} below are allowed.";
    }

    private static string Tiles(double tiles) => tiles.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
}
