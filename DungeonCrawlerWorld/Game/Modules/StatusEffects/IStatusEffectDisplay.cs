namespace Game.Modules.StatusEffects;

/// <summary>
/// Lets a concrete status-effect module (Burning, Poison, Paralysis, or any future effect) plug
/// its own remaining-duration, stack and source reads into a shared display lookup, so no central
/// Presentation code needs to hardcode a switch over every concrete effect type (see
/// HealthWindow/PlayerStatusEffectsContent's own doc comments for the two consumers). Registered
/// via StatusEffectDisplayRegistry during IGameModule.Configure (see BurningModule/PoisonModule/
/// ParalysisModule) -- the exact same shape as IStatusEffectApplier, for display instead of
/// application.
/// </summary>
/// <remarks>What is true of the type wherever it is read -- name, glyph, description, polarity -- is StatusEffectTypeFacts', not a display's; colour is Presentation's (HeldEffectIcons).</remarks>
public interface IStatusEffectDisplay
{
    StatusEffectType EffectType { get; }

    /// <summary>The most stacks of EffectType an entity can hold; 1 for an effect that doesn't stack, whose count isn't worth showing.</summary>
    int MaxStacks { get; }

    /// <summary>How long one of the ticks a grant's duration is counted in lasts (StatusEffectGrant.DurationTicks), in frames; null for an effect that takes no duration.</summary>
    ushort? FramesPerDurationTick { get; }

    /// <summary>This entity's remaining duration for EffectType as of frame now, in frames, or null if it isn't actually active on this entity (no timer component present).</summary>
    /// <param name="now">The simulation frame to measure from -- timers store absolute deadlines, so "remaining" depends on when you ask.</param>
    int? GetRemainingDurationFrames(int entityId, long now);

    /// <summary>This entity's current stack count for EffectType, or 0 if it isn't active.</summary>
    int GetStackCount(int entityId);

    /// <summary>What caused EffectType on this entity, or null if it isn't active or the effect records no source.</summary>
    Game.World.ActionSource? GetSource(int entityId);
}
