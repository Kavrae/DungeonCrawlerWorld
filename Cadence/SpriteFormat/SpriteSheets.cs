using System.Diagnostics.CodeAnalysis;
using System.Text;
using Engine.Content;

namespace SpriteFormat;

/// <summary>The loaded Sheets table: every sheet by Guid, and why each record left out was left out.</summary>
/// <remarks>
/// A content table like Sprites (a header line, then one record per line in Guid order). A disabled record is left out: a sheet is
/// never retired in favour of another, only deleted once nothing draws from it. A second record for a path already loaded is left out
/// and reported, so a path is one sheet, and so is one whose path could reach outside the spritesheets folder (SpriteSheetRecord.PathProblemOf).
/// </remarks>
public sealed class SpriteSheets
{
    public const string TableName = "Sheets";

    /// <summary>The table's file in a content layer's folder, beside Sprites.jsonl.</summary>
    public const string FileName = "Sheets.jsonl";

    private readonly Dictionary<Guid, SpriteSheetRecord> _sheetsById;

    private SpriteSheets(Dictionary<Guid, SpriteSheetRecord> sheetsById, IReadOnlyList<string> problems)
    {
        _sheetsById = sheetsById;
        Problems = problems;
    }

    public static SpriteSheets Empty { get; } = new([], []);

    /// <summary>Every sheet loaded.</summary>
    public IEnumerable<SpriteSheetRecord> All => _sheetsById.Values;

    /// <summary>Why each record left out was left out, in file order.</summary>
    public IReadOnlyList<string> Problems { get; }

    public bool TryGet(Guid id, [NotNullWhen(true)] out SpriteSheetRecord? sheet) => _sheetsById.TryGetValue(id, out sheet);

    /// <summary>The sheet cell draws from, or null when no record holds it.</summary>
    public SpriteSheetRecord? SheetOf(SpriteManifestCell cell) => _sheetsById.GetValueOrDefault(cell.SheetId);

    /// <summary>The sheets of records, the first of each path kept and every other reported.</summary>
    public static SpriteSheets FromRecords(IEnumerable<SpriteSheetRecord> records) => Check(records, []);

    /// <summary>Reads and checks the Sheets table at path; a missing file holds no sheets.</summary>
    public static SpriteSheets Load(string path) =>
        File.Exists(path) ? Read(File.ReadAllText(path, Encoding.UTF8), System.IO.Path.GetFileName(path)) : Empty;

    /// <summary>Reads and checks text, a whole Sheets table; fileName names it in problems.</summary>
    public static SpriteSheets Read(string text, string fileName)
    {
        var failures = new List<ContentFailure>();
        var file = ContentTable.Read<SpriteSheetRecord>(text, fileName, TableName, SpriteManifest.Types, NoContentReferences.Instance, failures);
        var recordsById = new Dictionary<Guid, ContentTableRecord<SpriteSheetRecord>>();
        foreach (var record in file.Records)
        {
            recordsById.Remove(record.Id);
            recordsById[record.Id] = record;
        }

        return Check(recordsById.Values.Where(static record => !record.IsDisabled && record.Value is not null).Select(static record => record.Value!), [.. failures.Select(static failure => failure.ToString())]);
    }

    private static SpriteSheets Check(IEnumerable<SpriteSheetRecord> records, List<string> problems)
    {
        var sheetsById = new Dictionary<Guid, SpriteSheetRecord>();
        var paths = new HashSet<string>(SpriteSheetRecord.PathComparer);
        foreach (var sheet in records)
        {
            if (SpriteSheetRecord.PathProblemOf(sheet.Path) is { } pathProblem)
            {
                problems.Add($"Sheet {ContentGuid.Format(sheet.Id)} is left out: {pathProblem}");
                continue;
            }

            if (!paths.Add(sheet.Path))
            {
                problems.Add($"Sheet '{sheet.Path}' appears more than once; a path is one sheet, so only the first is loaded.");
                continue;
            }

            sheetsById.TryAdd(sheet.Id, sheet);
        }

        return new SpriteSheets(sheetsById, problems);
    }
}
