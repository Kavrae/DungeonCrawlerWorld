using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Tags;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Modules.StatModifiers.Systems;
using Game.Tags;
using Game.World;

namespace Tests.GameTests.Modules.StatModifiers;

[TestClass]
public sealed class StatModifierRefreshTests
{
    private const int EntityId = 0;
    private const float Strength = -0.1f;
    private const ushort HolyGroundTerrainTypeId = 7;

    private static readonly Guid HolyGroundId = new("00000000-0000-0000-0000-0000000000f1");
    private static readonly Guid OtherGroundId = new("00000000-0000-0000-0000-0000000000f2");
    private static readonly ActionSource Terrain = ActionSource.FromTerrain(HolyGroundTerrainTypeId);

    private static MultiComponentPool<StatModifierComponent> CreatePool() => new(entityCapacity: 10, initialCapacity: 4, ComponentChangeObservation.Observed);

    private static void Grant(MultiComponentPool<StatModifierComponent> pool, uint expiresAtFrame, ActionSource? source = null, Guid? grantorId = null, float magnitude = Strength, GameplayTag conditionTag = default) =>
        StatModifierEffects.ApplyOrRefresh(pool, EntityId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: true, magnitude, expiresAtFrame, source ?? Terrain, grantorId ?? HolyGroundId, conditionTag);

    private static StatModifierComponent Only(MultiComponentPool<StatModifierComponent> pool)
    {
        Assert.AreEqual(1, pool.CountForEntity(EntityId));
        return pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(EntityId));
    }

    [TestMethod]
    public void ApplyOrRefresh_NothingHeld_AddsTheModifier()
    {
        var pool = CreatePool();

        Grant(pool, expiresAtFrame: 300);

        Assert.AreEqual(300u, Only(pool).ExpiresAtFrame);
        Assert.AreEqual(Terrain, Only(pool).Source);
        Assert.AreEqual(HolyGroundId, Only(pool).GrantorId);
    }

    [TestMethod]
    [DataRow(300u, 360u, 360u, DisplayName = "a later expiry is taken")]
    [DataRow(360u, 300u, 360u, DisplayName = "an earlier one never shortens it")]
    [DataRow(FrameDeadline.Never, 300u, FrameDeadline.Never, DisplayName = "a permanent one stays permanent")]
    [DataRow(300u, FrameDeadline.Never, FrameDeadline.Never, DisplayName = "a permanent grant makes it permanent")]
    public void ApplyOrRefresh_EquallyStrong_KeepsTheLaterExpiry(uint firstExpiry, uint secondExpiry, uint expected)
    {
        var pool = CreatePool();
        Grant(pool, firstExpiry);

        Grant(pool, secondExpiry);

        Assert.AreEqual(expected, Only(pool).ExpiresAtFrame);
    }

    [TestMethod]
    public void ApplyOrRefresh_FromADifferentSource_IsStillTheSameModifier_CreditedToTheLatest()
    {
        var pool = CreatePool();
        Grant(pool, expiresAtFrame: 300);

        Grant(pool, expiresAtFrame: 200, source: ActionSource.Admin);

        Assert.AreEqual(ActionSource.Admin, Only(pool).Source);
        Assert.AreEqual(300u, Only(pool).ExpiresAtFrame);
    }

    [TestMethod]
    public void ApplyOrRefresh_Stronger_ReplacesStrengthExpiryAndCredit()
    {
        var pool = CreatePool();
        Grant(pool, expiresAtFrame: 300);

        Grant(pool, expiresAtFrame: 200, source: ActionSource.Admin, magnitude: 2 * Strength);

        Assert.AreEqual(2 * Strength, Only(pool).Magnitude);
        Assert.AreEqual(200u, Only(pool).ExpiresAtFrame);
        Assert.AreEqual(ActionSource.Admin, Only(pool).Source);
    }

    [TestMethod]
    public void ApplyOrRefresh_Weaker_ChangesNothing()
    {
        var pool = CreatePool();
        Grant(pool, expiresAtFrame: 300);

        Grant(pool, expiresAtFrame: 900, source: ActionSource.Admin, magnitude: Strength / 2);

        Assert.AreEqual(Strength, Only(pool).Magnitude);
        Assert.AreEqual(300u, Only(pool).ExpiresAtFrame);
        Assert.AreEqual(Terrain, Only(pool).Source);
    }

    [TestMethod]
    public void ApplyOrRefresh_AnotherGrantorOrCondition_AddsASecond()
    {
        var pool = CreatePool();
        Grant(pool, expiresAtFrame: 300);

        Grant(pool, expiresAtFrame: 360, grantorId: OtherGroundId);
        Grant(pool, expiresAtFrame: 360, conditionTag: GameTags.DamageFire);

        Assert.AreEqual(3, pool.CountForEntity(EntityId));
    }

    /// <summary>What a race, a class or an injured body part adds holds no grantor: it stacks with itself, and no grant renews it.</summary>
    [TestMethod]
    public void DirectlyAddedModifiers_Stack_AndAnIdenticalGrantLeavesThemAlone()
    {
        var components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 10));
        var pool = components.GetMultiPool<StatModifierComponent>();
        for (var application = 0; application < 2; application++)
        {
            StatModifierEffects.Apply(components, EntityId, StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff, canModify: true, Strength, expiresAtFrame: 300, Terrain);
        }

        Grant(pool, expiresAtFrame: 900);
        Grant(pool, expiresAtFrame: 900, grantorId: Guid.Empty);

        Assert.AreEqual(4, pool.CountForEntity(EntityId));
        Assert.AreEqual(2, pool.CountMatching(EntityId, new ExpiresAtMatcher(300)));
    }

    private readonly struct ExpiresAtMatcher(uint expiresAtFrame) : IComponentMatcher<StatModifierComponent>
    {
        public bool Matches(in StatModifierComponent modifier) => modifier.ExpiresAtFrame == expiresAtFrame;
    }

    /// <summary>The entity's expiry timer was scheduled for the first deadline. A refresh must leave the modifier standing when that frame comes, and it must still expire on the deadline the refresh gave it.</summary>
    [TestMethod]
    public void RefreshedModifier_OutlivesItsOriginalDeadlineAndExpiresOnTheNewOne() =>
        AssertExpiresOn(150, firstExpiry: 100, secondExpiry: 150, secondMagnitude: Strength);

    /// <summary>A stronger grant can end sooner than the one it replaced, whose deadline the timer was scheduled for.</summary>
    [TestMethod]
    public void ReplacedModifier_ExpiresOnTheStrongerGrantsEarlierDeadline() =>
        AssertExpiresOn(100, firstExpiry: 150, secondExpiry: 100, secondMagnitude: 2 * Strength);

    private static void AssertExpiresOn(uint expected, uint firstExpiry, uint secondExpiry, float secondMagnitude)
    {
        const int SecondGrantFrame = 50;
        var pool = CreatePool();
        var expiries = new PackedComponentPool<ExpiringStatModifierComponent>(entityCapacity: 10, initialCapacity: 4, static (ref existing, incoming) =>
            existing.NextTickFrame = System.Math.Min(existing.NextTickFrame, incoming.NextTickFrame));
        var system = new StatModifierExpirySystem(pool, expiries, new EventBus());
        Grant(pool, firstExpiry);
        for (var frame = 1; frame < expected; frame++)
        {
            system.Update(new EngineTime(default, default, false, frame), 0);
            if (frame == SecondGrantFrame)
            {
                Grant(pool, secondExpiry, magnitude: secondMagnitude);
            }
        }

        Assert.AreEqual(1, pool.CountForEntity(EntityId), $"Still held on frame {expected - 1}.");

        system.Update(new EngineTime(default, default, false, expected), 0);

        Assert.AreEqual(0, pool.CountForEntity(EntityId));
    }
}
