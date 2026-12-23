using Engine.ECS.Components.Stores;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;

namespace Game.Modules.Actions;

/// <summary>The one way a Delayed action's windup is cancelled before it resolves.</summary>
/// <remarks>
/// Removing PendingWindupComponent is the whole cancel: DelayedActionSystem's timer wheel drops the entry as
/// stale when its frame comes round. The windup set the action lock and held movement when it began, so a caller
/// chooses whether the entity loses that time (TryCancel) or gets it back (TryCancelAndRelease).
/// </remarks>
public static class WindupCancel
{
    /// <summary>Cancels <paramref name="entityId"/>'s windup, if one is in progress, keeping the time it already cost. Returns whether one was.</summary>
    public static bool TryCancel(PackedComponentPool<PendingWindupComponent> pendingWindups, int entityId) => pendingWindups.Remove(entityId);

    /// <summary>Cancels <paramref name="entityId"/>'s windup, if one is in progress, and lets it act again from now, and step once its last step's own cooldown is over. Returns whether one was.</summary>
    public static bool TryCancelAndRelease(
        PackedComponentPool<PendingWindupComponent> pendingWindups,
        PackedComponentPool<ActionLockComponent> actionLocks,
        PackedComponentPool<MovementComponent> movements,
        int entityId,
        long now)
    {
        if (!TryCancel(pendingWindups, entityId))
        {
            return false;
        }

        ActionLockGate.Release(actionLocks, entityId, now);
        MovementCooldown.ReleaseWindupHold(movements, entityId);
        return true;
    }
}
