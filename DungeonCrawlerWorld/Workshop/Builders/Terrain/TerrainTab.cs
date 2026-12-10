using System.Text.Json.Nodes;
using Builders.Browsing;
using Builders.Editing;
using Engine.Content;
using Game.Effects;
using Game.Terrain;
using Presentation.UI;
using Presentation.UI.Details;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Filtering;
using Workshop.Editing;

namespace Builders.Terrain;

/// <summary>The Terrain tab: every terrain the content holds, floors and structures apart, edited in the inspector and shown in Terrain Details (ContentEditingTab).</summary>
/// <remarks>A row shows the terrain's sprite, else its glyph in its colour. A terrain decodes its aura grants through the Auras table, so it is built after it and re-evaluated when an aura it radiates changes.</remarks>
public sealed class TerrainTab(ContentEditingTable<TerrainDefinition> table, ContentEditing editing, IContentInspectorSource inspectorSource, ElementPoolService elementPool, SpriteSheetService spriteSheetService)
    : ContentEditingTab<TerrainDefinition, TerrainDetailsWindow>(table, editing, inspectorSource, elementPool)
{
    public const string TabTitle = "Terrain";

    public const string FloorsHeading = "Floors";
    public const string StructuresHeading = "Structures";

    public const string ContactsAndAurasChoice = "Contacts and auras";
    public const string ContactsChoice = "Contacts only";
    public const string AurasChoice = "Auras only";
    public const string NeitherChoice = "Neither";

    private const string EntriesKey = "e";

    private static readonly IReadOnlyList<string> HeadingsInOrder = [FloorsHeading, StructuresHeading];

    private static readonly IReadOnlyList<string> EffectChoicesInOrder = [ContactsAndAurasChoice, ContactsChoice, AurasChoice, NeitherChoice];

    public override string Title => TabTitle;

    protected override string SearchGhostText => "Search terrain";

    protected override string PreviewTitle => "Terrain Details";

    protected override string SingularName => NewRecords.SingularName;

    protected override string NameKey => NewRecords.NameKey;

    /// <summary>A new terrain: a name and a glyph -- a floor with no effects, which decodes and passes every check at once.</summary>
    public static ContentNewRecords NewRecords { get; } = new("terrain", TerrainContentCodecs.NameKey, static name => new JsonObject { [TerrainContentCodecs.NameKey] = name, [TerrainContentCodecs.GlyphKey] = ".." });

    public static string HeadingOf(TerrainDefinition terrain) => terrain.BlocksMovement ? StructuresHeading : FloorsHeading;

    /// <summary>What a terrain's effects hold: contacts, auras, both or neither.</summary>
    public static string EffectChoiceOf(TerrainDefinition terrain) => (terrain.HasContact, terrain.Auras.Count > 0) switch
    {
        (true, true) => ContactsAndAurasChoice,
        (true, false) => ContactsChoice,
        (false, true) => AurasChoice,
        _ => NeitherChoice,
    };

    protected override IReadOnlyList<RecordBrowserSection<TerrainDefinition>> SectionsOf(IEnumerable<TerrainDefinition> definitions, string search) =>
        RecordBrowserSections.Build(definitions, HeadingsInOrder, HeadingOf, static terrain => terrain.Name, static terrain => terrain.ContactTags, search, Workspace.Session.Catalogs.GameplayTags);

    /// <summary>Effects (contacts and auras, contacts only, auras only, neither), any of.</summary>
    protected override IReadOnlyList<ListFilterGroup<ContentRecordDocument<TerrainDefinition>>> TableFilterGroups =>
    [
        RecordFilterGroups.OneOf<ContentRecordDocument<TerrainDefinition>>("effects", "Effects", EffectChoicesInOrder, static document => EffectChoiceOf(document.LastGood)),
    ];

    protected override RecordRowAppearance LookOf(TerrainDefinition terrain) => new(terrain.Name, terrain.SpriteName, terrain.Glyph, terrain.GlyphColor);

    protected override void ShowDefinition(TerrainDetailsWindow preview, TerrainDefinition terrain, float contentWidth) =>
        preview.Configure(terrain, contentWidth);

    /// <summary>Terrain Details' content for terrain, for a column of Compare Previews.</summary>
    protected override IDetailsContent DetailsContentOf(TerrainDefinition terrain)
    {
        var content = new TerrainDetailsContent(ElementServices, spriteSheetService, EffectTextNames.Of(Workspace.Session.Catalogs));
        content.Configure(terrain);
        return content;
    }

    /// <summary>Each entry of record's effects whose type a cell can't apply (TerrainContentValidation), at the entry: shown the moment the type is chosen, before the entry's own fields are filled in and the record decodes.</summary>
    public static IReadOnlyList<ContentFieldProblem> EntryTypeProblemsOf(EditableContentRecord record, ContentTypeRegistry types)
    {
        if (record.Root[TerrainContentCodecs.EffectsKey] is not JsonArray effects)
        {
            return [];
        }

        var terrainName = record.Root[TerrainContentCodecs.NameKey] is JsonValue value && value.TryGetValue<string>(out var name) ? name : string.Empty;
        var problems = new List<ContentFieldProblem>();
        for (var effectIndex = 0; effectIndex < effects.Count; effectIndex++)
        {
            if (effects[effectIndex] is not JsonObject effect || effect[EntriesKey] is not JsonArray entries)
            {
                continue;
            }

            for (var entryIndex = 0; entryIndex < entries.Count; entryIndex++)
            {
                if (entries[entryIndex] is not JsonObject entry
                    || entry[ContentWriter.DiscriminatorKey] is not JsonValue member || !member.TryGetValue<string>(out var memberName)
                    || !types.TryGetMember(typeof(IEffectEntry), memberName, out var codec)
                    || TerrainContentValidation.AllowsEntryType(codec.ValueType))
                {
                    continue;
                }

                var path = ContentPath.Root.Key(TerrainContentCodecs.EffectsKey).Element(effectIndex).Key(EntriesKey).Element(entryIndex);
                problems.Add(new ContentFieldProblem(path, path.Text, TerrainContentValidation.ProblemText(terrainName, codec.ValueType.Name)));
            }
        }

        return problems;
    }

    /// <summary>A record standing in for one that doesn't decode: its own name when it has one as text, else "Terrain {Guid}".</summary>
    public static string PlaceholderJsonOf(EditableContentRecord record) =>
        new JsonObject
        {
            [ContentTable.IdKey] = ContentGuid.Format(record.Id),
            [TerrainContentCodecs.NameKey] = record.Root[TerrainContentCodecs.NameKey] is JsonValue value && value.TryGetValue<string>(out var name) && name.Length > 0 ? name : $"Terrain {ContentGuid.Format(record.Id)}",
            [TerrainContentCodecs.GlyphKey] = "??",
        }.ToJsonString();
}
