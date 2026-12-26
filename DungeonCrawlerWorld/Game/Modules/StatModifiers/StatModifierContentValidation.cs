using System.Text.Json;
using Engine.Content;
using Engine.Json;
using Game.Content;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Auras;
using Game.Terrain;

namespace Game.Modules.StatModifiers;

/// <summary>Checks that no definition grants the same stat modifier twice.</summary>
/// <remarks>
/// An entity holds one modifier per grantor, target, operation, polarity and condition tag
/// (StatModifierEffects.ApplyOrRefresh), so of two such grants in one definition only one would ever hold. Every entry a
/// definition holds counts, nested ones included. A scroll's effects are its spell's and granted by the spell, so only its
/// own activation effects are checked. ProblemsOf is the per-record form, for a definition made or edited during a session.
/// </remarks>
internal static class StatModifierContentValidation
{
    /// <summary>Throws on a definition that breaks the rule, at its record's file, line and column when it was read from content -- or, in a build that CollectsContentFailures, reports every such record.</summary>
    /// <exception cref="InvalidOperationException">A definition grants the same modifier twice, naming both.</exception>
    public static void EnsureValid(GameModuleContext context)
    {
        var failures = new List<ContentFailure>();
        foreach (var action in context.Actions.Definitions)
        {
            Check(context, GameContent.ActionsTable, action.Id, ProblemsOf(action, $"Action '{action.Name}'"), failures);
        }

        foreach (var item in context.Items.Definitions)
        {
            Check(context, GameContent.ItemsTable, item.Id, ProblemsOf(item, $"Item '{item.Name}'"), failures);
        }

        var auras = context.Auras;
        for (var auraId = 0; auraId < auras.Count; auraId++)
        {
            var aura = auras.Get((byte)auraId);
            Check(context, GameContent.AurasTable, aura.Id, ProblemsOf(aura.Effects, $"Aura '{aura.Name}'"), failures);
        }

        var terrain = context.Terrain;
        for (var typeId = 1; typeId <= terrain.Count; typeId++)
        {
            if (terrain.TryGet((ushort)typeId, out var definition))
            {
                Check(context, GameContent.TerrainTable, definition.Id, ProblemsOf(definition.Effects, $"Terrain '{definition.Name}'"), failures);
            }
        }

        if (failures.Count == 0)
        {
            return;
        }

        if (context.CollectsContentFailures)
        {
            context.ReportContentFailures(failures);
            return;
        }

        context.Content.ThrowIfFailed(failures);
    }

    /// <summary>A sentence naming heldBy for each modifier definition grants more than once.</summary>
    public static IReadOnlyList<string> ProblemsOf(ActivatableDefinition definition, string heldBy) =>
        definition.ActivatorOrNone is ISpellHoldingActivator
            ? ProblemsOf(definition.ActivationEffects, heldBy)
            : ProblemsOf(visit => EffectEntries.ForEach(definition, visit), heldBy);

    /// <inheritdoc cref="ProblemsOf(ActivatableDefinition, string)"/>
    public static IReadOnlyList<string> ProblemsOf(IReadOnlyList<Effect> effects, string heldBy) =>
        ProblemsOf(visit => EffectEntries.ForEach(effects, visit), heldBy);

    private static IReadOnlyList<string> ProblemsOf(Action<Action<IEffectEntry>> forEachEntry, string heldBy)
    {
        var granted = new HashSet<(StatModifierTarget, StatModifierOperation, StatModifierPolarity, Engine.Tags.GameplayTag)>();
        var problems = new List<string>();
        forEachEntry(entry =>
        {
            if (entry is StatModifierGrant grant && !granted.Add((grant.Target, grant.Operation, grant.Polarity, grant.ConditionTag)))
            {
                problems.Add($"{heldBy} grants the same {grant.Target} modifier twice, with one operation, polarity and condition tag: only one of them would hold.");
            }
        });

        return problems;
    }

    private static void Check(GameModuleContext context, string tableName, Guid id, IReadOnlyList<string> problems, List<ContentFailure> failures)
    {
        if (problems.Count == 0)
        {
            return;
        }

        if (!context.Content.TryGetLocation(tableName, id, out var location))
        {
            throw new InvalidOperationException(problems[0]);
        }

        var column = GameContent.RecordBytesAt(location) is { } recordBytes ? ColumnOfRepeatedGrant(recordBytes, location.File) : 0;
        failures.Add(new ContentFailure(location.File, location.Line, id, problems[0], column, location.Layer.Name));
    }

    /// <summary>The 1-based column of the first StatModifierGrant in a record's line that repeats an earlier one; 0 when none does.</summary>
    private static int ColumnOfRepeatedGrant(byte[] recordBytes, string file)
    {
        using var record = JsonDocument.Parse(recordBytes);
        return PathOfRepeatedGrant(record.RootElement, string.Empty, []) is { } path && JsonSourceMap.Of(recordBytes, file).TryGetPosition(path, out _, out var column)
            ? column
            : 0;
    }

    private static string? PathOfRepeatedGrant(JsonElement element, string path, HashSet<(string?, string?, string?, string?)> granted)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            var index = 0;
            foreach (var child in element.EnumerateArray())
            {
                if (PathOfRepeatedGrant(child, Join(path, index.ToString(System.Globalization.CultureInfo.InvariantCulture)), granted) is { } found)
                {
                    return found;
                }

                index++;
            }

            return null;
        }

        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        if (TextOf(element, ContentWriter.DiscriminatorKey) == nameof(StatModifierGrant)
            && !granted.Add((
                TextOf(element, StatModifierGrantContent.TargetKey),
                TextOf(element, StatModifierGrantContent.OperationKey),
                TextOf(element, StatModifierGrantContent.PolarityKey),
                TextOf(element, StatModifierGrantContent.ConditionTagKey))))
        {
            return path;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (PathOfRepeatedGrant(property.Value, Join(path, property.Name), granted) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private static string Join(string path, string part) => path.Length == 0 ? part : $"{path}/{part}";

    private static string? TextOf(JsonElement element, string key) =>
        element.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
