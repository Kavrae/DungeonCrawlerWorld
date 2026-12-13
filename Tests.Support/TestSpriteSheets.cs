using SpriteFormat;

namespace TestSupport;

/// <summary>Sheets and cells for sprite tests: a sheet's Guid is the one its path derives (SpriteSheetRecord.IdFor), so a test names sheets by path.</summary>
public static class TestSpriteSheets
{
    /// <summary>A cell on the sheet at sheetPath.</summary>
    public static SpriteManifestCell Cell(string sheetPath, int column, int row, int ColumnSpan = 1, int RowSpan = 1, int Rotation = 0, bool FlipHorizontal = false, bool FlipVertical = false, string? Tint = null) =>
        new(SpriteSheetRecord.IdFor(sheetPath), column, row, ColumnSpan, RowSpan, Rotation, FlipHorizontal, FlipVertical, Tint);

    /// <summary>The sheet at path, its Guid derived from it, cut into cells of the size given.</summary>
    public static SpriteSheetRecord Sheet(string path, int cellWidth = SpriteSheetRecord.DefaultCellPixels, int cellHeight = SpriteSheetRecord.DefaultCellPixels) =>
        new(path, cellWidth, cellHeight) { Id = SpriteSheetRecord.IdFor(path) };

    /// <summary>The sheets at paths, each cut into 16x16 cells.</summary>
    public static SpriteSheets Of(params string[] paths) => SpriteSheets.FromRecords(paths.Select(path => Sheet(path)));

    /// <summary>The sheets given.</summary>
    public static SpriteSheets Of(params SpriteSheetRecord[] sheets) => SpriteSheets.FromRecords(sheets);
}
