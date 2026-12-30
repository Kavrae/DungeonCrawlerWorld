using Engine.ECS.Properties;
using Game.Blueprints;

namespace Game.Modules.Class.Components;

/// <summary>The classes an entity spawned with and, for an NPC, any it gained since, as BlueprintRegistry class ids.</summary>
/// <remarks>
/// See RaceSlotsComponent for why these are ids rather than names. Two at most: a blueprint with more fails to resolve,
/// and an NPC that would hold more is refused (ClassGrants). The player gains any number, each a ClassMembershipComponent.
/// </remarks>
[DescribedComponent]
public partial struct ClassSlotsComponent(ushort class1, ushort class2 = BlueprintRegistry.None)
{
    public const ushort Empty = BlueprintRegistry.None;

    /// <summary>The most classes an NPC, or any blueprint, can have.</summary>
    public const int MaximumClasses = 2;

    [PropertyMeaning(GamePropertyMeanings.BlueprintId)]
    public ushort Class1 { get; set; } = class1;

    [PropertyMeaning(GamePropertyMeanings.BlueprintId)]
    public ushort Class2 { get; set; } = class2;

    /// <summary>The class a creature counts as when only one can be meant -- the one shown beside its name.</summary>
    public readonly ushort Primary => Class1;

    public readonly bool Has(ushort classId) => classId != Empty && (Class1 == classId || Class2 == classId);

    /// <summary>Fills the first empty slot with classId, unless it is already held or both slots are full.</summary>
    public void Add(ushort classId)
    {
        if (classId == Empty || Has(classId))
        {
            return;
        }

        if (Class1 == Empty)
        {
            Class1 = classId;
        }
        else if (Class2 == Empty)
        {
            Class2 = classId;
        }
    }
}
