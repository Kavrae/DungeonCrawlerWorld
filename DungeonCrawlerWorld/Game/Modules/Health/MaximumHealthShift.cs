using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Blueprints;
using Game.Modules.Death.Components;
using Game.Modules.Health.Components;
using Game.Modules.Race.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.World;

namespace Game.Modules.Health;

/// <summary>
/// Keeps current health in step with an entity's modifier-effective maximum: a MaximumHealth buff
/// heals by exactly what it added, and the same buff wearing off takes exactly that much back.
/// </summary>
/// <remarks>
/// <para>
/// The rule is that missing health is what survives a change of maximum. Gaining 50 maximum while
/// 30 short of it leaves you 30 short of the new one, and losing that maximum again leaves you 30
/// short of the old one -- so a buff cannot be cycled for free healing, and a buff applied while
/// hurt does not quietly top you up.
/// </para>
/// <para>
/// Neither direction is damage or healing: both write the health pools directly rather than going
/// through HealthDamage/HealthHeal, so no EntityDamagedEvent or EntityHealedEvent is published, no
/// IncomingDamage/IncomingHealing modifier scales the shift, and nothing attributes it to a killer.
/// A buff running out is bookkeeping, not a hit. For the same reason a decrease never takes a part
/// below 1: losing a buff is not a way to die or to have a limb disabled.
/// </para>
/// <para>
/// Capture, mutate, apply. <see cref="Capture"/> snapshots the entity's MaximumHealth sums, the
/// caller changes the modifiers, and <see cref="Apply"/> moves current health by however far each
/// maximum actually travelled. Two floats cover an entity's whole body part list because of how
/// the modifier formula composes -- see StatModifierMath.GetSums.
/// </para>
/// </remarks>
public static class MaximumHealthShift
{
    /// <summary>Snapshots the entity's MaximumHealth modifier state, to be handed to <see cref="Apply"/> once that state has changed.</summary>
    public static void Capture(ComponentManager componentManager, int entityId, out float additiveSum, out float multiplicativeSum) =>
        StatModifierMath.GetSums(StatModifiers(componentManager), entityId, StatModifierTarget.MaximumHealth, out additiveSum, out multiplicativeSum);

    /// <summary>Moves current health by the distance the effective maximum travelled since <see cref="Capture"/>.</summary>
    public static void Apply(ComponentManager componentManager, BlueprintRegistry creatures, int entityId, float additiveBefore, float multiplicativeBefore)
    {
        var statModifiers = StatModifiers(componentManager);
        StatModifierMath.GetSums(statModifiers, entityId, StatModifierTarget.MaximumHealth, out var additiveAfter, out var multiplicativeAfter);

        if (additiveBefore == additiveAfter && multiplicativeBefore == multiplicativeAfter)
        {
            return;
        }

        var health = componentManager.GetPackedPool<SimpleHealthComponent>();
        if (health.Has(entityId))
        {
            var storedMaximum = health.GetReadonly(entityId).BaseMaximumHealth;
            var shift = StatModifierMath.CalculateTotal(storedMaximum, additiveAfter, multiplicativeAfter)
                - StatModifierMath.CalculateTotal(storedMaximum, additiveBefore, multiplicativeBefore);

            health.TryUpdate(entityId, new ShiftedHealthUpdate(shift));
            return;
        }

        var bodyParts = BodyPartsOf(componentManager, creatures);

        foreach (var part in bodyParts.Parts(entityId))
        {
            var shift = StatModifierMath.CalculateTotal(part.BaseMaximumHealth, additiveAfter, multiplicativeAfter)
                - StatModifierMath.CalculateTotal(part.BaseMaximumHealth, additiveBefore, multiplicativeBefore);

            bodyParts.SetCurrentHealth(entityId, part.PartId, Shifted(part.CurrentHealth, shift));
        }
    }

    /// <summary>Grants a MaximumHealth modifier and moves current health with it, the one call a caller should use for this target.</summary>
    /// <remarks>StatModifierEffects.Apply on its own raises the cap and leaves current health where it was, which is what this exists to prevent. Every MaximumHealth grant, at blueprint build time or mid-game, goes through here.</remarks>
    public static void ApplyModifier(
        ComponentManager componentManager,
        BlueprintRegistry creatures,
        int entityId,
        StatModifierOperation operation,
        StatModifierPolarity polarity,
        bool canModify,
        float magnitude,
        uint expiresAtFrame,
        ActionSource source)
    {
        Capture(componentManager, entityId, out var additiveBefore, out var multiplicativeBefore);
        StatModifierEffects.Apply(componentManager, entityId, StatModifierTarget.MaximumHealth, operation, polarity, canModify, magnitude, expiresAtFrame, source);
        Apply(componentManager, creatures, entityId, additiveBefore, multiplicativeBefore);
    }

    /// <summary>Merges a source's base maximum into entityId's simple health -- added at full health when it has none -- and moves current health by as far as its modified maximum travelled. An entity with body parts is left as it is: it never holds both kinds of health.</summary>
    /// <remarks>
    /// For what originates health (a race without body parts, a class, an object's blueprint), whenever it is built: the
    /// bases merge by the pool's policy and the entity's MaximumHealth modifiers apply on top of the result, so a race
    /// merged onto a boss raises the base the boss's multiplier scales. Missing health is kept, as for any change of
    /// maximum. A corpse gains none.
    /// </remarks>
    public static void MergeBaseMaximum(ComponentManager componentManager, BlueprintRegistry creatures, int entityId, float baseMaximumHealth)
    {
        if (BodyPartsOf(componentManager, creatures).Has(entityId))
        {
            return;
        }

        var health = componentManager.GetPackedPool<SimpleHealthComponent>();
        Capture(componentManager, entityId, out var additiveSum, out var multiplicativeSum);
        var hadHealth = health.TryGetReadonly(entityId, out var before);

        componentManager.Merge(entityId, new SimpleHealthComponent(baseMaximumHealth, baseMaximumHealth));

        var baseAfter = health.GetReadonly(entityId).BaseMaximumHealth;
        var modifiedAfter = StatModifierMath.CalculateTotal(baseAfter, additiveSum, multiplicativeSum);
        if (componentManager.GetPackedPool<DeadComponent>().Has(entityId))
        {
            using var corpse = health.Write(entityId);
            corpse.Value.CurrentHealth = hadHealth ? System.Math.Min(before.CurrentHealth, modifiedAfter) : 0f;
            return;
        }

        var baseBefore = hadHealth ? before.BaseMaximumHealth : 0f;
        var modifiedBefore = hadHealth ? StatModifierMath.CalculateTotal(baseBefore, additiveSum, multiplicativeSum) : 0f;
        var modifiedTravel = modifiedAfter - modifiedBefore;
        var baseTravel = baseAfter - baseBefore;
        if (modifiedTravel != baseTravel)
        {
            health.TryUpdate(entityId, new ShiftedHealthUpdate(modifiedTravel - baseTravel));
        }
    }

    /// <summary>Makes entityId one of raceId's race as well, carrying the health it has onto its new body. Does nothing for a race it already is, or a third one.</summary>
    /// <remarks>
    /// The one way a race is granted, at build time or mid-game. A part the entity had keeps its missing health as its
    /// maximum changes; a disabled one stays disabled at 0. A part it gains starts at its full modified maximum. Simple
    /// health turns into the body parts of the first race that has any, each at the fraction of health the entity had, and
    /// a race without body parts grants simple health only to an entity that has none either. A corpse gains no health: its
    /// new parts are destroyed ones, and the parts it had are only ever lowered to a smaller maximum. An unhurt, unmodified
    /// entity holds no body part state and needs none written.
    /// </remarks>
    public static void GrantRace(ComponentManager componentManager, BlueprintRegistry creatures, int entityId, ushort raceId)
    {
        var hadRace = componentManager.GetPackedPool<RaceSlotsComponent>().TryGetReadonly(entityId, out var slotsBefore);
        if (hadRace && (slotsBefore.Has(raceId) || slotsBefore.Race2 != RaceSlotsComponent.Empty))
        {
            return;
        }

        var bodyParts = BodyPartsOf(componentManager, creatures);
        if (bodyParts.Has(entityId))
        {
            ExtendBody(componentManager, bodyParts, entityId, raceId);
            return;
        }

        componentManager.Merge(entityId, new RaceSlotsComponent(raceId));

        var race = creatures.Get(raceId).Race!;
        if (race.BodyParts.Length == 0)
        {
            if (race.SimpleMaximumHealth > 0)
            {
                MergeBaseMaximum(componentManager, creatures, entityId, race.SimpleMaximumHealth);
            }

            return;
        }

        var firstRaceSimpleMaximum = hadRace ? creatures.Get(slotsBefore.Race1).Race!.SimpleMaximumHealth : 0f;
        GiveFirstBody(componentManager, bodyParts, entityId, race, firstRaceSimpleMaximum);
    }

    /// <summary>Adds raceId to an entity that already has body parts, keeping what each of them is missing.</summary>
    private static void ExtendBody(ComponentManager componentManager, EntityBodyParts bodyParts, int entityId, ushort raceId)
    {
        Capture(componentManager, entityId, out var additiveSum, out var multiplicativeSum);
        var isDead = componentManager.GetPackedPool<DeadComponent>().Has(entityId);
        var isChanged = isDead
            || componentManager.GetPackedPool<BodyPartStateComponent>().Has(entityId)
            || additiveSum != 0f || multiplicativeSum != 0f;
        if (!isChanged)
        {
            componentManager.Merge(entityId, new RaceSlotsComponent(raceId));
            return;
        }

        Span<float> maximumBefore = stackalloc float[BodyPartStateComponent.MaximumParts];
        Span<float> currentBefore = stackalloc float[BodyPartStateComponent.MaximumParts];
        var countBefore = 0;
        foreach (var part in bodyParts.Parts(entityId))
        {
            maximumBefore[countBefore] = StatModifierMath.CalculateTotal(part.BaseMaximumHealth, additiveSum, multiplicativeSum);
            currentBefore[countBefore] = part.CurrentHealth;
            countBefore++;
        }

        componentManager.Merge(entityId, new RaceSlotsComponent(raceId));

        foreach (var part in bodyParts.Parts(entityId))
        {
            var maximum = StatModifierMath.CalculateTotal(part.BaseMaximumHealth, additiveSum, multiplicativeSum);
            if (part.PartId >= countBefore)
            {
                SetHealthOrDestroy(bodyParts, entityId, part.PartId, isDead ? 0f : maximum);
            }
            else if (!part.IsDisabled)
            {
                var current = currentBefore[part.PartId];
                bodyParts.SetCurrentHealth(entityId, part.PartId, isDead
                    ? System.Math.Min(current, maximum)
                    : Shifted(current, maximum - maximumBefore[part.PartId]));
            }
        }
    }

    /// <summary>Gives the entity, which has just become race, the health of its first body parts, turning any simple health into them.</summary>
    /// <remarks>
    /// The body plan already averages in the first race's simple maximum (BodyPlanMerge). Simple health that came from
    /// anything else -- a chest's, a Tank's baseline -- is known only here, so its share is the entity's own scale.
    /// </remarks>
    private static void GiveFirstBody(ComponentManager componentManager, EntityBodyParts bodyParts, int entityId, RaceFacet race, float firstRaceSimpleMaximum)
    {
        Capture(componentManager, entityId, out var additiveSum, out var multiplicativeSum);
        var fraction = componentManager.GetPackedPool<DeadComponent>().Has(entityId) ? 0f : 1f;

        var simpleHealth = componentManager.GetPackedPool<SimpleHealthComponent>();
        if (simpleHealth.TryGetReadonly(entityId, out var simple))
        {
            var simpleMaximum = StatModifierMath.CalculateTotal(simple.BaseMaximumHealth, additiveSum, multiplicativeSum);
            fraction *= simpleMaximum <= 0f ? 0f : System.Math.Clamp(simple.CurrentHealth / simpleMaximum, 0f, 1f);
            simpleHealth.Remove(entityId);

            if (simple.BaseMaximumHealth != firstRaceSimpleMaximum
                && bodyParts.TryGetCurrentAndBaseMaximumTotals(entityId, out _, out var planTotal) && planTotal > 0f)
            {
                var raceTotal = 0f;
                foreach (var part in race.BodyParts)
                {
                    raceTotal += part.BaseMaximumHealth;
                }

                bodyParts.SetMaximumHealthScale(entityId, (raceTotal + simple.BaseMaximumHealth) / 2f / planTotal);
            }
        }

        if (fraction == 1f && additiveSum == 0f && multiplicativeSum == 0f && !componentManager.GetPackedPool<BodyPartStateComponent>().Has(entityId))
        {
            return;
        }

        foreach (var part in bodyParts.Parts(entityId))
        {
            SetHealthOrDestroy(bodyParts, entityId, part.PartId, fraction * StatModifierMath.CalculateTotal(part.BaseMaximumHealth, additiveSum, multiplicativeSum));
        }
    }

    private static void SetHealthOrDestroy(EntityBodyParts bodyParts, int entityId, int partId, float currentHealth)
    {
        if (currentHealth > 0f)
        {
            bodyParts.SetCurrentHealth(entityId, partId, currentHealth);
        }
        else
        {
            bodyParts.Destroy(entityId, partId);
        }
    }

    /// <summary>A decrease stops at 1 rather than disabling a part or killing outright -- see this class's own remarks.</summary>
    private static float Shifted(float current, float shift) =>
        shift >= 0f ? current + shift : System.Math.Max(1f, current + shift);

    private static EntityBodyParts BodyPartsOf(ComponentManager componentManager, BlueprintRegistry creatures) =>
        EntityBodyParts.For(componentManager, creatures);

    private static MultiComponentPool<StatModifierComponent> StatModifiers(ComponentManager componentManager) =>
        componentManager.GetMultiPool<StatModifierComponent>();

    private readonly struct ShiftedHealthUpdate(float shift) : IComponentUpdater<SimpleHealthComponent>
    {
        public void Update(ref SimpleHealthComponent health) => health.CurrentHealth = Shifted(health.CurrentHealth, shift);
    }
}
