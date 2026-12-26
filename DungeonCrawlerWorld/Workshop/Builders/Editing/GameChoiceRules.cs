using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Content;
using Engine.Tags;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.StatusEffects;
using Game.Tags;
using Game.Terrain;
using Workshop.Editing;

namespace Builders.Editing;

/// <summary>Which choices a field of the game's content can hold where it is, each answered by the rule its check uses.</summary>
/// <remarks>Only a record's own effect entries are limited by its table: one nested in another entry is applied as that entry's chain is.</remarks>
public static class GameChoiceRules
{
    /// <summary>Whether place's field can hold choice: a tag's name, an effect entry's or activator's type, a targeting setting, or a cooldown.</summary>
    public static bool Offers(ContentInspectorPlace place, string choice, ContentTypeRegistry types)
    {
        var kind = place.Field.Kind == ContentFieldKind.List ? place.Field.ElementKind : place.Field.Kind;
        return kind switch
        {
            ContentFieldKind.Tag or ContentFieldKind.TagSet => !GameplayTag.TryGet(choice, out var tag) || ContentTagValidation.CanBeHeld(tag),
            ContentFieldKind.Polymorphic when place.Field.ValueType == typeof(IEffectEntry) => OffersEntry(place, choice, types),
            ContentFieldKind.Polymorphic when place.Field.ValueType == typeof(IActionActivator) => ActivatableRecordRules.OffersActivator(place, choice, types),
            ContentFieldKind.Enum when place.Field.ValueType == typeof(ActionCooldownKind) => ActivatableRecordRules.OffersCooldown(place, choice, types),
            ContentFieldKind.Enum => ActivatableRecordRules.OffersTargeting(place, choice, types),
            _ => true,
        };
    }

    /// <summary>The fields nothing reads in record's object at objectPath, whose schema and JSON are given: ActivatableRecordRules', a status effect's duration where the effect takes none, and the duration of an aura a terrain radiates.</summary>
    public static IReadOnlySet<string> UnreadKeysOf(EditableContentRecord record, ContentPath objectPath, ContentSchema schema, JsonElement json, ContentTypeRegistry types, ContentChecks checks) => schema.TypeName switch
    {
        nameof(StatusEffectGrant) when json.TryGetProperty(StatusEffectGrantContent.TypeKey, out var type)
            && type.ValueKind == JsonValueKind.String && Enum.TryParse<StatusEffectType>(type.GetString(), out var statusEffect)
            && !checks.TakesDuration(statusEffect) => StatusEffectDurationKey,
        nameof(AuraSourceGrant) when record.TableName == GameContent.TerrainTable && IsOwnEntry(objectPath, TerrainContentCodecs.EffectsKey) => AuraGrantDurationKey,
        _ => ActivatableRecordRules.UnreadKeysOf(record, objectPath, types),
    };

    private static readonly FrozenSet<string> StatusEffectDurationKey = [StatusEffectGrantContent.DurationKey];

    private static readonly FrozenSet<string> AuraGrantDurationKey = [AuraContentCodecs.SourceGrantDurationKey];

    private static bool IsOwnEntry(ContentPath path, string effectsKey) =>
        path.Segments is [{ Key: { } effects }, { IsIndex: true }, { Key: EffectRecordKeys.Entries }, { IsIndex: true }] && effects == effectsKey;

    private static bool OffersEntry(ContentInspectorPlace place, string memberName, ContentTypeRegistry types) =>
        EntryRuleOf(place.Record.TableName) is not { } rule
        || !IsOwnEffect(place.ObjectPath, rule.EffectsKey)
        || !types.TryGetMember(typeof(IEffectEntry), memberName, out var codec)
        || rule.Allows(codec.ValueType);

    private static bool IsOwnEffect(ContentPath path, string effectsKey) =>
        path.Segments is [{ Key: { } key }, { IsIndex: true }] && key == effectsKey;

    private static (string EffectsKey, Func<Type, bool> Allows)? EntryRuleOf(string tableName) => tableName switch
    {
        GameContent.AurasTable => (AuraContentCodecs.EffectsKey, AuraContentValidation.AllowsEntryType),
        GameContent.TerrainTable => (TerrainContentCodecs.EffectsKey, TerrainContentValidation.AllowsEntryType),
        _ => null,
    };

    /// <summary>Each entry of record's own effects whose type its table refuses, at the entry: known the moment the type is chosen, before the record decodes.</summary>
    /// <param name="problemText">The problem, given the record's name and the entry's type.</param>
    public static IReadOnlyList<ContentFieldProblem> EntryTypeProblemsOf(EditableContentRecord record, ContentTypeRegistry types, string nameKey, Func<string, Type, string> problemText)
    {
        if (EntryRuleOf(record.TableName) is not { } rule || record.Root[rule.EffectsKey] is not JsonArray effects)
        {
            return [];
        }

        var recordName = record.Root[nameKey] is JsonValue value && value.TryGetValue<string>(out var name) ? name : string.Empty;
        var problems = new List<ContentFieldProblem>();
        for (var effectIndex = 0; effectIndex < effects.Count; effectIndex++)
        {
            if (effects[effectIndex] is not JsonObject effect || effect[EffectRecordKeys.Entries] is not JsonArray entries)
            {
                continue;
            }

            for (var entryIndex = 0; entryIndex < entries.Count; entryIndex++)
            {
                if (entries[entryIndex] is not JsonObject entry
                    || entry[ContentWriter.DiscriminatorKey] is not JsonValue member || !member.TryGetValue<string>(out var memberName)
                    || !types.TryGetMember(typeof(IEffectEntry), memberName, out var codec)
                    || rule.Allows(codec.ValueType))
                {
                    continue;
                }

                var path = ContentPath.Root.Key(rule.EffectsKey).Element(effectIndex).Key(EffectRecordKeys.Entries).Element(entryIndex);
                problems.Add(new ContentFieldProblem(path, path.Text, problemText(recordName, codec.ValueType)));
            }
        }

        return problems;
    }
}
