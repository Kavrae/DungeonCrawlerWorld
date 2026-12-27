using Engine.Content;
using SpriteFormat;
using Workshop.Editing;
using Workshop.Sprites;

namespace Builders.Sprites;

/// <summary>What is wrong with a sprite record, beyond what its codec refuses: the rules the game loads sprites by (an error, which keeps it out of master), and what a tool marks but the game draws anyway (a warning).</summary>
public static class SpriteRecordProblems
{
    /// <summary>Why entry can't be published over sheets: a rule the game would leave it out for (SpriteManifestValidation), a cell on no held sheet among them, or no cells yet; none when it can.</summary>
    public static IReadOnlyList<string> ChecksOf(SpriteManifestEntry entry, SpriteSheets sheets, SpritePlacementRules reachBox)
    {
        if (SpriteManifestValidation.FindProblem(entry, sheets, reachBox) is { } refusal)
        {
            return [refusal];
        }

        return entry.Cells.All(static cell => cell is null) && entry.Top is null
            ? [$"Sprite '{entry.Name}' has no cells yet, so it stays a draft until it holds one."]
            : [];
    }

    /// <summary>
    /// Given every sprite, what is wrong with each against the others and its sheets: a name another sprite also has (an
    /// error at its name: each name is one sprite in every picker), a cell that doesn't fit its part's span and a sheet
    /// whose file can't be drawn or a cell lying past the edge of its sheet's image (errors at the cell, keeping the sprite in Drafts:
    /// SpritesheetFiles.ProblemOf, OutsideProblemOf).
    /// </summary>
    /// <param name="sheets">The sheets as they are held.</param>
    /// <param name="reachBox">The box the game holds sprites to.</param>
    /// <param name="sheetProblemOf">Why a sheet path's file can't be drawn, or null when it can.</param>
    /// <param name="sheetSizeOf">A sheet path's image size in pixels, or null when it isn't known.</param>
    /// <param name="isDisabled">Whether a sprite's Guid is disabled: the game never loads a disabled sprite, so its name is no other's repeat, and none repeats its.</param>
    public static Func<SpriteManifestEntry, IReadOnlyList<ContentFieldProblem>> Of(IReadOnlyList<SpriteManifestEntry> entries, SpriteSheets sheets, SpritePlacementRules reachBox, Func<string, string?> sheetProblemOf, Func<string, (int Width, int Height)?> sheetSizeOf, Func<Guid, bool>? isDisabled = null)
    {
        var countsByName = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (isDisabled?.Invoke(entry.Id) != true)
            {
                countsByName[entry.Name] = countsByName.GetValueOrDefault(entry.Name) + 1;
            }
        }

        return entry => ProblemsOf(entry, isDisabled?.Invoke(entry.Id) != true && countsByName.GetValueOrDefault(entry.Name) > 1, sheets, reachBox, sheetProblemOf, sheetSizeOf);
    }

    private static List<ContentFieldProblem> ProblemsOf(SpriteManifestEntry entry, bool repeatsName, SpriteSheets sheets, SpritePlacementRules reachBox, Func<string, string?> sheetProblemOf, Func<string, (int Width, int Height)?> sheetSizeOf)
    {
        var problems = new List<ContentFieldProblem>();
        if (repeatsName)
        {
            var namePath = ContentPath.Root.Key(SpriteContentCodecs.NameKey);
            problems.Add(new ContentFieldProblem(namePath, "Name", $"Another sprite is also named '{entry.Name}'; each name is one sprite, so give one of them another."));
        }

        var view = SpriteEntryView.Of(entry, sheets, path => sheetProblemOf(path) is null, reachBox);
        foreach (var part in view.Parts)
        {
            var isTop = part.Label == "Top";
            var cellsPath = isTop
                ? ContentPath.Root.Key(SpriteContentCodecs.TopKey).Key(SpriteContentCodecs.CellsKey)
                : ContentPath.Root.Key(SpriteContentCodecs.CellsKey);
            var displayPath = isTop ? "Top (a wall's) > Cells" : "Cells";
            if (SpriteEntryRules.CountMisfits(part.Part) is var misfits and > 0)
            {
                var (columns, rows) = part.Span;
                problems.Add(new ContentFieldProblem(cellsPath, displayPath, $"{misfits} cell(s) aren't the expected {columns}x{rows} in Width and Height.", IsWarning: true));
            }

            for (var cellIndex = 0; cellIndex < part.Part.Cells.Count; cellIndex++)
            {
                if (part.Part.Cells[cellIndex] is { } cell)
                {
                    AddCellProblem(cell, cellsPath.Element(cellIndex), $"{displayPath} > [{cellIndex}]");
                }
            }
        }

        for (var sizeIndex = 0; sizeIndex < entry.Sizes.Count; sizeIndex++)
        {
            AddCellProblem(entry.Sizes[sizeIndex].Cell, ContentPath.Root.Key(SpriteContentCodecs.SizesKey).Element(sizeIndex).Key(SpriteContentCodecs.SizeCellKey), $"Sizes > [{sizeIndex}] > Cell");
        }

        return problems;

        void AddCellProblem(SpriteManifestCell cell, ContentPath cellPath, string displayPath)
        {
            if (sheets.SheetOf(cell) is not { } sheet)
            {
                return;
            }

            if (sheetProblemOf(sheet.Path) is { } sheetProblem)
            {
                problems.Add(new ContentFieldProblem(cellPath.Key(SpriteContentCodecs.SheetKey), $"{displayPath} > Sheet", $"Draws from {sheet.DisplayName}, which can't be drawn: {sheetProblem}"));
            }
            else if (sheetSizeOf(sheet.Path) is { } size && OutsideProblemOf(cell, sheet, size) is { } outside)
            {
                problems.Add(new ContentFieldProblem(cellPath.Key(SpriteContentCodecs.ColumnKey), $"{displayPath} > Column", outside));
            }
        }
    }

    /// <summary>Why cell reaches past the edge of sheet's image, size pixels: its grid has fewer columns or rows than the cell asks for, so it would draw past the art; null when it lies inside.</summary>
    public static string? OutsideProblemOf(SpriteManifestCell cell, SpriteSheetRecord sheet, (int Width, int Height) size)
    {
        var source = cell.SourceRectangleOn(sheet);
        if (source.X + source.Width <= size.Width && source.Y + source.Height <= size.Height)
        {
            return null;
        }

        var span = cell.EffectiveColumnSpan > 1 || cell.EffectiveRowSpan > 1 ? $", {cell.EffectiveColumnSpan} x {cell.EffectiveRowSpan} cells," : "";
        return $"Cell ({cell.Column}, {cell.Row}){span} lies outside {sheet.DisplayName}: its grid is {sheet.ColumnsAcross(size.Width)} columns x {sheet.RowsDown(size.Height)} rows ({size.Width} x {size.Height} pixels). Its grid or image may have changed: pick the cell again.";
    }
}
