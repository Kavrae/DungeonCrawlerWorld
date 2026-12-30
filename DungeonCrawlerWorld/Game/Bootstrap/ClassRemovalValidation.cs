using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Game.Blueprints;
using Game.Blueprints.Races;
using Game.ComponentProperties;
using Game.Modules.Class.Components;

namespace Game.Bootstrap;

/// <summary>Checks, in a trial build, that every class, and every class combination, can be taken back: gaining and losing one a second time leaves an entity as the first time did.</summary>
/// <remarks>
/// A class's Build may write what stays for good, once: an action lock, a health baseline. What piles up each time
/// the class is gained, such as a stat modifier written in Build rather than declared, is what this refuses.
/// </remarks>
public static class ClassRemovalValidation
{
    /// <param name="checksOnlyModClasses">For a mod's trial: only a class or combination with a part the game didn't register is checked, since a mod answers for its own.</param>
    /// <exception cref="InvalidOperationException">A class or combination leaves more behind each time it is gained and lost; the message names it and the components.</exception>
    public static void EnsureEveryClassCanBeTakenBack(GameModuleBuild build, bool checksOnlyModClasses = false)
    {
        var context = build.Context;
        var snapshots = new GameEntitySnapshots(context, build.World);
        var playerEntityId = build.World.PlayerEntityId;
        try
        {
            foreach (var (subjectId, classIds) in SubjectsOf(context.Definitions))
            {
                if (checksOnlyModClasses && classIds.Append(subjectId).SelectMany(id => context.Definitions.Resolve(id).BuildOrder).All(partId => BlueprintsModule.IsBuiltIn(context.Definitions.Get(partId))))
                {
                    continue;
                }

                var entityId = context.EntityManager.CreateEntity();
                var humanId = context.Definitions.GetId(Human.Id);
                context.EntityFactory.BuildSkeleton(context.ComponentManager, entityId, humanId, seed: 1);
                context.EntityFactory.BuildComplete(context.ComponentManager, entityId, humanId, seed: 1, now: 0);
                build.World.PlayerEntityId = entityId;

                var afterOnce = GainAndLose(entityId, classIds);
                var afterTwice = GainAndLose(entityId, classIds);
                var changed = afterTwice.Where(component => afterOnce.GetValueOrDefault(component.Key) != component.Value).Select(static component => component.Key).ToList();
                if (changed.Count > 0)
                {
                    throw new InvalidOperationException($"{(classIds.Length == 1 ? "Class" : "Class combination")} '{context.Definitions.Get(subjectId).Name}' can't be taken back: each time it is gained and lost it changes {string.Join(", ", changed)}. What it grants is declared, for a class on its class features, not written in Build.");
                }

                context.EntityManager.DestroyEntity(entityId);
            }
        }
        finally
        {
            build.World.PlayerEntityId = playerEntityId;
        }

        Dictionary<string, string> GainAndLose(int entityId, ushort[] classIds)
        {
            foreach (var classId in classIds)
            {
                context.ClassGrants.Grant(entityId, classId, ClassGrantKind.Direct);
            }

            foreach (var classId in classIds)
            {
                context.ClassGrants.Remove(entityId, classId);
            }

            return ComponentsOf(snapshots, entityId);
        }
    }

    /// <summary>Every class with itself, then every combination with the classes it needs.</summary>
    private static List<(ushort SubjectId, ushort[] ClassIds)> SubjectsOf(BlueprintRegistry definitions)
    {
        var classIds = Enumerable.Range(1, definitions.Count).Select(static id => (ushort)id).Where(id => definitions.Classes.TryGet(id, out _)).ToList();
        return
        [
            .. classIds.Select(static id => (id, new[] { id })),
            .. definitions.CombinationsOf(classIds).Select(id => (id, definitions.Get(id).ClassCombination!.Classes.Select(definitions.GetId).ToArray())),
        ];
    }

    /// <summary>Each component entityId holds, by type name, as text that doesn't depend on the order a pool keeps an entity's entries in, nor on a fraction's rounding error.</summary>
    public static Dictionary<string, string> ComponentsOf(GameEntitySnapshots snapshots, int entityId)
    {
        var captured = snapshots.Capture([entityId]);
        if (captured.Json is null)
        {
            throw new InvalidOperationException(string.Join(" ", captured.Problems));
        }

        return JsonNode.Parse(captured.Json)!["entities"]![0]!.AsObject().ToDictionary(
            static component => component.Key,
            static component => string.Join("\n", component.Value!.AsArray().Select(static entry => WithRoundedFractions(entry!).ToJsonString()).Order(StringComparer.Ordinal)));
    }

    private static JsonNode WithRoundedFractions(JsonNode node) => node switch
    {
        JsonObject values => new JsonObject(values.Select(static value => KeyValuePair.Create(value.Key, value.Value is null ? null : WithRoundedFractions(value.Value)))),
        JsonArray rows => new JsonArray([.. rows.Select(static row => row is null ? null : WithRoundedFractions(row))]),
        JsonValue value when value.GetValueKind() == JsonValueKind.Number && value.GetValue<double>() is var number && number != System.Math.Truncate(number) =>
            JsonValue.Create(double.Parse(number.ToString("G5", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture)),
        _ => node.DeepClone(),
    };
}
