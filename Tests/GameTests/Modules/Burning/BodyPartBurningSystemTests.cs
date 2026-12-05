using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Game.Modules.Burning;
using Game.Modules.Burning.Systems;
using Game.Modules.Health;
using Game.Modules.Burning.Components;
using Game.Modules.Health.Components;
using Game.Modules.StatModifiers;
using Game.Modules.StatModifiers.Components;
using Game.Tags;
using Game.World;

namespace Tests.GameTests.Modules.Burning;

[TestClass]
public sealed class BodyPartBurningSystemTests
{
    private static MultiComponentPool<BodyPartBurningTimerComponent> CreateTimerPool() => new(entityCapacity: 10, initialCapacity: 8);

    private static PackedComponentPool<SimpleHealthComponent> CreateHealthPool() =>
        new(entityCapacity: 10, initialCapacity: 4, static (ref existing, incoming) => existing = incoming);

    private static EngineTime Frame(long frame) => new(default, default, false, frame);

    [TestMethod]
    public void Update_AtTickFrame_DamagesOnlyItsOwnNamedPart()
    {
        var timers = CreateTimerPool();
        var bodyParts = BodyPartTestWorld.WithParts(0, ("Head", BodyPartType.Head, 30, 30, true), ("Torso", BodyPartType.Torso, 60, 60, true)).BodyParts;
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 1, stackCount: 4, nextTickFrame: 1, ActionSource.Admin));
        var system = TestSystems.BodyPartBurningSystem(timers, bodyParts, CreateHealthPool(), new EventBus(), new TestPlayerQuery(0));

        system.Update(Frame(1), 0);

        Assert.AreEqual(30f, PartHealth(bodyParts, 0, "Head"), "Head must be untouched -- the burn is scoped to Torso's own PartId.");
        Assert.AreEqual(56f, PartHealth(bodyParts, 0, "Torso"));
        Assert.AreEqual(3, FindPartStackCount(timers, 0, 1), "One stack removed by this tick, leaving 3 of the original 4.");
    }

    [TestMethod]
    public void Update_AFireResistanceReducingATickBelowOne_StillDealsOne()
    {
        var timers = CreateTimerPool();
        var bodyParts = BodyPartTestWorld.WithParts(0, ("Torso", BodyPartType.Torso, 60, 60, true)).BodyParts;
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 0, stackCount: 2, nextTickFrame: 1, ActionSource.Admin));
        var statModifiers = new MultiComponentPool<StatModifierComponent>(entityCapacity: 10, initialCapacity: 4);
        statModifiers.Add(0, new StatModifierComponent(StatModifierTarget.IncomingDamage, StatModifierOperation.Multiplicative, StatModifierPolarity.Buff,
            canModify: false, magnitude: -0.9f, expiresAtFrame: FrameDeadline.Never, ActionSource.Admin, GameTags.DamageFire));
        var system = TestSystems.BodyPartBurningSystem(timers, bodyParts, CreateHealthPool(), new EventBus(), new TestPlayerQuery(0), statModifiers);

        system.Update(Frame(1), 0);

        Assert.AreEqual(59f, PartHealth(bodyParts, 0, "Torso"), "2 stacks at 90% resist would be 0.2; a tick deals at least 1 in all.");
    }

    [TestMethod]
    public void Update_TargetImmuneToFireDamage_LandsNothing_AndStillCountsDown()
    {
        var timers = CreateTimerPool();
        var bodyParts = BodyPartTestWorld.WithParts(0, ("Torso", BodyPartType.Torso, 60, 60, true)).BodyParts;
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 0, stackCount: 4, nextTickFrame: 1, ActionSource.Admin));
        var immunityPool = new MultiComponentPool<Game.Modules.Immunity.Components.ImmunityComponent>(entityCapacity: 10, initialCapacity: 4);
        immunityPool.Add(0, TestImmunities.Permanent(Game.Modules.Immunity.BuiltInImmunityIds.Fire));
        var eventBus = new EventBus();
        var damagedEvents = 0;
        eventBus.Subscribe<EntityDamagedEvent>(_ => damagedEvents++);
        var system = TestSystems.BodyPartBurningSystem(timers, bodyParts, CreateHealthPool(), eventBus, new TestPlayerQuery(0), immunities: new Game.Modules.Immunity.DamageImmunities(immunityPool, TestImmunities.Catalog));

        system.Update(Frame(1), 0);

        Assert.AreEqual(60f, PartHealth(bodyParts, 0, "Torso"));
        Assert.AreEqual(0, damagedEvents);
        Assert.AreEqual(3, FindPartStackCount(timers, 0, 0));
    }

    [TestMethod]
    public void Update_LastStackConsumed_RemovesTimerAndStacks()
    {
        var timers = CreateTimerPool();
        var bodyParts = BodyPartTestWorld.WithParts(0, ("Torso", BodyPartType.Torso, 60, 60, true)).BodyParts;
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 0, stackCount: 1, nextTickFrame: 1, ActionSource.Admin));
        var system = TestSystems.BodyPartBurningSystem(timers, bodyParts, CreateHealthPool(), new EventBus(), new TestPlayerQuery(0));

        system.Update(Frame(1), 0);

        Assert.IsFalse(timers.Has(0));
        Assert.AreEqual(0, FindPartStackCount(timers, 0, 0));
    }

    [TestMethod]
    public void Update_TwoPartsBurningConcurrently_EachDamagesOnlyItsOwnPart()
    {
        var timers = CreateTimerPool();
        var bodyParts = BodyPartTestWorld.WithParts(0, ("Left Foot", BodyPartType.Foot, 10, 10, false), ("Right Foot", BodyPartType.Foot, 10, 10, false)).BodyParts;

        // Constructed before either Add below -- both instances reach the wheel through the pool's
        // own change notification, each keyed by its PartId, not by a scan at construction.
        var system = TestSystems.BodyPartBurningSystem(timers, bodyParts, CreateHealthPool(), new EventBus(), new TestPlayerQuery(0));
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 0, stackCount: 2, nextTickFrame: 1, ActionSource.Admin));
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 1, stackCount: 1, nextTickFrame: 1, ActionSource.Admin));

        system.Update(Frame(1), 0);

        var leftFootDenseIndex = BodyPartSelectionFindByName(bodyParts, 0, "Left Foot");
        var rightFootDenseIndex = BodyPartSelectionFindByName(bodyParts, 0, "Right Foot");
        Assert.AreEqual(8f, PartHealth(bodyParts, 0, "Left Foot"), "Left Foot had 2 stacks -- 2 damage.");
        Assert.AreEqual(9f, PartHealth(bodyParts, 0, "Right Foot"), "Right Foot had 1 stack -- 1 damage, independently.");

        // Left Foot had 2 stacks (1 remains after this tick, timer entry kept); Right Foot had
        // only 1 stack (fully consumed, timer entry removed) -- Left Foot's own entry keeps the pool non-empty for entity 0.
        Assert.IsTrue(timers.Has(0));
    }

    /// <summary>Regression test: a Foot's own 10 HP easily survives a lightly-stacked burn tick, so BodyPartDamageEffects.ApplyToPart's own 0-only lockout never engages -- without BodyPartBurningSystem also calling ResetRegenLockout unconditionally, the part would have zero regen protection the instant the fire's stacks ran out.</summary>
    [TestMethod]
    public void Update_TickDoesNotReduceCurrentHealthToZero_StillRefreshesRegenLockout()
    {
        var timers = CreateTimerPool();
        var bodyParts = BodyPartTestWorld.WithParts(0, ("Left Foot", BodyPartType.Foot, 10, 10, false)).BodyParts;
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 0, stackCount: 1, nextTickFrame: 1, ActionSource.Admin));
        var system = TestSystems.BodyPartBurningSystem(timers, bodyParts, CreateHealthPool(), new EventBus(), new TestPlayerQuery(0));

        system.Update(Frame(1), 0);

        bodyParts.TryGet(0, BodyPartSelectionFindByName(bodyParts, 0, "Left Foot"), out var part);
        Assert.AreEqual(9f, part.CurrentHealth, "Sanity check: this tick's 1 damage doesn't reach 0.");
        Assert.IsFalse(part.IsDisabled);
        Assert.IsGreaterThan(0u, part.RegenLockedUntilFrame, "Even a non-lethal burn tick must refresh the lockout, or the part regens instantly once the fire's stacks run out.");
    }

    [TestMethod]
    public void Update_PartDropsToZero_DisablesPartAndDoesNotThrow()
    {
        var timers = CreateTimerPool();
        var bodyParts = BodyPartTestWorld.WithParts(0, ("Left Foot", BodyPartType.Foot, 2, 10, false)).BodyParts;
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 0, stackCount: 2, nextTickFrame: 1, ActionSource.Admin));
        var system = TestSystems.BodyPartBurningSystem(timers, bodyParts, CreateHealthPool(), new EventBus(), new TestPlayerQuery(0));

        system.Update(Frame(1), 0);

        bodyParts.TryGet(0, BodyPartSelectionFindByName(bodyParts, 0, "Left Foot"), out var part);
        Assert.AreEqual(0f, part.CurrentHealth);
        Assert.IsTrue(part.IsDisabled);
    }

    /// <summary>Each part's burn is its own wheel entry keyed by PartId -- one part ticking (and re-arming) never moves or fires the other's.</summary>
    [TestMethod]
    public void Update_TwoPartsOnDifferentFrames_EachTicksOnItsOwnFrame()
    {
        var timers = CreateTimerPool();
        var bodyParts = BodyPartTestWorld.WithParts(0, ("Left Foot", BodyPartType.Foot, 10, 10, false), ("Right Foot", BodyPartType.Foot, 10, 10, false)).BodyParts;
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 0, stackCount: 3, nextTickFrame: 5, ActionSource.Admin));
        timers.Add(0, new BodyPartBurningTimerComponent(partId: 1, stackCount: 3, nextTickFrame: 20, ActionSource.Admin));
        var system = TestSystems.BodyPartBurningSystem(timers, bodyParts, CreateHealthPool(), new EventBus(), new TestPlayerQuery(0));

        for (var frame = 0; frame <= 5; frame++)
        {
            system.Update(Frame(frame), 0);
        }

        Assert.AreEqual(7f, PartHealth(bodyParts, 0, "Left Foot"));
        Assert.AreEqual(10f, PartHealth(bodyParts, 0, "Right Foot"));
        Assert.AreEqual(5u + BurningEffects.TickIntervalFrames, FindPartNextTickFrame(timers, 0, 0), "Re-armed one interval after its own tick.");
        Assert.AreEqual(20u, FindPartNextTickFrame(timers, 0, 1), "The other part's deadline is untouched.");

        for (var frame = 6; frame <= 20; frame++)
        {
            system.Update(Frame(frame), 0);
        }

        Assert.AreEqual(7f, PartHealth(bodyParts, 0, "Right Foot"));
    }

    private static uint FindPartNextTickFrame(MultiComponentPool<BodyPartBurningTimerComponent> timers, int entityId, byte partId)
    {
        for (var denseIndex = timers.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = timers.GetNextDenseIndex(denseIndex))
        {
            var timer = timers.GetReadonlyByDenseIndex(denseIndex);
            if (timer.PartId == partId)
            {
                return timer.NextTickFrame;
            }
        }

        return 0;
    }

    private static float PartHealth(EntityBodyParts bodyParts, int entityId, string name)
    {
        bodyParts.TryGet(entityId, BodyPartSelectionFindByName(bodyParts, entityId, name), out var part);
        return part.CurrentHealth;
    }

    private static int BodyPartSelectionFindByName(EntityBodyParts bodyParts, int entityId, string name)
    {
        foreach (var part in bodyParts.Parts(entityId))
        {
            if (part.Name == name)
            {
                return part.PartId;
            }
        }

        return -1;
    }

    private static int FindPartStackCount(MultiComponentPool<BodyPartBurningTimerComponent> timers, int entityId, byte partId)
    {
        for (var denseIndex = timers.GetFirstDenseIndex(entityId); denseIndex != -1; denseIndex = timers.GetNextDenseIndex(denseIndex))
        {
            var timer = timers.GetReadonlyByDenseIndex(denseIndex);
            if (timer.PartId == partId)
            {
                return timer.StackCount;
            }
        }

        return 0;
    }
}
