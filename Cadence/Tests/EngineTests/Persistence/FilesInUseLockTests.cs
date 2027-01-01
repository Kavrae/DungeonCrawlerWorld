using Engine.Persistence;

namespace Cadence.Tests.EngineTests.Persistence;

[TestClass]
public sealed class FilesInUseLockTests
{
    private readonly string _directory = Directory.CreateTempSubdirectory("FilesInUseLockTests-").FullName;

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(_directory);

    private string LockPath => Path.Combine(_directory, "Folder", "files.lock");

    [TestMethod]
    public void ProgramsShareIt_AndOneTakesItAlone_OnlyWhenNoOtherHasIt()
    {
        using (var first = FilesInUseLock.Share(LockPath, TimeSpan.Zero))
        using (var second = FilesInUseLock.Share(LockPath, TimeSpan.Zero))
        {
            Assert.IsNotNull(first);
            Assert.IsNotNull(second);
            Assert.IsNull(FilesInUseLock.TryTakeAlone(LockPath));
        }

        using var alone = FilesInUseLock.TryTakeAlone(LockPath);
        Assert.IsNotNull(alone);
        Assert.IsNull(FilesInUseLock.Share(LockPath, TimeSpan.Zero));
    }

    [TestMethod]
    public async Task ASharer_WaitsForTheOneMovingTheFiles()
    {
        var alone = FilesInUseLock.TryTakeAlone(LockPath);
        var waiting = Task.Run(() => FilesInUseLock.Share(LockPath, TimeSpan.FromSeconds(30)));

        alone!.Dispose();

        using var shared = await waiting;
        Assert.IsNotNull(shared);
    }

    [TestMethod]
    public void ALockThatCannotBeMade_IsGivenUpOnAtOnce()
    {
        var file = Path.Combine(_directory, "file");
        File.WriteAllText(file, string.Empty);

        Assert.IsNull(FilesInUseLock.Share(Path.Combine(file, "files.lock"), TimeSpan.FromHours(1)));
    }
}
