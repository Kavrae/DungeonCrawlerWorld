namespace SpriteFormat;

/// <summary>One separately authored picture of a manifest entry: its cells, how they are placed on the map, and how they join their neighbours.</summary>
/// <param name="ColumnSpan">The span a tool fills this part's cells with (0 means 1). Authoring only: the game ignores it, since each cell carries its own span.</param>
/// <param name="RowSpan">See ColumnSpan.</param>
/// <param name="EdgeThicknessPixels">For an Edges part, how thick its slabs stand on the ground, in the cells' pixels (32 at 128 a tile is a quarter tile); null for a quarter tile.</param>
/// <remarks>An entry's own fields are its first part (a wall's face); SpriteManifestEntry.Top is a second one. Fields mean what they mean on SpriteManifestEntry.</remarks>
public sealed record SpriteManifestPart(
    List<SpriteManifestCell?> Cells,
    int? PixelsPerTile = null,
    int? PivotX = null,
    int? PivotY = null,
    SpriteLinking Linking = SpriteLinking.None,
    int ColumnSpan = 0,
    int RowSpan = 0,
    List<int>? VariantWeights = null,
    int? EdgeThicknessPixels = null)
{
    /// <summary>How thick an Edges part's slabs are, in tiles: EdgeThicknessPixels of its pixels per tile, a quarter tile when it says nothing.</summary>
    public float EdgeThicknessTiles => EdgeThicknessPixels is { } pixels && PixelsPerTile is { } pixelsPerTile ? pixels / (float)pixelsPerTile : SpriteEdgeSlabs.DefaultThicknessTiles;

    /// <summary>How cell, drawn from sheet, draws relative to its anchor tile, or null when it stretches to fill it.</summary>
    public SpritePlacement? PlacementFor(SpriteManifestCell cell, SpriteSheetRecord sheet) =>
        PixelsPerTile is { } pixelsPerTile
            ? new SpritePlacement(pixelsPerTile, PivotX ?? cell.SourceWidthOn(sheet) / 2, PivotY ?? cell.SourceHeightOn(sheet))
            : null;

    /// <summary>How many rows this part covers at a 1x1 footprint: its own tile plus every row it reaches above, a part row counting whole; a cell whose sheet sheets lacks reaches nothing.</summary>
    public int HeightRows(SpriteSheets sheets)
    {
        var rowsAbove = 0d;
        foreach (var cell in Cells)
        {
            if (cell is not null && sheets.SheetOf(cell) is { } sheet && PlacementFor(cell, sheet) is { } placement)
            {
                rowsAbove = Math.Max(rowsAbove, SpriteReach.RowsAboveOf(placement));
            }
        }

        return 1 + (int)Math.Ceiling(rowsAbove);
    }
}
