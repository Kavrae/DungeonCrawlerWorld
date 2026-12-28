using Engine.ECS.Entities;
using Game.Effects;
using Game.Effects.Entries;
using Engine.ECS.Systems;
using Engine.ECS.Components;
using Engine.Events;
using Engine.Math;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;

namespace Tests.GameTests.Effects.Entries;

[TestClass]
public sealed class StatModifierGrantTests
{
    private const int SourceEntityId = 1;
    private const int TargetEntityId = 2;

    private static EffectContext BuildContext(ComponentManager componentManager, float durationScaleMultiplier) => TestActionEffects.Context(
        SourceEntityId: SourceEntityId,
        TargetEntityId: TargetEntityId,
        Health: componentManager.GetPackedPool<SimpleHealthComponent>(),
        EventBus: new EventBus(),
        MathUtility: new MathUtility(),
        ComponentManager: componentManager,
        EntityKeys: new EntityKeys(),
        ActivatorName: "Test",
        ActivatorTags: [], Now: 0,
        StatModifiers: componentManager.GetMultiPool<StatModifierComponent>(),
        DurationScaleMultiplier: durationScaleMultiplier);

    private static ComponentManager Build()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));
        return componentManager;
    }

    private static StatModifierComponent GetGrantedModifier(ComponentManager componentManager)
    {
        var pool = componentManager.GetMultiPool<StatModifierComponent>();
        var denseIndex = pool.GetFirstDenseIndex(TargetEntityId);
        Assert.AreNotEqual(-1, denseIndex, "Expected a StatModifierComponent to have been granted.");
        return pool.GetReadonlyByDenseIndex(denseIndex);
    }

    [TestMethod]
    public void Apply_DurationScaleMultiplierAboveOne_ScalesDurationFrames()
    {
        var componentManager = Build();
        var entry = new StatModifierGrant(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, StatModifierPolarity.Buff, CanModify: true, Magnitude: 1f, DurationFrames: 100);

        entry.Apply(BuildContext(componentManager, durationScaleMultiplier: 4.0f));

        Assert.AreEqual(400u, GetGrantedModifier(componentManager).ExpiresAtFrame);
    }

    [TestMethod]
    public void Apply_DefaultDurationScaleMultiplier_LeavesDurationFramesUnchanged()
    {
        var componentManager = Build();
        var entry = new StatModifierGrant(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, StatModifierPolarity.Buff, CanModify: true, Magnitude: 1f, DurationFrames: 100);

        entry.Apply(BuildContext(componentManager, durationScaleMultiplier: 1.0f));

        Assert.AreEqual(100u, GetGrantedModifier(componentManager).ExpiresAtFrame);
    }

    [TestMethod]
    public void Apply_PermanentDuration_IsNeverScaled()
    {
        var componentManager = Build();
        var entry = new StatModifierGrant(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, StatModifierPolarity.Buff, CanModify: true, Magnitude: 1f, DurationFrames: null);

        entry.Apply(BuildContext(componentManager, durationScaleMultiplier: 4.0f));

        Assert.AreEqual(FrameDeadline.Never, GetGrantedModifier(componentManager).ExpiresAtFrame, "Permanent.");
    }

    [TestMethod]
    public void Apply_DebuffGrantWithOutgoingDebuffDurationOnCaster_ScalesDuration()
    {
        var componentManager = Build();
        componentManager.GetMultiPool<StatModifierComponent>().Add(SourceEntityId, new StatModifierComponent(
            StatModifierTarget.OutgoingDebuffDuration, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff, canModify: false, magnitude: 1.0f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(SourceEntityId)));
        var entry = new StatModifierGrant(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff, CanModify: false, Magnitude: 0.1f, DurationFrames: 100);

        entry.Apply(BuildContext(componentManager, durationScaleMultiplier: 1.0f));

        Assert.AreEqual(200u, GetGrantedModifier(componentManager).ExpiresAtFrame, "100 * (1 + 1.0) = 200.");
    }

    [TestMethod]
    public void Apply_DebuffGrantWithIncomingDebuffDurationOnTarget_ScalesDuration()
    {
        var componentManager = Build();
        componentManager.GetMultiPool<StatModifierComponent>().Add(TargetEntityId, new StatModifierComponent(
            StatModifierTarget.IncomingDebuffDuration, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff, canModify: false, magnitude: -0.5f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(TargetEntityId)));
        var entry = new StatModifierGrant(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff, CanModify: false, Magnitude: 0.1f, DurationFrames: 100);

        entry.Apply(BuildContext(componentManager, durationScaleMultiplier: 1.0f));

        Assert.AreEqual(50u, GetGrantedModifier(componentManager).ExpiresAtFrame, "100 * (1 - 0.5) = 50 -- debuffs against the target expire faster.");
    }

    [TestMethod]
    public void Apply_BuffGrant_UsesBuffDurationTargetsNotDebuff()
    {
        var componentManager = Build();
        // Scoped to Debuff -- must have zero effect on this Buff-polarity grant.
        componentManager.GetMultiPool<StatModifierComponent>().Add(TargetEntityId, new StatModifierComponent(
            StatModifierTarget.IncomingDebuffDuration, StatModifierOperation.Multiplicative, StatModifierPolarity.Debuff, canModify: false, magnitude: -0.9f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(TargetEntityId)));
        componentManager.GetMultiPool<StatModifierComponent>().Add(TargetEntityId, new StatModifierComponent(
            StatModifierTarget.IncomingBuffDuration, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: false, magnitude: 0.5f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(TargetEntityId)));
        var entry = new StatModifierGrant(StatModifierTarget.OutgoingDamage, StatModifierOperation.Additive, StatModifierPolarity.Buff, CanModify: true, Magnitude: 1f, DurationFrames: 100);

        entry.Apply(BuildContext(componentManager, durationScaleMultiplier: 1.0f));

        Assert.AreEqual(150u, GetGrantedModifier(componentManager).ExpiresAtFrame, "100 * (1 + 0.5) = 150 -- the IncomingDebuffDuration modifier must not apply to a Buff grant.");
    }

    private static StatModifierGrant MaximumHealthGrant(float magnitude) =>
        new(StatModifierTarget.MaximumHealth, StatModifierOperation.Additive, StatModifierPolarity.Buff, CanModify: true, magnitude, DurationFrames: 100);

    private static float CurrentHealthOf(ComponentManager componentManager) =>
        componentManager.GetPackedPool<SimpleHealthComponent>().GetReadonly(TargetEntityId).CurrentHealth;

    [TestMethod]
    public void AMaximumHealthGrant_MovesCurrentHealthWithTheMaximum_AndARenewalMovesItNoFurther()
    {
        var componentManager = Build();
        componentManager.GetPackedPool<SimpleHealthComponent>().Add(TargetEntityId, new SimpleHealthComponent(currentHealth: 60, baseMaximumHealth: 100));
        var context = BuildContext(componentManager, durationScaleMultiplier: 1f);

        MaximumHealthGrant(50f).Apply(context);
        Assert.AreEqual(110f, CurrentHealthOf(componentManager), "40 short before, 40 short after.");

        MaximumHealthGrant(50f).Apply(context);
        Assert.AreEqual(110f, CurrentHealthOf(componentManager));
    }

    [TestMethod]
    public void AStrongerMaximumHealthGrant_AddsOnlyTheDifference_AndAWeakerOneNothing()
    {
        var componentManager = Build();
        componentManager.GetPackedPool<SimpleHealthComponent>().Add(TargetEntityId, new SimpleHealthComponent(currentHealth: 100, baseMaximumHealth: 100));
        var context = BuildContext(componentManager, durationScaleMultiplier: 1f);

        MaximumHealthGrant(20f).Apply(context);
        MaximumHealthGrant(50f).Apply(context);
        Assert.AreEqual(150f, CurrentHealthOf(componentManager));

        MaximumHealthGrant(10f).Apply(context);
        Assert.AreEqual(150f, CurrentHealthOf(componentManager));
    }

    [TestMethod]
    public void AMaximumHealthGrant_OnACorpse_GivesItNoHealth()
    {
        var componentManager = Build();
        componentManager.GetPackedPool<SimpleHealthComponent>().Add(TargetEntityId, new SimpleHealthComponent(currentHealth: 0, baseMaximumHealth: 100));
        componentManager.GetPackedPool<Game.Modules.Death.Components.DeadComponent>().Add(TargetEntityId, default);

        MaximumHealthGrant(50f).Apply(BuildContext(componentManager, durationScaleMultiplier: 1f));

        Assert.AreEqual(0f, CurrentHealthOf(componentManager));
    }

    [TestMethod]
    public void AnAbilityScoreGrant_RaisesTheStoredTotalAtOnce()
    {
        var componentManager = Build();
        Game.Modules.AbilityScores.AbilityScoreEffects.Grant(componentManager, TargetEntityId, Game.Modules.AbilityScores.AbilityScoreType.Strength, baseValue: 10);

        new StatModifierGrant(StatModifierTarget.Strength, StatModifierOperation.Additive, StatModifierPolarity.Buff, CanModify: true, Magnitude: 5f, DurationFrames: 100)
            .Apply(BuildContext(componentManager, durationScaleMultiplier: 1f));

        componentManager.GetPackedPool<Game.Modules.AbilityScores.Components.AbilityScoresComponent>().GetReadonly(TargetEntityId).TryGet(Game.Modules.AbilityScores.AbilityScoreType.Strength, out var strength);
        Assert.AreEqual(15, strength.Total);
    }
}
