using Engine.Content;

namespace SpriteFormat;

/// <summary>One spritesheet: a PNG under the spritesheets folder, cut into a grid of cells CellWidth x CellHeight pixels, starting MarginX and MarginY pixels in, SpacingX and SpacingY pixels apart.</summary>
/// <param name="Path">The PNG's path relative to the spritesheets folder, '/' between folders; one record per path.</param>
/// <param name="CellWidth">The grid's cell width in pixels: every cell drawn from the sheet is a whole number of these across (its span).</param>
/// <param name="CellHeight">See CellWidth.</param>
/// <remarks>A cell names its sheet by Guid (SpriteManifestCell.SheetId), so the grid is the sheet's alone and changing it re-reads every cell on it.</remarks>
public sealed record SpriteSheetRecord(string Path, int CellWidth = SpriteSheetRecord.DefaultCellPixels, int CellHeight = SpriteSheetRecord.DefaultCellPixels)
{
    /// <summary>The cell size an omitted width or height means: the common grid.</summary>
    public const int DefaultCellPixels = 16;

    /// <summary>How two sheet paths are compared: ignoring case, as the file system they name does, so one file is one sheet however its path is spelled.</summary>
    public static StringComparer PathComparer => StringComparer.OrdinalIgnoreCase;

    /// <summary>Why path can't name a sheet -- empty, rooted, a '\' or a '..' segment, any of which could reach outside the spritesheets folder -- or null when it can.</summary>
    /// <remarks>The game leaves such a sheet out (SpriteSheets.Check) and never opens its file; the Workshop shows it as an error at the path.</remarks>
    public static string? PathProblemOf(string path)
    {
        if (path.Length == 0)
        {
            return "A sheet needs a path.";
        }

        if (path.Contains('\\'))
        {
            return $"'{path}' uses '\\': folders in a sheet path are separated by '/'.";
        }

        if (System.IO.Path.IsPathRooted(path) || path.StartsWith('/') || path.Contains(':'))
        {
            return $"'{path}' isn't relative: a sheet path starts inside the spritesheets folder.";
        }

        return path.Split('/').Any(static segment => segment is ".." or "." or "")
            ? $"'{path}' has an empty, '.' or '..' folder: a sheet path stays inside the spritesheets folder."
            : null;
    }

    /// <summary>Mixed with a path to derive a sheet's Guid (IdFor), so a derived sheet id never meets any other kind of derived id.</summary>
    private static readonly Guid PathIdNamespace = new("a8e3f1c6-24b9-4d70-8f5e-6b1d9c03e7a2");

    /// <summary>The sheet's identity in the Sheets table: what a cell names it by.</summary>
    public Guid Id { get; init; }

    /// <summary>The pixels left of the grid's first column (its left margin): the grid starts this far in, so a sheet with a border, or art drawn off the sheet's grid, can be cut on its own.</summary>
    public int MarginX { get; init; }

    /// <summary>The pixels above the grid's first row (its top margin); see MarginX.</summary>
    public int MarginY { get; init; }

    /// <summary>The pixels between one column of cells and the next: a gap the grid skips, as sprite packs leave 1 or 2 pixels between their cells.</summary>
    public int SpacingX { get; init; }

    /// <summary>The pixels between one row of cells and the next; see SpacingX.</summary>
    public int SpacingY { get; init; }

    /// <summary>The sheet pixel column column starts at.</summary>
    public int LeftOf(int column) => MarginX + column * (CellWidth + SpacingX);

    /// <summary>The sheet pixel row row starts at.</summary>
    public int TopOf(int row) => MarginY + row * (CellHeight + SpacingY);

    /// <summary>The pixel width of columnSpan columns side by side: their cells and the gaps between them, which a cell spanning them draws too.</summary>
    public int WidthOf(int columnSpan) => columnSpan <= 0 ? 0 : columnSpan * CellWidth + (columnSpan - 1) * SpacingX;

    /// <summary>The pixel height of rowSpan rows; see WidthOf.</summary>
    public int HeightOf(int rowSpan) => rowSpan <= 0 ? 0 : rowSpan * CellHeight + (rowSpan - 1) * SpacingY;

    /// <summary>The column whose cell, or the gap after it, holds sheet pixel x; negative left of the grid.</summary>
    public int ColumnAt(double x) => CellWidth > 0 ? (int)Math.Floor((x - MarginX) / (CellWidth + SpacingX)) : 0;

    /// <summary>The row whose cell, or the gap below it, holds sheet pixel y; negative above the grid.</summary>
    public int RowAt(double y) => CellHeight > 0 ? (int)Math.Floor((y - MarginY) / (CellHeight + SpacingY)) : 0;

    /// <summary>How many whole columns of the grid fit across a sheet width pixels wide, after MarginX, with SpacingX between them.</summary>
    public int ColumnsAcross(int width) => CellWidth > 0 ? Math.Max(0, width - MarginX + SpacingX) / (CellWidth + SpacingX) : 0;

    /// <summary>How many whole rows of the grid fit down a sheet height pixels tall, after MarginY, with SpacingY between them.</summary>
    public int RowsDown(int height) => CellHeight > 0 ? Math.Max(0, height - MarginY + SpacingY) / (CellHeight + SpacingY) : 0;

    /// <summary>Whether the sheet is drawn smoothly: loaded with mipmaps, premultiplied, and sampled linearly, for painted art drawn smaller than it was made. Pixel art stays unticked, drawn crisp.</summary>
    public bool Smooth { get; init; }

    /// <summary>What the sheet is called in lists and pickers; empty for its file name.</summary>
    public string Name { get; init; } = "";

    /// <summary>Name, else the file name of Path.</summary>
    public string DisplayName => Name.Length > 0 ? Name : System.IO.Path.GetFileName(Path);

    /// <summary>A Guid derived from a path alone: the id a sheet converted from cells that named it by path is given.</summary>
    public static Guid IdFor(string path) => ContentGuid.Derive(PathIdNamespace, System.Text.Encoding.UTF8.GetBytes(path));
}
