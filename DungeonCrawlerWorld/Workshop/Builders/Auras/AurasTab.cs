using System.Text.Json.Nodes;
using Builders.Browsing;
using Builders.Editing;
using Builders.References;
using Engine.Content;
using Game.Effects;
using Game.Modules.Auras;
using Presentation.UI;
using Presentation.UI.Details;
using UIEngine.UI;
using UIEngine.UI.Filtering;
using Workshop.Editing;

namespace Builders.Auras;

/// <summary>The Auras tab: every aura the content holds, grouped by what puts it in the world, edited in the inspector and shown in Aura Details (ContentEditingTab).</summary>
/// <remarks>An aura has no sprite, so its row shows a swatch of its glow colour. A game holds at most AuraCatalog.Capacity auras, so the browser's title counts them against it and New is refused at it (ContentWorkspace.NewRefusal).</remarks>
public sealed class AurasTab(ContentEditingTable<AuraDefinition> table, ContentEditing editing, IContentInspectorSource inspectorSource, ElementPoolService elementPool)
    : ContentEditingTab<AuraDefinition, AuraDetailsWindow>(table, editing, inspectorSource, elementPool)
{
    public const string TabTitle = "Auras";

    public const string AuraNameKey = "n";

    private const string EffectsKey = "fx";

    private const string EntriesKey = "e";

    private const string GlowSwatchGlyph = "●";

    public override string Title => TabTitle;

    protected override string SearchGhostText => "Search auras";

    protected override string PreviewTitle => "Aura Details";

    protected override string SingularName => NewRecords.SingularName;

    protected override string NameKey => NewRecords.NameKey;

    /// <summary>A new aura: a name alone -- a white glow with no effects, which decodes and passes every check at once.</summary>
    public static ContentNewRecords NewRecords { get; } = new("aura", AuraNameKey, static name => new JsonObject { [AuraNameKey] = name });

    protected override IReadOnlyList<RecordBrowserSection<AuraDefinition>> SectionsOf(IEnumerable<AuraDefinition> definitions, string search) =>
        AuraBrowserSections.Build(definitions, NamingKindsOf, search, Workspace.Session.Catalogs.GameplayTags);

    /// <summary>Magnitude (Scaling, Flat), Falloff (Linear, None) and Effects (has effects, glow only), each any of.</summary>
    protected override IReadOnlyList<ListFilterGroup<ContentRecordDocument<AuraDefinition>>> TableFilterGroups =>
    [
        RecordFilterGroups.OneOf<ContentRecordDocument<AuraDefinition>>("magnitude", "Magnitude", AuraBrowserSections.MagnitudesInOrder, static document => document.LastGood.Magnitude.ToString()),
        RecordFilterGroups.OneOf<ContentRecordDocument<AuraDefinition>>("falloff", "Falloff", AuraBrowserSections.FalloffsInOrder, static document => document.LastGood.Falloff.ToString()),
        RecordFilterGroups.OneOf<ContentRecordDocument<AuraDefinition>>("effects", "Effects", AuraBrowserSections.EffectChoicesInOrder, static document => AuraBrowserSections.EffectChoiceOf(document.LastGood)),
    ];

    protected override RecordRowAppearance LookOf(AuraDefinition aura) => new(aura.Name, null, GlowSwatchGlyph, aura.GlowColor);

    protected override void ShowDefinition(AuraDetailsWindow preview, AuraDefinition aura, float contentWidth) =>
        preview.Configure(aura, contentWidth);

    /// <summary>Aura Details' content for aura, for a column of Compare Previews.</summary>
    protected override IDetailsContent DetailsContentOf(AuraDefinition aura)
    {
        var content = new AuraDetailsContent(ElementServices, EffectTextNames.Of(Workspace.Session.Catalogs));
        content.Configure(aura);
        return content;
    }

    /// <summary>The kind of every record naming the aura id, held open or only in the session.</summary>
    private IEnumerable<ContentRecordKind> NamingKindsOf(Guid id)
    {
        foreach (var dependent in Workspace.RecordsNaming(Table.TableName, id))
        {
            if (dependent.Table is { } held && SessionContentTables.Named(held.TableName) is { } sessionTable)
            {
                yield return sessionTable.Kind;
            }
            else if (Enum.TryParse<ContentRecordKind>(dependent.Kind, out var kind))
            {
                yield return kind;
            }
        }
    }

    /// <summary>Each entry of record's effects whose type its tick can't place (AuraContentValidation), at the entry: shown the moment the type is chosen, before the entry's own fields are filled in and the record decodes.</summary>
    public static IReadOnlyList<ContentFieldProblem> TickPlacementProblemsOf(EditableContentRecord record, ContentTypeRegistry types)
    {
        if (record.Root[EffectsKey] is not JsonArray effects)
        {
            return [];
        }

        var auraName = record.Root[AuraNameKey] is JsonValue value && value.TryGetValue<string>(out var name) ? name : string.Empty;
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
                    || AuraContentValidation.PlacementOfEntryType(codec.ValueType) is var placement && placement == EffectPlacement.OnEachTarget)
                {
                    continue;
                }

                var path = ContentPath.Root.Key(EffectsKey).Element(effectIndex).Key(EntriesKey).Element(entryIndex);
                problems.Add(new ContentFieldProblem(path, path.Text, AuraContentValidation.ProblemText(auraName, codec.ValueType.Name, placement)));
            }
        }

        return problems;
    }

    /// <summary>A record standing in for one that doesn't decode: its own name when it has one as text, else "Aura {Guid}".</summary>
    public static string PlaceholderJsonOf(EditableContentRecord record) =>
        new JsonObject
        {
            [ContentTable.IdKey] = ContentGuid.Format(record.Id),
            [AuraNameKey] = record.Root[AuraNameKey] is JsonValue value && value.TryGetValue<string>(out var name) && name.Length > 0 ? name : $"Aura {ContentGuid.Format(record.Id)}",
        }.ToJsonString();
}
