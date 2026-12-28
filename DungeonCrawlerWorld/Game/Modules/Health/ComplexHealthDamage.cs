using Engine.ECS.Components.Stores;
using Engine.Events;
using Engine.Math;
using Game.Modules.Death.Components;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers.Components;
using Game.Resources;
using Game.World;

namespace Game.Modules.Health;

/// <summary>Complex-health counterpart to HealthDamage.Apply's Simple path -- damages one selected body part instead of a single shared pool (see ApplyToAllParts below for the "every part at once" counterpart).</summary>
/// <remarks>
/// Its only caller is HealthDamage.Apply, once it's confirmed entityId owns no
/// SimpleHealthComponent but does have a body plan, with the hit already reduced by the target's
/// IncomingDamage modifiers (HealthDamage.IncomingDamageOf, per portion, before a part is chosen). Mirrors the
/// Simple path's clamp against the effective MaximumHealth, scoped to the one part selected (BodyPartSelection.PickRandom/PickByTypeWithFallback/PickLowestPercentage,
/// depending on targetMode/targetRule), and disables that part (locking it out of passive regen
/// for 10 seconds from `now` -- see BodyPartStateComponent) the instant it lands at 0. EntityDiedEvent only fires off a
/// Vital part reaching 0 -- a Complex entity's summed total can still read well above 0 the
/// instant its last Vital part hits 0. EntityDamagedEvent's Current/MaximumHealth are still the
/// entity's real summed total (HealthQueries.TryGetTotals), not the single hit part, so the
/// HUD-facing event reports the same thing it would for a Simple entity.
/// </remarks>
public static class ComplexHealthDamage
{
    /// <returns>effectiveAmount, or 0 when entityId has no part to hit.</returns>
    public static float Apply(
        PackedComponentPool<SimpleHealthComponent> health,
        EntityBodyParts bodyParts,
        EventBus eventBus,
        int entityId,
        float effectiveAmount,
        ActionSource source,
        IPlayerQuery playerQuery,
        string damageType,
        MultiComponentPool<StatModifierComponent> statModifiers,
        MathUtility mathUtility,
        PackedComponentPool<DeadComponent> deadEntities,
        DamageLedger damageLedger,
        long now,
        BodyPartTargetRule? targetRule = null,
        BodyPartTargetMode targetMode = BodyPartTargetMode.SingleTarget)
    {
        var partId = targetMode == BodyPartTargetMode.LowestPercentage
            ? BodyPartSelection.PickLowestPercentage(bodyParts, entityId, now, statModifiers)
            : targetRule is { } rule
                ? BodyPartSelection.PickByTypeWithFallback(bodyParts, entityId, rule, mathUtility)
                : BodyPartSelection.PickRandom(bodyParts, entityId, mathUtility);
        if (partId == -1)
        {
            return 0;
        }

        var healthRemoved = BodyPartDamageEffects.ApplyToPart(bodyParts, entityId, partId, statModifiers, effectiveAmount, now, out var damagedPart);
        damageLedger.Record(entityId, source, healthRemoved, now);
        BodyPartDamageEffects.PublishDamageEvents(health, bodyParts, eventBus, entityId, in damagedPart, effectiveAmount, source, playerQuery, damageType, statModifiers, deadEntities);
        return effectiveAmount;
    }

    /// <summary>Lands one tick of an affliction held on one body part (BodyPartBurningSystem): the damage, the regen lockout, the ledger record, the events and the floating text of a hit on that part.</summary>
    /// <remarks>
    /// The lockout is refreshed on every tick, not only when the part lands at 0: a small part singed by a light burn
    /// would otherwise have no regen protection once the stacks run out, since BodyPartSelection.PickLowestPercentage's
    /// separate "is currently burning" exclusion stops applying the instant the last stack ticks off.
    /// </remarks>
    /// <param name="effectiveAmount">The tick's damage, with the target's immunities and IncomingDamage modifiers already applied.</param>
    public static void ApplyAfflictionTick(
        PackedComponentPool<SimpleHealthComponent> health,
        EntityBodyParts bodyParts,
        EventBus eventBus,
        int entityId,
        int partId,
        float effectiveAmount,
        ActionSource source,
        IPlayerQuery playerQuery,
        string damageType,
        MultiComponentPool<StatModifierComponent> statModifiers,
        PackedComponentPool<DeadComponent> deadEntities,
        DamageLedger damageLedger,
        FloatingTextFeed floatingTextFeed,
        long now)
    {
        var wasDead = deadEntities.Has(entityId);
        var healthRemoved = BodyPartDamageEffects.ApplyAfflictionTickToPart(bodyParts, entityId, partId, statModifiers, effectiveAmount, now, out var damagedPart);
        damageLedger.Record(entityId, source, healthRemoved, now);
        BodyPartDamageEffects.PublishDamageEvents(health, bodyParts, eventBus, entityId, in damagedPart, effectiveAmount, source, playerQuery, damageType, statModifiers, deadEntities);

        if (!wasDead)
        {
            HealthDamage.PublishDamageTaken(floatingTextFeed, entityId, effectiveAmount, ResourceLossCategory.StatusEffect);
        }
    }

    /// <summary>
    /// BodyPartTargetMode.All counterpart to Apply's single-part logic -- the hit, IncomingDamage
    /// already applied once to the whole of it (never per part), is split evenly across however many parts entityId owns. Computing it once
    /// up front (rather than re-deriving it per part) matters for any additive modifier, not just
    /// a flat damage component: applying an additive IncomingDamage reduction to each of N parts
    /// independently would multiply its effect by N, which is exactly the "unfairly multiplied by
    /// body part count" bug this mode exists to avoid. Publishes one aggregate
    /// EntityDamagedEvent/EntityDiedEvent pair for the whole hit (BodyPartDamageEffects.
    /// PublishAggregateDamageEvents) rather than one per part, so a fireball reads as a single hit
    /// on the HUD/combat log, not N separate small ones.
    /// </summary>
    /// <returns>effectiveAmount, or 0 when entityId has no parts.</returns>
    public static float ApplyToAllParts(
        PackedComponentPool<SimpleHealthComponent> health,
        EntityBodyParts bodyParts,
        EventBus eventBus,
        int entityId,
        float effectiveAmount,
        ActionSource source,
        IPlayerQuery playerQuery,
        string damageType,
        MultiComponentPool<StatModifierComponent> statModifiers,
        PackedComponentPool<DeadComponent> deadEntities,
        DamageLedger damageLedger,
        long now)
    {
        var partCount = bodyParts.Count(entityId);

        if (partCount == 0)
        {
            return 0;
        }

        var perPartAmount = effectiveAmount / partCount;

        var healthRemoved = 0f;
        for (var partId = 0; partId < partCount; partId++)
        {
            healthRemoved += BodyPartDamageEffects.ApplyToPart(bodyParts, entityId, partId, statModifiers, perPartAmount, now);
        }

        damageLedger.Record(entityId, source, healthRemoved, now);

        BodyPartDamageEffects.PublishAggregateDamageEvents(health, bodyParts, eventBus, entityId, effectiveAmount, source, playerQuery, damageType, statModifiers, deadEntities);
        return effectiveAmount;
    }
}
