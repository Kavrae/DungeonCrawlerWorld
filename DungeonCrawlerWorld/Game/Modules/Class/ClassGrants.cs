using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Game.Blueprints;
using Game.Floors;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Class.Components;
using Game.Modules.Core.Components;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.World;

namespace Game.Modules.Class;

/// <summary>Gives a live entity a class, and takes one back from the player, with everything the class brings: the one way either happens after spawning.</summary>
/// <remarks>
/// The player holds any number of classes, each for good or until a floor ends. An NPC holds
/// ClassSlotsComponent.MaximumClasses at most, all for good. Only a class gained since spawning can go: one the entity
/// spawned with is part of its spawn record. Class combinations come and go with the classes they need. A feature another
/// held class or combination brings stays. Cooldowns, hotkey bindings and spells learned
/// from a scroll or tome stay too, and so does what the class's Build step wrote.
/// </remarks>
public sealed class ClassGrants(
    ComponentManager componentManager,
    EventBus eventBus,
    BlueprintRegistry definitions,
    EntityFactory factory,
    EntityActions entityActions,
    Toggles toggles,
    IPlayerQuery playerQuery,
    FloorProgress floorProgress,
    SimulationClock clock)
{
    private readonly PackedComponentPool<ClassSlotsComponent> _slots = componentManager.GetPackedPool<ClassSlotsComponent>();
    private readonly MultiComponentPool<ClassMembershipComponent> _memberships = componentManager.GetMultiPool<ClassMembershipComponent>();

    /// <summary>Why entityId can't gain blueprintId, or None when it can.</summary>
    /// <param name="blueprintId">A class, or a blueprint that brings classes among its parts, which are gained all together or not at all.</param>
    /// <param name="expiresAfterFloor">The floor after which it would be lost, or ClassMembershipComponent.Permanent.</param>
    public ClassGrantRefusal RefusalOf(int entityId, ushort blueprintId, ushort expiresAfterFloor = ClassMembershipComponent.Permanent)
    {
        var brought = definitions.Resolve(blueprintId).Classes;
        if (brought.Count == 0)
        {
            return ClassGrantRefusal.NotAClass;
        }

        if (floorProgress.CurrentFloor < ClassAdvancementRule.FirstClassFloor
            && componentManager.GetDirectPool<SpawnRecordComponent>().TryGetReadonly(entityId, out var spawnRecord)
            && spawnRecord.Flags.HasFlag(SpawnFlags.Crawler))
        {
            return ClassGrantRefusal.BeforeFirstClassFloor;
        }

        var isPlayer = entityId == playerQuery.PlayerEntityId;
        if (!isPlayer && expiresAfterFloor != ClassMembershipComponent.Permanent)
        {
            return ClassGrantRefusal.TemporaryForNpc;
        }

        var held = HeldClasses(entityId);
        var gainedCount = brought.Count(classId => !held.Contains(classId));
        if (gainedCount == 0)
        {
            return definitions.Classes.TryGet(blueprintId, out _) && !IsOutlasted(entityId, blueprintId, expiresAfterFloor) ? ClassGrantRefusal.AlreadyHeld : ClassGrantRefusal.None;
        }

        return !isPlayer && held.Count + gainedCount > ClassSlotsComponent.MaximumClasses ? ClassGrantRefusal.NpcClassLimit : ClassGrantRefusal.None;
    }

    /// <summary>Gives entityId blueprintId; a class it already holds for less long is held for as long as this grant instead. False, changing nothing, when RefusalOf refuses it.</summary>
    /// <param name="blueprintId">A class, or a blueprint that brings classes among its parts.</param>
    /// <param name="expiresAfterFloor">The floor after which it is lost, or ClassMembershipComponent.Permanent.</param>
    /// <param name="advancementFloor">See ClassMembershipComponent.AdvancementFloor.</param>
    public bool Grant(int entityId, ushort blueprintId, ClassGrantKind grantedBy, ushort expiresAfterFloor = ClassMembershipComponent.Permanent, ushort advancementFloor = 0)
    {
        if (RefusalOf(entityId, blueprintId, expiresAfterFloor) != ClassGrantRefusal.None)
        {
            return false;
        }

        var held = HeldClasses(entityId);
        var brought = definitions.Resolve(blueprintId).Classes;
        foreach (var classId in brought)
        {
            ClassEffects.ExtendMembership(componentManager, entityId, classId, grantedBy, expiresAfterFloor, advancementFloor);
        }

        factory.Apply(entityId, blueprintId, grantedBy, expiresAfterFloor, advancementFloor);
        if (brought.Any(classId => !held.Contains(classId)))
        {
            foreach (var combinationId in definitions.CombinationsOf(HeldClasses(entityId)))
            {
                factory.Apply(entityId, combinationId);
            }

            eventBus.Publish(new ClassesChangedEvent(entityId));
        }

        return true;
    }

    /// <summary>Every class entityId holds; for one still a skeleton, those it will be built with.</summary>
    private List<ushort> HeldClasses(int entityId)
    {
        if (factory.Skeletons.IsSkeleton(entityId))
        {
            return [.. definitions.Resolve(componentManager.GetDirectPool<SpawnRecordComponent>().GetReadonly(entityId).BlueprintId).Classes];
        }

        var held = new List<ushort>();
        ClassQueries.CopyTo(_slots, _memberships, entityId, held);
        return held;
    }

    private bool IsOutlasted(int entityId, ushort classId, ushort expiresAfterFloor)
    {
        for (var denseIndex = _memberships.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = _memberships.GetNextDenseIndex(denseIndex))
        {
            ref readonly var membership = ref _memberships.GetReadonlyByDenseIndex(denseIndex);
            if (membership.ClassId == classId)
            {
                return membership.IsOutlastedBy(expiresAfterFloor);
            }
        }

        return false;
    }

    /// <summary>Every class entityId can lose, in the order it gained them.</summary>
    public IReadOnlyList<ushort> RemovableClasses(int entityId)
    {
        if (entityId != playerQuery.PlayerEntityId)
        {
            return [];
        }

        var memberships = new List<ClassMembershipComponent>();
        _memberships.CopyAll(entityId, memberships);
        return [.. memberships.OrderBy(static membership => membership.AcquisitionOrder).Select(static membership => membership.ClassId)];
    }

    /// <summary>Takes classId from entityId, with each combination that needs it and each feature nothing else it holds brings. False, changing nothing, when it isn't one of its RemovableClasses.</summary>
    /// <remarks>Between frames only.</remarks>
    public bool Remove(int entityId, ushort classId)
    {
        if (!RemovableClasses(entityId).Contains(classId))
        {
            return false;
        }

        var lostParts = PartsLostWith(entityId, classId);
        EndLostToggles(entityId, lostParts);
        factory.RemoveParts(entityId, lostParts, eventBus);
        ClassEffects.RemoveMembership(componentManager, entityId, classId);
        eventBus.Publish(new ClassesChangedEvent(entityId));
        return true;
    }

    /// <summary>The features of classId entityId would lose with it, in the order it gained them: not one it keeps, or that something else it holds brings.</summary>
    public IReadOnlyList<ushort> FeaturesLostWith(int entityId, ushort classId)
    {
        var classParts = definitions.Resolve(classId).BuildOrder;
        return [.. PartsLostWith(entityId, classId).Where(partId => classParts.Contains(partId) && definitions.Get(partId).ClassFeature is not null)];
    }

    /// <summary>Makes features of classId entityId's own, so that losing the class leaves them. Only what FeaturesLostWith names can be kept; the rest is ignored.</summary>
    /// <remarks>Between frames only.</remarks>
    public void Keep(int entityId, ushort classId, IReadOnlyCollection<ushort> featureIds) =>
        factory.KeepParts(entityId, [.. FeaturesLostWith(entityId, classId).Where(featureIds.Contains)], classId);

    private IReadOnlyList<ushort> PartsLostWith(int entityId, ushort classId)
    {
        var classesLeft = HeldClasses(entityId);
        classesLeft.Remove(classId);
        return AppliedBlueprints.PartsNotBroughtBy(componentManager.GetMultiPool<AppliedBlueprintComponent>(), definitions, entityId, classesLeft);
    }

    /// <summary>Switches off each toggle whose action goes, or changes definition, with lostParts, and cancels the windup of one about to go on.</summary>
    /// <remarks>Before the parts go: a toggle is reverted with the definition it was switched on with, which is found through them, and one left on or switched on afterwards could never be switched off.</remarks>
    private void EndLostToggles(int entityId, IReadOnlyList<ushort> lostParts)
    {
        var active = new List<ActiveToggleComponent>();
        componentManager.GetMultiPool<ActiveToggleComponent>().CopyAll(entityId, active);
        foreach (var toggle in active)
        {
            if (toggle.Owner.Kind == ActivatableKind.Action && ChangesWithout(entityId, toggle.Owner.ActionId, lostParts))
            {
                toggles.SwitchOff(entityId, toggle.Key, clock.CurrentFrame);
            }
        }

        var windups = componentManager.GetPackedPool<PendingWindupComponent>();
        if (windups.TryGetReadonly(entityId, out var windup)
            && windup.Activatable.Kind == ActivatableKind.Action
            && windup.Definition.Toggle is not null
            && ChangesWithout(entityId, windup.Activatable.ActionId, lostParts))
        {
            WindupCancel.TryCancelAndRelease(windups, componentManager.GetPackedPool<ActionLockComponent>(), componentManager.GetPackedPool<MovementComponent>(), entityId, clock.CurrentFrame);
        }
    }

    private bool ChangesWithout(int entityId, Guid actionId, IReadOnlyList<ushort> lostParts)
    {
        entityActions.TryGetEffectiveAction(entityId, actionId, out var held);
        entityActions.TryGetEffectiveActionWithout(entityId, actionId, lostParts, out var left);
        return !ReferenceEquals(held, left);
    }
}
