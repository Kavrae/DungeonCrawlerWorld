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
    private const string RepeatedGrantEnding = "twice, with one operation, polarity and condition tag: only one of them would hold.";

    /// <summary>Whether problem is one of ProblemsOf's, which ColumnOfRepeatedGrant finds the place of.</summary>
    public static bool IsRepeatedGrant(string problem) => problem.EndsWith(RepeatedGrantEnding, StringComparison.Ordinal);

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
                problems.Add($"{heldBy} grants the same {grant.Target} modifier {RepeatedGrantEnding}");
            }
        });

        return problems;
    }

    /// <summary>The 1-based column of the first StatModifierGrant in a record's line that repeats an earlier one; 0 when none does.</summary>
    public static int ColumnOfRepeatedGrant(byte[] recordBytes, string file)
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
