using Game.Modules.AbilityScores;
using Game.Modules.StatModifiers;
using Game.Modules.Health;
using Game.Resources;

namespace Game.Effects.Entries;

/// <summary>
/// Heals the target -- shared by actions/spells and consumables alike, mirroring DirectDamage's
/// own shape and order of operations:
/// 1. Base amount: FlatAmount + PercentOfMaxHealth * the target's own modifier-effective max
///    health (HealthQueries.TryGetEffectiveMaximum); no-op if &lt;= 0.
/// 2. Add the caster's ability-score tag bonus (AbilityScoreTagBonus -- e.g. a GameTags.StatsAbilityScoreWisdom-tagged
///    heal spell would add the caster's own Wisdom total). No built-in heal is tagged with an
///    ability score today, so this is currently always a 0 bonus -- kept for the same future
///    symmetry DirectDamage already has, not because anything uses it yet.
/// 3. HealthHeal.Apply/HealthHeal.ComputeAmount own the rest of the chain -- OutgoingHealing
///    (context.SourceEntityId's own modifiers) then IncomingHealing (context.TargetEntityId's own
///    modifiers), both tag-conditional via context.ActivatorTags (StatModifierComponent.ConditionTag)
///    the same way DirectDamage's OutgoingDamage/HealthDamage's IncomingDamage already are. Kept
///    there rather than inlined here (unlike OutgoingDamage, which DirectDamage applies itself) so
///    SimpleHealthRegenSystem/ComplexHealthRegenSystem's own self-heal tick -- which never goes
///    through DirectHeal at all -- still gets the identical modifier chain.
/// The already-ability-score-adjusted total is passed to HealthHeal.Apply as a flat amount
/// (percentOfMaxHealth: 0) rather than re-passing PercentOfMaxHealth down -- this keeps
/// BodyPartTargetMode.All's "compute the total once, then split evenly" behavior correct: the
/// percent is still resolved against the same overall effective max exactly once, before any
/// per-part split happens.
/// BodyPartTargetMode defaults to All (every body part heals, the total split evenly across them --
/// see ComplexHealthHeal's own doc comment for why) so every existing potion/scroll keeps its
/// "heals everyone" behavior unless it opts into SingleTarget/LowestPercentage.
/// FlatAmount is multiplied by context.Magnitude (an aura's power at the target; 1 otherwise).
/// A target with nothing to restore is left alone and reported as NoEffect -- HealthHeal.Apply's own
/// answer, so the check is made once.
/// </summary>
public sealed record DirectHeal(
    float PercentOfMaxHealth,
    float FlatAmount = 0f,
    BodyPartTargeting BodyPart = default,
    BodyPartTargetMode BodyPartTargetMode = BodyPartTargetMode.All) : IEffectEntry
{
    public EffectBearing Bearing => EffectBearing.Beneficial;

    /// <remarks>Both are applied at HealthHeal, the chokepoint regeneration shares.</remarks>
    private static readonly (StatModifierTarget, StatModifierTarget)[] Modifiers = [(StatModifierTarget.OutgoingHealing, StatModifierTarget.IncomingHealing)];

    public IReadOnlyList<(StatModifierTarget Outgoing, StatModifierTarget Incoming)> AmountModifiers => Modifiers;

    /// <summary>The flat heal, with the source's ability-score bonus and healing modifiers, and the percentage of the target's maximum health, with those modifiers' multipliers.</summary>
    public void PreviewAmounts(in EffectContext context, EffectAmountPreview preview)
    {
        var statModifiers = context.Services.StatModifiers;

        preview.Begin(EffectAmount.HealFlat, FlatAmount, context.Magnitude);
        var flat = FlatAmount * context.Magnitude;
        if (context.SourceEntityId is { } sourceEntityId)
        {
            flat += AbilityScoreTagBonus.Compute(sourceEntityId, context.ActivatorTags, context.Services.AbilityScores, preview.Contributions);
        }

        preview.End(HealthHeal.ScaleByHealingModifiers(statModifiers, context.SourceEntityId, context.TargetEntityId, context.ActivatorTags, flat, preview.Contributions));

        if (PercentOfMaxHealth > 0)
        {
            preview.Begin(EffectAmount.HealPercentOfMaximumHealth, PercentOfMaxHealth);
            var scaledPercentage = HealthHeal.ScaleByHealingModifiers(statModifiers, context.SourceEntityId, context.TargetEntityId, context.ActivatorTags, PercentOfMaxHealth, preview.Contributions);
            preview.EndFraction(scaledPercentage, HealthHeal.ScaleByHealingModifiers(statModifiers, context.SourceEntityId, context.TargetEntityId, context.ActivatorTags, 0f));
        }
    }

    public EffectOutcome Apply(in EffectContext context)
    {
        var percentageBaseHeal = 0f;
        if (PercentOfMaxHealth > 0 && HealthQueries.TryGetEffectiveMaximum(context.Services.Health, context.Services.BodyParts, context.Services.StatModifiers, context.TargetEntityId, out var effectiveMaxHealth))
        {
            percentageBaseHeal = PercentOfMaxHealth * effectiveMaxHealth;
        }

        var baseHeal = FlatAmount * context.Magnitude + percentageBaseHeal;
        if (baseHeal <= 0)
        {
            return EffectOutcome.NoEffect;
        }

        var healWithAbilityScoreScaling = context.SourceEntityId is { } sourceEntityId
            ? baseHeal + AbilityScoreTagBonus.Compute(sourceEntityId, context.ActivatorTags, context.Services.AbilityScores)
            : baseHeal;

        var targetRule = BodyPart.ResolveRule(in context);
        var healed = HealthHeal.Apply(context.Services.Health, context.TargetEntityId, percentOfMaxHealth: 0f, context.Now, context.Services.StatModifiers, context.Services.BodyParts, context.Services.DeadEntities, flatAmount: healWithAbilityScoreScaling, sourceEntityId: context.SourceEntityId, activatorTags: context.ActivatorTags, targetMode: BodyPartTargetMode, targetRule: targetRule, mathUtility: context.Services.MathUtility, eventBus: context.Services.EventBus, playerQuery: context.Services.PlayerQuery, floatingTextFeed: context.Services.FloatingTextFeed, healCategory: ResourceGainCategory.Direct, healType: context.ActivatorName);
        return healed ? EffectOutcome.Applied : EffectOutcome.NoEffect;
    }
}
