using SpriteFormat;

namespace Workshop.Sprites;

/// <summary>How many screen pixels the game draws one pixel of a sprite's sheet at, on a tile of its usual size: what a tool opens a sprite or a sheet at, so it is first seen as the player sees it.</summary>
public static class SpriteGameScale
{
    /// <summary>The scale of cell in part: its pixels per tile when it names them, else what stretches the cell across one tile.</summary>
    /// <param name="tileWidth">Pixels wide the game draws a tile.</param>
    public static float Of(SpriteManifestPart part, SpriteManifestCell cell, SpriteSheetRecord sheet, float tileWidth) =>
        tileWidth / Math.Max(1, part.PixelsPerTile ?? cell.SourceWidthOn(sheet));

    /// <summary>The scale entry's cells on sheet are drawn at, its first there when they differ, a size's at its real pixels; null when none is on it.</summary>
    public static float? Of(SpriteManifestEntry entry, SpriteSheetRecord sheet, float tileWidth)
    {
        SpriteManifestPart?[] parts = [entry.Face, entry.Top];
        foreach (var part in parts)
        {
            if (part?.Cells.FirstOrDefault(cell => cell?.SheetId == sheet.Id) is { } cell)
            {
                return Of(part, cell, sheet, tileWidth);
            }
        }

        return entry.Sizes.Any(size => size.Cell.SheetId == sheet.Id) ? 1f : null;
    }

    /// <summary>The scale the first of entries drawing from sheet is drawn at; one grid cell across a tile when none does.</summary>
    public static float Of(IEnumerable<SpriteManifestEntry> entries, SpriteSheetRecord sheet, float tileWidth)
    {
        foreach (var entry in entries)
        {
            if (Of(entry, sheet, tileWidth) is { } scale)
            {
                return scale;
            }
        }

        return tileWidth / Math.Max(1, sheet.CellWidth);
    }
}
