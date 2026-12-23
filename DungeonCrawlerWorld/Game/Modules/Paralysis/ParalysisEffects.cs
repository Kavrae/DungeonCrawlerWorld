using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Utilities;
using Game.Modules.Immunity;
using Game.Modules.Core.Components;
using Game.Modules.Paralysis.Components;
using Game.Modules.StatusEffects;
using Game.World;

namespace Game.Modules.Paralysis;

/// <summary>
/// Paralysis's own rules: how long it lasts and how a grant is applied. Locks the shared
/// ActionLockComponent for DurationFrames -- the same chokepoint
/// ActionActivationSystem's Immediate/Delayed paths already gate through (see
/// ActionLockGate.IsBlocked), so Immediate/Delayed ability activation is blocked
/// for free, with no gating code of Paralysis's own.
///
/// Deliberately does NOT block FreeCast: ActionActivationSystem.TryActivateFreeCast never
/// checks ActionLockGate.IsBlocked at all, so a paralyzed entity can still activate a
/// FreeCast-category ability. This is intentional, not a gap -- it's what lets a debuff-removal
/// spell/item (a FreeCast ability, usable during an Action Lock by design) actually be cast
/// while paralyzed, which is the entire point of a cleanse mechanic existing.
///
/// It holds the entity in place (ActionLockGate.HoldInPlace), not just locks it, which is what stops its steps (MovementCooldown.MayStep): a dodge used while paralyzed
/// (a FreeCast) dodges where the entity stands -- no step -- and frees no lock, so nothing
/// a paralyzed entity does ends Paralysis's lock early. Being paralysed also interrupts it as a Stagger does (EntityInterruptedEvent:
/// its windup is cancelled, keeping its lock, and the player's buffered command dropped), and curing it (StatusEffectRemoval) ends the hold and frees the lock it set (Cure).
/// </summary>
public static class ParalysisEffects
{
    public static readonly ushort DurationFrames = GameTiming.FramesForSeconds(5f);

    /// <summary>
    /// No-ops entirely if entityId is currently immune to Paralysis (Immunities).
    /// Otherwise not a stacking effect -- reapplying while already active pushes the expiry out to
    /// the later of what it already was and DurationFrames from now (never additive, same rule
    /// TimedStatusEffectStacks uses for Poison's duration).
    /// </summary>
    /// <param name="now">The simulation frame Paralysis is applied on.</param>
    /// <param name="announcesRefusal">False to leave an immunity's blocked event unpublished.</param>
    /// <param name="immunityAlreadyChecked">True when the caller has just found the entity not immune: no second check.</param>
    /// <returns>Whether it was applied.</returns>
    public static bool Apply(ComponentManager componentManager, int entityId, ActionSource source, long now, EventBus eventBus, IPlayerQuery playerQuery, bool announcesRefusal = true, bool immunityAlreadyChecked = false)
    {
        if (!immunityAlreadyChecked && Immunities.IsImmuneToStatus(componentManager, entityId, StatusEffectType.Paralysis, source, eventBus, playerQuery, announcesRefusal))
        {
            return false;
        }

        var timers = componentManager.GetPackedPool<ParalysisTimerComponent>();
        var expiresAtFrame = FrameDeadline.After(now, DurationFrames);

        if (timers.Has(entityId))
        {
            timers.TryUpdate(entityId, new ExtendUpdate(expiresAtFrame));
        }
        else
        {
            timers.Add(entityId, new ParalysisTimerComponent(expiresAtFrame));
        }

        if (ActionLockGate.HoldInPlace(componentManager.GetPackedPool<ActionLockComponent>(), entityId, now, DurationFrames))
        {
            eventBus.Publish(new EntityInterruptedEvent(entityId, source, InterruptionCause.HeldInPlace));
        }

        return true;
    }

    /// <summary>Ends the hold Paralysis put entityId under, once its timer has been removed before it ran out (a cure), freeing the lock the hold set.</summary>
    /// <param name="now">The simulation frame it is cured on.</param>
    public static void Cure(ComponentManager componentManager, int entityId, long now) =>
        ActionLockGate.EndHold(componentManager.GetPackedPool<ActionLockComponent>(), entityId, now);

    private readonly struct ExtendUpdate(uint expiresAtFrame) : IComponentUpdater<ParalysisTimerComponent>
    {
        public void Update(ref ParalysisTimerComponent timer) => timer.ExpiresAtFrame = Math.Max(timer.ExpiresAtFrame, expiresAtFrame);
    }
}
