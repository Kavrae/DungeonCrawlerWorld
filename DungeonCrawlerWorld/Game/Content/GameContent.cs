using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Engine.Content;
using Engine.Tags;
using Game.Areas;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Immunity;
using Game.Modules.Inventory;
using Game.Terrain;

namespace Game.Content;

/// <summary>The game's content as a build reads it: the actions, items, auras, area palettes and area placements, one JSON Lines table each, and areas, one file each, resolved across the build's content layers (master, then mods, then a save).</summary>
/// <remarks>
/// Actions, items and auras are indexed, not read whole: opening the content starts a scan of their tables on a worker
/// (ContentLayers.IndexTable), which finds every record's layer, file, line and bytes and a summary of it
/// (DefinitionSummary) without decoding any. ActionTable, ItemTable and AuraTable decode a record the first time it is
/// asked for (IndexedContentTable); Actions, Items and Auras decode every record, for a build that wants them all.
///
/// Areas are in the Areas folder, one ContentDocument per file read in file name order, so an area's rows are one per
/// line; they and the area tables are read whole the first time they are asked for. Every record keeps where it was
/// read from (TryGetLocation, and LocatedRecord for areas, palettes and placements), its layer included.
///
/// A disabled record isn't loaded; when it names a replacement, its Guid redirects to that record. A record that fails is a ContentFailure carrying its layer. Content opened to throw
/// (the game's) stops when the failure is in a master or mod layer, which must load whole; a save's failing record is
/// left out and kept in Failures, never stopping a game. Content opened for a tool collects every failure. The game reads
/// the master copy under its output directory (Content.csproj copies Definitions/Master only, never Definitions/Drafts).
/// </remarks>
public sealed class GameContent
{
    public const string ActionsTable = "Actions";
    public const string ItemsTable = "Items";
    public const string AurasTable = "Auras";
    public const string ImmunitiesTable = "Immunities";
    public const string TerrainTable = "Terrain";

    /// <summary>The sprites, presentation content: a game build reads only its index, to check the sprites content names (SpriteReferenceValidation); its records are decoded by SpriteFormat.</summary>
    public const string SpritesTable = "Sprites";

    /// <summary>The spritesheets sprites cut their cells from, each with its grid: presentation content the game never reads, decoded by SpriteFormat.</summary>
    public const string SheetsTable = "Sheets";

    public const string AreasTable = "Areas";
    public const string AreaPalettesTable = "AreaPalettes";
    public const string AreaPlacementsTable = "AreaPlacements";
    public const string RedirectsTable = "Redirects";

    public const string ActionsFileName = "Actions.jsonl";
    public const string ItemsFileName = "Items.jsonl";
    public const string AurasFileName = "Auras.jsonl";
    public const string ImmunitiesFileName = "Immunities.jsonl";
    public const string TerrainFileName = "Terrain.jsonl";
    public const string SpritesFileName = "Sprites.jsonl";
    public const string SheetsFileName = "Sheets.jsonl";
    public const string AreaPalettesFileName = "AreaPalettes.jsonl";
    public const string AreaPlacementsFileName = "AreaPlacements.jsonl";
    public const string RedirectsFileName = "Redirects.jsonl";

    /// <summary>The folder of area files, one area each (an AreasTable document).</summary>
    public const string AreasDirectoryName = "Areas";

    /// <summary>An area file's extension.</summary>
    public const string AreaFileExtension = ".json";

    /// <summary>What the shipped content's layer is called.</summary>
    public const string MasterLayerName = "Master";

    private const string NameKey = "n";
    private const string SpriteKey = "sp";
    private const string TagsKey = "t";
    private const string CanTradeKey = "tr";
    private const string ContentsKey = "ct";

    private readonly ContentReadState _state;
    private readonly Dictionary<string, Dictionary<Guid, ContentRecordLocation>> _locationsByTable = [];
    private readonly Task<Indexes> _indexing;
    private readonly HeldReferences _heldReferences;

    private LayeredRecords<AreaDefinition>? _areas;
    private LayeredRecords<ImmunityDefinition>? _immunities;
    private LayeredRecords<TerrainDefinition>? _terrain;
    private LayeredRecords<AreaPalette>? _areaPalettes;
    private LayeredRecords<AreaPlacement>? _areaPlacements;
    private LayeredRecords<ContentRedirect>? _redirects;

    private GameContent(ContentLayers layers, ContentTypeRegistry types, bool throwsOnFailure)
    {
        _state = new ContentReadState(layers, types, throwsOnFailure);
        _heldReferences = new HeldReferences(this);
        ActionTable = new IndexedContentTable<ActionDefinition, DefinitionSummary>(_state, ActionsTable, ActionsFileName, () => IndexesNow.Actions, _heldReferences);
        ItemTable = new IndexedContentTable<ItemDefinition, DefinitionSummary>(_state, ItemsTable, ItemsFileName, () => IndexesNow.Items, _heldReferences);
        AuraTable = new IndexedContentTable<AuraDefinition, DefinitionSummary>(_state, AurasTable, AurasFileName, () => IndexesNow.Auras, _heldReferences);
        _indexing = Task.Run(ScanIndexes);
    }

    /// <summary>Where the game's own build output keeps the master manifest.</summary>
    public static string DefaultMasterDirectory => Path.Combine(AppContext.BaseDirectory, "Definitions", "Master");

    /// <summary>The master manifest under directory, as a layer, read whole as it opens: the Workshop publishes into the master a game it started reads, so nothing is read from the folder later.</summary>
    public static ContentLayer MasterLayer(string directory) => ContentLayer.ReadWhole(MasterLayerName, ContentLayerKind.Master, directory);

    /// <summary>A stack of the master manifest under directory alone, as it is now.</summary>
    public static ContentLayers MasterOnly(string directory) => new([MasterLayer(directory)]);

    /// <summary>Every table, in the order the game reads them.</summary>
    public static IReadOnlyList<string> TableNames { get; } = [AurasTable, ImmunitiesTable, TerrainTable, ActionsTable, ItemsTable, AreaPalettesTable, AreaPlacementsTable, AreasTable, RedirectsTable];

    /// <summary>The layers this content is read across, lowest first.</summary>
    public ContentLayers Layers => _state.Layers;

    /// <summary>The actions, each decoded the first time it is asked for, with the auras it holds.</summary>
    public IndexedContentTable<ActionDefinition, DefinitionSummary> ActionTable { get; }

    /// <summary>The items, as ActionTable, a scroll's with its spell.</summary>
    public IndexedContentTable<ItemDefinition, DefinitionSummary> ItemTable { get; }

    /// <summary>The auras, as ActionTable.</summary>
    public IndexedContentTable<AuraDefinition, DefinitionSummary> AuraTable { get; }

    /// <summary>Every enabled aura, decoded now if it wasn't already, in index order.</summary>
    public IReadOnlyList<AuraDefinition> Auras => AuraTable.LoadAll();

    /// <summary>Every enabled action, decoded now if it wasn't already, in index order (each Guid where it first appeared) -- the order the catalogs register them in.</summary>
    public IReadOnlyList<ActionDefinition> Actions => ActionTable.LoadAll();

    /// <summary>Every enabled item, decoded now if it wasn't already, in index order.</summary>
    public IReadOnlyList<ItemDefinition> Items => ItemTable.LoadAll();

    /// <summary>Every enabled area, one per file of the Areas folder (in file name order within a layer), with where it was read from.</summary>
    public IReadOnlyList<LocatedRecord<AreaDefinition>> Areas => Located(_areas ??= ReadAreas());

    /// <summary>Every enabled immunity, in order, with where it was read from: read whole the first time it is asked for, the table being small and every build needing all of it.</summary>
    public IReadOnlyList<LocatedRecord<ImmunityDefinition>> Immunities => Located(_immunities ??= ReadTable<ImmunityDefinition>(ImmunitiesFileName, ImmunitiesTable));

    /// <summary>Each disabled immunity that names a replacement, from its Guid to the replacement's.</summary>
    public IReadOnlyDictionary<Guid, Guid> ImmunityRedirects => (_immunities ??= ReadTable<ImmunityDefinition>(ImmunitiesFileName, ImmunitiesTable)).Redirects;

    /// <summary>Every enabled terrain, in order, with where it was read from: read whole the first time it is asked for, as immunities are, every build with a map needing all of it. Its aura grants decode through the Auras table.</summary>
    public IReadOnlyList<LocatedRecord<TerrainDefinition>> Terrain => Located(_terrain ??= ReadTerrain());

    /// <summary>Each disabled terrain that names a replacement, from its Guid to the replacement's.</summary>
    public IReadOnlyDictionary<Guid, Guid> TerrainRedirects => (_terrain ??= ReadTerrain()).Redirects;

    /// <summary>Every enabled area palette, in order, with where it was read from.</summary>
    public IReadOnlyList<LocatedRecord<AreaPalette>> AreaPalettes => Located(_areaPalettes ??= ReadTable<AreaPalette>(AreaPalettesFileName, AreaPalettesTable));

    /// <summary>Every enabled fixed area placement, in order, with where it was read from.</summary>
    public IReadOnlyList<LocatedRecord<AreaPlacement>> AreaPlacements => Located(_areaPlacements ??= ReadTable<AreaPlacement>(AreaPlacementsFileName, AreaPlacementsTable));

    /// <summary>Every record removed outright and what it resolves to now (the Redirects table), across layers -- kept, not applied: nothing holds an old Guid until entity saves exist.</summary>
    public IReadOnlyList<ContentRedirect> Redirects => [.. (_redirects ??= ReadTable<ContentRedirect>(RedirectsFileName, RedirectsTable)).Records.Select(record => record.Value)];

    /// <summary>Each disabled area that names a replacement, from its Guid to the replacement's.</summary>
    public IReadOnlyDictionary<Guid, Guid> AreaRedirects => (_areas ??= ReadAreas()).Redirects;

    /// <summary>Each disabled area palette that names a replacement, from its Guid to the replacement's.</summary>
    public IReadOnlyDictionary<Guid, Guid> AreaPaletteRedirects => (_areaPalettes ??= ReadTable<AreaPalette>(AreaPalettesFileName, AreaPalettesTable)).Redirects;

    /// <summary>Each disabled area placement that names a replacement, from its Guid to the replacement's.</summary>
    public IReadOnlyDictionary<Guid, Guid> AreaPlacementRedirects => (_areaPlacements ??= ReadTable<AreaPlacement>(AreaPlacementsFileName, AreaPlacementsTable)).Redirects;

    /// <summary>Every record that couldn't be indexed or loaded so far, each with its layer.</summary>
    public IReadOnlyList<ContentFailure> Failures => _state.Failures;

    private Indexes IndexesNow
    {
        get
        {
            var indexes = _indexing.GetAwaiter().GetResult();
            _state.ThrowIfStopping();
            return indexes;
        }
    }

    /// <summary>The content across layers, each record read when first asked for; a master or mod record that fails throws then, and a save's that fails is left out.</summary>
    public static GameContent Open(ContentLayers layers, ContentTypeRegistry types) => new(layers, types, throwsOnFailure: true);

    /// <summary>The content across layers, each record read when first asked for, a record that fails left out and kept in Failures -- for a tool's build, which shows what is wrong instead of stopping.</summary>
    public static GameContent OpenCollectingFailures(ContentLayers layers, ContentTypeRegistry types) => new(layers, types, throwsOnFailure: false);

    /// <summary>Reads every table across layers now, collecting every failure in Failures rather than throwing; a table a layer lacks is empty in it.</summary>
    public static GameContent Load(ContentLayers layers, ContentTypeRegistry types)
    {
        var content = new GameContent(layers, types, throwsOnFailure: false);
        _ = content.Auras;
        _ = content.Immunities;
        _ = content.Terrain;
        _ = content.Actions;
        _ = content.Items;
        _ = content.AreaPalettes;
        _ = content.AreaPlacements;
        _ = content.Areas;
        _ = content.Redirects;
        return content;
    }

    /// <summary>Whether a layer's Sprites table holds id, directly or through a disabled sprite's replacement; read from the index alone, never decoding a sprite.</summary>
    public bool HasSprite(Guid id) => IndexesNow.Sprites.TryResolve(id, out _);

    /// <summary>A failure for every sprite an action, item (its map sprite too) or terrain names that no layer's Sprites table holds, at its file, line and the sprite's column, naming its layer.</summary>
    /// <remarks>Actions and items are read from their index, so none is decoded for it; terrain is read whole, as it always is, by a build that declares its codec.</remarks>
    public IReadOnlyList<ContentFailure> SpriteReferenceFailures()
    {
        var failures = new List<ContentFailure>();
        foreach (var entry in ActionTable.Entries.Concat(ItemTable.Entries))
        {
            AddFailureUnlessHeld(entry.Summary.SpriteId, SpriteKey, SpriteReferenceValidation.SpriteRole);
            AddFailureUnlessHeld(entry.Summary.MapSpriteId, ItemContent.MapSpriteKey, SpriteReferenceValidation.MapSpriteRole);

            void AddFailureUnlessHeld(Guid? spriteId, string key, string role)
            {
                if (spriteId is { } id && !HasSprite(id))
                {
                    var bytes = entry.Layer.ReadBytes(entry.File, entry.Offset, entry.Length);
                    failures.Add(SpriteReferenceFailure(entry.Layer, entry.File, entry.Line, ColumnOf(key, bytes, entry.File), entry.Id, entry.Summary.Name, id, role));
                }
            }
        }

        foreach (var terrain in _state.Types.TryGetValueCodec(typeof(TerrainDefinition), out _) ? Terrain : [])
        {
            if (terrain.Value.SpriteId is { } spriteId && !HasSprite(spriteId))
            {
                var location = terrain.Location;
                var column = RecordBytesAt(location) is { } recordBytes ? ColumnOf(SpriteKey, recordBytes, location.File) : 0;
                failures.Add(SpriteReferenceFailure(location.Layer, location.File, location.Line, column, terrain.Value.Id, terrain.Value.Name, spriteId, SpriteReferenceValidation.SpriteRole));
            }
        }

        return failures;
    }

    /// <summary>Where table tableName's record id was read from, once that table has been read or indexed; false for a Guid it doesn't hold.</summary>
    public bool TryGetLocation(string tableName, Guid id, [MaybeNullWhen(false)] out ContentRecordLocation location)
    {
        if (IndexedTableOf(tableName) is { } indexedTable)
        {
            return indexedTable.TryGetLocation(id, out location);
        }

        location = null;
        lock (_locationsByTable)
        {
            return _locationsByTable.TryGetValue(tableName, out var locations) && locations.TryGetValue(id, out location);
        }
    }

    /// <summary>For table tableName in layer: how many records the layer wins, how many of those are decoded so far, and how many of its lines failed and were left out.</summary>
    /// <remarks>An area table is read whole, so all it holds is decoded; an action, item or aura table counts a record decoded once something asked for it.</remarks>
    public ContentTableCounts CountIn(ContentLayer layer, string tableName)
    {
        if (IndexedTableOf(tableName) is { } indexedTable)
        {
            return indexedTable.CountIn(layer);
        }

        int records;
        lock (_locationsByTable)
        {
            records = _locationsByTable.TryGetValue(tableName, out var locations) ? locations.Values.Count(location => ReferenceEquals(location.Layer, layer)) : 0;
        }

        var leftOut = Failures.Count(failure => failure.Layer == layer.Name && IsFileOf(tableName, failure.File));
        return new ContentTableCounts(records, records, leftOut);
    }

    /// <summary>The file table tableName is read from; throws for Areas, which is a folder of files.</summary>
    public static string FileNameOf(string tableName) => tableName switch
    {
        ActionsTable => ActionsFileName,
        ItemsTable => ItemsFileName,
        AurasTable => AurasFileName,
        ImmunitiesTable => ImmunitiesFileName,
        TerrainTable => TerrainFileName,
        SpritesTable => SpritesFileName,
        SheetsTable => SheetsFileName,
        AreaPalettesTable => AreaPalettesFileName,
        AreaPlacementsTable => AreaPlacementsFileName,
        RedirectsTable => RedirectsFileName,
        _ => throw new ArgumentException($"{tableName} isn't one file.", nameof(tableName)),
    };

    /// <summary>Whether table tableName is read from file, a path inside a layer.</summary>
    public static bool IsFileOf(string tableName, string file) => tableName switch
    {
        ActionsTable => file == ActionsFileName,
        ItemsTable => file == ItemsFileName,
        AurasTable => file == AurasFileName,
        ImmunitiesTable => file == ImmunitiesFileName,
        TerrainTable => file == TerrainFileName,
        SpritesTable => file == SpritesFileName,
        SheetsTable => file == SheetsFileName,
        AreaPalettesTable => file == AreaPalettesFileName,
        AreaPlacementsTable => file == AreaPlacementsFileName,
        RedirectsTable => file == RedirectsFileName,
        AreasTable => file.StartsWith(AreasDirectoryName + "/", StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>Throws when any record read so far failed in a layer a game can't start without: master or a mod.</summary>
    public void ThrowIfFailed() => _state.ThrowIfFailed(Failures);

    /// <summary>Throws when any of failures, found by a check over the content, is in a layer a game can't start without: master or a mod.</summary>
    /// <remarks>A save's is left to the check that loads its records (ContentChecks), which leaves the record out.</remarks>
    public void ThrowIfFailed(IReadOnlyList<ContentFailure> failures) => _state.ThrowIfFailed(failures);

    /// <summary>The table tableName names when its records are indexed; null for one read whole.</summary>
    private IIndexedContentTable? IndexedTableOf(string tableName) => tableName switch
    {
        ActionsTable => ActionTable,
        ItemsTable => ItemTable,
        AurasTable => AuraTable,
        _ => null,
    };

    private Indexes ScanIndexes()
    {
        var failures = new List<ContentFailure>();
        var auras = _state.Layers.IndexTable(AurasFileName, AurasTable, Summarize, failures);
        var actions = _state.Layers.IndexTable(ActionsFileName, ActionsTable, Summarize, failures);
        var items = _state.Layers.IndexTable(ItemsFileName, ItemsTable, Summarize, failures);
        var sprites = _state.Layers.IndexTable(SpritesFileName, SpritesTable, SummarizeSprite, failures);
        _state.AddFailures(failures);

        return new Indexes(auras, actions, items, sprites);
    }

    /// <summary>A sprite record's name, the one thing a game build reads of it.</summary>
    private static string SummarizeSprite(JsonElement record) =>
        record.TryGetProperty(NameKey, out var nameElement) && nameElement.ValueKind == JsonValueKind.String ? nameElement.GetString()! : string.Empty;

    private static ContentFailure SpriteReferenceFailure(ContentLayer layer, string file, int line, int column, Guid recordId, string recordName, Guid spriteId, string role) =>
        new(file, line, recordId, $"'{recordName}' names {role} {ContentGuid.Format(spriteId)}, which no content layer's {SpritesTable} table holds.", column, layer.Name);

    /// <summary>The 1-based column the value of a record's own field key starts at, in recordBytes, one record's line; 0 when it can't be found.</summary>
    private static int ColumnOf(string key, byte[] recordBytes, string file) =>
        Engine.Json.JsonSourceMap.Of(recordBytes, file).TryGetPosition(key, out _, out var column) ? column : 0;

    /// <summary>The bytes of the table line a record was read from, or null when the layer no longer holds it.</summary>
    internal static byte[]? RecordBytesAt(ContentRecordLocation location) =>
        location.Layer.TryReadBytes(location.File, out var fileBytes) ? LineBytes(fileBytes, location.Line) : null;

    /// <summary>The bytes of the 1-based line in a file's bytes, or null past its end.</summary>
    private static byte[]? LineBytes(byte[] fileBytes, int line)
    {
        var start = 0;
        for (var current = 1; current < line; current++)
        {
            var newline = Array.IndexOf(fileBytes, (byte)'\n', start);
            if (newline < 0)
            {
                return null;
            }

            start = newline + 1;
        }

        var end = Array.IndexOf(fileBytes, (byte)'\n', start);
        return fileBytes[start..(end < 0 ? fileBytes.Length : end)];
    }

    /// <summary>What the summary holds of one enabled record's raw JSON: anything unreadable reads as its default, since decoding is what reports it.</summary>
    private static DefinitionSummary Summarize(JsonElement record)
    {
        ContentGuid.TryParse(record.GetProperty(ContentTable.IdKey).GetString()!, out var id);
        var name = record.TryGetProperty(NameKey, out var nameElement) && nameElement.ValueKind == JsonValueKind.String ? nameElement.GetString()! : string.Empty;
        var spriteId = GuidOf(record, SpriteKey);
        var mapSpriteId = GuidOf(record, ItemContent.MapSpriteKey);
        var canTrade = !record.TryGetProperty(CanTradeKey, out var tradeElement) || tradeElement.ValueKind != JsonValueKind.False;
        var hasContents = record.TryGetProperty(ContentsKey, out _);
        var isCore = record.TryGetProperty(ActionContentCodecs.CoreKey, out var coreElement) && coreElement.ValueKind == JsonValueKind.True;

        var tags = new List<GameplayTag>();
        if (record.TryGetProperty(TagsKey, out var tagsElement) && tagsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var tag in tagsElement.EnumerateArray())
            {
                if (tag.ValueKind == JsonValueKind.String && GameplayTag.TryGet(tag.GetString()!, out var gameplayTag))
                {
                    tags.Add(gameplayTag);
                }
            }
        }

        return new DefinitionSummary(id, name, spriteId, mapSpriteId, GameplayTagSet.Create(tags.ToArray()), canTrade, hasContents, isCore);
    }

    private static Guid? GuidOf(JsonElement record, string key) =>
        record.TryGetProperty(key, out var element) && element.ValueKind == JsonValueKind.String && ContentGuid.TryParse(element.GetString()!, out var id) ? id : null;

    private LayeredRecords<T> ReadTable<T>(string fileName, string tableName)
        where T : class =>
        Read(failures => _state.Layers.ReadTable<T>(fileName, tableName, _state.Types, NoContentReferences.Instance, failures), tableName);

    private LayeredRecords<TerrainDefinition> ReadTerrain() =>
        Read(failures => _state.Layers.ReadTable<TerrainDefinition>(TerrainFileName, TerrainTable, _state.Types, _heldReferences, failures), TerrainTable);

    private LayeredRecords<AreaDefinition> ReadAreas() =>
        Read(failures => _state.Layers.ReadDocuments<AreaDefinition>(AreasDirectoryName, AreaFileExtension, AreasTable, _state.Types, NoContentReferences.Instance, failures), AreasTable);

    /// <summary>Reads one whole table, remembers where each of its records came from, and throws if it failed where that stops the build.</summary>
    private LayeredRecords<T> Read<T>(Func<List<ContentFailure>, LayeredRecords<T>> read, string tableName)
        where T : class
    {
        var failures = new List<ContentFailure>();
        var records = read(failures);
        var locations = new Dictionary<Guid, ContentRecordLocation>(records.Records.Count);
        foreach (var record in records.Records)
        {
            locations[record.Id] = LocationOf(record);
        }

        lock (_locationsByTable)
        {
            _locationsByTable[tableName] = locations;
        }

        _state.AddFailures(failures);
        _state.ThrowIfStopping();
        return records;
    }

    private static ContentRecordLocation LocationOf<T>(ContentLayerRecord<T> record)
        where T : class =>
        new(record.Layer, record.File, record.Line, record.Source);

    private static List<LocatedRecord<T>> Located<T>(LayeredRecords<T> records)
        where T : class =>
        [.. records.Records.Select(record => new LocatedRecord<T>(record.Value, LocationOf(record)))];

    /// <summary>Writes auras, actions and items to directory's three tables, canonically and each in Guid order (ContentGuid.FileOrder) -- the master layer's files.</summary>
    /// <remarks>Disabled records already in a table are kept as written, at their Guid's place among the rest, so re-exporting never drops or moves them.</remarks>
    public static void WriteMaster(string directory, IEnumerable<AuraDefinition> auras, IEnumerable<ActionDefinition> actions, IEnumerable<ItemDefinition> items, ContentTypeRegistry types)
    {
        Directory.CreateDirectory(directory);
        WriteTable(Path.Combine(directory, AurasFileName), AurasTable, auras, static aura => aura.Id, types);
        WriteTable(Path.Combine(directory, ActionsFileName), ActionsTable, actions, static action => action.Id, types);
        WriteTable(Path.Combine(directory, ItemsFileName), ItemsTable, items, static item => item.Id, types);
    }

    private static void WriteTable<T>(string path, string tableName, IEnumerable<T> records, Func<T, Guid> idOf, ContentTypeRegistry types)
        where T : notnull
    {
        var table = ContentTableLines.Parse(ContentTable.Write(tableName, records.OrderBy(idOf, ContentGuid.FileOrder), types));
        foreach (var disabledLine in DisabledLines(path))
        {
            if (ContentTable.TryReadId(disabledLine, out var id) && !table.Contains(id))
            {
                table.Put(id, disabledLine);
            }
        }

        table.Write(path);
    }

    /// <summary>The disabled records' lines already in path, as written.</summary>
    private static IEnumerable<string> DisabledLines(string path)
    {
        if (!File.Exists(path))
        {
            return [];
        }

        return File.ReadAllLines(path).Skip(1).Where(line => line.Contains($"\"{ContentTable.DisabledKey}\":true", StringComparison.Ordinal));
    }

    private sealed record Indexes(ContentIndex<DefinitionSummary> Auras, ContentIndex<DefinitionSummary> Actions, ContentIndex<DefinitionSummary> Items, ContentIndex<string> Sprites);

    /// <summary>What a record names and holds decoded, resolved by Guid through the content itself, each decoded with whatever names it: an action's, item's or aura's auras, and a scroll's spell.</summary>
    /// <remarks>A spell resolves as the action catalog will hold it: a disabled one to the end of its replacements, a save's that failed its checks to the record beneath (ContentCatalogLoader settles those before any item decodes).</remarks>
    private sealed class HeldReferences(GameContent content) : IContentReferences
    {
        public bool TryResolve<T>(Guid id, [MaybeNullWhen(false)] out T value)
            where T : class
        {
            if (typeof(T) == typeof(AuraDefinition) && content.AuraTable.TryLoad(id, out var aura))
            {
                value = (T)(object)aura;
                return true;
            }

            if (typeof(T) == typeof(ActionDefinition) && content.ActionTable.TryLoad(id, out var action))
            {
                value = (T)(object)action;
                return true;
            }

            value = null;
            return false;
        }
    }
}

/// <summary>What a whole-catalog question needs of one action or item, read from its line without decoding it: its Guid, name, sprite, map sprite, declared tags, whether it trades, whether it holds contents and whether it is a Core action.</summary>
/// <remarks>Tags are the declared ones (an activator's implied tags aren't in the line). An action trades, holds nothing and has no map sprite; an item is never Core.</remarks>
public sealed record DefinitionSummary(Guid Id, string Name, Guid? SpriteId, Guid? MapSpriteId, GameplayTagSet DeclaredTags, bool CanTrade, bool HasContents, bool IsCore);
