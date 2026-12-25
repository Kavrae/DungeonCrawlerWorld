using Engine.Tags;
using Game.Modules.AbilityScores;
using Game.Modules.Health;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Resources;

namespace Game.Effects.Entries;

/// <summary>
/// Deals one hit of damage, made of typed portions (DamagePortion) -- shared by actions and consumables alike (a
/// thrown explosive deals damage the same way a spell does; nothing here is action-specific). Each portion's
/// MinFlatDamage/MaxFlatDamage is always rolled -- a per-race/per-instance fixed number (e.g. Goblin's Punch) is
/// expressed by granting an ActionInstanceComponent.Override whose portion sets MinFlatDamage == MaxFlatDamage (see
/// ActionOverrideEffects.OverrideFlatDamage), not a side channel on the context. A portion's PercentageDamage (if set) adds a further percentage of the target's
/// own modifier-effective max health on top (HealthQueries.TryGetEffectiveMaximum), converted to
/// a flat number and added before anything else runs -- an execute-style effect ("+10% of target's
/// max health") doesn't need any special-casing further down the chain. Order of operations,
/// itself an application of the "composition order is meaningful" rule one level down:
/// 1. Base, per portion: its MinFlatDamage..MaxFlatDamage roll x Magnitude + PercentageDamage x the target's effective max health.
/// 2. The caster's ability-score tag bonus (AbilityScoreTagBonus), added once to the whole hit and shared back out by
///    each portion's share of the flat rolls (all of it to the first portion when none has one), so splitting a hit never
///    adds or loses bonus (SharedBonus); a percentage of maximum health takes no share, so the preview, which can't know
///    the target's health, splits it exactly as a hit does.
/// 3. Per portion, the caster's OutgoingDamage stat modifiers, every portion in one walk of them (StatModifierMath.GetEffectiveValues): a modifier conditioned on a Damage type counts for the
///    portion of that type, any other condition when the activation carries it (context.ActivatorTags) -- how
///    BodyPartEffectsSystem's Arm/Hand penalty on GameTags.DeliveryMelee works (ModifierConditionTags).
/// 4. One crit roll for the whole hit; on success every portion is multiplied by CritMultiplier -- crit is the last
///    multiplier applied, matching Diablo/PoE's dominant convention (a crit amplifies the fully-modified number, not
///    a pre-buff base).
/// The portions then go to HealthDamage.Apply, which reduces each by the target's own modifiers and lands their sum
/// as one hit.
/// The portions' types are tags of the definition holding the hit (ImpliedTags).
/// A hit whose every damaging portion the target's immunities stop is Refused, reported only when
/// context.AnnouncesRefusal is set; a hit with any portion the target isn't immune to is Applied.
/// The flat roll is multiplied by context.Magnitude (an aura's power at the target; 1 otherwise).
/// BodyPart says which part it lands on; Unspecified leaves it to BodyPartTargetMode (one part at
/// random, or every part).
/// Steps 2 to 4 read the source entity, so with none (context.SourceEntityId null: terrain, an
/// aura) they are skipped: the damage is the base amount, never a crit.
/// DoT damage (Poison/Burning) never goes through this entry at all -- PoisonSystem/BurningSystem
/// call HealthDamage.Apply directly on their own tick timers, so DoT damage deliberately never
/// rolls variance or crit.
/// </summary>
public sealed record DirectDamage(
    IReadOnlyList<DamagePortion> Portions,
    BodyPartTargeting BodyPart = default,
    BodyPartTargetMode BodyPartTargetMode = BodyPartTargetMode.SingleTarget) : IEffectEntry
{
    public EffectBearing Bearing => EffectBearing.Harmful;

    /// <remarks>Neutral when the player is immune to every portion's damage type.</remarks>
    public EffectBearing BearingOnPlayer(int playerEntityId, in DamageImmunities immunities)
    {
        for (var index = 0; index < _portions.Count; index++)
        {
            if (!immunities.IsImmuneTo(playerEntityId, _portions[index].Type))
            {
                return Bearing;
            }
        }

        return EffectBearing.Neutral;
    }

    /// <remarks>Incoming is applied at HealthDamage, the chokepoint damage over time shares.</remarks>
    private static readonly (StatModifierTarget, StatModifierTarget)[] Modifiers = [(StatModifierTarget.OutgoingDamage, StatModifierTarget.IncomingDamage)];

    /// <summary>The most portions a hit works out on the stack; more is a list of its own.</summary>
    private const int MaximumStackPortions = 16;

    private readonly IReadOnlyList<DamagePortion> _portions = DamagePortions.Checked(Portions);

    /// <summary>A hit of one type: MinFlatDamage..MaxFlatDamage plus PercentageDamage of the target's maximum health.</summary>
    public DirectDamage(GameplayTag type, short minFlatDamage, short maxFlatDamage, float percentageDamage = 0f, BodyPartTargeting bodyPart = default, BodyPartTargetMode bodyPartTargetMode = BodyPartTargetMode.SingleTarget)
        : this([new DamagePortion(type, minFlatDamage, maxFlatDamage, percentageDamage)], bodyPart, bodyPartTargetMode)
    {
    }

    /// <summary>Each damage type's share of the hit, in order: at least one, each type named once (DamagePortions).</summary>
    public IReadOnlyList<DamagePortion> Portions
    {
        get => _portions;
        init => _portions = DamagePortions.Checked(value);
    }

    public IReadOnlyList<(StatModifierTarget Outgoing, StatModifierTarget Incoming)> AmountModifiers => Modifiers;

    /// <summary>Each portion's type: a definition holding the hit is tagged with the damage it deals.</summary>
    public IEnumerable<GameplayTag> ImpliedTags => _portions.Select(portion => portion.Type);

    public IEnumerable<GameplayTag> ReferencedDamageTypes => _portions.Select(portion => portion.Type);

    /// <summary>Each portion's lowest and highest roll, and its percentage of the target's maximum health, as they would land before the target's own modifiers and a critical hit, keyed by portion.</summary>
    /// <remarks>The ability-score bonus is shared by the portions' flat amounts, as Apply shares it; all of it goes to the first portion when no portion has a flat amount.</remarks>
    public void PreviewAmounts(in EffectContext context, EffectAmountPreview preview)
    {
        PreviewFlat(in context, preview, EffectAmount.DamageMinimum, maximum: false);
        PreviewFlat(in context, preview, EffectAmount.DamageMaximum, maximum: true);

        for (var index = 0; index < _portions.Count; index++)
        {
            var portion = _portions[index];
            if (portion.PercentageDamage > 0)
            {
                preview.Begin(EffectAmount.DamagePercentOfMaximumHealth, portion.PercentageDamage, portion: index);
                var scaledPercentage = EffectModifiers.ScaleOutgoing(in context, portion.PercentageDamage, StatModifierTarget.OutgoingDamage, portion.Type);
                preview.EndFraction(scaledPercentage, EffectModifiers.ScaleOutgoing(context with { AmountPreview = null }, 0f, StatModifierTarget.OutgoingDamage, portion.Type));
            }
        }
    }

    private void PreviewFlat(in EffectContext context, EffectAmountPreview preview, EffectAmount amount, bool maximum)
    {
        var totalBase = 0f;
        foreach (var portion in _portions)
        {
            totalBase += FlatOf(portion, maximum) * context.Magnitude;
        }

        List<ValueContribution>? bonusContributions = context.SourceEntityId is null ? null : [];
        float bonus = context.SourceEntityId is { } sourceEntityId
            ? AbilityScoreTagBonus.Compute(sourceEntityId, context.ActivatorTags, context.Services.AbilityScores, bonusContributions)
            : 0f;

        var bonusShared = 0f;
        for (var index = 0; index < _portions.Count; index++)
        {
            var portion = _portions[index];
            var flat = FlatOf(portion, maximum);
            var portionBase = flat * context.Magnitude;
            var share = SharedBonus(bonus, portionBase, totalBase, index, _portions.Count, ref bonusShared);

            preview.Begin(amount, flat, context.Magnitude, portion: index);
            if (bonusContributions is not null && bonus > 0 && share > 0)
            {
                foreach (var contribution in bonusContributions)
                {
                    preview.Add(contribution with { Amount = contribution.Amount * share / bonus });
                }
            }

            preview.End(EffectModifiers.ScaleOutgoing(in context, portionBase + share, StatModifierTarget.OutgoingDamage, portion.Type));
        }
    }

    private static float FlatOf(DamagePortion portion, bool maximum) => (ushort)(maximum ? portion.MaxFlatDamage : portion.MinFlatDamage);

    /// <summary>The part of bonus the portion at index takes, by its flat base's share of every portion's: the last takes what the others left, so the shares add up to exactly bonus, and with no flat base anywhere the first takes it all.</summary>
    private static float SharedBonus(float bonus, float flatBase, float totalFlatBase, int index, int portionCount, ref float bonusShared)
    {
        var share = index == portionCount - 1 ? bonus - bonusShared
            : totalFlatBase > 0 ? bonus * (flatBase / totalFlatBase)
            : index == 0 ? bonus : 0f;
        bonusShared += share;
        return share;
    }

    public bool Equals(DirectDamage? other) =>
        other is not null && BodyPart == other.BodyPart && BodyPartTargetMode == other.BodyPartTargetMode && _portions.SequenceEqual(other._portions);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(BodyPart);
        hash.Add(BodyPartTargetMode);
        foreach (var portion in _portions)
        {
            hash.Add(portion);
        }

        return hash.ToHashCode();
    }

    public EffectOutcome Apply(in EffectContext context)
    {
        Span<DamagePortionAmount> amounts = _portions.Count <= MaximumStackPortions
            ? stackalloc DamagePortionAmount[_portions.Count]
            : new DamagePortionAmount[_portions.Count];
        Span<float> flatBases = _portions.Count <= MaximumStackPortions
            ? stackalloc float[_portions.Count]
            : new float[_portions.Count];

        var baseDamage = 0f;
        var totalFlatBase = 0f;
        var hasEffectiveMaxHealth = false;
        var effectiveMaxHealth = 0f;
        for (var index = 0; index < _portions.Count; index++)
        {
            var portion = _portions[index];
            var flatRoll = portion.MinFlatDamage == portion.MaxFlatDamage ? portion.MinFlatDamage : context.Services.MathUtility.Next(portion.MinFlatDamage, portion.MaxFlatDamage + 1);
            var portionBase = (ushort)flatRoll * context.Magnitude;
            flatBases[index] = portionBase;
            totalFlatBase += portionBase;

            if (portion.PercentageDamage > 0)
            {
                hasEffectiveMaxHealth = hasEffectiveMaxHealth || HealthQueries.TryGetEffectiveMaximum(context.Services.Health, context.Services.BodyParts, context.Services.StatModifiers, context.TargetEntityId, out effectiveMaxHealth);
                if (hasEffectiveMaxHealth)
                {
                    portionBase += portion.PercentageDamage * effectiveMaxHealth;
                }
            }

            amounts[index] = new DamagePortionAmount(portion.Type, portionBase);
            baseDamage += portionBase;
        }

        if (baseDamage <= 0)
        {
            return EffectOutcome.NoEffect;
        }

        var isCritical = false;

        if (context.SourceEntityId is { } sourceEntityId)
        {
            var statModifiers = context.Services.StatModifiers;
            float bonus = AbilityScoreTagBonus.Compute(sourceEntityId, context.ActivatorTags, context.Services.AbilityScores);
            var bonusShared = 0f;
            Span<GameplayTag> types = amounts.Length <= MaximumStackPortions ? stackalloc GameplayTag[amounts.Length] : new GameplayTag[amounts.Length];
            Span<float> outgoing = amounts.Length <= MaximumStackPortions ? stackalloc float[amounts.Length] : new float[amounts.Length];
            for (var index = 0; index < amounts.Length; index++)
            {
                types[index] = amounts[index].Type;
                outgoing[index] = amounts[index].Amount + SharedBonus(bonus, flatBases[index], totalFlatBase, index, amounts.Length, ref bonusShared);
            }

            StatModifierMath.GetEffectiveValues(statModifiers, sourceEntityId, StatModifierTarget.OutgoingDamage, context.ActivatorTags, types, outgoing);

            var (critChanceSums, critMultiplierSums) = StatModifierMath.GetSums(statModifiers, sourceEntityId, StatModifierTarget.CritChance, StatModifierTarget.CritMultiplier);
            isCritical = context.Services.MathUtility.NextDouble() < StatModifierMath.CalculateTotal(CritMath.BaseCritChance, critChanceSums.Additive, critChanceSums.Multiplicative);
            var critMultiplier = isCritical ? StatModifierMath.CalculateTotal(CritMath.BaseCritMultiplier, critMultiplierSums.Additive, critMultiplierSums.Multiplicative) : 1f;
            for (var index = 0; index < amounts.Length; index++)
            {
                amounts[index] = amounts[index] with { Amount = outgoing[index] * critMultiplier };
            }
        }

        var targetRule = BodyPart.ResolveRule(in context);
        var landed = HealthDamage.Apply(context.Services.Health, context.Services.EventBus, context.TargetEntityId, amounts, context.Source, context.Services.PlayerQuery, context.ActivatorName, context.Now, context.Services.StatModifiers, context.Services.DamageImmunities, context.Services.BodyParts, context.Services.MathUtility, context.Services.DeadEntities, context.Services.DamageLedger, context.Services.FloatingTextFeed, ResourceLossCategory.Direct, targetRule, context.ActivatorTags, BodyPartTargetMode, isCritical, context.AnnouncesRefusal);
        return landed ? EffectOutcome.Applied : EffectOutcome.Refused;
    }
}
