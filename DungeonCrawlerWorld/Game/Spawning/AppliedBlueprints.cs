using Engine.ECS.Components.Stores;
using Game.Blueprints;

namespace Game.Spawning;

/// <summary>Reads the parts applied to an entity after it spawned.</summary>
public static class AppliedBlueprints
{
    /// <summary>Every part applied to entityId, in the order they were applied, which the pool doesn't keep.</summary>
    public static List<AppliedBlueprintComponent> InOrder(MultiComponentPool<AppliedBlueprintComponent> appliedParts, int entityId)
    {
        var applied = new List<AppliedBlueprintComponent>();
        appliedParts.CopyAll(entityId, applied);
        applied.Sort(static (first, second) => first.Order.CompareTo(second.Order));
        return applied;
    }

    /// <summary>The Order for the next part applied to entityId: one past the highest it holds, so no two parts share one after another was taken away.</summary>
    public static ushort NextOrder(MultiComponentPool<AppliedBlueprintComponent> appliedParts, int entityId)
    {
        var next = 0;
        for (var denseIndex = appliedParts.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = appliedParts.GetNextDenseIndex(denseIndex))
        {
            next = System.Math.Max(next, appliedParts.GetReadonlyByDenseIndex(denseIndex).Order + 1);
        }

        return (ushort)next;
    }

    /// <summary>What entityId loses when classIds are all the classes it has left: each part a class or a combination brought that none of them, nor a combination of them, brings.</summary>
    public static IReadOnlyList<ushort> PartsNotBroughtBy(MultiComponentPool<AppliedBlueprintComponent> appliedParts, BlueprintRegistry definitions, int entityId, IReadOnlyCollection<ushort> classIds)
    {
        var brought = classIds.Concat(definitions.CombinationsOf(classIds)).SelectMany(id => definitions.Resolve(id).BuildOrder).ToHashSet();
        return [.. InOrder(appliedParts, entityId)
            .Where(part => part.Reason is AppliedPartReason.Class or AppliedPartReason.Combination && !brought.Contains(part.BlueprintId))
            .Select(static part => part.BlueprintId)];
    }
}
