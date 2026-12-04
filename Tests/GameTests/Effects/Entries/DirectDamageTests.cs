using Engine.ECS.Entities;
using Game.Effects;
using Game.Effects.Entries;
using Engine.ECS.Systems;
using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.Events;
using Engine.Math;
using Engine.Tags;
using Game.Modules;
using Game.Modules.Actions;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Tags;
using Game.World;

namespace Tests.GameTests.Effects.Entries;

/// <summary>Covers DirectDamage's OutgoingDamage pass, including a GameTags.DeliveryMelee-conditional modifier (StatModifierComponent.ConditionTag) -- the generic mechanism BodyPartEffectsSystem's own Arm/Hand penalty now uses.</summary>
[TestClass]
public sealed class DirectDamageTests
{
    private const int SourceEntityId = 1;
    private const int TargetEntityId = 2;

    /// <summary>Fixes both the damage roll and the crit roll -- MinFlatDamage/MaxFlatDamage are always equal in these tests, so Next(min, max+1) is deterministic regardless; NextDouble always returns 1.0, comfortably above any crit chance.</summary>
    private sealed class DeterministicRandom : Random
    {
        public override double NextDouble() => 1.0;
    }

    private static (ComponentManager ComponentManager, EffectContext Context) Build(GameplayTagSet activatorTags)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));

        var health = componentManager.GetPackedPool<SimpleHealthComponent>();
        health.Add(TargetEntityId, new SimpleHealthComponent(currentHealth: 100, baseMaximumHealth: 100));

        var context = TestActionEffects.Context(
            SourceEntityId: SourceEntityId,
            TargetEntityId: TargetEntityId,
            Health: health,
            EventBus: new EventBus(),
            MathUtility: new MathUtility(new DeterministicRandom()),
            ComponentManager: componentManager,
            EntityKeys: new EntityKeys(),
            ActivatorName: "Test",
            ActivatorTags: activatorTags, Now: 0,
            StatModifiers: componentManager.GetMultiPool<StatModifierComponent>());

        return (componentManager, context);
    }

    /// <summary>Complex-health counterpart to Build -- a body-parts pool instead of SimpleHealthComponent, for BodyPartTargetMode.All/LowestPercentage coverage.</summary>
    private static (ComponentManager ComponentManager, EffectContext Context) BuildComplex(GameplayTagSet activatorTags, params (string Name, BodyPartType Type, float Current, ushort Max, bool Vital)[] parts)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));

        var bodyParts = BodyPartTestWorld.WithParts(componentManager, TargetEntityId, parts).BodyParts;

        var context = TestActionEffects.Context(
            SourceEntityId: SourceEntityId,
            TargetEntityId: TargetEntityId,
            Health: componentManager.GetPackedPool<SimpleHealthComponent>(),
            EventBus: new EventBus(),
            MathUtility: new MathUtility(new DeterministicRandom()),
            ComponentManager: componentManager,
            EntityKeys: new EntityKeys(),
            ActivatorName: "Test",
            ActivatorTags: activatorTags, Now: 0,
            StatModifiers: componentManager.GetMultiPool<StatModifierComponent>(),
            BodyParts: bodyParts);

        return (componentManager, context);
    }

    [TestMethod]
    public void Apply_PercentOfMaxHealth_AddsFlatAndPercentTogether()
    {
        var (componentManager, context) = Build([GameTags.ActionAttack]);

        new DirectDamage(GameTags.DamagePhysical, 10, 10, percentageDamage: 0.2f).Apply(context);

        Assert.AreEqual(70f, componentManager.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth, "10 flat + 20% of 100 max health = 30 damage.");
    }

    [TestMethod]
    public void Apply_OutgoingDamageMeleeConditionalBuff_IncreasesMeleeDamageOnly()
    {
        var (melee, meleeContext) = Build([GameTags.DeliveryMelee, GameTags.ActionAttack]);
        melee.GetMultiPool<StatModifierComponent>().Add(SourceEntityId, new StatModifierComponent(
            StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: false, magnitude: 0.10f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(SourceEntityId), GameTags.DeliveryMelee));
        new DirectDamage(GameTags.DamagePhysical, 20, 20).Apply(meleeContext);
        Assert.AreEqual(78f, melee.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth, "20 * 1.10 = 22 melee damage.");

        var (spell, spellContext) = Build([GameTags.Spell, GameTags.ActionAttack]);
        spell.GetMultiPool<StatModifierComponent>().Add(SourceEntityId, new StatModifierComponent(
            StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: false, magnitude: 0.10f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(SourceEntityId), GameTags.DeliveryMelee));
        new DirectDamage(GameTags.DamagePhysical, 20, 20).Apply(spellContext);
        Assert.AreEqual(80f, spell.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth, "A non-melee action must be untouched by the melee-only buff -- full 20 damage.");
    }

    [TestMethod]
    public void Apply_IncomingDamageMeleeConditionalDebuff_ReducesMeleeDamageOnly()
    {
        var (melee, meleeContext) = Build([GameTags.DeliveryMelee, GameTags.ActionAttack]);
        melee.GetMultiPool<StatModifierComponent>().Add(TargetEntityId, new StatModifierComponent(
            StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: false, magnitude: -0.30f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(TargetEntityId), GameTags.DeliveryMelee));
        new DirectDamage(GameTags.DamagePhysical, 20, 20).Apply(meleeContext);
        Assert.AreEqual(86f, melee.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth, "20 * 0.70 = 14 melee damage taken.");

        var (spell, spellContext) = Build([GameTags.Spell, GameTags.ActionAttack]);
        spell.GetMultiPool<StatModifierComponent>().Add(TargetEntityId, new StatModifierComponent(
            StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: false, magnitude: -0.30f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(TargetEntityId), GameTags.DeliveryMelee));
        new DirectDamage(GameTags.DamagePhysical, 20, 20).Apply(spellContext);
        Assert.AreEqual(80f, spell.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth, "A non-melee hit must take the melee-only reduction's full, unreduced 20 damage.");
    }

    [TestMethod]
    public void Apply_IncomingDamageUnconditionalDebuff_ReducesDamageRegardlessOfTags()
    {
        var (melee, meleeContext) = Build([GameTags.DeliveryMelee, GameTags.ActionAttack]);
        melee.GetMultiPool<StatModifierComponent>().Add(TargetEntityId, new StatModifierComponent(
            StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: false, magnitude: -0.05f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(TargetEntityId)));
        new DirectDamage(GameTags.DamagePhysical, 20, 20).Apply(meleeContext);
        Assert.AreEqual(81f, melee.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth, "20 * 0.95 = 19 melee damage taken.");

        var (spell, spellContext) = Build([GameTags.Spell, GameTags.ActionAttack]);
        spell.GetMultiPool<StatModifierComponent>().Add(TargetEntityId, new StatModifierComponent(
            StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: false, magnitude: -0.05f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(TargetEntityId)));
        new DirectDamage(GameTags.DamagePhysical, 20, 20).Apply(spellContext);
        Assert.AreEqual(81f, spell.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth, "Unconditional -- a non-melee hit is reduced the same way.");
    }

    [TestMethod]
    public void Apply_BodyPartTargetModeAll_SplitsTotalEvenlyAcrossParts()
    {
        var (componentManager, context) = BuildComplex(
            [GameTags.ActionAttack],
            ("Head", BodyPartType.Head, 40, 40, true),
            ("Torso", BodyPartType.Torso, 60, 60, true));

        new DirectDamage(GameTags.DamagePhysical, 20, 20, bodyPartTargetMode: BodyPartTargetMode.All).Apply(context);

        var bodyParts = context.Services.BodyParts;
        HealthQueries.TryGetTotals(componentManager.GetPackedPool<SimpleHealthComponent>(), bodyParts, componentManager.GetMultiPool<StatModifierComponent>(), TargetEntityId, out var current, out _);
        Assert.AreEqual(80f, current, "20 total damage / 2 parts = 10 each, regardless of each part's own max health -- Head 40-10=30, Torso 60-10=50, total 80.");
    }

    [TestMethod]
    public void Apply_MeleeTagWithConditionalOutgoingDamageDebuff_ReducesDamage()
    {
        var (componentManager, context) = Build([GameTags.DeliveryMelee, GameTags.ActionAttack]);
        // -50% multiplicative debuff scoped to GameTags.DeliveryMelee -- the same shape BodyPartEffectsSystem grants for a damaged arm.
        componentManager.GetMultiPool<StatModifierComponent>().Add(SourceEntityId, new StatModifierComponent(
            StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff, canModify: false, magnitude: -0.5f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(SourceEntityId), GameTags.DeliveryMelee));

        new DirectDamage(GameTags.DamagePhysical, 20, 20).Apply(context);

        Assert.AreEqual(90f, componentManager.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth, "20 base damage * 0.5x = 10 damage.");
    }

    [TestMethod]
    public void Apply_NoMeleeTag_MeleeConditionalOutgoingDamageDebuffHasNoEffect()
    {
        var (componentManager, context) = Build([GameTags.Spell, GameTags.ActionAttack]);
        componentManager.GetMultiPool<StatModifierComponent>().Add(SourceEntityId, new StatModifierComponent(
            StatModifierTarget.OutgoingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff, canModify: false, magnitude: -0.5f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(SourceEntityId), GameTags.DeliveryMelee));

        new DirectDamage(GameTags.DamagePhysical, 20, 20).Apply(context);

        Assert.AreEqual(80f, componentManager.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth, "A non-melee action's damage must be untouched by a GameTags.DeliveryMelee-conditional modifier -- full 20 damage.");
    }

    private sealed class AlwaysCritRandom : Random
    {
        public override double NextDouble() => 0.0;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Apply_FloatingTextCarriesWhetherTheHitWasCritical(bool isCritical)
    {
        var (_, context) = Build([]);
        var floatingText = new TestFloatingText().Place(TargetEntityId, Game.Modules.ProcessingTier.Components.ProcessingTierLevel.Local);
        context = context with
        {
            Services = context.Services with
            {
                MathUtility = isCritical ? new MathUtility(new AlwaysCritRandom()) : context.Services.MathUtility,
                FloatingTextFeed = floatingText.Feed,
            },
        };

        new DirectDamage(GameTags.DamagePhysical, 10, 10).Apply(context);

        var published = floatingText.Published.Single();
        Assert.AreEqual(isCritical ? FloatingTextFlags.Critical : FloatingTextFlags.None, published.Flags);
        Assert.AreEqual(isCritical ? 10 * CritMath.BaseCritMultiplier : 10, published.Amount, 0.001f);
    }

    [TestMethod]
    [DataRow(true, 1)]
    [DataRow(false, 0)]
    public void Apply_AHitEveryPortionOfWhichAnImmunityStops_IsRefused_AndReportedOnlyWhenItAnnouncesRefusal(bool announcesRefusal, int expectedBlockedEvents)
    {
        var (componentManager, context) = Build([]);
        TestImmunities.GrantPermanent(componentManager, TargetEntityId, Game.Modules.Immunity.BuiltInImmunityIds.Fire);
        var blockedEvents = 0;
        context.Services.EventBus.Subscribe<Game.Modules.Immunity.DamageImmunityBlockedEvent>(_ => blockedEvents++);
        context = context with { Services = context.Services with { PlayerQuery = new TestPlayerQuery(TargetEntityId) }, AnnouncesRefusal = announcesRefusal };

        var outcome = new DirectDamage(GameTags.DamageFire, 10, 10).Apply(context);

        Assert.AreEqual(EffectOutcome.Refused, outcome);
        Assert.AreEqual(expectedBlockedEvents, blockedEvents);
        Assert.AreEqual(100f, componentManager.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth);
    }

    [TestMethod]
    public void Apply_AHitWithAPortionTheTargetIsntImmuneTo_IsApplied_AndLandsOnlyThatPortion()
    {
        var (componentManager, context) = Build([]);
        TestImmunities.GrantPermanent(componentManager, TargetEntityId, Game.Modules.Immunity.BuiltInImmunityIds.Fire);

        var outcome = new DirectDamage([new DamagePortion(GameTags.DamageFire, 10, 10), new DamagePortion(GameTags.DamagePhysicalBlunt, 4, 4)]).Apply(context);

        Assert.AreEqual(EffectOutcome.Applied, outcome);
        Assert.AreEqual(96f, componentManager.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth);
    }
}
