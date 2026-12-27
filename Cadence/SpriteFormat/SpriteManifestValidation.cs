using Engine.Content;

namespace SpriteFormat;

/// <summary>The rules a manifest entry must keep to be loaded, each as the message that refuses it: the game leaves the entry out at load and reports it, a tool refuses the entry at save.</summary>
/// <remarks>
/// A linked part holds whole sets of cells (a slot may be empty while the set is unfinished, nothing else may); a Horizontal set holds its
/// standalone piece; an Edges set holds both tall slabs, has PixelsPerTile, and is at most half a tile thick; chances are one per variant set, none negative, adding up to 100; PixelsPerTile is positive; a tint is well formed;
/// every cell names a sheet the Sheets table holds; a rotation is a quarter turn of a square cell; and every placed cell stays inside the reach box at a 1x1 footprint, a wall's top
/// counted raised by its face's height so the two together stay inside it. Only a sprite of one cell, neither linked nor a wall, has sizes: each
/// listed once, its cell that many pixels along its longer edge and the shape of the sprite's own.
/// </remarks>
public static class SpriteManifestValidation
{
    /// <summary>Why entry can't be loaded where sprites are held to reach, or null when it can.</summary>
    public static string? FindProblem(SpriteManifestEntry entry, SpriteSheets sheets, SpritePlacementRules reach)
    {
        var face = entry.Face;
        if (FindProblem(entry.Name, null, face, raisedRows: 0, sheets, reach) is { } faceProblem)
        {
            return faceProblem;
        }

        if (entry.Top is { } top && FindProblem(entry.Name, "top", top, raisedRows: face.HeightRows(sheets), sheets, reach) is { } topProblem)
        {
            return topProblem;
        }

        return FindSizesProblem(entry, sheets);
    }

    /// <summary>Why entry's sizes can't be loaded, or null when they can.</summary>
    private static string? FindSizesProblem(SpriteManifestEntry entry, SpriteSheets sheets)
    {
        if (entry.Sizes.Count == 0)
        {
            return null;
        }

        var subject = $"Sprite manifest entry '{entry.Name}'";
        if (entry.Linking != SpriteLinking.None || entry.Top is not null)
        {
            return $"{subject} has sizes, but it is a linked set or a wall; only an icon, a sprite of one cell, has sizes.";
        }

        if (entry.Cells.Count != 1 || sheets.SheetOf(entry.Cells[0]!) is not { } masterSheet)
        {
            return $"{subject} has sizes and {entry.Cells.Count} cells; a sprite with sizes has exactly one cell, the picture its sizes repeat.";
        }

        var master = entry.Cells[0]!;
        var (masterWidth, masterHeight) = (master.SourceWidthOn(masterSheet), master.SourceHeightOn(masterSheet));
        var masterLongerEdge = Math.Max(masterWidth, masterHeight);
        var pixelsSeen = new HashSet<int>();
        foreach (var size in entry.Sizes)
        {
            if (!pixelsSeen.Add(size.Pixels))
            {
                return $"{subject} has two {size.Pixels} px sizes; each size is listed once.";
            }

            if (FindCellProblem($"{subject} ({size.Pixels} px)", size.Cell, sheets) is { } cellProblem)
            {
                return cellProblem;
            }

            var sheet = sheets.SheetOf(size.Cell)!;
            var (width, height) = (size.Cell.SourceWidthOn(sheet), size.Cell.SourceHeightOn(sheet));
            if (Math.Max(width, height) != size.Pixels)
            {
                return $"{subject} has a {size.Pixels} px size whose cell is {width}x{height}; its longer edge must be {size.Pixels} px.";
            }

            if (!IsScaled(masterWidth, width) || !IsScaled(masterHeight, height))
            {
                return $"{subject} has a {size.Pixels} px size whose cell, {width}x{height}, isn't the shape of the sprite's own {masterWidth}x{masterHeight} cell.";
            }

            bool IsScaled(int masterEdge, int edge) => Math.Abs(masterEdge * size.Pixels / (float)masterLongerEdge - edge) < 1f;
        }

        return null;
    }

    /// <summary>Why one part of an entry can't be loaded, or null when it can.</summary>
    /// <param name="partName">"top" for a wall's top, null for the entry's own cells.</param>
    /// <param name="raisedRows">How many rows above the entry's tile the part sits: a wall's top, its face's height; otherwise 0.</param>
    public static string? FindProblem(string entryName, string? partName, SpriteManifestPart part, int raisedRows, SpriteSheets sheets, SpritePlacementRules reach)
    {
        var subject = partName is null ? $"Sprite manifest entry '{entryName}'" : $"Sprite manifest entry '{entryName}' ({partName})";

        var cellsPerSet = SpriteLinks.CellsPerSet(part.Linking);
        if (part.Linking != SpriteLinking.None && (part.Cells.Count == 0 || part.Cells.Count % cellsPerSet != 0))
        {
            return $"{subject} is a linked set, so it needs its cells in whole sets of {cellsPerSet} (one per combination of joined sides), but it has {part.Cells.Count}.";
        }

        if (part.Linking == SpriteLinking.Horizontal)
        {
            for (var setStart = 0; setStart < part.Cells.Count; setStart += cellsPerSet)
            {
                if (part.Cells[setStart + SpriteLinks.Standalone] is null)
                {
                    return $"{subject} has no standalone piece in variant set {setStart / cellsPerSet + 1}; it is the one piece every set needs, since the left, right and middle pieces fall back to it.";
                }
            }
        }

        if (part.Linking == SpriteLinking.Edges)
        {
            if (part.PixelsPerTile is null)
            {
                return $"{subject} is a set of Edges slabs, which stand on part of a tile, so it needs PixelsPerTile.";
            }

            for (var setStart = 0; setStart < part.Cells.Count; setStart += cellsPerSet)
            {
                if (part.Cells[setStart + SpriteLinks.EdgeSlabAlongXTall] is null || part.Cells[setStart + SpriteLinks.EdgeSlabAlongYTall] is null)
                {
                    return $"{subject} lacks a tall slab in variant set {setStart / cellsPerSet + 1}; every set needs the tall slabs along x and along y, since the cut ones fall back to them.";
                }
            }
        }

        if (part.EdgeThicknessPixels is { } thickness && (part.Linking != SpriteLinking.Edges || thickness < 1 || thickness * 2 > part.PixelsPerTile))
        {
            return $"{subject} has an edge thickness of {thickness}; only a set of Edges slabs has one, from 1 to half its PixelsPerTile.";
        }

        if (part.VariantWeights is { } weights)
        {
            var setCount = part.Linking == SpriteLinking.None ? 0 : part.Cells.Count / cellsPerSet;
            if (part.Linking == SpriteLinking.None || weights.Count != setCount || weights.Any(weight => weight < 0) || weights.Sum() != SpriteLinks.PercentileRange)
            {
                return $"{subject} gives its variant sets the chances [{string.Join(", ", weights)}]; a linked part needs one chance per variant set ({setCount}), none negative, adding up to {SpriteLinks.PercentileRange}.";
            }
        }

        if (part.PixelsPerTile is < 1)
        {
            return $"{subject} has PixelsPerTile {part.PixelsPerTile}; it must be at least 1.";
        }

        if (part.Linking == SpriteLinking.None && part.Cells.Contains(null))
        {
            return $"{subject} has an empty cell; only a linked set may leave a slot empty.";
        }

        foreach (var cell in part.Cells)
        {
            if (cell is not null && FindCellProblem(subject, cell, sheets) is { } cellProblem)
            {
                return cellProblem;
            }
        }

        return FindReachProblem(entryName, partName, part, raisedRows, sheets, reach);
    }

    private static string? FindCellProblem(string subject, SpriteManifestCell cell, SpriteSheets sheets)
    {
        if (cell.Tint is { } tint && !SpriteTint.TryParse(tint, out _))
        {
            return $"{subject} has a cell tinted '{tint}'; a tint is written #RRGGBB or #RRGGBBAA.";
        }

        if (cell.Rotation is not (0 or 90 or 180 or 270))
        {
            return $"{subject} has a cell rotated {cell.Rotation} degrees; only 0, 90, 180 and 270 are allowed.";
        }

        if (sheets.SheetOf(cell) is not { } sheet)
        {
            return $"{subject} has a cell on a sheet no Sheets record holds ({ContentGuid.Format(cell.SheetId)}).";
        }

        return cell.Rotation is 90 or 270 && !cell.CanQuarterTurnOn(sheet)
            ? $"{subject} rotates a {cell.SourceWidthOn(sheet)}x{cell.SourceHeightOn(sheet)} cell by {cell.Rotation} degrees; a quarter turn needs a square cell."
            : null;
    }

    /// <summary>The first cell of part outside reach at a 1x1 footprint, as its refusal, or null when every cell is inside.</summary>
    public static string? FindReachProblem(string entryName, string? partName, SpriteManifestPart part, int raisedRows, SpriteSheets sheets, SpritePlacementRules reach)
    {
        foreach (var cell in part.Cells)
        {
            if (cell is null || sheets.SheetOf(cell) is not { } sheet)
            {
                continue;
            }

            var cellReach = part.PlacementFor(cell, sheet) is { } placement
                ? SpriteReach.Of(cell.SourceWidthOn(sheet), cell.SourceHeightOn(sheet), placement, reach, raisedRows)
                : SpriteReach.OfStretched(reach, raisedRows);
            if (!cellReach.IsWithinReachBox)
            {
                return cellReach.DescribeOutsideReachBox(entryName, partName);
            }
        }

        return null;
    }
}
