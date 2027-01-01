using Engine.ECS.Components;
using Engine.ECS.Components.Stores;

namespace Cadence.Tests.EngineTests.ECS.Components.Stores;

[TestClass]
public sealed class PackedComponentPoolTests
{
    private struct TestComponent
    {
        public int Value;
    }

    private readonly struct AddUpdate(int amount) : IComponentUpdater<TestComponent>
    {
        public void Update(ref TestComponent component) => component.Value += amount;
    }

    private static Engine.ECS.Components.MergeAction<TestComponent> AverageMerge =>
        (ref existing, incoming) => existing.Value = (existing.Value + incoming.Value) / 2;

    [TestMethod]
    public void EstimatedBytes_CountsPageTableDenseStorageAndAllocatedPages()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 10, initialCapacity: 2, AverageMerge);

        // One page-table slot (8) and its held count (4) + denseCapacity(2) * (sizeof(TestComponent)=4 + entityId int=4 + version uint=4); no page yet.
        Assert.AreEqual(12 + 2 * (4 + 4 + 4), pool.EstimatedBytes);

        pool.Add(0, new TestComponent { Value = 1 });
        pool.Add(1, new TestComponent { Value = 2 });
        pool.Add(2, new TestComponent { Value = 3 });

        // First page allocated (1024 ints); dense storage grew once, by the 16-slot minimum, to 18.
        Assert.AreEqual(12 + 1024 * 4 + 18 * (4 + 4 + 4), pool.EstimatedBytes);
    }

    [TestMethod]
    public void Add_PacksIntoDenseStorageStartingAtZero()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 10, initialCapacity: 2, AverageMerge);

        pool.Add(7, new TestComponent { Value = 1 });
        pool.Add(3, new TestComponent { Value = 2 });

        Assert.AreEqual(2, pool.Count);
        Assert.AreEqual(7, pool.GetEntityIdByDenseIndex(0));
        Assert.AreEqual(3, pool.GetEntityIdByDenseIndex(1));
    }

    [TestMethod]
    public void Add_BeyondInitialCapacity_GrowsDenseStorage()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 10, initialCapacity: 2, AverageMerge);

        pool.Add(0, new TestComponent());
        pool.Add(1, new TestComponent());
        pool.Add(2, new TestComponent());

        Assert.AreEqual(3, pool.Count);
        Assert.IsTrue(pool.Has(2));
    }

    [TestMethod]
    public void Remove_MiddleEntry_SwapsLastEntryIntoItsSlot()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 10, initialCapacity: 4, AverageMerge);
        pool.Add(0, new TestComponent { Value = 10 });
        pool.Add(1, new TestComponent { Value = 20 });
        pool.Add(2, new TestComponent { Value = 30 });

        var removed = pool.Remove(0);

        Assert.IsTrue(removed);
        Assert.AreEqual(2, pool.Count);
        Assert.IsFalse(pool.Has(0));
        // Entity 2 (previously the last dense entry) should have been swapped into slot 0.
        Assert.AreEqual(30, pool.GetReadonly(2).Value);
        Assert.IsTrue(pool.Has(1));
        Assert.IsTrue(pool.Has(2));
    }

    [TestMethod]
    public void UpdateByDenseIndex_MutatesAndBumpsVersion()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 10, initialCapacity: 4, AverageMerge);
        pool.Add(5, new TestComponent { Value = 1 });

        pool.UpdateByDenseIndex(0, new AddUpdate(100));

        Assert.AreEqual(101, pool.GetReadonlyByDenseIndex(0).Value);
        Assert.AreEqual(2u, pool.GetVersionByDenseIndex(0));
    }

    [TestMethod]
    public void Merge_ExistingComponent_AveragesValue()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 10, initialCapacity: 4, AverageMerge);
        pool.Add(0, new TestComponent { Value = 40 });

        pool.Merge(0, new TestComponent { Value = 60 });

        Assert.AreEqual(50, pool.GetReadonly(0).Value);
    }

    [TestMethod]
    public void Resize_OnlyGrowsSparseMap_NotDenseStorage()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 4, initialCapacity: 4, AverageMerge);

        pool.Resize(100);
        pool.Add(99, new TestComponent { Value = 1 });

        Assert.IsTrue(pool.Has(99));
    }

    [TestMethod]
    public void Has_EntityIdBeyondCapacity_ReturnsFalseInsteadOfThrowing()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 4, initialCapacity: 4, AverageMerge);

        Assert.IsFalse(pool.Has(1000));
        Assert.IsFalse(pool.TryGetReadonly(1000, out _));
        Assert.IsFalse(pool.Remove(1000));
    }

    [TestMethod]
    public void Add_EntityIdBeyondMaximumEntityCount_GrowsSparseMapOnDemand()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 4, initialCapacity: 4, AverageMerge);

        pool.Add(1000, new TestComponent { Value = 42 });

        Assert.IsTrue(pool.Has(1000));
        Assert.AreEqual(42, pool.GetReadonly(1000).Value);
    }

    [TestMethod]
    public void Merge_EntityIdBeyondMaximumEntityCount_GrowsSparseMapOnDemand()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 4, initialCapacity: 4, AverageMerge);

        pool.Merge(1000, new TestComponent { Value = 42 });

        Assert.IsTrue(pool.Has(1000));
        Assert.AreEqual(42, pool.GetReadonly(1000).Value);
    }

    [TestMethod]
    public void Reads_OfEntitiesInPagesNeverWritten_AllocateNothing()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 10, initialCapacity: 2, AverageMerge);
        var bytes = pool.EstimatedBytes;

        Assert.IsFalse(pool.Has(5_000_000));
        Assert.IsFalse(pool.Has(-1));
        Assert.IsFalse(pool.TryGetReadonly(700_000, out _));
        Assert.AreEqual(-1, pool.GetDenseIndex(700_000));
        Assert.IsFalse(pool.Remove(700_000));

        Assert.AreEqual(bytes, pool.EstimatedBytes);
    }

    [TestMethod]
    public void Add_WhenDenseStorageIsFull_GrowsItByHalf()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 1024, initialCapacity: 100, AverageMerge);
        for (var entityId = 0; entityId < 100; entityId++)
        {
            pool.Add(entityId, new TestComponent { Value = entityId });
        }

        var bytesAtCapacity = pool.EstimatedBytes;
        pool.Add(100, new TestComponent { Value = 100 });

        // 100 -> 150 dense slots, 12 bytes each (component 4 + entity id 4 + version 4); the page already existed.
        Assert.AreEqual(50L * (4 + 4 + 4), pool.EstimatedBytes - bytesAtCapacity);
        Assert.AreEqual(100, pool.GetReadonly(100).Value);
    }

    [TestMethod]
    public void Remove_OfTheLastHolderOnAPage_LeavesOtherPagesIntact()
    {
        var pool = new PackedComponentPool<TestComponent>(entityCapacity: 10, initialCapacity: 2, AverageMerge);
        pool.Add(5, new TestComponent { Value = 5 });
        pool.Add(5_000, new TestComponent { Value = 50 });

        pool.Remove(5);

        Assert.IsFalse(pool.Has(5));
        Assert.AreEqual(50, pool.GetReadonly(5_000).Value);
        Assert.AreEqual(0, pool.GetDenseIndex(5_000));
    }
}