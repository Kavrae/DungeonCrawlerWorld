namespace Game.Effects;

/// <summary>What applying an effect to a target came to.</summary>
/// <remarks>
/// An action or item ignores it. Something that applies the same effects to the same target again
/// and again -- an aura's tick, a terrain contact's repeat -- reads it to tell a stay where something is
/// refused (an immune entity beside lava) from one where nothing is, so it reports a refusal once rather than
/// on every application, whether or not something else in the same effects landed beside it.
/// </remarks>
[Flags]
public enum EffectOutcome : byte
{
    /// <summary>Nothing changed and nothing stood in the way: the target has no health to damage, is already at full health, already holds every stack.</summary>
    NoEffect = 0,

    /// <summary>The target refused it, or part of it: an immunity.</summary>
    Refused = 1,

    /// <summary>Something landed.</summary>
    Applied = 2,
}

public static class EffectOutcomes
{
    /// <summary>The outcome of two applications together: whatever either came to, so a refusal beside something that landed is still a refusal.</summary>
    public static EffectOutcome Combine(EffectOutcome first, EffectOutcome second) => first | second;

    /// <summary>Whether anything in outcome was refused, whatever else landed beside it.</summary>
    public static bool WasRefused(this EffectOutcome outcome) => (outcome & EffectOutcome.Refused) != 0;
}
