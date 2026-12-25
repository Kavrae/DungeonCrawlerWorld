using Engine.ECS.Components;
using Engine.Tags;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Immunity;
using Game.Modules.StatModifiers;
using Game.Modules.StatusEffects;
using Game.Tags;

namespace Tests.GameTests.Effects;

/// <summary>Whether effects help or hurt, on their own and on a player with immunities.</summary>
[TestClass]
public sealed class EffectBearingTests
{
    private const int PlayerEntityId = 3;

    private static readonly DirectDamage FireHit = new(GameTags.DamageFire, 5, 5);
    private static readonly DirectHeal Heal = new(0f, FlatAmount: 1);
    private static readonly StatusEffectGrant Burning = new(StatusEffectType.Burning);

    private static IReadOnlyList<Effect> Effects(params IEffectEntry[] entries) => [new Effect(entries)];

    private static StatModifierGrant Modifier(StatModifierTarget target, StatModifierPolarity polarity) =>
        new(target, StatModifierOperation.Multiplicative, polarity, CanModify: true, 0.5f, DurationFrames: 60);

    private static DamageImmunities ImmuneTo(params Guid[] immunityIds)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(16, 16));
        foreach (var immunityId in immunityIds)
        {
            TestImmunities.GrantPermanent(componentManager, PlayerEntityId, immunityId);
        }

        return TestImmunities.DamageImmunitiesOf(componentManager);
    }

    private static EffectBearing OnPlayer(DamageImmunities immunities, params IEffectEntry[] entries) =>
        EffectBearings.OnPlayer(Effects(entries), PlayerEntityId, in immunities);

    [TestMethod]
    public void AnyHarmfulEntry_MakesEffectsHarmful_WhateverTheOrder()
    {
        Assert.AreEqual(EffectBearing.Harmful, EffectBearings.Of(Effects(Heal, FireHit)));
        Assert.AreEqual(EffectBearing.Harmful, EffectBearings.Of(Effects(FireHit, Heal)));
        Assert.AreEqual(EffectBearing.Beneficial, EffectBearings.Of(Effects(new LayerChange(LayerDirection.Up), Heal)));
        Assert.AreEqual(EffectBearing.Neutral, EffectBearings.Of([]));
    }

    [TestMethod]
    public void AChainedEffect_FollowsWhatItTriggers()
    {
        Assert.AreEqual(EffectBearing.Beneficial, new ChainedEffect(1f, Effects(Heal)).Bearing);
        Assert.AreEqual(EffectBearing.Harmful, new ChainedEffect(1f, Effects(new ChainedEffect(1f, Effects(Heal, FireHit)))).Bearing);
        Assert.AreEqual(EffectBearing.Neutral, OnPlayer(ImmuneTo(BuiltInImmunityIds.Fire), new ChainedEffect(1f, Effects(FireHit))));
    }

    [TestMethod]
    public void AModifier_FollowsItsPolarity_AndACureIsTheOppositeOfWhatItEnds()
    {
        Assert.AreEqual(EffectBearing.Beneficial, Modifier(StatModifierTarget.OutgoingDamage, StatModifierPolarity.Buff).Bearing);
        Assert.AreEqual(EffectBearing.Harmful, Modifier(StatModifierTarget.OutgoingDamage, StatModifierPolarity.Debuff).Bearing);
        Assert.AreEqual(EffectBearing.Beneficial, new StatusEffectRemoval(StatusEffectType.Poison).Bearing);
    }

    [TestMethod]
    public void AnNpcDriveModifier_IsHarmful_ButNothingToThePlayer()
    {
        var fear = Modifier(StatModifierTarget.BehaviorCaution, StatModifierPolarity.Debuff);

        Assert.AreEqual(EffectBearing.Harmful, fear.Bearing);
        Assert.AreEqual(EffectBearing.Neutral, OnPlayer(ImmuneTo(), fear));
        Assert.AreEqual(EffectBearing.Harmful, OnPlayer(ImmuneTo(), Modifier(StatModifierTarget.OutgoingDamage, StatModifierPolarity.Debuff)));
    }

    [TestMethod]
    public void WhatThePlayerIsImmuneTo_CountsForNothing()
    {
        var immuneToFire = ImmuneTo(BuiltInImmunityIds.Fire);

        Assert.AreEqual(EffectBearing.Neutral, OnPlayer(immuneToFire, FireHit, Burning));
        Assert.AreEqual(EffectBearing.Harmful, OnPlayer(immuneToFire, FireHit, new StatusEffectGrant(StatusEffectType.Poison)));
        Assert.AreEqual(EffectBearing.Beneficial, OnPlayer(immuneToFire, FireHit, Heal), "Only the heal is left.");
        Assert.AreEqual(EffectBearing.Harmful, OnPlayer(ImmuneTo(BuiltInImmunityIds.Toxic), FireHit, Burning));
    }

    [TestMethod]
    public void AHitOfSeveralTypes_IsHarmfulUntilEveryPortionIsStopped()
    {
        var hit = new DirectDamage([new DamagePortion(GameTags.DamageFire, 5, 5), new DamagePortion(GameTags.DamageToxic, 5, 5)]);

        Assert.AreEqual(EffectBearing.Harmful, OnPlayer(ImmuneTo(BuiltInImmunityIds.Fire), hit));
        Assert.AreEqual(EffectBearing.Neutral, OnPlayer(ImmuneTo(BuiltInImmunityIds.Fire, BuiltInImmunityIds.Toxic), hit));
    }
}
