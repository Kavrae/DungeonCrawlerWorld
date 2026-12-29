using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Game.Blueprints;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.World;

namespace Game.Modules.Class;

/// <summary>Takes a class back from the player, with everything it brought.</summary>
/// <remarks>
/// Only a class gained since spawning can go: one the entity spawned with is part of its spawn record, and an NPC's
/// classes are for good. A feature another held class brings stays. Cooldowns, hotkey bindings and spells learned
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
    SimulationClock clock)
{
    /// <summary>Every class entityId can lose, in the order it gained them.</summary>
    public IReadOnlyList<ushort> RemovableClasses(int entityId) =>
        entityId != playerQuery.PlayerEntityId
            ? []
            : [.. AppliedBlueprints.InOrder(componentManager.GetMultiPool<AppliedBlueprintComponent>(), entityId)
                .Select(static part => part.BlueprintId)
                .Where(partId => definitions.Classes.TryGet(partId, out _))];

    /// <summary>Takes classId from entityId, with each of its features no other held class brings. False, changing nothing, when it isn't one of its RemovableClasses.</summary>
    /// <remarks>Between frames only.</remarks>
    public bool Remove(int entityId, ushort classId)
    {
        if (!RemovableClasses(entityId).Contains(classId))
        {
            return false;
        }

        var lostParts = AppliedBlueprints.PartsLostWithClass(componentManager.GetMultiPool<AppliedBlueprintComponent>(), definitions, entityId, classId);
        EndLostToggles(entityId, lostParts);
        factory.RemoveParts(entityId, lostParts, eventBus);
        ClassEffects.Remove(componentManager, entityId, classId);
        return true;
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
