using System.Text.Json.Nodes;
using Builders.Editing;
using SpriteFormat;
using Workshop.Editing;
using Workshop.Notes;

namespace Builders.Sprites;

/// <summary>
/// The save check for sheet grids: a sheet the save would write whose grid -- cell size, margin or spacing -- differs from
/// its saved line (its draft, else master's), and every held sprite with a cell on it that now cuts a different rectangle.
/// </summary>
/// <remarks>
/// A sheet saved as a draft was asked about by that save, so publishing it later asks nothing; a new sheet cut nothing
/// before. A sprite reached by several changed sheets is listed once, under the first.
/// </remarks>
public sealed class SheetGridChanges(ContentEditingTable<SpriteSheetRecord> sheets, ContentEditingTable<SpriteManifestEntry> sprites, Func<DateOnly>? today = null) : IContentSaveCheck
{
    public const string Subject = "grid changes";

    public ContentSaveCheckResult? Check(IReadOnlySet<ContentRecordKey>? only)
    {
        var changed = ChangedGrids(only);
        if (changed.Count == 0)
        {
            return null;
        }

        var written = today?.Invoke() ?? DateOnly.FromDateTime(DateTime.Now);

        var marks = new List<ContentSaveCheckMark>();
        foreach (var sprite in sprites.Documents)
        {
            if (sprite.IsReadOnly)
            {
                continue;
            }

            foreach (var (before, after) in changed)
            {
                if (CellsOf(sprite.LastGood).Any(cell => cell is not null && cell.SheetId == after.Id && cell.SourceRectangleOn(before) != cell.SourceRectangleOn(after)))
                {
                    marks.Add(new ContentSaveCheckMark(sprites, sprite.Id, $"{sprites.NameOf(sprite.Id)}  ({after.DisplayName})", new WorkshopNote(NoteOf(before, after), written)));
                    break;
                }
            }
        }

        if (marks.Count == 0)
        {
            return null;
        }

        var spritesText = marks.Count == 1 ? "1 sprite" : $"{marks.Count} sprites";
        return new ContentSaveCheckResult(
            Subject,
            $"Changed grids re-cut the cells of {spritesText}: each draws different pixels from its sheet.",
            $"Mark {spritesText} TODO: sheet grids changed",
            marks);
    }

    /// <summary>Each sheet of only (every sheet, when null) whose grid as held differs from its saved line's: the grid saved, then the grid held.</summary>
    private List<(SpriteSheetRecord Before, SpriteSheetRecord After)> ChangedGrids(IReadOnlySet<ContentRecordKey>? only)
    {
        var changed = new List<(SpriteSheetRecord Before, SpriteSheetRecord After)>();
        foreach (var sheet in sheets.Documents)
        {
            if (sheet.IsReadOnly
                || (only is not null && !only.Contains(new ContentRecordKey(sheets.TableName, sheet.Id)))
                || (sheet.DraftJson ?? sheet.MasterLine) is not { } savedLine
                || JsonNode.Parse(savedLine) is not JsonObject saved)
            {
                continue;
            }

            var before = WithGridOf(sheet.LastGood, saved);
            var after = WithGridOf(sheet.LastGood, sheet.Record.Root);
            if (!SameGrid(before, after))
            {
                changed.Add((before, after));
            }
        }

        return changed;
    }

    private static IEnumerable<SpriteManifestCell?> CellsOf(SpriteManifestEntry entry) => entry.Cells.Concat(entry.Top?.Cells ?? []);

    /// <summary>sheet with the grid json holds, each value omitted read as its default.</summary>
    private static SpriteSheetRecord WithGridOf(SpriteSheetRecord sheet, JsonObject json) => sheet with
    {
        CellWidth = PixelsOf(json, SpriteContentCodecs.CellWidthKey, SpriteSheetRecord.DefaultCellPixels),
        CellHeight = PixelsOf(json, SpriteContentCodecs.CellHeightKey, SpriteSheetRecord.DefaultCellPixels),
        MarginX = PixelsOf(json, SpriteContentCodecs.MarginXKey, 0),
        MarginY = PixelsOf(json, SpriteContentCodecs.MarginYKey, 0),
        SpacingX = PixelsOf(json, SpriteContentCodecs.SpacingXKey, 0),
        SpacingY = PixelsOf(json, SpriteContentCodecs.SpacingYKey, 0),
    };

    private static int PixelsOf(JsonObject json, string key, int omitted) =>
        json[key] is JsonValue value && value.TryGetValue<int>(out var pixels) ? pixels : omitted;

    private static bool SameGrid(SpriteSheetRecord left, SpriteSheetRecord right) =>
        left.CellWidth == right.CellWidth && left.CellHeight == right.CellHeight
        && left.MarginX == right.MarginX && left.MarginY == right.MarginY
        && left.SpacingX == right.SpacingX && left.SpacingY == right.SpacingY;

    /// <summary>"terrain.png's grid changed from 16 x 16 (margin 0 x 0, spacing 0 x 0) to 16 x 24 (margin 0 x 0, spacing 1 x 1): check its cells."</summary>
    public static string NoteOf(SpriteSheetRecord before, SpriteSheetRecord after) =>
        $"{after.DisplayName}'s grid changed from {GridText(before)} to {GridText(after)}: check its cells.";

    private static string GridText(SpriteSheetRecord sheet) =>
        $"{sheet.CellWidth} x {sheet.CellHeight} (margin {sheet.MarginX} x {sheet.MarginY}, spacing {sheet.SpacingX} x {sheet.SpacingY})";
}
