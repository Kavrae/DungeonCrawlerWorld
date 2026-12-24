using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Game.Modules.Immunity;
using Game.Modules.Immunity.Components;
using Game.Modules.Immunity.Systems;
using Game.World;

namespace Tests.GameTests.Modules.Immunities;

[TestClass]
public sealed class ImmunityExpirySystemTests
{
    private const int EntityId = 1;

    private static ImmunityCatalog Catalog => TestImmunities.Catalog;

    private static EngineTime Frame(long frame) => new(default, default, false, frame);

    private static MultiComponentPool<ImmunityComponent> CreatePool() => new(entityCapacity: 10, initialCapacity: 4);

    private static ImmunityExpirySystem CreateSystem(MultiComponentPool<ImmunityComponent> immunities) => new(immunities, new SimulationScope(static _ => true));

    private static void Grant(MultiComponentPool<ImmunityComponent> immunities, Guid immunity, uint expiresAtFrame) =>
        Game.Modules.Immunity.Immunities.Grant(immunities, Catalog, EntityId, Catalog.GetId(immunity), expiresAtFrame, ActionSource.Admin, TestImmunities.GrantorId);

    private static void Run(ImmunityExpirySystem system, long from, long to)
    {
        for (var frame = from; frame <= to; frame++)
        {
            system.Update(Frame(frame), 0);
        }
    }

    private static bool Holds(MultiComponentPool<ImmunityComponent> immunities, Guid immunity)
    {
        var immunityId = Catalog.GetId(immunity);
        for (var denseIndex = immunities.GetFirstDenseIndex(EntityId); denseIndex != -1; denseIndex = immunities.GetNextDenseIndex(denseIndex))
        {
            if (immunities.GetReadonlyByDenseIndex(denseIndex).ImmunityId == immunityId)
            {
                return true;
            }
        }

        return false;
    }

    [TestMethod]
    public void BeforeItsExpiryFrame_ImmunityStays()
    {
        var immunities = CreatePool();
        Grant(immunities, BuiltInImmunityIds.Fire, expiresAtFrame: 100);
        var system = CreateSystem(immunities);

        Run(system, 0, 99);

        Assert.IsTrue(Holds(immunities, BuiltInImmunityIds.Fire));
    }

    [TestMethod]
    public void OnItsExpiryFrame_ImmunityIsRemoved()
    {
        var immunities = CreatePool();
        Grant(immunities, BuiltInImmunityIds.Fire, expiresAtFrame: 100);
        var system = CreateSystem(immunities);

        Run(system, 0, 100);

        Assert.IsFalse(Holds(immunities, BuiltInImmunityIds.Fire));
    }

    [TestMethod]
    public void PermanentImmunity_IsNeverRemoved()
    {
        var immunities = CreatePool();
        Grant(immunities, BuiltInImmunityIds.Electrical, FrameDeadline.Never);
        var system = CreateSystem(immunities);

        Run(system, 0, 500);

        Assert.IsTrue(Holds(immunities, BuiltInImmunityIds.Electrical));
    }

    [TestMethod]
    public void TwoImmunities_EachExpiresOnItsOwnFrame()
    {
        var immunities = CreatePool();
        Grant(immunities, BuiltInImmunityIds.Fire, expiresAtFrame: 30);
        Grant(immunities, BuiltInImmunityIds.Toxic, expiresAtFrame: 90);
        var system = CreateSystem(immunities);

        Run(system, 0, 30);
        Assert.IsFalse(Holds(immunities, BuiltInImmunityIds.Fire));
        Assert.IsTrue(Holds(immunities, BuiltInImmunityIds.Toxic));

        Run(system, 31, 90);
        Assert.IsFalse(Holds(immunities, BuiltInImmunityIds.Toxic));
    }

    [TestMethod]
    public void ASecondGrant_ExtendsTheOneInstanceToTheLaterFrame()
    {
        var immunities = CreatePool();
        Grant(immunities, BuiltInImmunityIds.Fire, expiresAtFrame: 50);
        var system = CreateSystem(immunities);

        Grant(immunities, BuiltInImmunityIds.Fire, expiresAtFrame: 200);
        Assert.AreEqual(1, immunities.CountForEntity(EntityId));

        Run(system, 0, 50);
        Assert.IsTrue(Holds(immunities, BuiltInImmunityIds.Fire), "The old frame passed, but the immunity was extended.");

        Run(system, 51, 200);
        Assert.IsFalse(Holds(immunities, BuiltInImmunityIds.Fire));
    }

    [TestMethod]
    public void AShorterGrant_KeepsTheLongerDeadline()
    {
        var immunities = CreatePool();
        Grant(immunities, BuiltInImmunityIds.Toxic, FrameDeadline.Never);
        var system = CreateSystem(immunities);

        Grant(immunities, BuiltInImmunityIds.Toxic, expiresAtFrame: 10);

        Run(system, 0, 100);

        Assert.IsTrue(Holds(immunities, BuiltInImmunityIds.Toxic));
    }

    [TestMethod]
    public void HeldAndTimedInstancesOfOneImmunity_ExpireApart()
    {
        var immunities = CreatePool();
        Grant(immunities, BuiltInImmunityIds.Toxic, expiresAtFrame: 20);
        Game.Modules.Immunity.Immunities.GrantHeld(immunities, Catalog, EntityId, Catalog.GetId(BuiltInImmunityIds.Toxic), heldGrantKey: 3, ActionSource.Admin);
        var system = CreateSystem(immunities);

        Run(system, 0, 100);

        Assert.AreEqual(1, immunities.CountForEntity(EntityId), "Only the timed one ends.");
    }
}
