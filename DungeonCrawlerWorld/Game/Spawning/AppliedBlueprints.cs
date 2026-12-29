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

    /// <summary>What entityId loses with the class classId: the class and each of its features that no other class applied to it brings. Empty when the class wasn't applied to it (it spawned with it, or doesn't hold it).</summary>
    public static IReadOnlyList<ushort> PartsLostWithClass(MultiComponentPool<AppliedBlueprintComponent> appliedParts, BlueprintRegistry definitions, int entityId, ushort classId)
    {
        var applied = InOrder(appliedParts, entityId);
        if (!definitions.Classes.TryGet(classId, out _) || !applied.Exists(part => part.BlueprintId == classId))
        {
            return [];
        }

        var broughtByClass = definitions.Resolve(classId).BuildOrder;
        var otherClasses = applied
            .Where(part => part.BlueprintId != classId && definitions.Classes.TryGet(part.BlueprintId, out _))
            .Select(part => definitions.Resolve(part.BlueprintId).BuildOrder)
            .ToList();

        return [.. applied
            .Where(part => part.Reason == AppliedPartReason.Class
                && broughtByClass.Contains(part.BlueprintId)
                && !otherClasses.Exists(brought => brought.Contains(part.BlueprintId)))
            .Select(static part => part.BlueprintId)];
    }
}
