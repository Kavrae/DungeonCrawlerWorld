using Game.Modules.Immunity;
using Game.Modules.StatModifiers;

namespace Game.Effects;

/// <summary>Whether an effect helps or hurts whoever it lands on.</summary>
/// <remarks>In rising order of what decides for several effects together: any harmful one makes them harmful (EffectBearings.Combine).</remarks>
public enum EffectBearing : byte
{
    /// <summary>Neither.</summary>
    Neutral,

    Beneficial,

    Harmful,
}

/// <summary>The bearing of several effects together.</summary>
public static class EffectBearings
{
    /// <summary>Harmful if either is, otherwise Beneficial if either is.</summary>
    public static EffectBearing Combine(EffectBearing first, EffectBearing second) => first > second ? first : second;

    public static EffectBearing Of(StatModifierPolarity polarity) => polarity == StatModifierPolarity.Buff ? EffectBearing.Beneficial : EffectBearing.Harmful;

    /// <summary>The bearing of every entry of effects together.</summary>
    public static EffectBearing Of(IReadOnlyList<Effect> effects)
    {
        var bearing = EffectBearing.Neutral;
        for (var effectIndex = 0; effectIndex < effects.Count; effectIndex++)
        {
            var entries = effects[effectIndex].Entries;
            for (var entryIndex = 0; entryIndex < entries.Count; entryIndex++)
            {
                bearing = Combine(bearing, entries[entryIndex].Bearing);
            }
        }

        return bearing;
    }

    /// <summary>The bearing on the player of every entry of effects together (IEffectEntry.BearingOnPlayer): an entry that can't do anything to them counts for nothing.</summary>
    public static EffectBearing OnPlayer(IReadOnlyList<Effect> effects, int playerEntityId, in DamageImmunities immunities)
    {
        var bearing = EffectBearing.Neutral;
        for (var effectIndex = 0; effectIndex < effects.Count; effectIndex++)
        {
            var entries = effects[effectIndex].Entries;
            for (var entryIndex = 0; entryIndex < entries.Count; entryIndex++)
            {
                bearing = Combine(bearing, entries[entryIndex].BearingOnPlayer(playerEntityId, in immunities));
            }
        }

        return bearing;
    }
}
