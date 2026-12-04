using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Tags;
using Game.Modules.Actions;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Tags;
using Game.World;

namespace Tests.GameTests.Modules.StatModifiers;

[TestClass]
public sealed class StatModifierMathTests
{
    private static MultiComponentPool<StatModifierComponent> CreatePool() => new(entityCapacity: 10, initialCapacity: 4);

    private static StatModifierComponent Modifier(StatModifierTarget target, StatModifierOperation operation, float magnitude) =>
        new(target, operation, StatModifierPolarity.Buff, canModify: false, magnitude, FrameDeadline.Never, ActionSource.Admin);

    [TestMethod]
    public void GetEffectiveValues_NoModifiers_ReturnsBothBaseValuesUnchanged()
    {
        var pool = CreatePool();
        var destination = new float[2];

        StatModifierMath.GetEffectiveValues(pool, 0, [(StatModifierTarget.HealthRegen, 10f), (StatModifierTarget.MaximumHealth, 200f)], destination);

        Assert.AreEqual(10f, destination[0]);
        Assert.AreEqual(200f, destination[1]);
    }

    [TestMethod]
    public void GetEffectiveValues_MatchesGetEffectiveValue_ForEachTargetIndependently_AdditiveOnly()
    {
        var pool = CreatePool();
        pool.Add(0, Modifier(StatModifierTarget.HealthRegen, StatModifierOperation.Additive, 5f));
        pool.Add(0, Modifier(StatModifierTarget.MaximumHealth, StatModifierOperation.Additive, 50f));
        var destination = new float[2];

        StatModifierMath.GetEffectiveValues(pool, 0, [(StatModifierTarget.HealthRegen, 10f), (StatModifierTarget.MaximumHealth, 200f)], destination);

        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.HealthRegen, 10f), destination[0]);
        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.MaximumHealth, 200f), destination[1]);
    }

    [TestMethod]
    public void GetEffectiveValues_MatchesGetEffectiveValue_ForEachTargetIndependently_MultiplicativeOnly()
    {
        var pool = CreatePool();
        pool.Add(0, Modifier(StatModifierTarget.HealthRegen, StatModifierOperation.Multiplicative, 1f));
        pool.Add(0, Modifier(StatModifierTarget.MaximumHealth, StatModifierOperation.Multiplicative, -0.5f));
        var destination = new float[2];

        StatModifierMath.GetEffectiveValues(pool, 0, [(StatModifierTarget.HealthRegen, 10f), (StatModifierTarget.MaximumHealth, 200f)], destination);

        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.HealthRegen, 10f), destination[0]);
        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.MaximumHealth, 200f), destination[1]);
    }

    [TestMethod]
    public void GetEffectiveValues_MatchesGetEffectiveValue_BothAdditiveAndMultiplicative()
    {
        var pool = CreatePool();
        pool.Add(0, Modifier(StatModifierTarget.HealthRegen, StatModifierOperation.Additive, 5f));
        pool.Add(0, Modifier(StatModifierTarget.HealthRegen, StatModifierOperation.Multiplicative, 1f));
        pool.Add(0, Modifier(StatModifierTarget.MaximumHealth, StatModifierOperation.Additive, 50f));
        pool.Add(0, Modifier(StatModifierTarget.MaximumHealth, StatModifierOperation.Multiplicative, -0.25f));
        // A modifier targeting neither -- must not leak into either accumulator.
        pool.Add(0, Modifier(StatModifierTarget.IncomingDamage, StatModifierOperation.Additive, 999f));
        var destination = new float[2];

        StatModifierMath.GetEffectiveValues(pool, 0, [(StatModifierTarget.HealthRegen, 10f), (StatModifierTarget.MaximumHealth, 200f)], destination);

        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.HealthRegen, 10f), destination[0]);
        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.MaximumHealth, 200f), destination[1]);
    }

    [TestMethod]
    public void GetEffectiveValues_OnePair_MatchesGetEffectiveValue()
    {
        var pool = CreatePool();
        pool.Add(0, Modifier(StatModifierTarget.HealthRegen, StatModifierOperation.Additive, 5f));
        var destination = new float[1];

        StatModifierMath.GetEffectiveValues(pool, 0, [(StatModifierTarget.HealthRegen, 10f)], destination);

        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.HealthRegen, 10f), destination[0]);
    }

    [TestMethod]
    public void GetEffectiveValues_FivePairs_ComputesEachIndependently()
    {
        var pool = CreatePool();
        pool.Add(0, Modifier(StatModifierTarget.HealthRegen, StatModifierOperation.Additive, 5f));
        pool.Add(0, Modifier(StatModifierTarget.MaximumHealth, StatModifierOperation.Additive, 50f));
        pool.Add(0, Modifier(StatModifierTarget.ManaRegen, StatModifierOperation.Multiplicative, 1f));
        pool.Add(0, Modifier(StatModifierTarget.MaximumMana, StatModifierOperation.Multiplicative, -0.5f));
        pool.Add(0, Modifier(StatModifierTarget.IncomingDamage, StatModifierOperation.Additive, 2f));
        var destination = new float[5];

        StatModifierMath.GetEffectiveValues(
            pool,
            0,
            [
                (StatModifierTarget.HealthRegen, 10f),
                (StatModifierTarget.MaximumHealth, 200f),
                (StatModifierTarget.ManaRegen, 5f),
                (StatModifierTarget.MaximumMana, 100f),
                (StatModifierTarget.IncomingDamage, 0f),
            ],
            destination);

        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.HealthRegen, 10f), destination[0]);
        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.MaximumHealth, 200f), destination[1]);
        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.ManaRegen, 5f), destination[2]);
        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.MaximumMana, 100f), destination[3]);
        Assert.AreEqual(StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 0f), destination[4]);
    }

    [TestMethod]
    public void GetEffectiveValues_MismatchedLengths_Throws()
    {
        var pool = CreatePool();
        var destination = new float[1];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
            StatModifierMath.GetEffectiveValues(pool, 0, [(StatModifierTarget.HealthRegen, 10f), (StatModifierTarget.MaximumHealth, 200f)], destination));
    }

    private static readonly GameplayTag LavaDamage = GameplayTag.Get("Damage.Fire.StatModifierMathTestsLava");

    private static StatModifierComponent HalvedIncomingDamage(GameplayTag conditionTag) =>
        new(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: false, -0.5f, FrameDeadline.Never, ActionSource.Admin, conditionTag);

    [TestMethod]
    public void AFireConditionedModifier_AppliesToAFirePortionAndItsDescendants_WithOrWithoutMagic()
    {
        var pool = CreatePool();
        pool.Add(0, HalvedIncomingDamage(GameTags.DamageFire));

        Assert.AreEqual(50f, StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 100f, new ModifierConditionTags(GameplayTagSet.Empty, GameTags.DamageFire)), "A torch's plain fire.");
        Assert.AreEqual(50f, StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 100f, new ModifierConditionTags([GameTags.Magic], GameTags.DamageFire)), "A fireball's magical fire.");
        Assert.AreEqual(50f, StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 100f, new ModifierConditionTags(GameplayTagSet.Empty, LavaDamage)), "A child of Damage.Fire.");
        Assert.AreEqual(100f, StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 100f, new ModifierConditionTags(GameplayTagSet.Empty, GameTags.DamagePoison)));
        Assert.AreEqual(100f, StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 100f, new ModifierConditionTags([GameTags.DamageFire], GameTags.DamagePoison)), "A Damage condition is matched against the portion's type, never the activation's tags.");
        Assert.AreEqual(100f, StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 100f, new ModifierConditionTags([GameTags.DamageFire])), "No portion: not damage.");
    }

    [TestMethod]
    public void AMagicConditionedModifier_AppliesToMagicalFire_ButNotPlainFire()
    {
        var pool = CreatePool();
        pool.Add(0, HalvedIncomingDamage(GameTags.Magic));

        Assert.AreEqual(50f, StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 100f, new ModifierConditionTags([GameTags.Magic], GameTags.DamageFire)), "A fireball.");
        Assert.AreEqual(50f, StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 100f, TestContent.Action(BuiltInActionIds.MagicMissile).Tags), "Magic Missile: Damage.Energy + Magic.");
        Assert.AreEqual(100f, StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.IncomingDamage, 100f, new ModifierConditionTags(GameplayTagSet.Empty, GameTags.DamageFire)), "A torch.");
    }

    private static readonly GameplayTag[] MixedHitTypes = [GameTags.DamageFire, GameTags.DamagePhysicalSlashing, GameTags.DamageLightning, GameTags.DamagePoison, LavaDamage];

    private static readonly float[] MixedHitAmounts = [100f, 40f, 30f, 10f, 25f];

    private static StatModifierComponent ConditionedModifier(StatModifierTarget target, StatModifierOperation operation, float magnitude, GameplayTag conditionTag) =>
        new(target, operation, magnitude >= 0 ? StatModifierPolarity.Buff : StatModifierPolarity.Debuff, canModify: false, magnitude, FrameDeadline.Never, ActionSource.Admin, conditionTag);

    private static MultiComponentPool<StatModifierComponent> PoolWithMixedConditions(StatModifierTarget target)
    {
        var pool = CreatePool();
        pool.Add(0, Modifier(target, StatModifierOperation.Additive, 3f));
        pool.Add(0, Modifier(target, StatModifierOperation.Multiplicative, -0.1f));
        pool.Add(0, ConditionedModifier(target, StatModifierOperation.Multiplicative, -0.5f, GameTags.Magic));
        pool.Add(0, ConditionedModifier(target, StatModifierOperation.Multiplicative, -0.25f, GameTags.DamageFire));
        pool.Add(0, ConditionedModifier(target, StatModifierOperation.Multiplicative, -0.5f, GameTags.DamageFire));
        pool.Add(0, ConditionedModifier(target, StatModifierOperation.Multiplicative, 0.5f, GameTags.DamagePhysical));
        pool.Add(0, ConditionedModifier(target, StatModifierOperation.Multiplicative, 0.25f, GameTags.DamagePhysical));
        pool.Add(0, ConditionedModifier(target, StatModifierOperation.Additive, 2f, GameTags.DamageLightning));
        pool.Add(0, ConditionedModifier(target, StatModifierOperation.Additive, 7f, GameTags.Spell));
        pool.Add(0, Modifier(StatModifierTarget.HealthRegen, StatModifierOperation.Additive, 999f));
        return pool;
    }

    [TestMethod]
    public void GetEffectiveValues_ForAHitsPortions_MatchesGetEffectiveValuePerPortion()
    {
        var pool = PoolWithMixedConditions(StatModifierTarget.OutgoingDamage);
        GameplayTagSet activationTags = [GameTags.Magic];
        var amounts = (float[])MixedHitAmounts.Clone();

        StatModifierMath.GetEffectiveValues(pool, 0, StatModifierTarget.OutgoingDamage, activationTags, MixedHitTypes, amounts);

        for (var portion = 0; portion < MixedHitTypes.Length; portion++)
        {
            var expected = StatModifierMath.GetEffectiveValue(pool, 0, StatModifierTarget.OutgoingDamage, MixedHitAmounts[portion], new ModifierConditionTags(activationTags, MixedHitTypes[portion]));
            Assert.AreEqual(expected, amounts[portion], 0.0001f, MixedHitTypes[portion].ToString());
        }
    }

    [TestMethod]
    public void GetIncomingDamage_ForAHitsPortions_MatchesGetIncomingDamagePerPortion()
    {
        var pool = PoolWithMixedConditions(StatModifierTarget.IncomingDamage);
        GameplayTagSet activationTags = [GameTags.Magic];
        var amounts = (float[])MixedHitAmounts.Clone();

        StatModifierMath.GetIncomingDamage(pool, 0, activationTags, MixedHitTypes, amounts);

        for (var portion = 0; portion < MixedHitTypes.Length; portion++)
        {
            var expected = StatModifierMath.GetIncomingDamage(pool, 0, MixedHitAmounts[portion], new ModifierConditionTags(activationTags, MixedHitTypes[portion]));
            Assert.AreEqual(expected, amounts[portion], 0.0001f, MixedHitTypes[portion].ToString());
        }
    }

    [TestMethod]
    public void GetIncomingDamage_ForAHitsPortions_LeavesAmountsAsTheyAre_WithNoModifiers()
    {
        var amounts = (float[])MixedHitAmounts.Clone();

        StatModifierMath.GetIncomingDamage(CreatePool(), 0, [GameTags.Magic], MixedHitTypes, amounts);

        CollectionAssert.AreEqual(MixedHitAmounts, amounts);
    }

    [TestMethod]
    public void AConditionedModifier_IsLeftOutOfTheUnconditionalSums()
    {
        var pool = CreatePool();
        pool.Add(0, HalvedIncomingDamage(GameTags.DamageFire));
        pool.Add(0, Modifier(StatModifierTarget.IncomingDamage, StatModifierOperation.Additive, 3f));

        StatModifierMath.GetSums(pool, 0, StatModifierTarget.IncomingDamage, out var additiveSum, out var multiplicativeSum);

        Assert.AreEqual(3f, additiveSum);
        Assert.AreEqual(0f, multiplicativeSum);
    }
}
