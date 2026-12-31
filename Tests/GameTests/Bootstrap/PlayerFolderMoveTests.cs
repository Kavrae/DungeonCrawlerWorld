using Game.Bootstrap;

namespace Tests.GameTests.Bootstrap;

/// <summary>Moving characters, mods and logs between two temporary roots, by renaming and by copying as to another drive, and carrying on from each point a move can stop at.</summary>
[TestClass]
public sealed class PlayerFolderMoveTests
{
    private readonly string _directory = Directory.CreateTempSubdirectory("PlayerFolderMoveTests-").FullName;
    private readonly PlayerFolders _old;
    private readonly PlayerFolders _new;

    public PlayerFolderMoveTests()
    {
        _old = new PlayerFolders(Path.Combine(_directory, "Old"));
        _new = new PlayerFolders(Path.Combine(_directory, "New"));
        Directory.CreateDirectory(_old.Root);
        Directory.CreateDirectory(_new.Root);
    }

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(_directory);

    private PlayerFolderMove Move(bool isSameDrive, long? freeBytes = null) => new(_old, _new, (_, _) => isSameDrive, _ => freeBytes);

    private static void Write(string text, params string[] path)
    {
        var file = Path.Combine(path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    private void WriteOldFiles()
    {
        Write("header", _old.Characters, "One", "character.json");
        Write("table", _old.Characters, "One", "Definitions", "Items.jsonl");
        Write("dll", _old.Mods, "Example", "mod.dll");
        Write("log", _old.Logs, "player-activity-2026-01-01.log");
    }

    private void AssertAllMoved()
    {
        Assert.AreEqual("header", File.ReadAllText(Path.Combine(_new.Characters, "One", "character.json")));
        Assert.AreEqual("table", File.ReadAllText(Path.Combine(_new.Characters, "One", "Definitions", "Items.jsonl")));
        Assert.AreEqual("dll", File.ReadAllText(Path.Combine(_new.Mods, "Example", "mod.dll")));
        Assert.AreEqual("log", File.ReadAllText(Path.Combine(_new.Logs, "player-activity-2026-01-01.log")));
        Assert.IsEmpty(Directory.EnumerateFileSystemEntries(_old.Root));
        Assert.HasCount(4, Directory.EnumerateFiles(_new.Root, "*", SearchOption.AllDirectories));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EverythingMoves_AndTheOldFoldersAreGone(bool isSameDrive)
    {
        WriteOldFiles();
        Write("settings", _old.Root, "settings.json");
        File.SetAttributes(Path.Combine(_old.Mods, "Example", "mod.dll"), FileAttributes.ReadOnly);
        var move = Move(isSameDrive);

        var plan = move.Plan();
        var result = move.Run();

        Assert.IsNull(plan.Refusal);
        Assert.AreEqual((1, 1, 1, 17L), (plan.CharacterCount, plan.ModCount, plan.LogFileCount, plan.ByteCount));
        Assert.AreEqual((1, 1, 1), (result.CharacterCount, result.ModCount, result.LogFileCount));
        Assert.IsEmpty(result.Left);
        Assert.IsEmpty(result.CleanupProblems);
        Assert.AreEqual("settings", File.ReadAllText(Path.Combine(_old.Root, "settings.json")), "Only the three folders move.");
        File.Delete(Path.Combine(_old.Root, "settings.json"));
        File.SetAttributes(Path.Combine(_new.Mods, "Example", "mod.dll"), FileAttributes.Normal);
        AssertAllMoved();
        Assert.IsFalse(PlayerFolderMove.HoldsFiles(_old));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void ATakenName_StaysAndIsNamed_AndNothingIsOverwritten(bool isSameDrive)
    {
        WriteOldFiles();
        Write("theirs", _new.Mods, "Example", "mod.dll");
        var move = Move(isSameDrive);

        Assert.AreEqual(Path.Combine("Mods", "Example"), move.Plan().Staying.Single());
        var result = move.Run();

        Assert.AreEqual(Path.Combine("Mods", "Example"), result.Left.Single().Item);
        Assert.AreEqual(2, result.MovedCount);
        Assert.AreEqual("theirs", File.ReadAllText(Path.Combine(_new.Mods, "Example", "mod.dll")));
        Assert.AreEqual("dll", File.ReadAllText(Path.Combine(_old.Mods, "Example", "mod.dll")));
        Assert.IsTrue(PlayerFolderMove.HoldsFiles(_old));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    [DataRow(true, FileShare.None)]
    [DataRow(false, FileShare.None)]
    [DataRow(false, FileShare.Read)]
    public void AFileHeldOpen_KeepsItsWholeItemWhereItWas(bool isSameDrive, FileShare share)
    {
        WriteOldFiles();
        using (new FileStream(Path.Combine(_old.Mods, "Example", "mod.dll"), FileMode.Open, FileAccess.Read, share))
        {
            var result = Move(isSameDrive).Run();

            Assert.AreEqual(Path.Combine("Mods", "Example"), result.Left.Single().Item);
            Assert.AreEqual(2, result.MovedCount);
            Assert.IsFalse(Directory.Exists(_new.Mods) && Directory.EnumerateFileSystemEntries(_new.Mods).Any(), "No half copy is left.");
        }

        Assert.AreEqual("dll", File.ReadAllText(Path.Combine(_old.Mods, "Example", "mod.dll")));
        Move(isSameDrive).Run();
        AssertAllMoved();
    }

    [TestMethod]
    public void AMoveIsRefused_WithTooLittleRoom_OnlyWhenItCopies()
    {
        WriteOldFiles();

        StringAssert.Contains(Move(isSameDrive: false, freeBytes: 16).Plan().Refusal, "enough room");
        Assert.IsNull(Move(isSameDrive: false, freeBytes: 17).Plan().Refusal);
        Assert.IsNull(Move(isSameDrive: true, freeBytes: 0).Plan().Refusal);
    }

    [TestMethod]
    public void OneFolderLinkedToAnotherDrive_IsCopied_WhileTheRestAreRenamed()
    {
        WriteOldFiles();
        var move = new PlayerFolderMove(_old, _new, (oldFolder, _) => oldFolder != _old.Characters, _ => 10);

        StringAssert.Contains(move.Plan().Refusal, "enough room", "The character's 11 bytes are copied.");
        Assert.AreEqual(3, move.Run().MovedCount);

        AssertAllMoved();
    }

    [TestMethod]
    public void WhetherFoldersAreOnOneDrive_IsFoundByTrying_LeavingNothingBehind()
    {
        WriteOldFiles();
        var move = new PlayerFolderMove(_old, _new);

        Assert.IsNull(move.Plan().Refusal);
        Assert.IsEmpty(Directory.EnumerateFileSystemEntries(_new.Root));
        Assert.AreEqual(3, move.Run().MovedCount);

        AssertAllMoved();
    }

    [TestMethod]
    public void AMoveIsRefused_IntoItsOwnFolders_ToAMissingOne_AndWithNothingToMove()
    {
        StringAssert.Contains(Move(isSameDrive: true).Plan().Refusal, "no files");
        WriteOldFiles();

        StringAssert.Contains(new PlayerFolderMove(_old, new PlayerFolders(Path.Combine(_old.Characters, "One"))).Plan().Refusal, "inside the old Characters folder");
        StringAssert.Contains(new PlayerFolderMove(_old, new PlayerFolders(Path.Combine(_directory, "Missing"))).Plan().Refusal, "doesn't exist");
        Assert.IsNull(new PlayerFolderMove(_old, new PlayerFolders(Directory.CreateDirectory(Path.Combine(_old.Root, "CharactersToo")).FullName)).Plan().Refusal, "Only the three folders move, so beside them is fine.");
    }

    [TestMethod]
    public void AMoveStoppedWhileCopying_StartsThatItemAgain()
    {
        WriteOldFiles();
        Write("hea", _new.Characters, "One" + PlayerFolderMove.CopyingSuffix, "character.json");

        Assert.IsFalse(Move(isSameDrive: false).WasInterrupted);
        Assert.AreEqual(3, Move(isSameDrive: false).Run().MovedCount);

        AssertAllMoved();
    }

    [TestMethod]
    public void AMoveCarriedOn_KeepsWhatWasCopiedWhole_AndDropsWhatIsNoLongerThere()
    {
        WriteOldFiles();
        var copy = Path.Combine(_new.Characters, "One" + PlayerFolderMove.CopyingSuffix);
        Write("header", copy, "character.json");
        Write("tab", copy, "Definitions", "Items.jsonl");
        Write("gone", copy, "Definitions", "Deleted.jsonl");
        var copiedBefore = DateTime.UtcNow.AddDays(-3);
        File.SetLastWriteTimeUtc(Path.Combine(copy, "character.json"), copiedBefore);

        Move(isSameDrive: false).Run();

        Assert.AreEqual(copiedBefore, File.GetLastWriteTimeUtc(Path.Combine(_new.Characters, "One", "character.json")));
        AssertAllMoved();
    }

    [TestMethod]
    public void AMoveStoppedOnceTheCopyIsWhole_IsFinished()
    {
        WriteOldFiles();
        Write("header", _new.Characters, "One" + PlayerFolderMove.CopyingSuffix, "character.json");
        Write("table", _new.Characters, "One" + PlayerFolderMove.CopyingSuffix, "Definitions", "Items.jsonl");
        Directory.Move(Path.Combine(_old.Characters, "One"), Path.Combine(_old.Characters, "One" + PlayerFolderMove.MovedAwaySuffix));

        Assert.IsTrue(Move(isSameDrive: false).WasInterrupted);
        Assert.IsTrue(PlayerFolderMove.HoldsFiles(_old));
        Assert.AreEqual(1, Move(isSameDrive: false).Plan().CharacterCount);
        Assert.AreEqual(3, Move(isSameDrive: false).Run().MovedCount);

        AssertAllMoved();
    }

    [TestMethod]
    public void AMoveStoppedWhileDeletingTheOriginal_IsFinished()
    {
        WriteOldFiles();
        Write("header", _new.Characters, "One", "character.json");
        Write("table", _new.Characters, "One", "Definitions", "Items.jsonl");
        Directory.Move(Path.Combine(_old.Characters, "One"), Path.Combine(_old.Characters, "One" + PlayerFolderMove.MovedAwaySuffix));
        File.Delete(Path.Combine(_old.Characters, "One" + PlayerFolderMove.MovedAwaySuffix, "character.json"));

        Assert.AreEqual(3, Move(isSameDrive: false).Run().MovedCount);

        AssertAllMoved();
    }

    [TestMethod]
    public void AnOriginalMarkedMoved_WithoutAWholeCopy_GetsItsNameBack()
    {
        WriteOldFiles();
        Write("someone else's", _new.Characters, "One", "character.json");
        Directory.Move(Path.Combine(_old.Characters, "One"), Path.Combine(_old.Characters, "One" + PlayerFolderMove.MovedAwaySuffix));

        var result = Move(isSameDrive: false).Run();

        Assert.AreEqual(Path.Combine("Characters", "One"), result.Left.Single().Item);
        Assert.AreEqual("header", File.ReadAllText(Path.Combine(_old.Characters, "One", "character.json")));
        Assert.AreEqual("someone else's", File.ReadAllText(Path.Combine(_new.Characters, "One", "character.json")));
    }
}
