using Engine.ECS.Components.Stores;
using Engine.Tags;
using Game.Modules.StatModifiers.Components;

namespace Game.Modules.StatModifiers;

/// <summary>Provides mathematical operations for calculating effective stat values with modifiers.</summary>
/// <cleanupVersion>1</cleanupVersion>
public static class StatModifierMath
{
    /// <summary>Calculates the effective value of a stat with the given modifiers.</summary>
    /// <remarks>Additive modifiers are all applied before multiplicative modifiers.</remarks>
    /// <param name="pool">The pool of stat modifiers.</param>
    /// <param name="entityId">The ID of the entity.</param>
    /// <param name="target">The target stat.</param>
    /// <param name="baseValue">The base value of the stat.</param>
    /// <param name="conditionTags">What a modifier's ConditionTag is matched against (ModifierConditionTags): the activation's tags (EffectContext.ActivatorTags) and, for a portion of a hit, its damage type; the default matches only unconditional modifiers.</param>
    /// <param name="contributions">Receives each modifier that counted, in chain order, when given -- how a preview shows what changed a value (EffectAmountPreview).</param>
    /// <returns>The effective value of the stat.</returns>
    public static float GetEffectiveValue(MultiComponentPool<StatModifierComponent> pool, int entityId, StatModifierTarget target, float baseValue, ModifierConditionTags conditionTags = default, List<ValueContribution>? contributions = null)
    {
        var additiveSum = 0f;
        var multiplicativeSum = 0f;

        for (var denseIndex = pool.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            ref readonly var modifier = ref pool.GetReadonlyByDenseIndex(denseIndex);
            if (modifier.Target != target)
            {
                continue;
            }

            if (!conditionTags.Matches(modifier.ConditionTag))
            {
                continue;
            }

            if (modifier.Operation == StatModifierOperation.Additive)
            {
                additiveSum += modifier.Magnitude;
            }
            else
            {
                multiplicativeSum += modifier.Magnitude;
            }

            contributions?.Add(new ValueContribution(ValueContributionKind.Modifier, modifier.Operation, modifier.Magnitude, modifier.Source, ConditionTag: modifier.ConditionTag));
        }

        return CalculateTotal(baseValue, additiveSum, multiplicativeSum);
    }

    /// <summary>One portion of a hit after the target's IncomingDamage modifiers, where resistances multiply rather than add up.</summary>
    /// <remarks>
    /// (amount + additive sum) x (1 + sum of positive multiplicative magnitudes) x the product of (1 + each negative one),
    /// each factor at least 0: a 50% Physical and a 50% Slashing resistance on a Slashing portion leave 25%, never 0, while
    /// vulnerabilities still add up. The IncomingDamage rule alone; every other stat sums as GetEffectiveValue does. Not
    /// floored: HealthDamage.IncomingDamageOf takes away a negative result. An interim rule until armour replaces it.
    /// </remarks>
    /// <param name="contributions">Receives each modifier that counted, in chain order, when given.</param>
    public static float GetIncomingDamage(MultiComponentPool<StatModifierComponent> pool, int entityId, float amount, ModifierConditionTags conditionTags, List<ValueContribution>? contributions = null)
    {
        var additiveSum = 0f;
        var vulnerabilitySum = 0f;
        var resistanceProduct = 1f;

        for (var denseIndex = pool.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            ref readonly var modifier = ref pool.GetReadonlyByDenseIndex(denseIndex);
            if (modifier.Target != StatModifierTarget.IncomingDamage || !conditionTags.Matches(modifier.ConditionTag))
            {
                continue;
            }

            if (modifier.Operation == StatModifierOperation.Additive)
            {
                additiveSum += modifier.Magnitude;
            }
            else if (modifier.Magnitude >= 0f)
            {
                vulnerabilitySum += modifier.Magnitude;
            }
            else
            {
                resistanceProduct *= MathF.Max(0f, 1f + modifier.Magnitude);
            }

            contributions?.Add(new ValueContribution(ValueContributionKind.Modifier, modifier.Operation, modifier.Magnitude, modifier.Source, ConditionTag: modifier.ConditionTag));
        }

        return (amount + additiveSum) * MathF.Max(0f, 1f + vulnerabilitySum) * resistanceProduct;
    }

    /// <summary>Same as GetEffectiveValue, but for any number of targets in a single walk of the entity's modifier chain -- for callers (e.g. SimpleHealthRegenSystem, needing both HealthRegen and MaximumHealth) that would otherwise walk the same chain once per target per cycle.</summary>
    /// <remarks>
    /// destination receives each pairs entry's effective value at the same index -- a
    /// caller-owned buffer rather than an allocated return array, matching this codebase's
    /// convention for a hot per-entity per-frame path (see
    /// MultiComponentPool.CopyAll/StatusEffectQueries.GetActiveEffectTypes). pairs and
    /// destination must be the same length.
    /// </remarks>
    /// <param name="pool">The pool of stat modifiers.</param>
    /// <param name="entityId">The ID of the entity.</param>
    /// <param name="pairs">Each target stat and its base value.</param>
    /// <param name="destination">Receives each pairs entry's effective value, at the same index.</param>
    /// <param name="conditionTags">Same meaning as GetEffectiveValue's own conditionTags parameter, applied uniformly across every pair.</param>
    public static void GetEffectiveValues(MultiComponentPool<StatModifierComponent> pool, int entityId, ReadOnlySpan<(StatModifierTarget Target, float BaseValue)> pairs, Span<float> destination, ModifierConditionTags conditionTags = default)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(pairs.Length, destination.Length);

        Span<float> additiveSums = stackalloc float[pairs.Length];
        Span<float> multiplicativeSums = stackalloc float[pairs.Length];

        for (var denseIndex = pool.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            ref readonly var modifier = ref pool.GetReadonlyByDenseIndex(denseIndex);

            if (!conditionTags.Matches(modifier.ConditionTag))
            {
                continue;
            }

            for (var i = 0; i < pairs.Length; i++)
            {
                if (modifier.Target != pairs[i].Target)
                {
                    continue;
                }

                if (modifier.Operation == StatModifierOperation.Additive)
                {
                    additiveSums[i] += modifier.Magnitude;
                }
                else
                {
                    multiplicativeSums[i] += modifier.Magnitude;
                }

                break;
            }
        }

        for (var i = 0; i < pairs.Length; i++)
        {
            destination[i] = CalculateTotal(pairs[i].BaseValue, additiveSums[i], multiplicativeSums[i]);
        }
    }

    /// <summary>GetEffectiveValue for every portion of a hit in one walk of the entity's modifiers: amounts[i], the portion of damageTypes[i], becomes what GetEffectiveValue(target, amounts[i], new ModifierConditionTags(activationTags, damageTypes[i])) gives.</summary>
    /// <remarks>A modifier that isn't conditioned on a damage type is matched once and counts for every portion; one that is counts for each portion of that type or a descendant (ModifierConditionTags).</remarks>
    public static void GetEffectiveValues(MultiComponentPool<StatModifierComponent> pool, int entityId, StatModifierTarget target, GameplayTagSet activationTags, ReadOnlySpan<GameplayTag> damageTypes, Span<float> amounts)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(damageTypes.Length, amounts.Length);

        var firstDenseIndex = pool.GetFirstDenseIndex(entityId);
        if (firstDenseIndex == -1)
        {
            return;
        }

        var portionCount = damageTypes.Length;
        Span<float> portionSums = portionCount <= MaximumStackPortions ? stackalloc float[2 * portionCount] : new float[2 * portionCount];
        portionSums.Clear();
        var sharedAdditive = 0f;
        var sharedMultiplicative = 0f;

        for (var denseIndex = firstDenseIndex; denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            ref readonly var modifier = ref pool.GetReadonlyByDenseIndex(denseIndex);
            if (modifier.Target != target)
            {
                continue;
            }

            var isAdditive = modifier.Operation == StatModifierOperation.Additive;
            if (!ModifierConditionTags.IsDamageCondition(modifier.ConditionTag))
            {
                if (ModifierConditionTags.MatchesActivation(modifier.ConditionTag, activationTags))
                {
                    if (isAdditive)
                    {
                        sharedAdditive += modifier.Magnitude;
                    }
                    else
                    {
                        sharedMultiplicative += modifier.Magnitude;
                    }
                }

                continue;
            }

            for (var portion = 0; portion < portionCount; portion++)
            {
                if (damageTypes[portion].IsSelfOrDescendantOf(modifier.ConditionTag))
                {
                    portionSums[2 * portion + (isAdditive ? 0 : 1)] += modifier.Magnitude;
                }
            }
        }

        for (var portion = 0; portion < portionCount; portion++)
        {
            amounts[portion] = CalculateTotal(amounts[portion], sharedAdditive + portionSums[2 * portion], sharedMultiplicative + portionSums[2 * portion + 1]);
        }
    }

    /// <summary>GetIncomingDamage for every portion of a hit in one walk of the entity's modifiers: amounts[i], the portion of damageTypes[i], becomes what GetIncomingDamage(amounts[i], new ModifierConditionTags(activationTags, damageTypes[i])) gives.</summary>
    /// <remarks>As GetEffectiveValues for a hit's portions: a modifier not conditioned on a damage type is matched once for them all.</remarks>
    public static void GetIncomingDamage(MultiComponentPool<StatModifierComponent> pool, int entityId, GameplayTagSet activationTags, ReadOnlySpan<GameplayTag> damageTypes, Span<float> amounts)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(damageTypes.Length, amounts.Length);

        var firstDenseIndex = pool.GetFirstDenseIndex(entityId);
        if (firstDenseIndex == -1)
        {
            return;
        }

        var portionCount = damageTypes.Length;
        Span<float> portionTerms = portionCount <= MaximumStackPortions ? stackalloc float[3 * portionCount] : new float[3 * portionCount];
        for (var portion = 0; portion < portionCount; portion++)
        {
            portionTerms[3 * portion] = 0f;
            portionTerms[3 * portion + 1] = 0f;
            portionTerms[3 * portion + 2] = 1f;
        }

        var sharedAdditive = 0f;
        var sharedVulnerability = 0f;
        var sharedResistance = 1f;

        for (var denseIndex = firstDenseIndex; denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            ref readonly var modifier = ref pool.GetReadonlyByDenseIndex(denseIndex);
            if (modifier.Target != StatModifierTarget.IncomingDamage)
            {
                continue;
            }

            if (!ModifierConditionTags.IsDamageCondition(modifier.ConditionTag))
            {
                if (ModifierConditionTags.MatchesActivation(modifier.ConditionTag, activationTags))
                {
                    AddIncomingTerm(in modifier, ref sharedAdditive, ref sharedVulnerability, ref sharedResistance);
                }

                continue;
            }

            for (var portion = 0; portion < portionCount; portion++)
            {
                if (damageTypes[portion].IsSelfOrDescendantOf(modifier.ConditionTag))
                {
                    AddIncomingTerm(in modifier, ref portionTerms[3 * portion], ref portionTerms[3 * portion + 1], ref portionTerms[3 * portion + 2]);
                }
            }
        }

        for (var portion = 0; portion < portionCount; portion++)
        {
            amounts[portion] = (amounts[portion] + sharedAdditive + portionTerms[3 * portion])
                * MathF.Max(0f, 1f + sharedVulnerability + portionTerms[3 * portion + 1])
                * sharedResistance * portionTerms[3 * portion + 2];
        }
    }

    private static void AddIncomingTerm(in StatModifierComponent modifier, ref float additiveSum, ref float vulnerabilitySum, ref float resistanceProduct)
    {
        if (modifier.Operation == StatModifierOperation.Additive)
        {
            additiveSum += modifier.Magnitude;
        }
        else if (modifier.Magnitude >= 0f)
        {
            vulnerabilitySum += modifier.Magnitude;
        }
        else
        {
            resistanceProduct *= MathF.Max(0f, 1f + modifier.Magnitude);
        }
    }

    /// <summary>The most portions of a hit worked out on the stack; more take an array.</summary>
    private const int MaximumStackPortions = 16;

    /// <summary>The entity's accumulated additive and multiplicative sums for one target, before any base value is folded in.</summary>
    /// <remarks>
    /// Two floats are enough to reproduce the target's effect on <i>any</i> base value, because
    /// CalculateTotal is (base + additive) * (1 + multiplicative) and multiplicative modifiers are
    /// summed rather than compounded. That is what lets a caller snapshot an entity's whole
    /// modifier state for a target before changing it and reconstruct every affected value's old
    /// result afterwards -- see MaximumHealthShift, which does exactly that across a body part list.
    ///
    /// Unconditional modifiers only: a ConditionTag modifier depends on the activation being
    /// resolved, which a snapshot has no notion of.
    /// </remarks>
    public static void GetSums(MultiComponentPool<StatModifierComponent> pool, int entityId, StatModifierTarget target, out float additiveSum, out float multiplicativeSum)
    {
        additiveSum = 0f;
        multiplicativeSum = 0f;

        for (var denseIndex = pool.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            ref readonly var modifier = ref pool.GetReadonlyByDenseIndex(denseIndex);
            if (modifier.Target != target || !modifier.ConditionTag.IsNone)
            {
                continue;
            }

            if (modifier.Operation == StatModifierOperation.Additive)
            {
                additiveSum += modifier.Magnitude;
            }
            else
            {
                multiplicativeSum += modifier.Magnitude;
            }
        }
    }

    /// <summary>GetSums for two targets in one walk of the entity's modifier chain, for a caller whose second base value is derived from the first's result.</summary>
    /// <remarks>Unconditional modifiers only, as GetSums; summed in chain order, so each result is exactly what a GetEffectiveValue with no active tags would give.</remarks>
    public static (StatModifierSums First, StatModifierSums Second) GetSums(MultiComponentPool<StatModifierComponent> pool, int entityId, StatModifierTarget first, StatModifierTarget second)
    {
        float firstAdditive = 0f, firstMultiplicative = 0f, secondAdditive = 0f, secondMultiplicative = 0f;

        for (var denseIndex = pool.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            ref readonly var modifier = ref pool.GetReadonlyByDenseIndex(denseIndex);
            if (!modifier.ConditionTag.IsNone)
            {
                continue;
            }

            var isAdditive = modifier.Operation == StatModifierOperation.Additive;
            if (modifier.Target == first)
            {
                if (isAdditive)
                {
                    firstAdditive += modifier.Magnitude;
                }
                else
                {
                    firstMultiplicative += modifier.Magnitude;
                }
            }
            else if (modifier.Target == second)
            {
                if (isAdditive)
                {
                    secondAdditive += modifier.Magnitude;
                }
                else
                {
                    secondMultiplicative += modifier.Magnitude;
                }
            }
        }

        return (new StatModifierSums(firstAdditive, firstMultiplicative), new StatModifierSums(secondAdditive, secondMultiplicative));
    }

    /// <summary>Applies a base value's accumulated additive and multiplicative modifier sums.</summary>
    /// <remarks>Additive first, then multiplicative, per TODO.md's documented order -- see this class's own doc comment for the full formula rationale.</remarks>
    public static float CalculateTotal(float baseValue, float additiveSum, float multiplicativeSum) => (baseValue + additiveSum) * (1f + multiplicativeSum);
}
