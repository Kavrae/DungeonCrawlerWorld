using Engine.ECS.Components;
using Engine.ECS.Entities;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Health.Components;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;

namespace Tests.GameTests.Effects.Entries;

[TestClass]
public sealed class ImmunityGrantTests
{
    private const int SourceEntityId = 1;
    private const int TargetEntityId = 2;

    private static EffectContext BuildContext(ComponentManager componentManager, float durationScaleMultiplier = 1.0f, uint? heldGrantKey = null) => TestActionEffects.Context(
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
        DurationScaleMultiplier: durationScaleMultiplier) with { HeldGrantKey = heldGrantKey };

    private static ComponentManager Build() => BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));

    private static ImmunityComponent GetGrantedImmunity(ComponentManager componentManager)
    {
        var pool = componentManager.GetMultiPool<ImmunityComponent>();
        var denseIndex = pool.GetFirstDenseIndex(TargetEntityId);
        Assert.AreNotEqual(-1, denseIndex, "Expected an ImmunityComponent to have been granted.");
        return pool.GetReadonlyByDenseIndex(denseIndex);
    }

    [TestMethod]
    public void Apply_GrantsTheNamedImmunity_ForItsDuration()
    {
        var componentManager = Build();

        new ImmunityGrant(BuiltInImmunityIds.Fire, DurationFrames: 100).Apply(BuildContext(componentManager));

        var immunity = GetGrantedImmunity(componentManager);
        Assert.AreEqual(TestImmunities.Catalog.GetId(BuiltInImmunityIds.Fire), immunity.ImmunityId);
        Assert.AreEqual(100u, immunity.ExpiresAtFrame);
        Assert.IsTrue(Immunities.HasStatusImmunity(componentManager, TargetEntityId, Game.Modules.StatusEffects.StatusEffectType.Burning), "Fire's record lists Burning.");
    }

    [TestMethod]
    public void Apply_NullDuration_GrantsPermanentImmunity()
    {
        var componentManager = Build();

        new ImmunityGrant(BuiltInImmunityIds.Poison).Apply(BuildContext(componentManager));

        Assert.AreEqual(FrameDeadline.Never, GetGrantedImmunity(componentManager).ExpiresAtFrame);
    }

    [TestMethod]
    public void Apply_DurationScaleMultiplier_ScalesDurationFrames()
    {
        var componentManager = Build();

        new ImmunityGrant(BuiltInImmunityIds.Fire, DurationFrames: 100).Apply(BuildContext(componentManager, durationScaleMultiplier: 4.0f));

        Assert.AreEqual(400u, GetGrantedImmunity(componentManager).ExpiresAtFrame);
    }

    [TestMethod]
    public void Apply_IncomingBuffDurationOnTarget_ScalesDuration()
    {
        var componentManager = Build();
        componentManager.GetMultiPool<StatModifierComponent>().Add(TargetEntityId, new StatModifierComponent(
            StatModifierTarget.IncomingBuffDuration, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: false, magnitude: 0.5f, expiresAtFrame: FrameDeadline.Never, TestSources.Entity(TargetEntityId)));

        new ImmunityGrant(BuiltInImmunityIds.Fire, DurationFrames: 100).Apply(BuildContext(componentManager));

        Assert.AreEqual(150u, GetGrantedImmunity(componentManager).ExpiresAtFrame, "Immunity is a Buff, so IncomingBuffDuration applies.");
    }

    [TestMethod]
    public void HeldByAToggle_IsRevertedUnderItsKey()
    {
        var componentManager = Build();
        var entry = new ImmunityGrant(BuiltInImmunityIds.Poison);
        var context = BuildContext(componentManager, heldGrantKey: 9);

        entry.Apply(context);
        Assert.AreEqual(9u, GetGrantedImmunity(componentManager).HeldGrantKey);

        entry.Revert(context);
        Assert.AreEqual(0, componentManager.GetMultiPool<ImmunityComponent>().CountForEntity(TargetEntityId));
    }
}
