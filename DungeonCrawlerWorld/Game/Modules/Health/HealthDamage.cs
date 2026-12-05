using Engine.ECS.Components.Stores;
using Engine.Events;
using Engine.Math;
using Engine.Tags;
using Game.Modules.Death.Components;
using Game.Modules.Health.Components;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Resources;
using Game.World;
using Microsoft.Xna.Framework;

namespace Game.Modules.Health;

/// <summary>Simple/Complex dispatching facade for dealing damage -- the one shared chokepoint every non-Effect damage caller (TerrainContactSystem, PoisonSystem/BurningSystem's DoT ticks) as well as Effect's own DirectDamage lean on.</summary>
/// <remarks>
/// Dispatches on which pool actually has entityId: SimpleHealthComponent runs the original
/// single-pool logic unchanged; a BodyPartComponent-owning entity with no SimpleHealthComponent
/// delegates to ComplexHealthDamage.Apply, which requires mathUtility -- a caller that reaches a
/// Complex entity without ever wiring mathUtility is a real construction bug, not a state worth
/// degrading gracefully from (mirrors MovementModule.Configure's own still-null-dependency
/// throw). Neither pool having entityId is today's existing no-op -- an "immortal" entity a
/// status effect still applied to.
///
/// `now` is the simulation frame this damage lands on. Only the Complex path uses it -- disabling a
/// body part locks it out of passive regen until a deadline measured from it (see
/// BodyPartComponent.RegenLockedUntilFrame) -- but it is required rather than optional so no caller
/// can silently pass "frame 0" and give a part a lockout that expired before it started.
///
/// A hit arrives as its typed portions (DamagePortionAmount), everything on the source's side already
/// applied. Each portion is taken on its own (IncomingDamageOf): a portion whose type one of the target's
/// immunities stops is 0, any other is reduced by the target's IncomingDamage modifiers (a Damage-conditioned
/// one by the portion's type, any other by activationTags); then the portions are summed
/// and the sum lands as one hit: one body part, one ledger record, one floating number. A hit whose every portion an
/// immunity stops lands nothing at all (TryGetIncomingDamage): Apply returns false, and an "Immune" floating text (FloatingTextKind.DamageImmune) and DamageImmunityBlockedEvent say so
/// instead, unless the caller has already reported it (announcesRefusal). A portion the target isn't immune to always lands.
///
/// No amount is ever rounded: health is held as a float, so a hit the target's modifiers cut to 0.4
/// takes 0.4. Only the floating text, which shows a whole number, rounds (PublishDamageTaken).
/// </remarks>
public static class HealthDamage
{
    /// <summary>The least a status effect's tick deals, however far resistances reduce it: only an immunity stops one.</summary>
    public const float MinimumStatusEffectTickDamage = 1f;

    /// <returns>False when the target's immunities stopped every portion carrying damage, so nothing landed; true otherwise.</returns>
    /// <param name="announcesRefusal">False to leave the "Immune" floating text and DamageImmunityBlockedEvent unpublished: the caller keeps hitting the same target with the same thing and has already reported it (EffectContext.AnnouncesRefusal, a DoT's tick).</param>
    /// <param name="minimumDamage">The least the hit deals once an immunity hasn't stopped it, however far IncomingDamage modifiers reduce it (MinimumStatusEffectTickDamage for a status effect's tick).</param>
    public static bool Apply(
        PackedComponentPool<SimpleHealthComponent> health,
        EventBus eventBus,
        int entityId,
        ReadOnlySpan<DamagePortionAmount> portions,
        ActionSource source,
        IPlayerQuery playerQuery,
        string damageType,
        long now,
        MultiComponentPool<StatModifierComponent> statModifiers,
        DamageImmunities immunities,
        EntityBodyParts bodyParts,
        MathUtility? mathUtility,
        PackedComponentPool<DeadComponent> deadEntities,
        DamageLedger damageLedger,
        FloatingTextFeed floatingTextFeed,
        ResourceLossCategory damageCategory,
        BodyPartTargetRule? targetRule = null,
        GameplayTagSet activationTags = default,
        BodyPartTargetMode targetMode = BodyPartTargetMode.SingleTarget,
        bool isCritical = false,
        bool announcesRefusal = true,
        float minimumDamage = 0f)
    {
        if (!TryGetIncomingDamage(statModifiers, immunities, entityId, portions, activationTags, out var effectiveAmount))
        {
            if (announcesRefusal)
            {
                floatingTextFeed.Publish(entityId, FloatingTextKind.DamageImmune, 0);

                if (entityId == playerQuery.PlayerEntityId || source.IsEntity(playerQuery.PlayerEntityKey))
                {
                    eventBus.Publish(new DamageImmunityBlockedEvent(entityId, damageType, source));
                }
            }

            return false;
        }

        effectiveAmount = MathF.Max(minimumDamage, effectiveAmount);
        var wasDead = deadEntities.Has(entityId);

        var healthDenseIndex = health.GetDenseIndex(entityId);
        if (healthDenseIndex < 0)
        {
            if (bodyParts.Has(entityId))
            {
                if (mathUtility is null)
                {
                    throw new InvalidOperationException($"{nameof(HealthDamage)}.{nameof(Apply)} requires {nameof(mathUtility)} to be set for a Complex-health entity (entityId {entityId}).");
                }

                var complexEffectiveAmount = targetMode == BodyPartTargetMode.All
                    ? ComplexHealthDamage.ApplyToAllParts(health, bodyParts, eventBus, entityId, effectiveAmount, source, playerQuery, damageType, statModifiers, deadEntities, damageLedger, now)
                    : ComplexHealthDamage.Apply(health, bodyParts, eventBus, entityId, effectiveAmount, source, playerQuery, damageType, statModifiers, mathUtility, deadEntities, damageLedger, now, targetRule, targetMode);

                if (!wasDead)
                {
                    PublishDamageTaken(floatingTextFeed, entityId, complexEffectiveAmount, damageCategory, isCritical);
                }
            }

            return true; // No SimpleHealthComponent or BodyPartComponent -- fine, e.g. an "immortal" entity a status effect still applied to.
        }

        var beforeHealth = health.GetReadonlyByDenseIndex(healthDenseIndex);
        var wasAlive = beforeHealth.CurrentHealth > 0;

        // Clamped against the effective (modifier-adjusted) max, not the raw stored field, so a
        // permanent +max-HP buff actually raises the ceiling damage is clamped against -- see
        // StatModifierMath's own doc comment for why this is recomputed here rather than baked
        // into SimpleHealthComponent.BaseMaximumHealth itself.
        var effectiveMaximumHealth = StatModifierMath.GetEffectiveValue(statModifiers, entityId, StatModifierTarget.MaximumHealth, beforeHealth.BaseMaximumHealth);
        health.UpdateByDenseIndex(healthDenseIndex, new ShiftCurrentHealthUpdate(-effectiveAmount, effectiveMaximumHealth));

        var updatedHealth = health.GetReadonlyByDenseIndex(healthDenseIndex);
        damageLedger.Record(entityId, source, beforeHealth.CurrentHealth - updatedHealth.CurrentHealth, now);

        // Only on the wasAlive -> 0 transition, not every subsequent hit against an
        // already-dead corpse -- and never for the player, who is deliberately exempted from
        // dying for now (see TODO.md's Death at 0 HP item: the player-specific reaction, a game
        // over screen, doesn't exist yet). Published unconditionally otherwise (unlike
        // EntityDamagedEvent below, which only fires when the player is involved) since death needs
        // to be knowable for any entity, not just player-involved damage.
        if (wasAlive && updatedHealth.CurrentHealth == 0 && entityId != playerQuery.PlayerEntityId)
        {
            eventBus.Publish(new EntityDiedEvent(entityId, source));
        }

        if (!wasDead)
        {
            PublishDamageTaken(floatingTextFeed, entityId, effectiveAmount, damageCategory, isCritical);
        }

        var playerInvolved = entityId == playerQuery.PlayerEntityId
            || source.IsEntity(playerQuery.PlayerEntityKey);
        if (!playerInvolved)
        {
            return true;
        }

        // EntityDamagedEvent's Current/MaximumHealth are short -- it's a display/logging event (see
        // its own doc comment), not simulation state, so it truncates rather than widening its
        // contract to float for a fractional value nothing reading this event needs.
        var effectiveMaximumHealthForEvent = MathUtility.ClampUShort(StatModifierMath.GetEffectiveValue(statModifiers, entityId, StatModifierTarget.MaximumHealth, updatedHealth.BaseMaximumHealth), 0, ushort.MaxValue);
        eventBus.Publish(new EntityDamagedEvent(entityId, effectiveAmount, source, (ushort)updatedHealth.CurrentHealth, effectiveMaximumHealthForEvent, damageType));
        return true;
    }

    /// <summary>A hit after entityId's immunities and IncomingDamage modifiers: a portion an immunity stops is 0, every other is reduced on its own (as IncomingDamageOf would), and the rest summed into total.</summary>
    /// <remarks>Every portion is worked out together: one walk of the target's immunities (DamageImmunities.FindStopped) and one of its modifiers (StatModifierMath.GetIncomingDamage over the portions), however many types the hit carries.</remarks>
    /// <returns>False when the immunities stop every portion that carries damage (and at least one does) -- the hit lands nothing, so it is reported as blocked rather than as a hit for 0. A portion the target isn't immune to always lands, whatever its other portions are stopped.</returns>
    public static bool TryGetIncomingDamage(MultiComponentPool<StatModifierComponent> statModifiers, DamageImmunities immunities, int entityId, ReadOnlySpan<DamagePortionAmount> portions, GameplayTagSet activationTags, out float total)
    {
        var portionCount = portions.Length;
        Span<GameplayTag> types = portionCount <= MaximumStackPortions ? stackalloc GameplayTag[portionCount] : new GameplayTag[portionCount];
        Span<float> amounts = portionCount <= MaximumStackPortions ? stackalloc float[portionCount] : new float[portionCount];
        Span<bool> stopped = portionCount <= MaximumStackPortions ? stackalloc bool[portionCount] : new bool[portionCount];
        for (var portion = 0; portion < portionCount; portion++)
        {
            types[portion] = portions[portion].Type;
            amounts[portion] = portions[portion].Amount;
        }

        immunities.FindStopped(entityId, types, stopped);
        StatModifierMath.GetIncomingDamage(statModifiers, entityId, activationTags, types, amounts);

        total = 0f;
        var stoppedDamage = false;
        var unstoppedDamage = false;
        for (var portion = 0; portion < portionCount; portion++)
        {
            if (stopped[portion])
            {
                stoppedDamage |= portions[portion].Amount > 0f;
                continue;
            }

            unstoppedDamage |= portions[portion].Amount > 0f;
            total += MathF.Max(0f, amounts[portion]);
        }

        return unstoppedDamage || !stoppedDamage;
    }

    /// <summary>The most portions of a hit worked out on the stack; more take arrays.</summary>
    private const int MaximumStackPortions = 16;

    /// <summary>One portion after entityId's immunities and IncomingDamage modifiers: 0 when an immunity stops its type (DamageImmunities); otherwise reduced by the modifiers matched by its type and the activation's tags (ModifierConditionTags), resistances multiplying (StatModifierMath.GetIncomingDamage), floored at 0 so a large enough reduction can't turn damage into healing, and never rounded.</summary>
    /// <param name="contributions">Receives each modifier that counted, when given; none for a portion an immunity stops.</param>
    public static float IncomingDamageOf(MultiComponentPool<StatModifierComponent> statModifiers, DamageImmunities immunities, int entityId, DamagePortionAmount portion, GameplayTagSet activationTags, List<ValueContribution>? contributions = null) =>
        immunities.IsImmuneTo(entityId, portion.Type)
            ? 0f
            : ReducedByModifiers(statModifiers, entityId, portion, activationTags, contributions);

    /// <summary>One portion after entityId's IncomingDamage modifiers alone, for a caller that has already asked its immunities (IncomingDamageOf, less the immunity check).</summary>
    /// <param name="contributions">Receives each modifier that counted, when given.</param>
    public static float ReducedByModifiers(MultiComponentPool<StatModifierComponent> statModifiers, int entityId, DamagePortionAmount portion, GameplayTagSet activationTags, List<ValueContribution>? contributions = null) =>
        MathF.Max(0f, StatModifierMath.GetIncomingDamage(statModifiers, entityId, portion.Amount, new ModifierConditionTags(activationTags, portion.Type), contributions));

    /// <summary>Publishes the floating text for damage entityId has just taken.</summary>
    /// <remarks>
    /// For a damage source that applies damage to a body part itself rather than through Apply (BodyPartBurningSystem).
    /// Damage fully absorbed by modifiers shows nothing. The text is the amount to the nearest whole point, but at least 1:
    /// a fraction of a point really was taken, so it never reads as a "0" hit.
    /// </remarks>
    public static void PublishDamageTaken(FloatingTextFeed floatingTextFeed, int entityId, float effectiveAmount, ResourceLossCategory damageCategory, bool isCritical = false)
    {
        if (effectiveAmount <= 0)
        {
            return;
        }

        var shownAmount = (ushort)Math.Clamp(MathF.Round(effectiveAmount, MidpointRounding.AwayFromZero), 1f, ushort.MaxValue);
        var kind = damageCategory == ResourceLossCategory.StatusEffect ? FloatingTextKind.StatusEffectDamageTaken : FloatingTextKind.DamageTaken;
        floatingTextFeed.Publish(entityId, kind, shownAmount, flags: isCritical ? FloatingTextFlags.Critical : FloatingTextFlags.None);
    }
}
