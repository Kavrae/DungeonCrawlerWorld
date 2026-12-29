using Engine.Persistence;
using Engine.Settings;
using Game.Bootstrap;

namespace Tests.GameTests.Bootstrap;

/// <summary>Starts, one after another, over a temporary home folder: which folders each uses, what it moves, and what it tells the player.</summary>
[TestClass]
public sealed class PlayerStartupTests
{
    private readonly string _directory = Directory.CreateTempSubdirectory("PlayerStartupTests-").FullName;
    private readonly PlayerFolders _home;
    private readonly PlayerFolders _chosen;

    public PlayerStartupTests()
    {
        _home = new PlayerFolders(Path.Combine(_directory, "Home"));
        _chosen = new PlayerFolders(Path.Combine(_directory, "Chosen"));
    }

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(_directory);

    private PlayerStartup StartGame() => PlayerStartup.ForGame(_home, PlayerStartupSettings.All, static _ => { });

    private PlayerStartup StartWorkshop() => PlayerStartup.ReadOnly(_home, static _ => { });

    private static void WriteSave(PlayerFolders folders, string name = "One")
    {
        Directory.CreateDirectory(Path.Combine(folders.Saves, name));
        File.WriteAllText(Path.Combine(folders.Saves, name, "save.json"), name);
    }

    private static bool HasSave(PlayerFolders folders, string name = "One") => File.Exists(Path.Combine(folders.Saves, name, "save.json"));

    /// <summary>A game in which the player chooses _chosen, and to move the files there when moves is true.</summary>
    private void ChooseFolder(bool moves)
    {
        using var startup = StartGame();
        var location = startup.CreateSaveLocation();
        Assert.IsNull(PlayerSaveLocation.ProblemWith(_chosen.Root));
        location.Choose(_chosen.Root);
        if (moves)
        {
            location.MoveAtNextStart(location.PossibleMoveSources()[0]);
        }
    }

    [TestMethod]
    public void AFirstStart_UsesTheHomeFolder_AndWritesNoSettings()
    {
        using var startup = StartGame();

        Assert.AreEqual(_home.Root, startup.Folders.Root);
        Assert.AreEqual(Path.Combine(_home.Root, "Saves"), startup.Folders.Saves);
        Assert.AreEqual(Path.Combine(_home.Root, "Mods"), startup.Folders.Mods);
        Assert.AreEqual(Path.Combine(_home.Root, "Logs", "player-activity.log"), startup.Folders.PlayerActivityLog);
        Assert.AreEqual(PlayerStartupSettings.LogExpirationDays.DefaultValue, startup.LogRetentionDays);
        Assert.IsEmpty(startup.Notices);
        Assert.IsFalse(File.Exists(Path.Combine(_home.Root, PlayerStartup.SettingsFileName)));
    }

    [TestMethod]
    public void AChosenFolder_IsUsedFromTheNextStart_LeavingTheFiles_WhichCanMoveLater()
    {
        WriteSave(_home);
        ChooseFolder(moves: false);

        using (var second = StartGame())
        {
            Assert.AreEqual(_chosen.Root, second.Folders.Root);
            Assert.IsTrue(HasSave(_home));
            Assert.IsEmpty(second.Notices);
        }

        using (var third = StartGame())
        {
            var location = third.CreateSaveLocation();
            Assert.AreEqual(_home.Root, location.PossibleMoveSources().Single());
            location.MoveAtNextStart(_home.Root);
        }

        using var fourth = StartGame();
        Assert.IsTrue(HasSave(_chosen));
        Assert.IsFalse(HasSave(_home));
    }

    [TestMethod]
    public void APendingMove_IsMadeOnce_AndTold()
    {
        WriteSave(_home);
        ChooseFolder(moves: true);

        using (var second = StartGame())
        {
            Assert.AreEqual(_chosen.Root, second.Folders.Root);
            Assert.IsTrue(HasSave(_chosen));
            Assert.IsFalse(Directory.Exists(_home.Saves));
            Assert.IsFalse(second.CreateSaveLocation().IsMovePending);
            StringAssert.StartsWith(second.Notices.Single().Text, "1 save, 0 mods and 0 log files moved");
        }

        using var third = StartGame();
        Assert.IsEmpty(third.Notices);
    }

    [TestMethod]
    public void ACancelledMove_AndOneToAFolderNoLongerChosen_MoveNothing()
    {
        WriteSave(_home);
        ChooseFolder(moves: true);
        using (var workshop = StartWorkshop())
        {
            var location = workshop.CreateSaveLocation();
            location.Choose(Path.Combine(_directory, "Other"));
            location.Choose(_chosen.Root);
            Assert.IsFalse(location.IsMovePending, "Going back to a folder doesn't bring its move back.");
            location.MoveAtNextStart(_home.Root);
            location.CancelMove();
        }

        using var next = StartGame();
        Assert.AreEqual(_chosen.Root, next.Folders.Root);
        Assert.IsTrue(HasSave(_home));
        Assert.IsEmpty(next.Notices);
    }

    [TestMethod]
    public void WithAnotherProgramOpen_TheMoveWaits_AndTheOldFoldersStayInUse()
    {
        WriteSave(_home);
        ChooseFolder(moves: true);

        using (var workshop = StartWorkshop())
        {
            Assert.AreEqual(_home.Root, workshop.Folders.Root, "The files are still there.");
            using var game = StartGame();
            Assert.AreEqual(_home.Root, game.Folders.Root);
            Assert.IsTrue(HasSave(_home));
            StringAssert.Contains(game.Notices.Single().Text, "already open");
            Assert.IsTrue(game.CreateSaveLocation().IsMovePending);
        }

        using var next = StartGame();
        Assert.IsTrue(HasSave(_chosen));
        Assert.AreEqual(_chosen.Root, next.Folders.Root);
    }

    [TestMethod]
    public void AMissingFolder_IsReplacedByHome_ForThatStartOnly()
    {
        ChooseFolder(moves: false);
        StartGame().Dispose();
        var unplugged = _chosen.Root + " unplugged";
        Directory.Move(_chosen.Root, unplugged);

        using (var without = StartGame())
        {
            Assert.AreEqual(_home.Root, without.Folders.Root);
            Assert.AreEqual(_chosen.Root, without.CreateSaveLocation().ChosenRoot);
            StringAssert.Contains(without.Notices.Single().Text, _chosen.Root);
            Assert.IsFalse(Directory.Exists(_chosen.Root));
            WriteSave(_home, "Made without it");
        }

        Directory.Move(unplugged, _chosen.Root);
        using var again = StartGame();
        Assert.AreEqual(_chosen.Root, again.Folders.Root);
        Assert.IsEmpty(again.Notices);
        Assert.AreEqual(_home.Root, again.CreateSaveLocation().PossibleMoveSources().Single(), "What was saved meanwhile can move.");
    }

    [TestMethod]
    public void AMoveToAMissingFolder_Waits_WithTheOldFoldersInUse()
    {
        WriteSave(_home);
        ChooseFolder(moves: true);
        Directory.Delete(_chosen.Root);

        using (var without = StartGame())
        {
            Assert.AreEqual(_home.Root, without.Folders.Root);
            Assert.IsTrue(without.CreateSaveLocation().IsMovePending);
            StringAssert.Contains(without.Notices.Single().Text, "haven't moved");
        }

        Directory.CreateDirectory(_chosen.Root);
        using var next = StartGame();
        Assert.IsTrue(HasSave(_chosen));
    }

    [TestMethod]
    public void AMoveFromAMissingFolder_Waits_WithTheChosenFolderInUse()
    {
        ChooseFolder(moves: false);
        var other = Path.Combine(_directory, "Other");
        Directory.CreateDirectory(other);
        using (var second = StartGame())
        {
            var location = second.CreateSaveLocation();
            location.Choose(other);
            location.MoveAtNextStart(_chosen.Root);
        }

        Directory.Delete(_chosen.Root, recursive: true);

        using var next = StartGame();
        Assert.AreEqual(other, next.Folders.Root);
        Assert.IsTrue(next.CreateSaveLocation().IsMovePending);
        StringAssert.Contains(next.Notices.Single().Text, "haven't moved");
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void AMoveLeavingAnItemBetweenTheFolders_IsFinishedByALaterStart()
    {
        WriteSave(_home, "Two");
        ChooseFolder(moves: true);
        WriteSave(_home, "One" + PlayerFolderMove.MovedAwaySuffix);
        WriteSave(_chosen, "One" + PlayerFolderMove.CopyingSuffix);
        File.Copy(Path.Combine(_home.Saves, "One" + PlayerFolderMove.MovedAwaySuffix, "save.json"), Path.Combine(_chosen.Saves, "One" + PlayerFolderMove.CopyingSuffix, "save.json"), overwrite: true);

        using (new FileStream(Path.Combine(_home.Saves, "One" + PlayerFolderMove.MovedAwaySuffix, "save.json"), FileMode.Open, FileAccess.Read, FileShare.None))
        using (var blocked = StartGame())
        {
            Assert.AreEqual(_chosen.Root, blocked.Folders.Root, "What did move is there.");
            Assert.IsTrue(HasSave(_chosen, "Two"));
            Assert.IsTrue(blocked.CreateSaveLocation().IsMovePending);
            StringAssert.Contains(blocked.Notices.Single().Text, "try again");
        }

        using var next = StartGame();
        Assert.IsTrue(HasSave(_chosen));
        Assert.IsFalse(next.CreateSaveLocation().IsMovePending);
        Assert.IsFalse(PlayerFolderMove.HoldsFiles(_home));
    }

    [TestMethod]
    public void SettingsThatCannotBeRead_AreTold_AndOnlyTheGameSetsThemAside()
    {
        ChooseFolder(moves: false);
        var settingsFile = Path.Combine(_home.Root, PlayerStartup.SettingsFileName);
        File.WriteAllText(settingsFile, "{ broken");

        using (var workshop = StartWorkshop())
        {
            StringAssert.Contains(workshop.Notices.Single().Text, settingsFile);
        }

        Assert.AreEqual("{ broken", File.ReadAllText(settingsFile));
        using (var game = StartGame())
        {
            Assert.AreEqual(_home.Root, game.Folders.Root);
            StringAssert.Contains(game.Notices.Single().Text, "Save Location");
        }

        Assert.AreEqual("{ broken", File.ReadAllText(settingsFile + ".bad"));
        using var next = StartGame();
        Assert.IsEmpty(next.Notices);
    }

    [TestMethod]
    public void AProgramBesideTheGame_UsesTheSameFolders_AndWritesNothing()
    {
        ChooseFolder(moves: false);
        var settingsFile = Path.Combine(_home.Root, PlayerStartup.SettingsFileName);
        var before = File.ReadAllText(settingsFile);

        using var workshop = StartWorkshop();

        Assert.AreEqual(_chosen.Root, workshop.Folders.Root);
        Assert.AreEqual(before, File.ReadAllText(settingsFile));
    }

    [TestMethod]
    [DataRow("  \"C:\\Games\\Mine\\\"  ", "C:\\Games\\Mine")]
    [DataRow("Games", null)]
    [DataRow("\\Games", null)]
    [DataRow("   ", null)]
    [OSCondition(OperatingSystems.Windows)]
    public void AFolderTyped_IsReadAsAFullPath_OrRefused(string text, string? expectedRoot)
    {
        var problem = PlayerSaveLocation.TryRead(text, out var root);

        Assert.AreEqual(expectedRoot is null, problem is not null);
        if (expectedRoot is not null)
        {
            Assert.AreEqual(expectedRoot, root);
        }
    }
}
