using Engine.Tags;
using Game.Tags;

namespace Game.Modules.StatModifiers;

/// <summary>What a modifier's ConditionTag is matched against: the activation's tags and, for one portion of a hit, its damage type.</summary>
/// <remarks>
/// A condition under Damage is matched against DamageType alone, parent-aware (Damage.Physical matches a Slashing
/// portion), so a fire buff never reaches the lightning share of the same hit, and never matches an amount that isn't
/// damage (no DamageType). Any other condition is matched against ActivationTags (Delivery.Melee, Spell, Magic), so it
/// applies to every portion of the hit. An unconditional modifier always matches.
/// </remarks>
public readonly record struct ModifierConditionTags(GameplayTagSet ActivationTags, GameplayTag DamageType = default)
{
    public static implicit operator ModifierConditionTags(GameplayTagSet activationTags) => new(activationTags);

    public bool Matches(GameplayTag condition)
    {
        if (condition.IsNone)
        {
            return true;
        }

        return IsDamageCondition(condition)
            ? DamageType.IsSelfOrDescendantOf(condition)
            : ActivationTags.Has(condition);
    }

    /// <summary>Whether condition is matched against a portion's damage type rather than the activation's tags: a tag under Damage.</summary>
    public static bool IsDamageCondition(GameplayTag condition) => !condition.IsNone && condition.IsSelfOrDescendantOf(GameTags.Damage);

    /// <summary>Whether condition, not a damage condition (IsDamageCondition), holds for an activation tagged activationTags: unconditional, or one of its tags.</summary>
    public static bool MatchesActivation(GameplayTag condition, GameplayTagSet activationTags) => condition.IsNone || activationTags.Has(condition);
}
