using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Views;

namespace Presentation.UI;

/// <summary>How much of an action's or item's icon the cooldown wedge covers: a hotbar slot holding it and its Actions window cell draw the same.</summary>
public static class ActionSlotFill
{
    /// <summary>The wedge over action.</summary>
    /// <param name="actions">The entity's actions, for its cooldowns; null shows no cooldown, only the lock.</param>
    public static float Of(ActionStateView actionStateView, EntityActions? actions, int entityId, ActionDefinition action, long now) =>
        Of(actionStateView, entityId, action.Activator.Timing, actions?.CooldownFramesRemaining(entityId, action.Id, now) ?? 0, now);

    /// <summary>The wedge over an item, by its stack's own cooldown; 0 for an item nothing uses.</summary>
    /// <remarks>Never the potion cooldown: it doesn't block a second potion (PotionCooldownEffects), so a wedge for it would mislead.</remarks>
    public static float Of(ActionStateView actionStateView, int entityId, ItemDefinition item, in InventoryItemStackComponent stack, long now) =>
        item.Activator is { } activator ? Of(actionStateView, entityId, activator.Timing, stack.CooldownFramesRemaining(now), now) : 0f;

    /// <summary>The part of actionLock still to run.</summary>
    public static float LockFraction(in ActionLockComponent actionLock, long now) => actionLock.CurrentLockTotalFrames > 0
        ? (float)ActionLockGate.FramesRemaining(actionLock, now) / actionLock.CurrentLockTotalFrames
        : 0f;

    /// <summary>
    /// A dodge's: the cooldown the last dodge set. Any other's: its own cooldown while it counts down; otherwise the shared action lock's, unless the use is
    /// FreeCast -- 0 when neither holds it.
    /// </summary>
    /// <remarks>
    /// The shared lock is set by whichever Immediate or Delayed use took it, so taking the larger of the two would
    /// spike this icon to an unrelated windup's fraction while its own, longer cooldown runs; its own cooldown is the more
    /// specific signal whenever it exists, and the lock is shown only for one with none. A step under way isn't
    /// shown: no use waits for it.
    /// </remarks>
    private static float Of(ActionStateView actionStateView, int entityId, ActionTiming timing, long cooldownFramesRemaining, long now)
    {
        if (timing.UsesMovementCooldown)
        {
            return actionStateView.DodgeCooldownFraction(entityId, now);
        }

        if (cooldownFramesRemaining > 0 && timing.CooldownFrames is { } cooldownFrames && cooldownFrames > 0)
        {
            return System.Math.Min(1f, (float)cooldownFramesRemaining / cooldownFrames);
        }

        return timing.Category != ActionTimingCategory.FreeCast && actionStateView.TryGetActionLock(entityId, out var actionLock)
            ? LockFraction(in actionLock, now)
            : 0f;
    }
}
