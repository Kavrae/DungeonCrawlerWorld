using Engine.ECS.Components.Stores;
using Game.Effects;
using Game.Modules.AbilityScores;
using Game.Modules.Actions.Components;
using Game.Modules.BodyPartEffects.Components;
using Game.Modules.Core.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;

namespace Game.Modules.Actions;

/// <summary>One use of an action or an item, as the activation sequence (Activations.TryUse) sees it: the steps that differ between the two.</summary>
/// <remarks>Implemented by a struct, so the sequence is specialized per kind and nothing is allocated per use.</remarks>
public interface IActivationUse
{
    /// <summary>What is being used: the entity's effective action, or the stack's effective item.</summary>
    ActivatableDefinition Definition { get; }

    /// <summary>How it is timed.</summary>
    ActionTiming Timing { get; }

    /// <summary>Whether it is a toggle, so using it turns it on or off rather than applying its effects.</summary>
    bool IsToggle { get; }

    /// <summary>Whether it is a toggle that is on now, so this use turns it off.</summary>
    bool IsToggledOn { get; }

    /// <summary>Whether it is aimed at a map layer its user may aim it at now (TargetResolution.LayerAimRefusalOf); not asked of a toggle, which applies to its user.</summary>
    bool IsAimedInReachOfLayer { get; }

    /// <summary>Whether its own cooldown still holds at frame now.</summary>
    bool IsOnCooldown(long now);

    /// <summary>Starts its cooldown, if it has one, from frame now: before the use applies anything or flips, so an item flips or winds up the unit that is cooling.</summary>
    void StartCooldown(long now);

    /// <summary>Takes what using it uses up apart from its activation effects (an item's unit or charge). False, taking nothing, when there is nothing to take.</summary>
    bool TrySpend(long now);

    /// <summary>Applies its effects now, where its selection lands.</summary>
    void ApplyNow(long now);

    /// <summary>Turns the toggle on now.</summary>
    /// <remarks>The sequence has started its cooldown and taken its activation effects by then, so this cannot refuse: what could stop it is asked before (the blocker).</remarks>
    void TurnOn(long now);

    /// <summary>Turns the toggle off now.</summary>
    /// <remarks>The sequence has started its cooldown by then, so this cannot refuse.</remarks>
    void TurnOff(long now);

    /// <summary>The windup a Delayed use starts, holding the definition it resolves with.</summary>
    PendingWindupComponent CreateWindup();
}

/// <summary>The one activation sequence, run for every use of an action or an item.</summary>
/// <remarks>
/// Cooldown, blocker, the map layer it is aimed at, timers (ActivationQueries.FramesUntilTimersAllow), then what it spends, its cooldown starting, its
/// activation effects and its timing step, then a dodge's CancelsWindup and UsesMovementCooldown -- so actions and items
/// can differ only in what IActivationUse supplies. None waits for a step under way. FreeCast neither waits for the action lock nor sets
/// it; Immediate waits for it, applies, and sets it; Delayed waits for it and winds up (Windups.Begin),
/// holding it and movement, and the windup resolves with the definition it captured. A non-toggle use takes what it spends, then its activation
/// effects, before its timing step. A toggle that is off takes its activation effects and turns on (a Delayed one
/// winds up first); one that is on turns off and takes nothing -- both are timed by the toggle's own timing.
/// </remarks>
public sealed class Activations(
    PackedComponentPool<ActionLockComponent> actionLocks,
    PackedComponentPool<MovementComponent> movements,
    PackedComponentPool<PendingWindupComponent> pendingWindups,
    PackedComponentPool<MeleeDisabledComponent> meleeDisabled,
    EffectServices effectServices)
{
    /// <summary>Uses use for entityId at frame now if nothing refuses it. Returns whether it went ahead.</summary>
    public bool TryUse<TUse>(int entityId, ref TUse use, long now) where TUse : struct, IActivationUse
    {
        if (use.IsOnCooldown(now))
        {
            return false;
        }

        var definition = use.Definition;
        if (ActivationQueries.GetBlocker(entityId, definition, definition.ActivatorOrNone, use.IsToggledOn, meleeDisabled, effectServices, now) != ActivationBlocker.None)
        {
            return false;
        }

        if (!use.IsToggle && !use.IsAimedInReachOfLayer)
        {
            return false;
        }

        var timing = use.Timing;
        if (ActivationQueries.FramesUntilTimersAllow(entityId, timing, actionLocks, movements, now) > 0)
        {
            return false;
        }

        if (use.IsToggle)
        {
            FlipToggle(entityId, ref use, timing, now);
        }
        else if (!TryApply(entityId, ref use, timing, now))
        {
            return false;
        }

        if (timing.CancelsWindup)
        {
            WindupCancel.TryCancelAndRelease(pendingWindups, actionLocks, movements, entityId, now);
        }

        if (timing.UsesMovementCooldown)
        {
            MovementCooldown.AddDodge(movements, entityId, now, MovementCooldown.ResolveStepFrames(effectServices.AbilityScores, effectServices.StatModifiers, entityId));
        }

        return true;
    }

    /// <summary>Turns off use, a toggle that is on, for a user whose simulation an open menu holds. False, changing nothing, when it isn't on or its cooldown still holds.</summary>
    /// <remarks>Neither waits for the action lock nor sets it: like a drop, it is inventory management while no time passes. Its cooldown starts as usual.</remarks>
    public static bool TryTurnOffAtOnce<TUse>(ref TUse use, long now) where TUse : struct, IActivationUse
    {
        if (!use.IsToggledOn || use.IsOnCooldown(now))
        {
            return false;
        }

        use.StartCooldown(now);
        use.TurnOff(now);
        return true;
    }

    private bool TryApply<TUse>(int entityId, ref TUse use, ActionTiming timing, long now) where TUse : struct, IActivationUse
    {
        if (!use.TrySpend(now))
        {
            return false;
        }

        use.StartCooldown(now);
        ActivationEffectsApplier.Apply(effectServices, entityId, use.Definition, now);

        switch (timing.Category)
        {
            case ActionTimingCategory.Immediate:
                use.ApplyNow(now);
                ActionLockGate.Lock(actionLocks, entityId, now, LockFramesFor(entityId, timing));
                break;
            case ActionTimingCategory.Delayed:
                Windups.Begin(actionLocks, movements, pendingWindups, entityId, now, LockFramesFor(entityId, timing), use.CreateWindup());
                break;
            case ActionTimingCategory.FreeCast:
                use.ApplyNow(now);
                break;
        }

        return true;
    }

    private void FlipToggle<TUse>(int entityId, ref TUse use, ActionTiming timing, long now) where TUse : struct, IActivationUse
    {
        use.StartCooldown(now);

        if (use.IsToggledOn)
        {
            use.TurnOff(now);
        }
        else
        {
            ActivationEffectsApplier.Apply(effectServices, entityId, use.Definition, now);

            if (timing.Category == ActionTimingCategory.Delayed)
            {
                Windups.Begin(actionLocks, movements, pendingWindups, entityId, now, LockFramesFor(entityId, timing), use.CreateWindup());
                return;
            }

            use.TurnOn(now);
        }

        if (timing.Category != ActionTimingCategory.FreeCast)
        {
            ActionLockGate.Lock(actionLocks, entityId, now, LockFramesFor(entityId, timing));
        }
    }

    /// <summary>The lock the timing states, or the entity's standard lock when it states none.</summary>
    private ushort LockFramesFor(int entityId, ActionTiming timing) =>
        StandardActionLockFrames.ResolveForEntity(effectServices.AbilityScores, effectServices.StatModifiers, entityId, timing.ActionLockFrames);
}
