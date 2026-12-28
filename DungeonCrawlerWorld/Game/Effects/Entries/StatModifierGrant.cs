using Engine.ECS.Systems;
using Engine.Tags;
using Game.Modules.AbilityScores;
using Game.Modules.Health;
using Game.Modules.Immunity;
using Game.Modules.NpcBehavior;
using Game.Modules.StatModifiers;

namespace Game.Effects.Entries;

/// <summary>
/// Grants one StatModifierComponent to context.TargetEntityId -- always the resolved target, no
/// separate Source/Target choice: a caller that wants to buff itself (e.g. a self-targeted
/// action) does so via a Self-shaped TargetingSpec, which already resolves TargetEntityId to the
/// caster, the same way every other effect entry reads "who this lands on" (see AuraSourceGrant's
/// own doc comment for the identical reasoning).
/// DurationFrames is scaled by context.DurationScaleMultiplier (a spell's use, cast or read from a
/// scroll, sets this off the caster's Intelligence -- see SpellScalingEffects; every other use leaves
/// it at the default 1.0, a no-op) -- guarded so a permanent (null) duration is never multiplied
/// into a meaningless number. Then, still guarded the same way, scaled through StatModifierMath
/// against the caster's own Outgoing{Buff,Debuff}Duration (context.SourceEntityId) and then the
/// target's own Incoming{Buff,Debuff}Duration (context.TargetEntityId) -- Polarity picks which of
/// the two pairs applies, both tag-conditional via context.ActivatorTags, exactly like
/// DirectDamage's own OutgoingDamage step. The scaled result becomes an absolute deadline from
/// context.Now. A second grant of the same modifier from the same definition (context.GrantorId) never adds to
/// the first: it renews it, or replaces it when stronger (StatModifierEffects.ApplyOrRefresh), so a buff an entity keeps
/// being given (terrain it stands on, an aura it stands in, a potion drunk twice) is held once. Magnitude
/// is the modifier's own and is never scaled by context.Magnitude.
/// What is worked out from the modified stat moves with every grant, a renewal and a stronger one replacing a weaker
/// included: current health with MaximumHealth (MaximumHealthShift), an ability score's stored total with the score.
/// FixedDuration uses DurationFrames as written, scaled by nothing: a grant that holds only by being applied again (an
/// aura's tick) must never be shortened below its interval, or the modifier would lapse between applications.
/// </summary>
public sealed record StatModifierGrant(
    StatModifierTarget Target,
    StatModifierOperation Operation,
    StatModifierPolarity Polarity,
    bool CanModify,
    float Magnitude,
    ushort? DurationFrames,
    GameplayTag ConditionTag = default,
    bool FixedDuration = false) : IEffectEntry
{
    public StatModifierDurationKind DurationKind =>
        DurationFrames is null ? StatModifierDurationKind.Permanent : FixedDuration ? StatModifierDurationKind.NumberOfFramesNeverScaled : StatModifierDurationKind.NumberOfFrames;

    public EffectBearing Bearing => EffectBearings.Of(Polarity);

    /// <remarks>Neutral for a modifier of an NPC drive: nothing decides for the player.</remarks>
    public EffectBearing BearingOnPlayer(int playerEntityId, in DamageImmunities immunities) =>
        NpcDrives.IsRuntimeTarget(Target) ? EffectBearing.Neutral : Bearing;

    /// <remarks>The duration of a timed modifier, by polarity, unless FixedDuration. The magnitude is not scaled.</remarks>
    public IReadOnlyList<(StatModifierTarget Outgoing, StatModifierTarget Incoming)> AmountModifiers =>
        DurationFrames is null || FixedDuration ? [] : EffectDurations.ModifiersFor(Polarity);

    public IEnumerable<GameplayTag> ReferencedTags => ConditionTag.IsNone ? [] : [ConditionTag];

    public bool GrantsUntilRevoked => DurationFrames is null;

    /// <summary>The duration, unless it is fixed: the modifier's own magnitude is never scaled.</summary>
    public void PreviewAmounts(in EffectContext context, EffectAmountPreview preview)
    {
        if (DurationFrames is { } durationFrames && !FixedDuration)
        {
            preview.Begin(EffectAmount.Duration, durationFrames);
            preview.End(EffectDurations.Scale(in context, durationFrames, Polarity) ?? 0);
        }
    }

    public EffectOutcome Apply(in EffectContext context)
    {
        var durationFrames = FixedDuration ? DurationFrames : EffectDurations.Scale(in context, DurationFrames, Polarity);
        var expiresAtFrame = durationFrames is { } frames ? FrameDeadline.After(context.Now, frames) : FrameDeadline.Never;

        if (Target == StatModifierTarget.MaximumHealth)
        {
            MaximumHealthShift.Capture(context.Services.ComponentManager, context.TargetEntityId, out var additiveBefore, out var multiplicativeBefore);
            AddModifier(in context, expiresAtFrame);
            MaximumHealthShift.Apply(context.Services.ComponentManager, context.Services.Definitions, context.TargetEntityId, additiveBefore, multiplicativeBefore);
            return EffectOutcome.Applied;
        }

        AddModifier(in context, expiresAtFrame);
        AbilityScoreEffects.RecomputeIfAbilityScore(context.Services.ComponentManager, context.TargetEntityId, Target);
        return EffectOutcome.Applied;
    }

    private void AddModifier(in EffectContext context, uint expiresAtFrame) =>
        StatModifierEffects.ApplyOrRefresh(context.Services.StatModifiers, context.TargetEntityId, Target, Operation, Polarity, CanModify, Magnitude,
            expiresAtFrame, context.Source, context.GrantorId, ConditionTag);
}
