using Engine.ECS.Components.Stores;
using Engine.Math;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;

namespace Game.Modules.Health;

/// <summary>Selection rules for picking one of a Complex entity's body parts, by part id.</summary>
/// <remarks>
/// Shared by every system/helper that needs to pick a part, rather than each walking entityId's own
/// parts its own way. PickRandom/PickByType/PickTopmost/PickBottommost all prefer a non-disabled
/// part, falling back to any part (including a disabled one) only when every part is disabled --
/// the defensive same-frame edge case where an entity's last Vital part just hit 0 but death
/// processing hasn't removed it yet, since the entity should otherwise already be dead.
/// Every method returns a part id (its index in the entity's own body plan, stable for its
/// lifetime), or -1 when nothing matched.
/// </remarks>
public static class BodyPartSelection
{
    /// <summary>Picks one of entityId's non-disabled body parts uniformly at random, falling back to any part (including a disabled one) if every part is currently disabled.</summary>
    /// <remarks>The "attacks hit a random body part (for now)" placeholder TODO.md's Body parts item names, until the Targeted body part damage follow-up adds real selection rules.</remarks>
    public static int PickRandom(EntityBodyParts bodyParts, int entityId, MathUtility mathUtility)
    {
        var alivePartId = PickRandomFiltered(bodyParts, entityId, mathUtility, aliveOnly: true);
        return alivePartId != -1
            ? alivePartId
            : PickRandomFiltered(bodyParts, entityId, mathUtility, aliveOnly: false);
    }

    /// <summary>Shared two-pass walk behind PickRandom's alive-preferring and any-part fallback behavior.</summary>
    private static int PickRandomFiltered(EntityBodyParts bodyParts, int entityId, MathUtility mathUtility, bool aliveOnly)
    {
        // Bits, not views: this runs on every melee hit and every burning tick, and a BodyPartView
        // per part per pass was what made the damage path cost more than the chain walk it replaced.
        var partCount = bodyParts.Count(entityId);
        var disabled = aliveOnly ? bodyParts.DisabledMask(entityId) : 0u;

        var count = 0;
        for (var partId = 0; partId < partCount; partId++)
        {
            if ((disabled & (1u << partId)) == 0)
            {
                count++;
            }
        }

        if (count == 0)
        {
            return -1;
        }

        var targetOrdinal = mathUtility.Next(0, count);
        var ordinal = 0;
        for (var partId = 0; partId < partCount; partId++)
        {
            if ((disabled & (1u << partId)) != 0)
            {
                continue;
            }

            if (ordinal == targetOrdinal)
            {
                return partId;
            }

            ordinal++;
        }

        return -1; // Unreachable given count > 0, guarded for completeness.
    }

    /// <summary>Picks entityId's body part with the lowest CurrentHealth/effective-MaximumHealth fraction, skipping any part still inside its regen lockout.</summary>
    /// <remarks>
    /// The yo-yo-prevention case the regen lockout exists for -- a deadline compared against
    /// `now` here, which is the only place in the game that consults it. Its only caller is
    /// ComplexHealthRegenSystem's own passive-regen tick -- an active heal (potion/scroll) never
    /// goes through this method at all, see ComplexHealthHeal.ApplyFractionToAllParts, which heals
    /// every part at once rather than picking one, so there is no "should this ignore the lockout"
    /// question for the heal path to begin with. Fraction is computed against each part's own
    /// modifier-effective maximum (StatModifierMath, same chain ComplexHealthDamage/
    /// ComplexHealthRegenSystem's own clamp already uses), not the raw template maximum -- a
    /// part sitting at 100% of its raw max with an active MaximumHealth buff still has real
    /// headroom up to the effective one, and treating it as "already full" here would leave it
    /// permanently unselectable, stuck below the true cap regen should still be closing.
    /// Returns -1 if entityId has no body parts, or every part is either at its effective
    /// maximum or locked out.
    /// </remarks>
    public static int PickLowestPercentage(
        EntityBodyParts bodyParts,
        int entityId,
        long now,
        MultiComponentPool<StatModifierComponent> statModifiers)
    {
        var bestPartId = -1;
        var bestFraction = float.MaxValue;
        StatModifierMath.GetSums(statModifiers, entityId, StatModifierTarget.MaximumHealth, out var maximumHealthAdditive, out var maximumHealthMultiplicative);

        foreach (var part in bodyParts.Parts(entityId))
        {
            if (part.IsRegenLockedOut(now))
            {
                continue;
            }

            var effectiveMaximumHealth = StatModifierMath.CalculateTotal(part.BaseMaximumHealth, maximumHealthAdditive, maximumHealthMultiplicative);
            var fraction = effectiveMaximumHealth > 0 ? part.CurrentHealth / effectiveMaximumHealth : 1f;
            if (fraction >= 1f)
            {
                continue; // Already at its effective maximum, nothing to gain by selecting it.
            }

            if (fraction < bestFraction)
            {
                bestFraction = fraction;
                bestPartId = part.PartId;
            }
        }

        return bestPartId;
    }

    /// <summary>Picks entityId's highest-VerticalPosition non-disabled body part (e.g. the Head), falling back to the highest overall if every part is disabled. preferAlive: false skips straight to the disabled-inclusive pass, for a caller that needs a deterministic, disabled-status-independent pick instead (see BurningApplier's own doc comment for why).</summary>
    public static int PickTopmost(EntityBodyParts bodyParts, int entityId, bool preferAlive = true)
    {
        if (preferAlive)
        {
            var alivePartId = PickExtreme(bodyParts, entityId, preferHigher: true, aliveOnly: true);
            if (alivePartId != -1)
            {
                return alivePartId;
            }
        }

        return PickExtreme(bodyParts, entityId, preferHigher: true, aliveOnly: false);
    }

    /// <summary>Picks entityId's lowest-VerticalPosition non-disabled body part (e.g. a Foot), falling back to the lowest overall if every part is disabled. preferAlive: false skips straight to the disabled-inclusive pass, for a caller that needs a deterministic, disabled-status-independent pick instead (see BurningApplier's own doc comment for why).</summary>
    public static int PickBottommost(EntityBodyParts bodyParts, int entityId, bool preferAlive = true)
    {
        if (preferAlive)
        {
            var alivePartId = PickExtreme(bodyParts, entityId, preferHigher: false, aliveOnly: true);
            if (alivePartId != -1)
            {
                return alivePartId;
            }
        }

        return PickExtreme(bodyParts, entityId, preferHigher: false, aliveOnly: false);
    }

    /// <summary>Shared linear walk behind PickTopmost/PickBottommost, parameterized by comparison direction and by whether disabled parts are excluded from consideration.</summary>
    private static int PickExtreme(EntityBodyParts bodyParts, int entityId, bool preferHigher, bool aliveOnly)
    {
        var bestPartId = -1;
        var bestPosition = preferHigher ? float.NegativeInfinity : float.PositiveInfinity;

        foreach (var part in bodyParts.Parts(entityId))
        {
            if (aliveOnly && part.IsDisabled)
            {
                continue;
            }

            if (preferHigher ? part.VerticalPosition > bestPosition : part.VerticalPosition < bestPosition)
            {
                bestPosition = part.VerticalPosition;
                bestPartId = part.PartId;
            }
        }

        return bestPartId;
    }

    /// <summary>Picks entityId's first non-disabled body part of the requested type, falling back to a disabled part of that type if no alive one exists. preferAlive: false returns the first match outright regardless of disabled status, for a caller that needs a deterministic, disabled-status-independent pick instead (see BurningApplier's own doc comment for why).</summary>
    /// <remarks>Returns -1 if entityId has no body part of that type at all -- the expected "no Foot on this race" outcome, not an error case.</remarks>
    public static int PickByType(EntityBodyParts bodyParts, int entityId, BodyPartType type, bool preferAlive = true)
    {
        var disabledMatchPartId = -1;

        foreach (var part in bodyParts.Parts(entityId))
        {
            if (part.Type != type)
            {
                continue;
            }

            if (!preferAlive || !part.IsDisabled)
            {
                return part.PartId;
            }

            if (disabledMatchPartId == -1)
            {
                disabledMatchPartId = part.PartId;
            }
        }

        return disabledMatchPartId;
    }

    /// <summary>
    /// Picks entityId's body part matching rule.PreferredType, falling back to rule.Fallback's own
    /// selection when no part of that type exists (or rule.PreferredType is null -- no type
    /// preference at all, e.g. lava's generic bottom-up targeting).
    /// </summary>
    /// <remarks>
    /// preferAlive: false makes the whole resolution deterministic and disabled-status-independent
    /// -- the same rule always maps to the same part, whether or not that part is currently
    /// disabled. BurningApplier is the one caller that needs this: it must keep re-resolving to
    /// the *same* part on every aura re-grant tick so it keeps topping off the one existing timer
    /// instead of drifting to a different part once the original target hits 0 (see its own doc
    /// comment) -- reusing the ordinary alive-preferring pick (the default here, used by every other
    /// caller -- ComplexHealthDamage/TerrainContactSystem's own fresh, one-off hit resolutions, which
    /// *should* keep steering away from an already-destroyed part) would silently break that
    /// stability the instant the target part became disabled.
    /// </remarks>
    public static int PickByTypeWithFallback(EntityBodyParts bodyParts, int entityId, BodyPartTargetRule rule, MathUtility mathUtility, bool preferAlive = true)
    {
        var typeMatch = rule.PreferredType is { } type ? PickByType(bodyParts, entityId, type, preferAlive) : -1;
        if (typeMatch != -1)
        {
            return typeMatch;
        }

        return rule.Fallback switch
        {
            BodyPartFallback.Topmost => PickTopmost(bodyParts, entityId, preferAlive),
            BodyPartFallback.Bottommost => PickBottommost(bodyParts, entityId, preferAlive),
            _ => PickRandom(bodyParts, entityId, mathUtility),
        };
    }
}
