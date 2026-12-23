using System.Diagnostics.CodeAnalysis;
using System.Text;
using Engine.Content;

namespace SpriteFormat;

/// <summary>A loaded sprite manifest: every entry of the Sprites table that keeps the rules, by name, by Guid and in file order, the redirects of disabled ones, and why each other record was left out.</summary>
/// <remarks>
/// The game loads Definitions/Master/Sprites.jsonl, with the Sheets table beside it (Sheets.jsonl, SpriteSheets), through Load; the
/// Workshop edits the same records and builds a manifest of what it holds through FromEntries. One model serves both: fields only an
/// editor reads (spans, an unfinished set's empty slots) are content the next edit needs, and the game simply doesn't read them.
///
/// The table is a content table like any other (SpriteContentCodecs): a header line, then one record per line in Guid order, a
/// disabled record ("off") kept in its place with the Guid that replaces it ("rep"). A record that doesn't decode, breaks a rule of
/// SpriteManifestValidation, or repeats a name already loaded is left out and reported in Problems rather than refusing the whole
/// table: one bad sprite draws its glyph, the way a sprite the manifest lacks does.
/// </remarks>
public sealed class SpriteManifest
{
    public const string TableName = "Sprites";

    /// <summary>The table's file in a content layer's folder (Definitions/Master).</summary>
    public const string FileName = "Sprites.jsonl";

    /// <summary>How many redirects are followed from one Guid before the chain is taken as a cycle.</summary>
    private const int MaximumRedirectHops = 16;

    private readonly Dictionary<string, SpriteManifestEntry> _entriesByName;
    private readonly Dictionary<Guid, SpriteManifestEntry> _entriesById;

    private SpriteManifest(List<SpriteManifestEntry> entries, Dictionary<string, SpriteManifestEntry> entriesByName, Dictionary<Guid, SpriteManifestEntry> entriesById, IReadOnlyDictionary<Guid, Guid> redirects, SpriteSheets sheets, List<string> problems)
    {
        Entries = entries;
        Sheets = sheets;
        _entriesByName = entriesByName;
        _entriesById = entriesById;
        Redirects = redirects;
        Problems = problems;
    }

    /// <summary>The Sprites table's codecs, and nothing else: what the table is read and written with outside a game build.</summary>
    public static ContentTypeRegistry Types { get; } = ContentTypeRegistry.ForOwners(new SpriteContentTypes());

    /// <summary>The sheets the entries were checked against, which their cells draw from.</summary>
    public SpriteSheets Sheets { get; }

    /// <summary>Every entry that was loaded, in the order the table lists them.</summary>
    public IReadOnlyList<SpriteManifestEntry> Entries { get; }

    /// <summary>Each disabled record's Guid and the Guid replacing it; one disabled with nothing replacing it isn't listed.</summary>
    public IReadOnlyDictionary<Guid, Guid> Redirects { get; }

    /// <summary>Why each record left out was left out, in file order; empty when every record loaded.</summary>
    public IReadOnlyList<string> Problems { get; }

    public bool TryGetEntry(string name, [NotNullWhen(true)] out SpriteManifestEntry? entry) => _entriesByName.TryGetValue(name, out entry);

    /// <summary>The entry id names, following a disabled record's replacement as far as it goes; a miss for a Guid nothing loaded holds, one disabled with nothing replacing it, or a cycle of replacements.</summary>
    public bool TryGetEntry(Guid id, [NotNullWhen(true)] out SpriteManifestEntry? entry)
    {
        for (var hop = 0; hop < MaximumRedirectHops; hop++)
        {
            if (_entriesById.TryGetValue(id, out entry))
            {
                return true;
            }

            if (!Redirects.TryGetValue(id, out id))
            {
                return false;
            }
        }

        entry = null;
        return false;
    }

    /// <summary>Reads and checks the Sprites table at path against the Sheets table beside it, each entry held to reachBox; a missing file is an empty manifest, and the sheets' problems come first among its own.</summary>
    public static SpriteManifest Load(string path, SpritePlacementRules reachBox)
    {
        var sheets = SpriteSheets.Load(Path.Combine(Path.GetDirectoryName(path) ?? string.Empty, SpriteSheets.FileName));
        var manifest = File.Exists(path) ? Read(File.ReadAllText(path, Encoding.UTF8), Path.GetFileName(path), sheets, reachBox) : FromEntries([], sheets, reachBox);
        return sheets.Problems.Count == 0 ? manifest : new SpriteManifest([.. manifest.Entries], manifest._entriesByName, manifest._entriesById, manifest.Redirects, sheets, [.. sheets.Problems, .. manifest.Problems]);
    }

    /// <summary>Reads and checks the Sprites and Sheets tables across layers, as every content table is read (a later layer's line for a Guid wins, a disabled one redirects): master's, then each mod's beside it; each record that fails is left out and listed, the sheets' first.</summary>
    /// <remarks>A mod's sheet names its PNG under the game's spritesheets folder, as master's does.</remarks>
    public static SpriteManifest Load(ContentLayers layers, SpritePlacementRules reachBox)
    {
        var failures = new List<ContentFailure>();
        var sheetRecords = layers.ReadTable<SpriteSheetRecord>(SpriteSheets.FileName, SpriteSheets.TableName, Types, NoContentReferences.Instance, failures);
        var sheetFailures = failures.Select(static failure => failure.ToString()).ToList();
        failures.Clear();
        var sheets = SpriteSheets.FromRecords(sheetRecords.Records.Select(static record => record.Value));
        var spriteRecords = layers.ReadTable<SpriteManifestEntry>(FileName, TableName, Types, NoContentReferences.Instance, failures);
        return Check(spriteRecords.Records.Select(static record => record.Value), spriteRecords.Redirects, sheets, reachBox, [.. sheetFailures, .. sheets.Problems, .. failures.Select(static failure => failure.ToString())]);
    }

    /// <summary>Reads and checks text, a whole Sprites table, against sheets, leaving out every record that fails, breaks a rule or repeats a name; fileName names it in problems.</summary>
    public static SpriteManifest Read(string text, string fileName, SpriteSheets sheets, SpritePlacementRules reachBox)
    {
        var failures = new List<ContentFailure>();
        var file = ContentTable.Read<SpriteManifestEntry>(text, fileName, TableName, Types, NoContentReferences.Instance, failures);
        var recordsById = new Dictionary<Guid, ContentTableRecord<SpriteManifestEntry>>();
        foreach (var record in file.Records)
        {
            recordsById.Remove(record.Id);
            recordsById[record.Id] = record;
        }

        var redirects = new Dictionary<Guid, Guid>();
        var enabled = new List<SpriteManifestEntry>();
        foreach (var record in recordsById.Values)
        {
            if (record.IsDisabled)
            {
                if (record.Replacement is { } replacement)
                {
                    redirects[record.Id] = replacement;
                }
            }
            else if (record.Value is { } entry)
            {
                enabled.Add(entry);
            }
        }

        return Check(enabled, redirects, sheets, reachBox, [.. failures.Select(failure => failure.ToString())]);
    }

    /// <summary>A manifest of entries drawing from sheets, checked as Load checks a table's: each that breaks a rule or repeats a name is left out and reported.</summary>
    public static SpriteManifest FromEntries(IEnumerable<SpriteManifestEntry> entries, SpriteSheets sheets, SpritePlacementRules reachBox) => Check(entries, new Dictionary<Guid, Guid>(), sheets, reachBox, []);

    /// <summary>A manifest of entries with redirects (a disabled sprite's Guid to its replacement's), checked as FromEntries checks.</summary>
    public static SpriteManifest FromEntries(IEnumerable<SpriteManifestEntry> entries, IReadOnlyDictionary<Guid, Guid> redirects, SpriteSheets sheets, SpritePlacementRules reachBox) => Check(entries, redirects, sheets, reachBox, []);

    private static SpriteManifest Check(IEnumerable<SpriteManifestEntry> candidates, IReadOnlyDictionary<Guid, Guid> redirects, SpriteSheets sheets, SpritePlacementRules reachBox, List<string> problems)
    {
        var entries = new List<SpriteManifestEntry>();
        var entriesByName = new Dictionary<string, SpriteManifestEntry>();
        var entriesById = new Dictionary<Guid, SpriteManifestEntry>();
        foreach (var entry in candidates)
        {
            if (SpriteManifestValidation.FindProblem(entry, sheets, reachBox) is { } problem)
            {
                problems.Add(problem);
                continue;
            }

            if (!entriesByName.TryAdd(entry.Name, entry))
            {
                problems.Add($"Sprite manifest entry '{entry.Name}' appears more than once; each name is one sprite, so only the first is loaded.");
                continue;
            }

            entriesById.TryAdd(entry.Id, entry);
            entries.Add(entry);
        }

        return new SpriteManifest(entries, entriesByName, entriesById, redirects, sheets, problems);
    }

    /// <summary>The enabled entries of the Sprites table at path that decode, unchecked, in file order; none when there is no file yet.</summary>
    public static List<SpriteManifestEntry> ReadEntries(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        var file = ContentTable.Read<SpriteManifestEntry>(path, TableName, Types, NoContentReferences.Instance, []);
        return [.. file.Records.Where(record => !record.IsDisabled && record.Value is not null).Select(record => record.Value!)];
    }

    /// <summary>The whole Sprites table for entries, canonical: the header, then each entry's line in Guid order (ContentGuid.FileOrder).</summary>
    public static string Serialize(IEnumerable<SpriteManifestEntry> entries) =>
        ContentTable.Write(TableName, entries.OrderBy(entry => entry.Id, ContentGuid.FileOrder), Types);
}
