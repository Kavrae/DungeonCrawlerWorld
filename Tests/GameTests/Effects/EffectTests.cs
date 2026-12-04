using Engine.ECS.Entities;
using Engine.ECS.Components;
using Game.Effects;
using Game.Effects.Entries;
using Engine.ECS.Components.Stores;
using Engine.Events;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Health;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Tags;

using Tests.GameTests.Blueprints;

namespace Tests.GameTests.Effects;

/// <summary>
/// Focused coverage for the new composable entry types this plan introduced, exercised directly
/// against IEffectEntry.Apply rather than only indirectly through ActivationEffectResolver/
/// ItemActivationSystem -- these are now the real unit of shared behavior.
/// </summary>
[TestClass]
public sealed class EffectTests
{
    private const int SourceEntityId = 1;
    private const int TargetEntityId = 2;

    /// <summary>Always rolls a crit/always triggers a chain -- NextDouble always returns 0.0.</summary>
    private sealed class AlwaysCritRandom : Random
    {
        public override double NextDouble() => 0.0;
    }

    /// <summary>Never rolls a crit/never triggers a chain -- NextDouble always returns 1.0.</summary>
    private sealed class NeverCritRandom : Random
    {
        public override double NextDouble() => 1.0;
    }

    private static (ComponentManager ComponentManager, PackedComponentPool<SimpleHealthComponent> Health, EventBus EventBus) Build()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));
        return (componentManager, componentManager.GetPackedPool<SimpleHealthComponent>(), new EventBus());
    }

    private static EffectContext Context(
        ComponentManager componentManager,
        PackedComponentPool<SimpleHealthComponent> health,
        EventBus eventBus,
        MathUtility mathUtility,
        MultiComponentPool<StatModifierComponent>? statModifiers = null) =>
        TestActionEffects.Context(SourceEntityId, TargetEntityId, health, eventBus, mathUtility, componentManager, new EntityKeys(), "Test Action", ActivatorTags: [], Now: 0, StatModifiers: statModifiers);

    [TestMethod]
    public void DirectDamage_RollsWithinMinMaxRange_WhenNoOverride()
    {
        var (componentManager, health, eventBus) = Build();
        health.Add(TargetEntityId, new SimpleHealthComponent(100, 100));
        var mathUtility = new MathUtility(new NeverCritRandom());

        new DirectDamage(GameTags.DamagePhysical, 10, 10).Apply(Context(componentManager, health, eventBus, mathUtility));

        Assert.AreEqual(90, health.GetReadonly(TargetEntityId).CurrentHealth);
    }

    [TestMethod]
    public void DirectDamage_CritRoll_MultipliesTheFullyScaledResult()
    {
        var (componentManager, health, eventBus) = Build();
        health.Add(TargetEntityId, new SimpleHealthComponent(100, 100));
        var mathUtility = new MathUtility(new AlwaysCritRandom());

        new DirectDamage(GameTags.DamagePhysical, 10, 10).Apply(Context(componentManager, health, eventBus, mathUtility));

        // 10 base * CritMath.BaseCritMultiplier (3x) = 30.
        Assert.AreEqual(70, health.GetReadonly(TargetEntityId).CurrentHealth);
    }

    [TestMethod]
    public void DirectDamage_ZeroBaseAmount_DoesNothing()
    {
        var (componentManager, health, eventBus) = Build();
        health.Add(TargetEntityId, new SimpleHealthComponent(100, 100));
        var mathUtility = new MathUtility(new NeverCritRandom());

        new DirectDamage(GameTags.DamagePhysical, 0, 0).Apply(Context(componentManager, health, eventBus, mathUtility));

        Assert.AreEqual(100, health.GetReadonly(TargetEntityId).CurrentHealth);
    }

    [TestMethod]
    public void DirectDamage_ComplexTarget_LandsOnExactlyOneBodyPart()
    {
        var (componentManager, health, eventBus) = Build();
        var bodyParts = BodyPartTestWorld.WithParts(componentManager, TargetEntityId, ("Torso", BodyPartType.Torso, 100, 100, true)).BodyParts;
        var mathUtility = new MathUtility(new NeverCritRandom());
        var context0 = Context(componentManager, health, eventBus, mathUtility);
        var context = context0 with { Services = context0.Services with { BodyParts = bodyParts } };

        new DirectDamage(GameTags.DamagePhysical, 10, 10).Apply(context);

        bodyParts.TryGet(TargetEntityId, 0, out var part);
        Assert.AreEqual("Torso", part.Name);
        Assert.AreEqual(90, part.CurrentHealth);
    }

    /// <summary>Mirrors DirectDamage_ComplexTarget_LandsOnExactlyOneBodyPart's fixture-building style -- proves BodyPart actually reaches HealthDamage.Apply as a BodyPartTargetRule, the same path MagicMissileAction's own Head-targeting relies on.</summary>
    [TestMethod]
    public void DirectDamage_BodyPartTypeNamed_LandsOnThatTypeAgainstComplexTarget()
    {
        var (componentManager, health, eventBus) = Build();
        var bodyParts = BodyPartTestWorld.WithParts(componentManager, TargetEntityId, ("Head", BodyPartType.Head, 30, 30, true), ("Torso", BodyPartType.Torso, 100, 100, true)).BodyParts;
        var mathUtility = new MathUtility(new NeverCritRandom());
        var context0 = Context(componentManager, health, eventBus, mathUtility);
        var context = context0 with { Services = context0.Services with { BodyParts = bodyParts } };

        new DirectDamage(GameTags.DamagePhysical, 10, 10, bodyPart: BodyPartTargeting.Of(BodyPartType.Head)).Apply(context);

        bodyParts.TryGet(TargetEntityId, BodyPartSelection.PickByType(bodyParts, TargetEntityId, BodyPartType.Head), out var head);
        Assert.AreEqual(20, head.CurrentHealth);
        bodyParts.TryGet(TargetEntityId, BodyPartSelection.PickByType(bodyParts, TargetEntityId, BodyPartType.Torso), out var torso);
        Assert.AreEqual(100, torso.CurrentHealth, "Torso must be untouched -- the hit landed on Head.");
    }

    [TestMethod]
    public void DirectHeal_ComplexTarget_SplitsOneTotalEvenlyAcrossParts_InsteadOfPerPartFraction()
    {
        var (componentManager, health, eventBus) = Build();
        var bodyParts = BodyPartTestWorld.WithParts(componentManager, TargetEntityId, ("Head", BodyPartType.Head, 10, 20, true), ("Torso", BodyPartType.Torso, 30, 60, true)).BodyParts;
        var mathUtility = new MathUtility();
        var context0 = Context(componentManager, health, eventBus, mathUtility);
        var context = context0 with { Services = context0.Services with { BodyParts = bodyParts } };

        new DirectHeal(0.5f).Apply(context);

        // Total = 50% of the entity's overall max (20+60=80) = 40, split evenly across 2 parts =
        // 20 each -- Head: 10+20=30, clamped to its own max of 20. Torso: 30+20=50 (under its max of 60).
        foreach (var part in bodyParts.Parts(TargetEntityId))
        {
            var expected = part.Name == "Head" ? 20f : 50f;
            Assert.AreEqual(expected, part.CurrentHealth, $"Part {part.Name} should have received an equal absolute share of the total heal, clamped at its own max.");
        }
    }

    [TestMethod]
    public void StatModifierGrant_LandsOnTargetEntityNotSourceEntity()
    {
        var (componentManager, health, eventBus) = Build();
        var statModifiers = componentManager.GetMultiPool<StatModifierComponent>();
        var mathUtility = new MathUtility();
        var entry = new StatModifierGrant(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, StatModifierPolarity.Buff, CanModify: true, Magnitude: 5f, DurationFrames: 60);

        entry.Apply(Context(componentManager, health, eventBus, mathUtility, statModifiers));

        Assert.AreEqual(5f, StatModifierMath.GetEffectiveValue(statModifiers, TargetEntityId, StatModifierTarget.OutgoingDamage, 0f));
        Assert.AreEqual(0f, StatModifierMath.GetEffectiveValue(statModifiers, SourceEntityId, StatModifierTarget.OutgoingDamage, 0f));
    }

    /// <summary>A caller that wants to buff the caster itself does so via a Self-shaped TargetingSpec, which resolves TargetEntityId to the caster -- not by anything StatModifierGrant itself does with SourceEntityId.</summary>
    [TestMethod]
    public void StatModifierGrant_SourceAndTargetAreSameEntity_LandsOnThatEntity()
    {
        var (componentManager, health, eventBus) = Build();
        var statModifiers = componentManager.GetMultiPool<StatModifierComponent>();
        var mathUtility = new MathUtility();
        var entry = new StatModifierGrant(StatModifierTarget.CritChance, StatModifierOperation.Additive, StatModifierPolarity.Buff, CanModify: true, Magnitude: 0.5f, DurationFrames: 60);
        var context = Context(componentManager, health, eventBus, mathUtility, statModifiers) with { TargetEntityId = SourceEntityId };

        entry.Apply(context);

        Assert.AreEqual(0.5f, StatModifierMath.GetEffectiveValue(statModifiers, SourceEntityId, StatModifierTarget.CritChance, 0f));
    }

    [TestMethod]
    public void ChainedEffect_TriggerRolled_AppliesAllTriggeredEffectsInOrder()
    {
        var (componentManager, health, eventBus) = Build();
        health.Add(TargetEntityId, new SimpleHealthComponent(currentHealth: 10, baseMaximumHealth: 100));
        var mathUtility = new MathUtility(new AlwaysCritRandom()); // NextDouble() -> 0.0, always below TriggerChance.
        // DirectHeal, not DirectDamage -- AlwaysCritRandom would also force every nested
        // damage roll to crit, coupling this test to crit math it isn't trying to exercise.
        Effect[] triggered = [new([new DirectHeal(0.1f)]), new([new DirectHeal(0.1f)])];

        new ChainedEffect(TriggerChance: 1f, TriggeredEffects: triggered).Apply(Context(componentManager, health, eventBus, mathUtility));

        // Two 10%-of-100-max heals from CurrentHealth 10: 10 -> 20 -> 30.
        Assert.AreEqual(30, health.GetReadonly(TargetEntityId).CurrentHealth, "Both triggered Effects must apply.");
    }

    [TestMethod]
    public void ChainedEffect_TriggerNotRolled_DoesNothing()
    {
        var (componentManager, health, eventBus) = Build();
        health.Add(TargetEntityId, new SimpleHealthComponent(100, 100));
        var mathUtility = new MathUtility(new NeverCritRandom());
        Effect[] triggered = [new([new DirectDamage(GameTags.DamagePhysical, 5, 5)])];

        new ChainedEffect(TriggerChance: 0.5f, TriggeredEffects: triggered).Apply(Context(componentManager, health, eventBus, mathUtility));

        Assert.AreEqual(100, health.GetReadonly(TargetEntityId).CurrentHealth);
    }

    /// <summary>MaxChainDepth guards the same failure mode WoW/PoE explicitly design around: a proc that (directly or via a longer cycle) triggers itself.</summary>
    [TestMethod]
    public void ChainedEffect_SelfReferentialChain_TerminatesInsteadOfRecursingForever()
    {
        var (componentManager, health, eventBus) = Build();
        health.Add(TargetEntityId, new SimpleHealthComponent(100, 100));
        var mathUtility = new MathUtility(new AlwaysCritRandom());

        List<IEffectEntry> entries = [];
        var selfEffect = new Effect(entries);
        var selfChain = new ChainedEffect(TriggerChance: 1f, TriggeredEffects: [selfEffect]);
        entries.Add(selfChain);

        selfChain.Apply(Context(componentManager, health, eventBus, mathUtility));
    }

    [TestMethod]
    public void EffectSequence_MultipleEffects_AppliesAllInOrder()
    {
        var (componentManager, health, eventBus) = Build();
        health.Add(TargetEntityId, new SimpleHealthComponent(100, 100));
        var mathUtility = new MathUtility(new NeverCritRandom());
        Effect[] effects = [new([new DirectDamage(GameTags.DamagePhysical, 5, 5)]), new([new DirectDamage(GameTags.DamagePhysical, 5, 5)])];

        EffectSequence.Apply(effects, Context(componentManager, health, eventBus, mathUtility));

        Assert.AreEqual(90, health.GetReadonly(TargetEntityId).CurrentHealth);
    }
}
