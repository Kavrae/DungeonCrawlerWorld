using Engine.ECS.Components.Stores;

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
}
