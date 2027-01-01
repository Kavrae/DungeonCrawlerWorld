using Engine.ECS.Components;
using Engine.ECS.Entities;

namespace Cadence.Tests.EngineTests.ECS.Entities;

[TestClass]
public sealed class EntityManagerTests
{
    private struct TestComponent
    {
        public int Value;
    }

    [TestMethod]
    public void CreateEntity_FirstCall_ReturnsZero()
    {
        var componentManager = new ComponentManager(4, 4);
        var entityManager = new EntityManager(componentManager, 4);

        var entityId = entityManager.CreateEntity();

        Assert.AreEqual(0, entityId);
        Assert.IsTrue(entityManager.EntityExists(0));
        Assert.AreEqual(1, entityManager.LivingEntityCount);
    }

    [TestMethod]
    public void DestroyEntity_RemovesAllComponentsAndMarksNotAlive()
    {
        var componentManager = new ComponentManager(4, 4);
        componentManager.RegisterDirectPool<TestComponent>((ref existing, incoming) => existing = incoming);
        var entityManager = new EntityManager(componentManager, 4);
        var entityId = entityManager.CreateEntity();
        componentManager.GetDirectPool<TestComponent>().Add(entityId, new TestComponent { Value = 1 });

        entityManager.DestroyEntity(entityId);

        Assert.IsFalse(entityManager.EntityExists(entityId));
        Assert.IsFalse(componentManager.GetDirectPool<TestComponent>().Has(entityId));
    }

    [TestMethod]
    public void DestroyThenCreate_RecyclesTheReleasedId()
    {
        // This is the entity-id-recycling behavior Old's static, non-recycling
        // EntityManager never had -- ids must stay bounded to the living-entity
        // high-water mark, not grow forever across churn.
        var componentManager = new ComponentManager(4, 4);
        var entityManager = new EntityManager(componentManager, 4);

        var first = entityManager.CreateEntity();
        entityManager.DestroyEntity(first);
        var second = entityManager.CreateEntity();

        Assert.AreEqual(first, second);
    }

    [TestMethod]
    public void CreateEntity_BeyondInitialCapacity_GrowsComponentPools()
    {
        var componentManager = new ComponentManager(2, 4);
        componentManager.RegisterDirectPool<TestComponent>((ref existing, incoming) => existing = incoming);
        var entityManager = new EntityManager(componentManager, 2);

        entityManager.CreateEntity();
        entityManager.CreateEntity();
        var third = entityManager.CreateEntity();

        Assert.IsGreaterThan(2, entityManager.Capacity);
        // The direct pool must have grown to accommodate the third entity id without throwing.
        componentManager.GetDirectPool<TestComponent>().Add(third, new TestComponent { Value = 1 });
        Assert.IsTrue(componentManager.GetDirectPool<TestComponent>().Has(third));
    }

    [TestMethod]
    public void DestroyEntity_NotAlive_IsANoOp()
    {
        var componentManager = new ComponentManager(4, 4);
        var entityManager = new EntityManager(componentManager, 4);

        entityManager.DestroyEntity(0);

        Assert.IsFalse(entityManager.EntityExists(0));
        Assert.AreEqual(0, entityManager.LivingEntityCount);
    }

    [TestMethod]
    public void ReserveCapacity_KeepsLivingEntitiesAndTheirKeys()
    {
        var componentManager = new ComponentManager(4, 4);
        var entityManager = new EntityManager(componentManager, 4);
        var first = entityManager.CreateEntity();
        var second = entityManager.CreateEntity();
        var firstKey = entityManager.Keys.GetKey(first);
        var secondKey = entityManager.Keys.GetKey(second);

        entityManager.ReserveCapacity(1000);
        var createdIds = Enumerable.Range(0, 998).Select(_ => entityManager.CreateEntity()).ToList();

        Assert.AreEqual(firstKey, entityManager.Keys.GetKey(first));
        Assert.AreEqual(secondKey, entityManager.Keys.GetKey(second));
        Assert.IsTrue(entityManager.Keys.TryGetEntityId(secondKey, out var resolved) && resolved == second);
        CollectionAssert.AreEqual(Enumerable.Range(2, 998).ToList(), createdIds);
        Assert.AreEqual(1000, entityManager.LivingEntityCount);
    }

    [TestMethod]
    public void IsDestroying_IsTrueFromEntityDestroyingUntilTheComponentsAreRemoved_AndOnlyForThatEntity()
    {
        var componentManager = new ComponentManager(4, 4);
        componentManager.RegisterMultiPool<TestComponent>(observation: ComponentChangeObservation.Observed);
        var entityManager = new EntityManager(componentManager, 4);
        var destroyed = entityManager.CreateEntity();
        var other = entityManager.CreateEntity();
        var pool = componentManager.GetMultiPool<TestComponent>();
        pool.Add(destroyed, new TestComponent { Value = 1 });

        var duringEvent = false;
        var duringRemoval = false;
        var otherDuringRemoval = true;
        entityManager.EntityDestroying += entityId => duringEvent = entityManager.IsDestroying(entityId);
        pool.ComponentRemoving += (entityId, _) =>
        {
            duringRemoval = entityManager.IsDestroying(entityId);
            otherDuringRemoval = entityManager.IsDestroying(other);
        };

        Assert.IsFalse(entityManager.IsDestroying(destroyed));

        entityManager.DestroyEntity(destroyed);

        Assert.IsTrue(duringEvent);
        Assert.IsTrue(duringRemoval);
        Assert.IsFalse(otherDuringRemoval);
        Assert.IsFalse(entityManager.IsDestroying(destroyed));
    }
}
