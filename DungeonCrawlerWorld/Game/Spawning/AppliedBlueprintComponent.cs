using Engine.ECS.Properties;

namespace Game.Spawning;

/// <summary>Why an entity has a part that was applied to it, which decides what takes the part away again.</summary>
public enum AppliedPartReason : byte
{
    /// <summary>Applied for its own sake (a curse, a trait): nothing takes it away.</summary>
    Direct,

    /// <summary>A class, or a feature a class brought: gone once no class the entity holds brings it.</summary>
    Class,
}

/// <summary>One blueprint part built onto an entity after it spawned (EntityFactory.Apply).</summary>
/// <remarks>
/// A Multi pool entry per applied part, beside the spawn record: together they are everything the
/// entity was built from, so a part is never built onto it twice, and an applied part's definition
/// data -- its actions, its class name, its name suffix -- is read through here the way a spawned
/// part's is read through the spawn record. Sparse: an entity nothing was applied to holds none.
/// Order is kept explicitly because the pool hands entries back in whatever order its chain holds.
/// </remarks>
/// <param name="BlueprintId">The applied part, as a BlueprintRegistry id.</param>
/// <param name="Order">Its place among the entity's applied parts, higher for a later one: a later one wins where parts disagree. Numbers can be missing where a part was taken away, and are never shared.</param>
/// <param name="Reason">Why the entity has it.</param>
/// <cleanupVersion>1</cleanupVersion>
[DescribedComponent]
public readonly partial record struct AppliedBlueprintComponent(
    [property: ReadOnlyProperty, PropertyMeaning(GamePropertyMeanings.BlueprintId)] ushort BlueprintId,
    [property: ReadOnlyProperty] ushort Order,
    [property: ReadOnlyProperty] AppliedPartReason Reason = AppliedPartReason.Direct);
