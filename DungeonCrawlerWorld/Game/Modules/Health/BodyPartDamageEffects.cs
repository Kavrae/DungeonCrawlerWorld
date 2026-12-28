using Engine.ECS.Components.Stores;
using Engine.Events;
using Engine.Math;
using Game.Modules.Death.Components;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.World;

namespace Game.Modules.Health;

/// <summary>Shared per-part damage application, extracted so every damage source that already knows which one part it's hitting (ComplexHealthDamage.Apply, BodyPartBurningSystem's own DoT tick) applies the exact same clamp-and-disable and event-publishing rules instead of re-implementing them.</summary>
public static class BodyPartDamageEffects
{
    /// <summary>How long a part stays out of passive regen once it is disabled, or once a sustained affliction last ticked on it.</summary>
    public const ushort RegenLockoutFrames = 10 * GameFrameRate.FramesPerSecond;

    /// <summary>Clamps the part's current health down by amount against its modifier-effective MaximumHealth, disabling the part (and locking it out of regen for a fresh 10 seconds from now) the instant it lands at 0 -- re-armed on every hit that leaves it at 0, not only the first transition into 0.</summary>
    /// <param name="now">The simulation frame this hit lands on -- the lockout is a deadline measured from it (see BodyPartStateComponent).</param>
    /// <returns>The health the part actually lost: amount, capped at what the part had left.</returns>
    public static float ApplyToPart(EntityBodyParts bodyParts, int entityId, int partId, MultiComponentPool<StatModifierComponent> statModifiers, float amount, long now) =>
        ApplyToPart(bodyParts, entityId, partId, statModifiers, amount, now, out _);

    /// <inheritdoc cref="ApplyToPart(EntityBodyParts, int, int, MultiComponentPool{StatModifierComponent}, float, long)"/>
    /// <param name="damagedPart">The part as the damage left it, for PublishDamageEvents.</param>
    public static float ApplyToPart(EntityBodyParts bodyParts, int entityId, int partId, MultiComponentPool<StatModifierComponent> statModifiers, float amount, long now, out BodyPartView damagedPart)
    {
        return bodyParts.Damage(entityId, partId, amount, statModifiers, now, RegenLockoutFrames, out damagedPart);
    }

    /// <summary>ApplyToPart for one tick of a sustained affliction, which locks the part out of regen as ResetRegenLockout does whatever health it has left.</summary>
    public static float ApplyAfflictionTickToPart(EntityBodyParts bodyParts, int entityId, int partId, MultiComponentPool<StatModifierComponent> statModifiers, float amount, long now, out BodyPartView damagedPart) =>
        bodyParts.Damage(entityId, partId, amount, statModifiers, now, RegenLockoutFrames, out damagedPart, alwaysLocksOut: true);

    /// <summary>Unconditionally pushes the part's regen lockout out to a fresh 10 seconds from now, regardless of whether this hit actually landed the part at 0.</summary>
    /// <remarks>
    /// For an ongoing per-tick damage source (BodyPartBurningSystem) whose single tick often
    /// doesn't deal enough damage to zero out a small part (e.g. a 10 HP Foot against a
    /// lightly-stacked burn) -- without this, ApplyToPart's own 0-only lockout never engages at
    /// all, and the *only* thing excluding the part from regen is BodyPartSelection.
    /// PickLowestPercentage's separate "is currently burning" check, which stops applying the
    /// instant the fire's last stack ticks off -- giving zero cooldown after the fire genuinely
    /// goes out. Calling this every burn tick means the lockout is always freshly 10 seconds out
    /// from the *last* tick, so there's a real grace period once burning actually stops, not just
    /// while it's active. Not called by ComplexHealthDamage's own single discrete hits (melee,
    /// spells) -- a one-off hit that doesn't finish a part off shouldn't lock it out of regen for
    /// 10 seconds; only a sustained per-tick affliction should.
    /// </remarks>
    public static void ResetRegenLockout(EntityBodyParts bodyParts, int entityId, int partId, long now) =>
        bodyParts.LockOutOfRegen(entityId, partId, now, RegenLockoutFrames);

    /// <summary>Publishes EntityDiedEvent (on a Vital part's own wasAlive-to-0 transition) and, for player-involved damage, EntityDamagedEvent with the entity's real summed totals -- the same post-clamp bookkeeping ComplexHealthDamage.Apply always did inline, now shared with BodyPartBurningSystem's own tick.</summary>
    /// <param name="damagedPart">The part hit, as the damage left it.</param>
    public static void PublishDamageEvents(
        PackedComponentPool<SimpleHealthComponent> health,
        EntityBodyParts bodyParts,
        EventBus eventBus,
        int entityId,
        in BodyPartView damagedPart,
        float effectiveAmount,
        ActionSource source,
        IPlayerQuery playerQuery,
        string damageType,
        MultiComponentPool<StatModifierComponent> statModifiers,
        PackedComponentPool<DeadComponent> deadEntities)
    {
        var isVitalPartAtZero = damagedPart.IsVital && damagedPart.CurrentHealth == 0;
        PublishHit(health, bodyParts, eventBus, entityId, isVitalPartAtZero, effectiveAmount, source, playerQuery, damageType, statModifiers, deadEntities);
    }

    /// <summary>
    /// BodyPartTargetMode.All counterpart to PublishDamageEvents -- that method is shaped around
    /// one already-known part; this one scans every part entityId owns once a whole-entity
    /// hit has already been applied to all of them, so a fireball fires at most one
    /// EntityDiedEvent (any Vital part landed at 0) and exactly one aggregate EntityDamagedEvent
    /// for the whole hit, not one of each per part.
    /// </summary>
    public static void PublishAggregateDamageEvents(
        PackedComponentPool<SimpleHealthComponent> health,
        EntityBodyParts bodyParts,
        EventBus eventBus,
        int entityId,
        float effectiveAmount,
        ActionSource source,
        IPlayerQuery playerQuery,
        string damageType,
        MultiComponentPool<StatModifierComponent> statModifiers,
        PackedComponentPool<DeadComponent> deadEntities)
    {
        PublishHit(health, bodyParts, eventBus, entityId, IsAnyVitalPartAtZero(bodyParts, entityId), effectiveAmount, source, playerQuery, damageType, statModifiers, deadEntities);
    }

    /// <summary>Whether any part entityId can't live without has no health left.</summary>
    public static bool IsAnyVitalPartAtZero(EntityBodyParts bodyParts, int entityId)
    {
        foreach (var part in bodyParts.Parts(entityId))
        {
            if (part.IsVital && part.CurrentHealth == 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>The events of one hit already dealt to entityId's parts: its death, when the hit left a Vital part at 0, and what the player sees of it.</summary>
    private static void PublishHit(
        PackedComponentPool<SimpleHealthComponent> health,
        EntityBodyParts bodyParts,
        EventBus eventBus,
        int entityId,
        bool isVitalPartAtZero,
        float effectiveAmount,
        ActionSource source,
        IPlayerQuery playerQuery,
        string damageType,
        MultiComponentPool<StatModifierComponent> statModifiers,
        PackedComponentPool<DeadComponent> deadEntities)
    {
        if (isVitalPartAtZero && !deadEntities.Has(entityId))
        {
            EntityDeaths.Publish(eventBus, playerQuery, entityId, source);
        }

        var playerInvolved = entityId == playerQuery.PlayerEntityId
            || source.IsEntity(playerQuery.PlayerEntityKey);
        if (!playerInvolved)
        {
            return;
        }

        HealthQueries.TryGetTotals(health, bodyParts, statModifiers, entityId, out var totalCurrent, out var totalMaximum);
        var effectiveMaximumHealthForEvent = MathUtility.ClampUShort(totalMaximum, 0, ushort.MaxValue);
        eventBus.Publish(new EntityDamagedEvent(entityId, effectiveAmount, source, MathUtility.ClampUShort(totalCurrent, 0, ushort.MaxValue), effectiveMaximumHealthForEvent, damageType));
    }
}
