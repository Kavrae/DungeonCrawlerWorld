using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Tags;
using Game.Modules.BodyPartEffects.Components;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.ProcessingTier.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Tags;
using Game.World;
using Engine.Math;

namespace Game.Modules.BodyPartEffects.Systems;

/// <summary>
/// Translates Complex-health body-part condition into ordinary StatModifierComponent grants, so
/// MovementSystem/DirectDamage stay exactly as ignorant of body parts as every other stat
/// consumer.
/// </summary>
/// <remarks>
/// Each due entity's own Leg/Foot parts compound multiplicatively (per-part 1x at 100% HP up to
/// 2x at 0% HP) into a single StatModifierTarget.MovementCooldownFrames debuff; Arm/Hand parts
/// average (per-part 1x down to 0x, so one destroyed hand costs its share of melee damage, never all
/// of it) into a StatModifierTarget.OutgoingDamage debuff scoped to
/// GameTags.DeliveryMelee via StatModifierComponent.ConditionTag (melee-only, unlike the movement debuff
/// above, which applies unconditionally). A non-disabled
/// Wing part suppresses the leg penalty (and the hard block below) entirely, checked before
/// either. Every Leg/Foot (or Arm/Hand) simultaneously disabled grants a hard-block marker
/// (MovementDisabledComponent/MeleeDisabledComponent) instead of just an extreme multiplier --
/// MovementSystem/ActionActivationSystem check those directly, the same way they already check
/// DeadComponent, so this stays the only place that reads BodyPartComponent for these effects.
/// </remarks>
public sealed class BodyPartEffectsSystem : ITieredSystem
{
    /// <summary>Per-part multiplier at 0% HP -- 1x at 100% HP, compounding multiplicatively across every Leg/Foot the entity owns.</summary>
    private const float MaxMovementCooldownMultiplierPerPart = 2f;

    private const float ModifierMagnitudeEpsilon = 0.001f;

    public byte StripeCount => (byte)GameFrameRate.FramesPerSecond;

    private readonly EntityBodyParts _bodyParts;
    private readonly PackedComponentPool<MovementDisabledComponent> _movementDisabled;
    private readonly PackedComponentPool<MeleeDisabledComponent> _meleeDisabled;
    private readonly MultiComponentPool<StatModifierComponent> _statModifiers;
    private readonly TieredEntityStripeSet _tieredStripeSet;

    public BodyPartEffectsSystem(
        EntityBodyParts bodyParts,
        PackedComponentPool<BodyPartStateComponent> bodyPartStates,
        PackedComponentPool<MovementDisabledComponent> movementDisabled,
        PackedComponentPool<MeleeDisabledComponent> meleeDisabled,
        DirectComponentPool<ProcessingTierComponent> processingTiers,
        ProcessingTierEvents processingTierEvents,
        MultiComponentPool<StatModifierComponent> statModifiers)
    {
        _bodyParts = bodyParts;
        _movementDisabled = movementDisabled;
        _meleeDisabled = meleeDisabled;
        _statModifiers = statModifiers;

        _tieredStripeSet = ProcessingTierWiring.CreateAndWire(StripeCount, bodyPartStates, processingTiers, processingTierEvents);
    }

    public void Update(EngineTime time, byte stripeIndex) => TieredSystemRunner.Run(this, time);

    public TieredEntityStripeSet Tiers => _tieredStripeSet;

    /// <summary>One tier's due entities. Takes framesPerVisit and ignores it: this system owns no countdown of its own -- see ITieredSystem.UpdateBucket.</summary>
    public void UpdateBucket(EngineTime time, ReadOnlySpan<int> entityIds, ushort framesPerVisit)
    {
        foreach (var entityId in entityIds)
        {
            StatModifierMath.GetSums(_statModifiers, entityId, StatModifierTarget.MaximumHealth, out var maximumHealthAdditive, out var maximumHealthMultiplicative);
            SyncLegPenalty(entityId, maximumHealthAdditive, maximumHealthMultiplicative);
            SyncArmPenalty(entityId, maximumHealthAdditive, maximumHealthMultiplicative);
        }
    }

    private void SyncLegPenalty(int entityId, float maximumHealthAdditive, float maximumHealthMultiplicative)
    {
        var hasFunctionalWing = false;
        var anyLegOrFoot = false;
        var allDisabled = true;
        var combinedMultiplier = 1f;

        foreach (var part in _bodyParts.Parts(entityId))
        {

            if (part.Type == BodyPartType.Wing && !part.IsDisabled)
            {
                hasFunctionalWing = true;
                break;
            }

            if (part.Type is not (BodyPartType.Leg or BodyPartType.Foot))
            {
                continue;
            }

            anyLegOrFoot = true;
            allDisabled &= part.IsDisabled;
            combinedMultiplier *= MaxMovementCooldownMultiplierPerPart - HealthFraction(part, maximumHealthAdditive, maximumHealthMultiplicative) * (MaxMovementCooldownMultiplierPerPart - 1f);
        }

        // A winged entity flies regardless of its own Leg/Foot condition -- checked before the
        // hard-block gate below, so both legs disabled still doesn't block a winged entity.
        if (!anyLegOrFoot || hasFunctionalWing)
        {
            _movementDisabled.Remove(entityId);
            RemoveModifier(entityId, StatModifierTarget.MovementCooldownFrames);
            return;
        }

        if (allDisabled)
        {
            if (!_movementDisabled.Has(entityId))
            {
                _movementDisabled.Add(entityId, default);
            }

            RemoveModifier(entityId, StatModifierTarget.MovementCooldownFrames);
            return;
        }

        _movementDisabled.Remove(entityId);
        SyncModifier(entityId, StatModifierTarget.MovementCooldownFrames, combinedMultiplier);
    }

    private void SyncArmPenalty(int entityId, float maximumHealthAdditive, float maximumHealthMultiplicative)
    {
        var armAndHandCount = 0;
        var allDisabled = true;
        var healthFractionSum = 0f;

        foreach (var part in _bodyParts.Parts(entityId))
        {

            if (part.Type is not (BodyPartType.Arm or BodyPartType.Hand))
            {
                continue;
            }

            armAndHandCount++;
            allDisabled &= part.IsDisabled;
            healthFractionSum += HealthFraction(part, maximumHealthAdditive, maximumHealthMultiplicative);
        }

        if (armAndHandCount == 0)
        {
            _meleeDisabled.Remove(entityId);
            RemoveModifier(entityId, StatModifierTarget.OutgoingDamage, GameTags.DeliveryMelee);
            return;
        }

        if (allDisabled)
        {
            if (!_meleeDisabled.Has(entityId))
            {
                _meleeDisabled.Add(entityId, default);
            }

            RemoveModifier(entityId, StatModifierTarget.OutgoingDamage, GameTags.DeliveryMelee);
            return;
        }

        _meleeDisabled.Remove(entityId);
        SyncModifier(entityId, StatModifierTarget.OutgoingDamage, healthFractionSum / armAndHandCount, GameTags.DeliveryMelee);
    }

    /// <summary>The part's current health over its maximum with the entity's MaximumHealth modifiers applied, clamped to [0, 1].</summary>
    private static float HealthFraction(in BodyPartView part, float maximumHealthAdditive, float maximumHealthMultiplicative)
    {
        var maximumHealth = StatModifierMath.CalculateTotal(part.BaseMaximumHealth, maximumHealthAdditive, maximumHealthMultiplicative);
        return maximumHealth > 0 ? MathUtility.Clamp(part.CurrentHealth / maximumHealth, 0f, 1f) : 0f;
    }

    /// <summary>Grants/updates/removes this system's own permanent multiplicative StatModifierComponent for target, so its effective value equals baseValue * combinedMultiplier (see StatModifierMath's own additive-then-multiplicative formula) -- StatModifierComponent's fields are get-only, so an actual change always means remove-then-re-add rather than an in-place magnitude edit.</summary>
    private void SyncModifier(int entityId, StatModifierTarget target, float combinedMultiplier, GameplayTag conditionTag = default)
    {
        var desiredMagnitude = combinedMultiplier - 1f;
        var existingDenseIndex = FindModifierDenseIndex(entityId, target, conditionTag, out var existingMagnitude);

        if (System.Math.Abs(desiredMagnitude) <= ModifierMagnitudeEpsilon)
        {
            if (existingDenseIndex != -1)
            {
                _statModifiers.RemoveByDenseIndex(existingDenseIndex);
            }

            return;
        }

        if (existingDenseIndex != -1)
        {
            if (System.Math.Abs(existingMagnitude - desiredMagnitude) <= ModifierMagnitudeEpsilon)
            {
                return;
            }

            _statModifiers.RemoveByDenseIndex(existingDenseIndex);
        }

        _statModifiers.Add(entityId, new StatModifierComponent(
            target, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff, canModify: false, desiredMagnitude, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin, conditionTag));
    }

    private void RemoveModifier(int entityId, StatModifierTarget target, GameplayTag conditionTag = default)
    {
        var denseIndex = FindModifierDenseIndex(entityId, target, conditionTag, out _);
        if (denseIndex != -1)
        {
            _statModifiers.RemoveByDenseIndex(denseIndex);
        }
    }

    /// <summary>
    /// Matches on (Target, ConditionTag) together, not Target alone -- MovementCooldownFrames is still
    /// unconditional and unique to this system, but OutgoingDamage is not: a player-granted melee
    /// buff can also target OutgoingDamage (with its own, different ConditionTag/no condition at
    /// all), and matching by Target alone would find/clobber that unrelated modifier instead of
    /// this system's own GameTags.DeliveryMelee-scoped grant.
    /// </summary>
    private int FindModifierDenseIndex(int entityId, StatModifierTarget target, GameplayTag conditionTag, out float magnitude)
    {
        for (var denseIndex = _statModifiers!.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = _statModifiers.GetNextDenseIndex(denseIndex))
        {
            ref readonly var modifier = ref _statModifiers.GetReadonlyByDenseIndex(denseIndex);
            if (modifier.Target == target && modifier.ConditionTag == conditionTag && modifier.Source.Kind == ActionSourceKind.Admin)
            {
                magnitude = modifier.Magnitude;
                return denseIndex;
            }
        }

        magnitude = 0f;
        return -1;
    }
}
