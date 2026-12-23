using SpriteFormat;

namespace Workshop.Sprites;

/// <summary>What a manifest entry is: interchangeable options, a linked set, or a wall (a face and a top).</summary>
public enum SpriteEntryKind : byte
{
    Options,
    LinkedSet,
    Wall,
}

/// <summary>One separately authored picture of an entry as the Sprites tab shows it: the entry itself, or a wall's face or top.</summary>
/// <param name="Label">"Face" or "Top" for a wall's parts, the entry's kind otherwise.</param>
/// <param name="Layout">How its slots join, for a linked part; null for options.</param>
/// <param name="RaisedRows">How many rows above its tile it sits: a wall's top, its face's height; otherwise 0.</param>
public sealed record SpriteEntryPartView(string Label, SpriteManifestPart Part, SpriteLinkLayout? Layout, int RaisedRows)
{
    /// <summary>The span the part was authored at (SpriteEntryRules.SpanOf).</summary>
    public (int Columns, int Rows) Span => SpriteEntryRules.SpanOf(Part);

    /// <summary>Its variant sets, each a slot per mask; one set holding every option for options.</summary>
    public IReadOnlyList<SpriteManifestCell?[]> VariantSets =>
        Layout is { } layout
            ? [.. Part.Cells.Chunk(layout.SlotCount)]
            : [[.. Part.Cells]];

    /// <summary>The cell the placement preview draws: a linked part's required piece (a face's standalone one) or fallback (a top's fully joined one) from its first variant set, else its first cell.</summary>
    public SpriteManifestCell? PreviewCell =>
        (Layout is { } layout && Part.Cells.Count >= layout.SlotCount ? layout.PieceFor([.. Part.Cells.Take(layout.SlotCount)], layout.DefaultSelectedMask) : null)
        ?? Part.Cells.FirstOrDefault(cell => cell is not null);
}

/// <summary>One problem with an entry, as the Error List shows it.</summary>
public sealed record SpriteEntryProblem(WorkshopProblemSeverity Severity, string Description);

/// <summary>A manifest entry as the Sprites tab shows it: its kind, its parts, the sheets it draws from, and what is wrong with it.</summary>
/// <remarks>
/// Errors are what the game refuses at load (SpriteManifestValidation): the entry is left out and its name draws its glyph.
/// Warnings are what an editor marks but the game draws anyway: a cell that doesn't fit its part's span, a sheet whose file isn't there.
/// </remarks>
/// <param name="Sheets">The sheets its cells draw from, each once, in the order its cells first name them; a sheet no record holds isn't listed (an error).</param>
public sealed record SpriteEntryView(SpriteManifestEntry Entry, SpriteEntryKind Kind, IReadOnlyList<SpriteEntryPartView> Parts, IReadOnlyList<SpriteSheetRecord> Sheets, IReadOnlyList<SpriteEntryProblem> Problems)
{
    public string Name => Entry.Name;

    /// <summary>The paths of Sheets, in their order.</summary>
    public IReadOnlyList<string> SheetPaths => [.. Sheets.Select(static sheet => sheet.Path)];

    /// <param name="sheets">The sheets the entry's cells name.</param>
    /// <param name="sheetExists">Whether a sheet path (relative to the spritesheets folder) is a file there.</param>
    /// <param name="reachBox">The box the game holds sprites to (SpriteManifest.ReachBox).</param>
    public static SpriteEntryView Of(SpriteManifestEntry entry, SpriteSheets sheets, Func<string, bool> sheetExists, SpritePlacementRules reachBox)
    {
        var face = entry.Face;
        var kind = entry.Top is not null ? SpriteEntryKind.Wall : entry.Linking != SpriteLinking.None ? SpriteEntryKind.LinkedSet : SpriteEntryKind.Options;
        List<SpriteEntryPartView> parts = kind == SpriteEntryKind.Wall
            ? [new("Face", face, LayoutOf(face.Linking), 0), new("Top", entry.Top!, LayoutOf(entry.Top!.Linking), face.HeightRows(sheets))]
            : [new(kind == SpriteEntryKind.LinkedSet ? "Linked set" : "Options", face, LayoutOf(face.Linking), 0)];

        var entrySheets = parts.SelectMany(static part => part.Part.Cells).OfType<SpriteManifestCell>().Select(cell => cell.SheetId).Distinct()
            .Select(id => sheets.TryGet(id, out var sheet) ? sheet : null).OfType<SpriteSheetRecord>().ToList();
        return new SpriteEntryView(entry, kind, parts, entrySheets, ProblemsOf(entry, parts, sheets, entrySheets, sheetExists, reachBox));
    }

    /// <summary>How a part linked by linking lays out its slots; null for None.</summary>
    public static SpriteLinkLayout? LayoutOf(SpriteLinking linking) => linking switch
    {
        SpriteLinking.Cardinal => SpriteLinkLayout.Cardinal,
        SpriteLinking.Horizontal => SpriteLinkLayout.Horizontal,
        SpriteLinking.Edges => SpriteLinkLayout.Edges,
        _ => null,
    };

    private static List<SpriteEntryProblem> ProblemsOf(SpriteManifestEntry entry, IReadOnlyList<SpriteEntryPartView> parts, SpriteSheets sheets, IReadOnlyList<SpriteSheetRecord> entrySheets, Func<string, bool> sheetExists, SpritePlacementRules reachBox)
    {
        var problems = new List<SpriteEntryProblem>();
        if (SpriteManifestValidation.FindProblem(entry, sheets, reachBox) is { } refusal)
        {
            problems.Add(new SpriteEntryProblem(WorkshopProblemSeverity.Error, $"{refusal} The game leaves it out, so its name draws its glyph."));
        }

        foreach (var part in parts)
        {
            if (SpriteEntryRules.CountMisfits(part.Part) is var misfits and > 0)
            {
                var (columns, rows) = part.Span;
                var subject = parts.Count > 1 ? $"'{entry.Name}' ({part.Label.ToLowerInvariant()})" : $"'{entry.Name}'";
                problems.Add(new SpriteEntryProblem(WorkshopProblemSeverity.Warning, $"Sprite {subject} has {misfits} cell(s) that aren't its expected {columns}x{rows} cells in Width and Height."));
            }
        }

        foreach (var sheet in entrySheets.Where(sheet => !sheetExists(sheet.Path)))
        {
            problems.Add(new SpriteEntryProblem(WorkshopProblemSeverity.Warning, $"Sprite '{entry.Name}' draws from {sheet.Path}, which isn't in the spritesheets folder."));
        }

        return problems;
    }
}
