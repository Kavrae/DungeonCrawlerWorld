using Engine.ECS.Components.Stores;
using Engine.Events;
using Engine.Math;
using Engine.Tags;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.World;

namespace Game.Modules.Health;

/// <summary>Complex-health counterpart to a healing potion/scroll's DirectHeal, and to a regen tick's own periodic self-heal.</summary>
/// <remarks>
/// BodyPartTargetMode.All (ApplyToAllParts): the total heal amount is computed exactly once
/// against the entity's overall modifier-effective max health (HealthQueries.TryGetEffectiveMaximum,
/// summed across every part), via the same HealthHeal.ComputeAmount the Simple path uses, then
/// split evenly across however many parts the entity owns -- not scaled independently per part by
/// that part's own max, the way this used to work. This matters for FlatAmount and for any
/// additive OutgoingHealing/IncomingHealing modifier: applying either independently to N parts
/// would multiply its effect by N, exactly the "unfairly multiplied by body part count" bug this
/// mode exists to avoid (mirrors ComplexHealthDamage.ApplyToAllParts' identical reasoning).
/// SingleTarget/LowestPercentage (ApplyToSinglePart): the same total lands entirely on one
/// selected part -- random, a specific BodyPartType with fallback, or the most-damaged part
/// (BodyPartSelection.PickLowestPercentage, excluding a part inside its regen lockout the same way
/// ComplexHealthRegenSystem's own tick does). A
/// SingleTarget pick needs MathUtility and throws without it, as HealthDamage.Apply does; it is
/// optional only because All and LowestPercentage never draw.
/// Both apply-to-part paths clear IsDisabled the instant a part's CurrentHealth ticks back above
/// 0, and never check the regen lockout -- that lockout only ever gates passive regen,
/// never an active heal. Each publishes one aggregate EntityHealedEvent for the whole heal (via
/// HealthHeal.PublishHealEvent, reusing HealthQueries.TryGetTotals for the entity's real summed
/// current/max) rather than one per part.
/// </remarks>
public static class ComplexHealthHeal
{
    public static void ApplyToAllParts(
        EntityBodyParts bodyParts,
        PackedComponentPool<SimpleHealthComponent> health,
        int entityId,
        float percentOfMaxHealth,
        float flatAmount,
        MultiComponentPool<StatModifierComponent> statModifiers,
        EventBus eventBus,
        IPlayerQuery playerQuery,
        int? sourceEntityId = null,
        GameplayTagSet activatorTags = default,
        string healType = "Heal",
        bool appliesHealingModifiers = true)
    {
        var partCount = bodyParts.Count(entityId);

        if (partCount == 0)
        {
            return;
        }

        var effectiveMaximumHealth = EffectiveMaximumFor(percentOfMaxHealth, bodyParts, health, statModifiers, entityId);
        var totalAmount = HealthHeal.ComputeAmount(statModifiers, sourceEntityId, entityId, activatorTags, percentOfMaxHealth, flatAmount, effectiveMaximumHealth, appliesHealingModifiers);
        var perPartAmount = totalAmount / partCount;

        for (var partId = 0; partId < partCount; partId++)
        {
            bodyParts.Heal(entityId, partId, perPartAmount, statModifiers);
        }

        PublishAggregateHealEvent(bodyParts, health, eventBus, playerQuery, entityId, sourceEntityId, totalAmount, healType, statModifiers);
    }

    public static void ApplyToSinglePart(
        EntityBodyParts bodyParts,
        PackedComponentPool<SimpleHealthComponent> health,
        int entityId,
        float percentOfMaxHealth,
        float flatAmount,
        MultiComponentPool<StatModifierComponent> statModifiers,
        int? sourceEntityId,
        GameplayTagSet activatorTags,
        BodyPartTargetRule? targetRule,
        BodyPartTargetMode targetMode,
        MathUtility? mathUtility,
        long now,
        EventBus eventBus,
        IPlayerQuery playerQuery,
        string healType = "Heal",
        bool appliesHealingModifiers = true)
    {
        var partId = ResolvePartId(bodyParts, entityId, statModifiers, targetRule, targetMode, mathUtility, now);
        if (partId == -1)
        {
            return;
        }

        var effectiveMaximumHealth = EffectiveMaximumFor(percentOfMaxHealth, bodyParts, health, statModifiers, entityId);
        var amount = HealthHeal.ComputeAmount(statModifiers, sourceEntityId, entityId, activatorTags, percentOfMaxHealth, flatAmount, effectiveMaximumHealth, appliesHealingModifiers);
        bodyParts.Heal(entityId, partId, amount, statModifiers);

        PublishAggregateHealEvent(bodyParts, health, eventBus, playerQuery, entityId, sourceEntityId, amount, healType, statModifiers);
    }

    private static int ResolvePartId(EntityBodyParts bodyParts, int entityId, MultiComponentPool<StatModifierComponent> statModifiers, BodyPartTargetRule? targetRule, BodyPartTargetMode targetMode, MathUtility? mathUtility, long now)
    {
        if (targetMode == BodyPartTargetMode.LowestPercentage)
        {
            return BodyPartSelection.PickLowestPercentage(bodyParts, entityId, now, statModifiers);
        }

        if (mathUtility is null)
        {
            throw new InvalidOperationException($"{nameof(ComplexHealthHeal)}.{nameof(ApplyToSinglePart)} requires {nameof(mathUtility)} to be set to pick a body part (entityId {entityId}).");
        }

        return targetRule is { } rule
            ? BodyPartSelection.PickByTypeWithFallback(bodyParts, entityId, rule, mathUtility)
            : BodyPartSelection.PickRandom(bodyParts, entityId, mathUtility);
    }

    /// <summary>The entity's modifier-effective maximum health for a heal that is a share of it; 0, without summing its parts, for a flat one.</summary>
    private static float EffectiveMaximumFor(float percentOfMaxHealth, EntityBodyParts bodyParts, PackedComponentPool<SimpleHealthComponent> health, MultiComponentPool<StatModifierComponent> statModifiers, int entityId) =>
        percentOfMaxHealth != 0f && HealthQueries.TryGetEffectiveMaximum(health, bodyParts, statModifiers, entityId, out var effectiveMaximumHealth) ? effectiveMaximumHealth : 0f;

    private static void PublishAggregateHealEvent(EntityBodyParts bodyParts, PackedComponentPool<SimpleHealthComponent> health, EventBus eventBus, IPlayerQuery playerQuery, int entityId, int? sourceEntityId, float amount, string healType, MultiComponentPool<StatModifierComponent> statModifiers)
    {
        if (!HealthHeal.IsPlayerInvolved(playerQuery, entityId, sourceEntityId))
        {
            return;
        }

        HealthQueries.TryGetTotals(health, bodyParts, statModifiers, entityId, out var totalCurrent, out var effectiveMaximumHealthForEvent);
        HealthHeal.PublishHealEvent(eventBus, playerQuery, entityId, sourceEntityId, amount, healType, totalCurrent, effectiveMaximumHealthForEvent);
    }
}
