using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Modules.Class.Components;

namespace Game.Modules.Class;

/// <summary>
/// Write surface for an entity's classes: a permanent class fills a free slot, anything else becomes
/// a membership beside them (see ClassMembershipComponent). Blueprints still merge
/// ClassSlotsComponent directly -- they run before an entity holds anything else, and every class
/// they grant is permanent.
/// </summary>
/// <remarks>Storage only: a class gained since spawning is taken back, with everything it brought, through ClassGrants.</remarks>
public static class ClassEffects
{
    /// <summary>Grants classId, in a free slot when it is permanent and one is free, as a membership otherwise. No-ops if the entity already holds it.</summary>
    /// <param name="expiresAfterFloor">The floor after which the class is removed, or ClassMembershipComponent.Permanent.</param>
    public static void Grant(ComponentManager componentManager, int entityId, ushort classId, ClassGrantKind grantedBy, ushort expiresAfterFloor = ClassMembershipComponent.Permanent)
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

        if (expiresAfterFloor == ClassMembershipComponent.Permanent && HasFreeSlot(slots, entityId))
        {
            slots.Merge(entityId, new ClassSlotsComponent(classId));
            return;
        }

        var acquisitionOrder = (byte)System.Math.Min(byte.MaxValue, NextAcquisitionOrder(memberships, entityId));
        memberships.Add(entityId, new ClassMembershipComponent(classId, grantedBy, acquisitionOrder, expiresAfterFloor));
    }

    /// <summary>Removes classId from wherever the entity holds it, closing the slot gap so Class1 stays the primary.</summary>
    /// <returns>True if it held it.</returns>
    public static bool Remove(ComponentManager componentManager, int entityId, ushort classId)
    {
        var removed = componentManager.GetMultiPool<ClassMembershipComponent>()
            .RemoveFirst(entityId, new ClassMatcher(classId));

        var slots = componentManager.GetPackedPool<ClassSlotsComponent>();
        if (slots.TryGetReadonly(entityId, out var entitySlots) && entitySlots.Has(classId))
        {
            slots.TryUpdate(entityId, new RemoveClassUpdate(classId));
            if (slots.GetReadonly(entityId).Primary == ClassSlotsComponent.Empty)
            {
                slots.Remove(entityId);
            }

            removed = true;
        }

        return removed;
    }

    /// <summary>Removes every membership held only for floor or earlier -- what a floor-end event calls (see TODO.md's Former Child Actress rule, whose residue roll runs before this).</summary>
    /// <returns>How many were removed.</returns>
    public static int ExpireForFloor(ComponentManager componentManager, int entityId, ushort floor)
    {
        var memberships = componentManager.GetMultiPool<ClassMembershipComponent>();
        var removed = 0;
        while (memberships.RemoveFirst(entityId, new ExpiredByFloorMatcher(floor)))
        {
            removed++;
        }

        return removed;
    }

    private static bool HasFreeSlot(PackedComponentPool<ClassSlotsComponent> slots, int entityId) =>
        !slots.TryGetReadonly(entityId, out var entitySlots) || entitySlots.Class2 == ClassSlotsComponent.Empty;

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

    private readonly struct ExpiredByFloorMatcher(ushort completedFloor) : IComponentMatcher<ClassMembershipComponent>
    {
        public bool Matches(in ClassMembershipComponent membership) => !membership.IsPermanent && membership.ExpiresAfterFloor <= completedFloor;
    }

    private readonly struct RemoveClassUpdate(ushort classId) : IComponentUpdater<ClassSlotsComponent>
    {
        public void Update(ref ClassSlotsComponent slots)
        {
            if (slots.Class1 == classId)
            {
                slots.Class1 = slots.Class2;
                slots.Class2 = ClassSlotsComponent.Empty;
            }
            else
            {
                slots.Class2 = ClassSlotsComponent.Empty;
            }
        }
    }
}
