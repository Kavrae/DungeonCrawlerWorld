using Engine.ECS.Components;
using Game.Modules.Class;
using Game.Modules.Class.Components;

namespace Tests.GameTests.Modules.Class;

[TestClass]
public sealed class ClassQueriesTests
{
    private const int EntityId = 0;
    private const ushort Tank = 1;
    private const ushort Engineer = 2;
    private const ushort IceMage = 3;
    private const ushort FireMage = 4;

    private static ComponentManager CreateManager()
    {
        var componentManager = new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 8);
        new ClassModule().RegisterComponents(componentManager);
        return componentManager;
    }

    private static List<ushort> ClassesOf(ComponentManager componentManager, int entityId)
    {
        var classes = new List<ushort>();
        ClassQueries.CopyTo(componentManager.GetPackedPool<ClassSlotsComponent>(), componentManager.GetMultiPool<ClassMembershipComponent>(), entityId, classes);
        return classes;
    }

    [TestMethod]
    public void SlotsAndMemberships_ReadAsOneSet_SlotsFirst()
    {
        var componentManager = CreateManager();

        ClassEffects.GrantMembership(componentManager, EntityId, IceMage, ClassGrantKind.Achievement);
        ClassEffects.GrantSlot(componentManager, EntityId, Tank);
        ClassEffects.GrantSlot(componentManager, EntityId, Engineer);

        var slots = componentManager.GetPackedPool<ClassSlotsComponent>().GetReadonly(EntityId);
        Assert.AreEqual(Tank, slots.Class1);
        Assert.AreEqual(Engineer, slots.Class2);
        Assert.AreEqual(1, componentManager.GetMultiPool<ClassMembershipComponent>().CountForEntity(EntityId));
        CollectionAssert.AreEqual(new List<ushort> { Tank, Engineer, IceMage }, ClassesOf(componentManager, EntityId));
    }

    /// <summary>A membership never takes a slot, even when one is free.</summary>
    [TestMethod]
    public void AMembershipAlone_IsHeldAndIsThePrimary()
    {
        var componentManager = CreateManager();

        ClassEffects.GrantMembership(componentManager, EntityId, Tank, ClassGrantKind.TemporaryForFloor, expiresAfterFloor: 3);

        Assert.IsFalse(componentManager.GetPackedPool<ClassSlotsComponent>().Has(EntityId));
        Assert.IsTrue(ClassQueries.Has(componentManager.GetPackedPool<ClassSlotsComponent>(), componentManager.GetMultiPool<ClassMembershipComponent>(), EntityId, Tank));
        Assert.IsTrue(ClassQueries.TryGetPrimary(componentManager.GetPackedPool<ClassSlotsComponent>(), componentManager.GetMultiPool<ClassMembershipComponent>(), EntityId, out var primary));
        Assert.AreEqual(Tank, primary);
    }

    [TestMethod]
    public void GrantMembership_DoesNotDuplicateAClassAlreadyHeld()
    {
        var componentManager = CreateManager();

        ClassEffects.GrantSlot(componentManager, EntityId, Tank);
        ClassEffects.GrantMembership(componentManager, EntityId, Tank, ClassGrantKind.Achievement);

        CollectionAssert.AreEqual(new List<ushort> { Tank }, ClassesOf(componentManager, EntityId));
        Assert.IsEmpty(ClassesOf(componentManager, 1), "Another entity holds nothing.");
    }

    /// <summary>Four Seasons' four elements, read back in the order they were acquired.</summary>
    [TestMethod]
    public void CopyTo_ReturnsMembershipsInAcquisitionOrder()
    {
        var componentManager = CreateManager();

        ClassEffects.GrantMembership(componentManager, EntityId, IceMage, ClassGrantKind.Advancement);
        ClassEffects.GrantMembership(componentManager, EntityId, FireMage, ClassGrantKind.Advancement);
        ClassEffects.GrantMembership(componentManager, EntityId, Tank, ClassGrantKind.Advancement);
        ClassEffects.GrantMembership(componentManager, EntityId, Engineer, ClassGrantKind.Advancement);

        CollectionAssert.AreEqual(new List<ushort> { IceMage, FireMage, Tank, Engineer }, ClassesOf(componentManager, EntityId));
    }

    [TestMethod]
    public void EndsWith_IsTrueFromTheFloorAMembershipLastsTo_AndNeverForAPermanentOne()
    {
        var untilFloorThree = new ClassMembershipComponent(IceMage, ClassGrantKind.TemporaryForFloor, acquisitionOrder: 0, expiresAfterFloor: 3);
        var permanent = new ClassMembershipComponent(Tank, ClassGrantKind.Advancement, acquisitionOrder: 0);

        Assert.IsFalse(untilFloorThree.EndsWith(2));
        Assert.IsTrue(untilFloorThree.EndsWith(3));
        Assert.IsTrue(untilFloorThree.EndsWith(4));
        Assert.IsFalse(permanent.EndsWith(3));
    }

    [TestMethod]
    public void Grant_AfterARemoval_KeepsEveryClassHeld()
    {
        var componentManager = CreateManager();
        foreach (var classId in new[] { Tank, Engineer, IceMage, FireMage })
        {
            ClassEffects.GrantMembership(componentManager, EntityId, classId, ClassGrantKind.Advancement);
        }

        ClassEffects.RemoveMembership(componentManager, EntityId, IceMage);
        ClassEffects.GrantMembership(componentManager, EntityId, IceMage, ClassGrantKind.Advancement);

        CollectionAssert.AreEqual(new List<ushort> { Tank, Engineer, FireMage, IceMage }, ClassesOf(componentManager, EntityId));
    }

    [TestMethod]
    public void RemoveMembership_LeavesAClassInASlot()
    {
        var componentManager = CreateManager();

        ClassEffects.GrantSlot(componentManager, EntityId, Tank);
        ClassEffects.GrantMembership(componentManager, EntityId, Engineer, ClassGrantKind.Direct);

        Assert.IsTrue(ClassEffects.RemoveMembership(componentManager, EntityId, Engineer));
        Assert.IsFalse(ClassEffects.RemoveMembership(componentManager, EntityId, Engineer), "Removing a class it no longer holds changes nothing.");
        Assert.IsFalse(ClassEffects.RemoveMembership(componentManager, EntityId, Tank));

        CollectionAssert.AreEqual(new List<ushort> { Tank }, ClassesOf(componentManager, EntityId));
    }
}
