using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Nodes;
using Engine.Content;
using Engine.Tags;
using Game.Content;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Workshop.Editing;

namespace Builders.Editing;

/// <summary>ActivatableContentRules asked of an action's or item's record as edited: which activators and targeting settings its lists offer, and each broken rule at its field.</summary>
/// <remarks>
/// Each rule reads only its own part of the record, so a record half filled in is still answered; a part that doesn't decode
/// is refused nothing. The tags read are the record's own: no built-in activator or effect implies one the targeting rules
/// ask about, and one a mod implied would offer more here than the check accepts, never less. Only the record's own
/// activator is limited: a spell written whole inside an effect isn't checked by these rules.
/// </remarks>
public static class ActivatableRecordRules
{
    private static readonly ContentPath ActivatorPath = ContentPath.Root.Key(ActivatableContent.ActivatorKey);

    private static readonly ContentPath TargetingPath = ActivatorPath.Key(ActivatableContent.TargetingKey);

    private static readonly ContentPath TimingPath = ActivatorPath.Key(ActivatableContent.TimingKey);

    public static bool OffersActivator(ContentInspectorPlace place, string memberName, ContentTypeRegistry types) =>
        !IsActivatable(place.Record)
        || !place.ObjectPath.IsRoot
        || !types.TryGetMember(typeof(IActionActivator), memberName, out var codec)
        || ActivatorProblem(place.Record, codec.ValueType) is null;

    /// <summary>Whether a targeting setting can be choice, the record's other settings as they are.</summary>
    /// <remarks>
    /// A shape is asked about alone, since each is refused whatever is chosen beside it. Reaches between map layers lists every layer: it needs
    /// two, so its first alone is refused.
    /// </remarks>
    public static bool OffersTargeting(ContentInspectorPlace place, string choice, ContentTypeRegistry types)
    {
        if (!IsActivatable(place.Record) || place.ObjectPath.Text != TargetingPath.Text || place.Field.Key == TargetingKeys.CrossLayers || place.Record.Find(TargetingPath) is not JsonObject targeting)
        {
            return true;
        }

        var candidate = (JsonObject)targeting.DeepClone();
        candidate[place.Field.Key] = choice;
        return TargetingOf(candidate, types) is not { } spec
            || ActivatableContentRules.TargetingProblemsOf(spec, UseOf(place.Record, types), DefinedBy(place.Record)).All(problem => problem.FieldKey != place.Field.Key);
    }

    /// <summary>The fields nothing reads in record's object at objectPath: an item's effects or toggle beside an activator that uses neither, and settings its targeting ignores. None where the activator or targeting doesn't decode.</summary>
    public static IReadOnlySet<string> UnreadKeysOf(EditableContentRecord record, ContentPath objectPath, ContentTypeRegistry types)
    {
        if (IsActivatable(record) && objectPath.Text == TargetingPath.Text)
        {
            return record.Find(TargetingPath) is JsonObject targeting && TargetingOf(targeting, types) is { } spec
                ? ActivatableContentRules.UnreadTargetingKeysOf(spec, UseOf(record, types))
                : FrozenSet<string>.Empty;
        }

        var activatorType = ActivatorTypeOf(record, types);
        if (!IsItem(record) || !objectPath.IsRoot || (activatorType is null && record.Root[ActivatableContent.ActivatorKey] is not null))
        {
            return FrozenSet<string>.Empty;
        }

        var unread = new HashSet<string>(StringComparer.Ordinal);
        if (ActivatableContentRules.ItemEffectsProblem(activatorType) is not null)
        {
            unread.Add(ActivatableContent.EffectsKey);
        }

        if (ActivatableContentRules.ItemToggleProblem(activatorType, hasToggle: true, string.Empty) is not null)
        {
            unread.Add(ActivatableContent.ToggleKey);
        }

        return unread;
    }

    /// <summary>Whether a timing's cooldown can be choice, beside its category and for what uses it.</summary>
    public static bool OffersCooldown(ContentInspectorPlace place, string choice, ContentTypeRegistry types) =>
        !IsActivatable(place.Record)
        || place.ObjectPath.Text != TimingPath.Text
        || place.Record.Find(TimingPath) is not JsonObject timing
        || CategoryOf(timing) is not { } category
        || !Enum.TryParse<ActionCooldownKind>(choice, out var cooldown)
        || ActivatableContentRules.CooldownProblem(category, cooldown, IsItem(place.Record) ? ActivatorTypeOf(place.Record, types) : null, DefinedBy(place.Record)) is null;

    /// <summary>Every activator, targeting, timing and toggle rule record breaks, at the field it blames, whether or not the record decodes.</summary>
    public static IReadOnlyList<ContentFieldProblem> ProblemsOf(EditableContentRecord record, ContentTypeRegistry types)
    {
        var definedBy = DefinedBy(record);
        var activatorType = ActivatorTypeOf(record, types);
        var problems = new List<ContentFieldProblem>();
        if (activatorType is not null && ActivatorProblem(record, activatorType) is { } activatorProblem)
        {
            Add(ContentPath.Root, activatorProblem);
        }

        if (IsItem(record) && (activatorType is not null || record.Root[ActivatableContent.ActivatorKey] is null)
            && ActivatableContentRules.ItemToggleProblem(activatorType, HasToggle(record), definedBy) is { } toggleProblem)
        {
            Add(ContentPath.Root, toggleProblem);
        }

        if (IsItem(record) && record.Root[ActivatableContent.EffectsKey] is JsonArray { Count: > 0 } && ActivatableContentRules.ItemEffectsProblem(activatorType) is { } effectsProblem)
        {
            Add(ContentPath.Root, effectsProblem);
        }

        if (record.Find(TargetingPath) is JsonObject targeting && TargetingOf(targeting, types) is { } spec)
        {
            foreach (var problem in ActivatableContentRules.TargetingProblemsOf(spec, UseOf(record, types), definedBy))
            {
                Add(TargetingPath, problem);
            }
        }

        if (record.Find(TimingPath) is JsonObject timing
            && CategoryOf(timing) is { } category
            && EnumOf<ActionCooldownKind>(timing, ActionTimingKeys.Cooldown) is { } cooldown
            && ActivatableContentRules.CooldownProblem(category, cooldown, IsItem(record) ? activatorType : null, definedBy) is { } cooldownProblem)
        {
            Add(TimingPath, cooldownProblem);
        }

        return problems;

        void Add(ContentPath objectPath, ContentRuleProblem problem)
        {
            var path = objectPath.Key(problem.FieldKey);
            problems.Add(new ContentFieldProblem(path, path.Text, problem.Message));
        }
    }

    private static bool IsItem(EditableContentRecord record) => record.TableName == GameContent.ItemsTable;

    private static bool IsActivatable(EditableContentRecord record) => IsItem(record) || record.TableName == GameContent.ActionsTable;

    private static bool HasToggle(EditableContentRecord record) => record.Root[ActivatableContent.ToggleKey] is not null;

    private static string DefinedBy(EditableContentRecord record)
    {
        var name = record.Root[ActivatableContent.NameKey] is JsonValue value && value.TryGetValue<string>(out var text) ? text : string.Empty;
        return IsItem(record) ? $"Item '{name}'" : $"Action '{name}'";
    }

    private static ContentRuleProblem? ActivatorProblem(EditableContentRecord record, Type activatorType) =>
        IsItem(record)
            ? ActivatableContentRules.ItemActivatorProblem(activatorType, DefinedBy(record))
            : ActivatableContentRules.ActionActivatorProblem(activatorType, DefinedBy(record));

    private static Type? ActivatorTypeOf(EditableContentRecord record, ContentTypeRegistry types) =>
        record.Root[ActivatableContent.ActivatorKey] is JsonObject activator
        && activator[ContentWriter.DiscriminatorKey] is JsonValue member && member.TryGetValue<string>(out var memberName)
        && types.TryGetMember(typeof(IActionActivator), memberName, out var codec)
            ? codec.ValueType
            : null;

    private static TargetingUse UseOf(EditableContentRecord record, ContentTypeRegistry types)
    {
        var tags = new List<GameplayTag>();
        if (record.Root[ActivatableContent.TagsKey] is JsonArray names)
        {
            foreach (var name in names)
            {
                if (name is JsonValue value && value.TryGetValue<string>(out var text) && GameplayTag.TryGet(text, out var tag))
                {
                    tags.Add(tag);
                }
            }
        }

        var use = TargetingUse.Tagged([.. tags]);
        return IsItem(record)
            ? use with { IsPotion = ActivatorTypeOf(record, types) == typeof(PotionActivator) }
            : use with { IsToggleAction = HasToggle(record) };
    }

    private static TargetingSpec? TargetingOf(JsonObject targeting, ContentTypeRegistry types)
    {
        try
        {
            using var json = JsonDocument.Parse(targeting.ToJsonString());
            return ContentObject.Read<TargetingSpec>(json.RootElement, types, NoContentReferences.Instance);
        }
        catch (Exception exception) when (exception is ContentFormatException or OverflowException)
        {
            return null;
        }
    }

    private static ActionTimingCategory? CategoryOf(JsonObject timing) => EnumOf<ActionTimingCategory>(timing, ActionTimingKeys.Category);

    /// <summary>The member json holds at key, its default when it holds none; null when what it holds isn't one.</summary>
    private static TEnum? EnumOf<TEnum>(JsonObject json, string key)
        where TEnum : struct, Enum =>
        json[key] is not { } held ? default(TEnum)
        : held is JsonValue value && value.TryGetValue<string>(out var name) && Enum.TryParse<TEnum>(name, out var member) ? member
        : null;
}
