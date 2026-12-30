using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Modules.Class.Components;

namespace Game.Modules.Class;

/// <summary>Write surface for an entity's classes: a slot for a class it spawned with or an NPC gains, a membership for one the player gains.</summary>
/// <remarks>Storage only: a class gained since spawning is granted, and taken back, with everything it brings, through ClassGrants.</remarks>
public static class ClassEffects
{
    /// <summary>Puts classId in entityId's first free slot. No-ops if it already holds it.</summary>
    /// <remarks>For a class the entity spawns with, or an NPC gains; whoever grants one keeps to ClassSlotsComponent.MaximumClasses.</remarks>
    public static void GrantSlot(ComponentManager componentManager, int entityId, ushort classId)
    {
        if (classId != ClassSlotsComponent.Empty)
        {
            componentManager.GetPackedPool<ClassSlotsComponent>().Merge(entityId, new ClassSlotsComponent(classId));
        }
    }

    /// <summary>Gives entityId a membership of classId, last in its acquisition order. No-ops if it already holds it.</summary>
    /// <param name="expiresAfterFloor">The floor after which the class is removed, or ClassMembershipComponent.Permanent.</param>
    /// <param name="advancementFloor">See ClassMembershipComponent.AdvancementFloor.</param>
    public static void GrantMembership(ComponentManager componentManager, int entityId, ushort classId, ClassGrantKind grantedBy, ushort expiresAfterFloor = ClassMembershipComponent.Permanent, ushort advancementFloor = 0)
    {
        if (classId == ClassSlotsComponent.Empty)
        {
            return;
        }

        var slots = componentManager.GetPackedPool<ClassSlotsComponent>();
        var memberships = componentManager.GetMultiPool<ClassMembershipComponent>();

        if (ClassQueries.Has(slots, memberships, entityId, classId))
        {
            return;
        }

        var acquisitionOrder = (byte)System.Math.Min(byte.MaxValue, NextAcquisitionOrder(memberships, entityId));
        memberships.Add(entityId, new ClassMembershipComponent(classId, grantedBy, acquisitionOrder, expiresAfterFloor, advancementFloor));
    }

    /// <summary>Makes entityId's membership of classId last until expiresAfterFloor, recording how that longer grant was made. It keeps its place in the acquisition order, and the floor whose offer it took when the longer grant takes none.</summary>
    /// <returns>False, changing nothing, when it has no such membership or one that lasts as long.</returns>
    public static bool ExtendMembership(ComponentManager componentManager, int entityId, ushort classId, ClassGrantKind grantedBy, ushort expiresAfterFloor, ushort advancementFloor)
    {
        using var membership = componentManager.GetMultiPool<ClassMembershipComponent>().TryWriteFirst(entityId, new OutlastedMatcher(classId, expiresAfterFloor));
        if (!membership.Found)
        {
            return false;
        }

        membership.Value = new ClassMembershipComponent(classId, grantedBy, membership.Value.AcquisitionOrder, expiresAfterFloor, advancementFloor == 0 ? membership.Value.AdvancementFloor : advancementFloor);
        return true;
    }

    /// <summary>Removes entityId's membership of classId. A class in a slot is held for good.</summary>
    /// <returns>True if it had one.</returns>
    public static bool RemoveMembership(ComponentManager componentManager, int entityId, ushort classId) =>
        componentManager.GetMultiPool<ClassMembershipComponent>().RemoveFirst(entityId, new ClassMatcher(classId));

    /// <summary>One past the highest order among entityId's memberships, so no two share one after another was removed.</summary>
    private static int NextAcquisitionOrder(MultiComponentPool<ClassMembershipComponent> memberships, int entityId)
    {
        var next = 0;
        for (var denseIndex = memberships.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = memberships.GetNextDenseIndex(denseIndex))
        {
            next = System.Math.Max(next, memberships.GetReadonlyByDenseIndex(denseIndex).AcquisitionOrder + 1);
        }

        return next;
    }

    private readonly struct ClassMatcher(ushort classId) : IComponentMatcher<ClassMembershipComponent>
    {
        public bool Matches(in ClassMembershipComponent membership) => membership.ClassId == classId;
    }

    private readonly struct OutlastedMatcher(ushort classId, ushort expiresAfterFloor) : IComponentMatcher<ClassMembershipComponent>
    {
        public bool Matches(in ClassMembershipComponent membership) => membership.ClassId == classId && membership.IsOutlastedBy(expiresAfterFloor);
    }
}
