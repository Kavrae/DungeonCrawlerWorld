using Engine.Persistence;
using Engine.Settings;

namespace Cadence.Tests.EngineTests.Persistence;

/// <summary>Writes made on the queue's thread, and what a settings store saving through it says meanwhile.</summary>
[TestClass]
public sealed class FileWriteQueueTests
{
    private static readonly UserSetting<int> Count = UserSetting.Of("Test", "Count", 3, static _ => null);
    private static readonly UserSetting<int> Size = UserSetting.Of("Test", "Size", 3, static _ => null);

    private readonly string _directory = Directory.CreateTempSubdirectory("FileWriteQueueTests-").FullName;

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(_directory);

    [TestMethod]
    public void Writes_RunInOrder_OnOneOtherThread_AndTheLastBeforeDisposeReturns()
    {
        var ran = new List<(int Index, int Thread)>();
        var queue = new FileWriteQueue();
        for (var index = 0; index < 50; index++)
        {
            var written = index;
            queue.Enqueue(() => ran.Add((written, Environment.CurrentManagedThreadId)));
        }

        queue.Dispose();

        CollectionAssert.AreEqual(Enumerable.Range(0, 50).ToArray(), ran.Select(static write => write.Index).ToArray());
        Assert.AreNotEqual(Environment.CurrentManagedThreadId, ran.Select(static write => write.Thread).Distinct().Single());
        queue.Enqueue(() => ran.Add((50, Environment.CurrentManagedThreadId)));
        Assert.HasCount(51, ran);
    }

    [TestMethod]
    public void AStoreWithAQueue_AppliesAChangeAtOnce_AndSavesAllOfThemOnceTheQueueGetsThere()
    {
        var path = Path.Combine(_directory, "settings.json");
        using var queue = new FileWriteQueue();
        var store = UserSettingsStore.Open(path, [Count, Size], static problem => Assert.Fail(problem), writes: queue);
        using (var isHeld = new ManualResetEventSlim())
        {
            queue.Enqueue(isHeld.Wait);
            store.Set(Count, 7);
            store.Set(Size, 8);

            Assert.AreEqual((7, 8), (store.Get(Count), store.Get(Size)));
            Assert.IsTrue(store.IsSaving);
            Assert.IsFalse(File.Exists(path));
            isHeld.Set();
            queue.Flush();
        }

        Assert.IsFalse(store.IsSaving);
        Assert.IsNull(store.SaveProblem);
        var read = UserSettingsStore.Open(path, [Count, Size], static problem => Assert.Fail(problem));
        Assert.AreEqual((7, 8), (read.Get(Count), read.Get(Size)));
    }

    [TestMethod]
    public void AChangeTheQueueCouldNotSave_SaysSoOnceItWasTried_AndIsSavedWithTheNext()
    {
        var blocked = Path.Combine(_directory, "folder");
        File.WriteAllText(blocked, string.Empty);
        var path = Path.Combine(blocked, "settings.json");
        using var queue = new FileWriteQueue();
        var store = UserSettingsStore.Open(path, [Count, Size], static _ => { }, writes: queue);

        store.Set(Count, 7);
        queue.Flush();
        Assert.IsNotNull(store.SaveProblem);

        File.Delete(blocked);
        store.Set(Size, 8);
        queue.Flush();

        Assert.IsNull(store.SaveProblem);
        Assert.AreEqual(7, UserSettingsStore.Open(path, [Count, Size], static problem => Assert.Fail(problem)).Get(Count));
    }
}
