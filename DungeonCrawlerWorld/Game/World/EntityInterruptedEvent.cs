namespace Game.World;

/// <summary>What interrupted an entity: an EntityInterruptedEvent's cause.</summary>
public enum InterruptionCause : byte
{
    /// <summary>A hit from a use tagged GameTags.TraitStaggering (ActivationEffectResolver.Apply).</summary>
    Stagger,

    /// <summary>Being held in place (ActionLockGate.HoldInPlace): Paralysis landing (ParalysisEffects.Apply).</summary>
    HeldInPlace,
}

/// <summary>Published when something interrupts an entity -- a Stagger or a hold in place -- so everything an interruption ends is ended in one place, whatever caused it.</summary>
/// <remarks>
/// Immediate, not IBufferedEvent, the same as ActivationUsedEvent. ActionsModule cancels the entity's windup on it, keeping
/// the lock the windup set; PlayerCommands drops the player's buffered command, keeping a Dodge's step waiting on its
/// activation. A dodged hit never staggers: the resolver skips a dodging target before publishing. Unrelated to
/// FrameDeadline.AfterStaggered, which spreads periodic timers across frames.
/// </remarks>
public readonly record struct EntityInterruptedEvent(int EntityId, ActionSource Source, InterruptionCause Cause);
