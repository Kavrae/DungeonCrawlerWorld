using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Auras.Systems;

namespace Tests.GameTests.Modules.Auras;

[TestClass]
public sealed class AuraSourceExpirySystemTests
{
    private const int EntityId = 1;

    private static EngineTime Frame(long frame) => new(default, default, false, frame);

    private static (AuraSourceExpirySystem System, MultiComponentPool<AuraSourceExpiryComponent> Expiries, MultiComponentPool<AuraSourceComponent> Sources, EventBus EventBus) Build()
    {
        var expiries = new MultiComponentPool<AuraSourceExpiryComponent>(entityCapacity: 10, initialCapacity: 4);
        var sources = new MultiComponentPool<AuraSourceComponent>(entityCapacity: 10, initialCapacity: 4);
        var eventBus = new EventBus();

        return (new AuraSourceExpirySystem(expiries, sources, eventBus, new SimulationScope(static _ => true)), expiries, sources, eventBus);
    }

    [TestMethod]
    public void BeforeItsExpiryFrame_SourceAndExpiryStay()
    {
        var (system, expiries, sources, eventBus) = Build();
        AuraSourceEffects.Apply(sources, eventBus, EntityId, TestAuras.LightId, power: 8, size: 3);
        AuraSourceEffects.ExpireAt(expiries, EntityId, TestAuras.LightId, expiresAtFrame: 100);

        system.Update(Frame(99), 0);

        Assert.IsTrue(expiries.Has(EntityId));
        Assert.IsTrue(sources.Has(EntityId));
    }

    [TestMethod]
    public void OnItsExpiryFrame_RevokesMatchingAuraSourceAndRemovesExpiry()
    {
        var (system, expiries, sources, eventBus) = Build();
        AuraSourceEffects.Apply(sources, eventBus, EntityId, TestAuras.LightId, power: 8, size: 3);
        AuraSourceEffects.ExpireAt(expiries, EntityId, TestAuras.LightId, expiresAtFrame: 100);

        system.Update(Frame(100), 0);

        Assert.IsFalse(expiries.Has(EntityId));
        Assert.IsFalse(sources.Has(EntityId));
    }

    /// <summary>Only revokes the expired Type -- an unrelated aura source the entity also carries (e.g. Poison from an unrelated toggle) must survive.</summary>
    [TestMethod]
    public void OnExpiry_LeavesOtherAuraSourceTypesIntact()
    {
        var (system, expiries, sources, eventBus) = Build();
        AuraSourceEffects.Apply(sources, eventBus, EntityId, TestAuras.LightId, power: 8, size: 3);
        TestAuras.ToggleSource(sources, eventBus, EntityId, TestAuras.PoisonId, power: 5, size: 2);
        AuraSourceEffects.ExpireAt(expiries, EntityId, TestAuras.LightId, expiresAtFrame: 1);

        system.Update(Frame(1), 0);

        Assert.AreEqual(1, sources.CountForEntity(EntityId));
    }

    /// <summary>A re-grant moves the expiry it has -- the old frame must not revoke the refreshed source.</summary>
    [TestMethod]
    public void RefreshedBeforeExpiry_OnlyTheNewFrameRevokes()
    {
        var (system, expiries, sources, eventBus) = Build();
        AuraSourceEffects.Apply(sources, eventBus, EntityId, TestAuras.LightId, power: 8, size: 3);
        AuraSourceEffects.ExpireAt(expiries, EntityId, TestAuras.LightId, expiresAtFrame: 100);
        system.Update(Frame(50), 0);

        AuraSourceEffects.ExpireAt(expiries, EntityId, TestAuras.LightId, expiresAtFrame: 250);
        system.Update(Frame(100), 0);
        Assert.IsTrue(sources.Has(EntityId), "The old frame passed, but the refreshed expiry is later.");

        system.Update(Frame(250), 0);
        Assert.IsFalse(sources.Has(EntityId));
    }

    [TestMethod]
    public void TimedSourcesOfTwoAuras_EachEndInTheirOwnTime()
    {
        var (system, expiries, sources, eventBus) = Build();
        AuraSourceEffects.Apply(sources, eventBus, EntityId, TestAuras.LightId, power: 8, size: 3);
        AuraSourceEffects.ExpireAt(expiries, EntityId, TestAuras.LightId, expiresAtFrame: 100);
        AuraSourceEffects.Apply(sources, eventBus, EntityId, TestAuras.PoisonId, power: 5, size: 2);
        AuraSourceEffects.ExpireAt(expiries, EntityId, TestAuras.PoisonId, expiresAtFrame: 200);

        system.Update(Frame(100), 0);

        Assert.AreEqual(1, sources.CountForEntity(EntityId));
        Assert.AreEqual(TestAuras.PoisonId, sources.GetReadonlyByDenseIndex(sources.GetFirstDenseIndex(EntityId)).AuraId);

        system.Update(Frame(200), 0);

        Assert.IsFalse(sources.Has(EntityId));
        Assert.IsFalse(expiries.Has(EntityId));
    }

    [TestMethod]
    public void NoExpiries_DoesNotThrow()
    {
        var (system, _, _, _) = Build();

        system.Update(default, 0);
    }
}
