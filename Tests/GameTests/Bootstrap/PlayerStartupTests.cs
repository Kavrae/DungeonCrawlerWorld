using Engine.Persistence;
using Engine.Settings;
using Game.Bootstrap;
using Game.Characters;

namespace Tests.GameTests.Bootstrap;

/// <summary>Starts, one after another, over a temporary home folder: which folders each uses, what it moves, and what it tells the player.</summary>
[TestClass]
public sealed class PlayerStartupTests
{
    private readonly string _directory = Directory.CreateTempSubdirectory("PlayerStartupTests-").FullName;
    private readonly PlayerFolders _home;
    private readonly PlayerFolders _chosen;

    private static readonly UserSetting<int> Count = UserSetting.Of("Test", "Count", 3, static _ => null);
    private static readonly IReadOnlyList<UserSetting> CharacterSettings = [Count];
    private static readonly UserSetting<int> Layout = UserSetting.Of("Test", "Layout", 1, static _ => null);
    private static readonly DateTimeOffset LongAgo = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public PlayerStartupTests()
    {
        _home = new PlayerFolders(Path.Combine(_directory, "Home"));
        _chosen = new PlayerFolders(Path.Combine(_directory, "Chosen"));
    }

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(_directory);

    private PlayerStartup StartGame(string? characterId = null) => PlayerStartup.ForGame(_home, PlayerStartupSettings.All, CharacterSettings, [Layout], static _ => { }, characterId);

    private PlayerStartup StartWorkshop() => PlayerStartup.ReadOnly(_home, static _ => { });

    /// <summary>A character in a folder of its name alone, last played some days after LongAgo.</summary>
    private static void WriteCharacter(PlayerFolders folders, string name = "One", int playedOnDay = 0)
    {
        var id = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))[..CharacterIdentity.IdLength].ToLowerInvariant();
        Directory.CreateDirectory(Path.Combine(folders.Characters, name));
        File.WriteAllText(Path.Combine(folders.Characters, name, CharacterFolder.IdentityFileName), new CharacterIdentity(id, name, LongAgo, LongAgo.AddDays(playedOnDay)).Write());
    }

    private static bool HasCharacter(PlayerFolders folders, string name = "One") => File.Exists(Path.Combine(folders.Characters, name, CharacterFolder.IdentityFileName));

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
        Assert.AreEqual(Path.Combine(_home.Root, "Characters"), startup.Folders.Characters);
        Assert.AreEqual(Path.Combine(_home.Root, "Mods"), startup.Folders.Mods);
        Assert.AreEqual(Path.Combine(_home.Root, "Logs", "player-activity.log"), startup.Folders.PlayerActivityLog);
        Assert.AreEqual(PlayerStartupSettings.LogExpirationDays.DefaultValue, startup.LogRetentionDays);
        Assert.IsEmpty(startup.Notices);
        Assert.IsFalse(File.Exists(Path.Combine(_home.Root, FileSettingsSource.FileName)));
    }

    [TestMethod]
    public void AFirstStart_MakesTest_WhichLaterStartsPlayAgain()
    {
        string directory;
        using (var first = StartGame())
        {
            directory = first.Character!.Directory;
            Assert.AreEqual("Test", first.Character.Identity.Name);
            Assert.AreEqual(Path.Combine(directory, "Saves"), first.Character.Saves);
            Assert.IsNotNull(first.Saves);
        }

        using var second = StartGame();
        Assert.AreEqual(directory, second.Character!.Directory);
        Assert.AreEqual(directory, Directory.GetDirectories(_home.Characters).Single());
    }

    [TestMethod]
    public void TheMostRecentlyPlayedCharacter_IsPlayed()
    {
        WriteCharacter(_home, "Older", playedOnDay: 1);
        WriteCharacter(_home, "Newer", playedOnDay: 2);

        using (var workshop = StartWorkshop())
        {
            Assert.AreEqual("Newer", workshop.Character!.Identity.Name);
        }

        using var game = StartGame();
        Assert.AreEqual("Newer", game.Character!.Identity.Name);
        Assert.IsGreaterThan(LongAgo.AddDays(2), CharacterFolder.FindAll(_home.Characters).MostRecentlyPlayed!.Identity.LastPlayedUtc);
    }

    [TestMethod]
    public void ACharactersSetting_IsInItsOwnFile_AndNotAnothers()
    {
        WriteCharacter(_home, "One", playedOnDay: 1);
        WriteCharacter(_home, "Two");
        using (var asOne = StartGame())
        {
            asOne.CharacterSettings.Set(Count, 7);
            asOne.Settings.Set(PlayerStartupSettings.LogExpirationDays, 5);
        }

        StringAssert.Contains(File.ReadAllText(Path.Combine(_home.Characters, "One", "settings.json")), "Test.Count");
        Assert.DoesNotContain("Test.Count", File.ReadAllText(Path.Combine(_home.Root, "settings.json")));
        WriteCharacter(_home, "Two", playedOnDay: 100000);

        using var asTwo = StartGame();
        Assert.AreEqual("Two", asTwo.Character!.Identity.Name);
        Assert.AreEqual(Count.DefaultValue, asTwo.CharacterSettings.Get(Count));
        Assert.AreEqual(5, asTwo.LogRetentionDays);
    }

    private static void InstallMod(PlayerFolders folders, string name) => Directory.CreateDirectory(Path.Combine(folders.Mods, name, "Definitions"));

    [TestMethod]
    public void AModInstalledLater_IsOffForACharacterThatExists_AndToldOnce()
    {
        InstallMod(_home, "First");
        using (var first = StartGame())
        {
            CollectionAssert.AreEqual(new[] { "First" }, first.Mods.ModsToLoad.ToArray());
            Assert.IsEmpty(first.Notices);
        }

        InstallMod(_home, "Second");
        using (var second = StartGame())
        {
            CollectionAssert.AreEqual(new[] { "First" }, second.Mods.ModsToLoad.ToArray());
            var notice = second.Notices.Single();
            StringAssert.Contains(notice.Text, "Second");
            StringAssert.Contains(notice.Text, "Test");
        }

        using var third = StartGame();
        Assert.IsEmpty(third.Notices);
    }

    [TestMethod]
    public void EachCharacter_HasItsOwnMods()
    {
        InstallMod(_home, "Mod");
        WriteCharacter(_home, "One", playedOnDay: 1);
        using (var asOne = StartGame())
        {
            asOne.Mods.SetOn("Mod", false);
        }

        WriteCharacter(_home, "Two", playedOnDay: 100000);
        using (var asTwo = StartGame())
        {
            Assert.Contains("Mod", asTwo.Mods.ModsToLoad);
        }

        WriteCharacter(_home, "One", playedOnDay: 200000);
        using var asOneAgain = StartGame();
        Assert.IsEmpty(asOneAgain.Mods.ModsToLoad);
    }

    [TestMethod]
    public void AModThatIsMissing_OrModsThatCannotBeRead_AreTold()
    {
        InstallMod(_home, "Mod");
        string modsPath;
        using (var first = StartGame())
        {
            modsPath = first.Character!.ModsPath;
        }

        Directory.Delete(Path.Combine(_home.Mods, "Mod"), recursive: true);
        using (var without = StartGame())
        {
            StringAssert.Contains(without.Notices.Single().Text, "aren't installed");
        }

        InstallMod(_home, "Mod");
        File.WriteAllText(modsPath, "{ not json");
        using var unreadable = StartGame();
        StringAssert.Contains(unreadable.Notices.Single().Text, "no mods are on");
        Assert.IsEmpty(unreadable.Mods.ModsToLoad);
    }

    [TestMethod]
    public void WhatAnInterruptedMoveLeft_IsNoMod()
    {
        InstallMod(_home, "Mod" + PlayerFolderMove.MovedAwaySuffix);
        InstallMod(_home, "Mod" + PlayerFolderMove.CopyingSuffix);
        using var startup = StartGame();

        Assert.IsEmpty(startup.Mods.Listed);
    }

    [TestMethod]
    public void AProgramBesideTheGame_WritesNoMods()
    {
        InstallMod(_home, "Mod");
        WriteCharacter(_home);
        using var workshop = StartWorkshop();

        Assert.IsEmpty(workshop.Mods.Listed);
        Assert.IsFalse(File.Exists(workshop.Character!.ModsPath));
    }

    [TestMethod]
    public void ACharacterPlayedInAnotherGame_IsPlayedWithoutSaves_AndTold()
    {
        using (var first = StartGame())
        {
            using var second = StartGame();

            Assert.AreEqual(first.Character!.Directory, second.Character!.Directory);
            Assert.IsNotNull(first.Saves);
            Assert.IsNull(second.Saves);
            Assert.IsNull(second.BeginGame(null, savesNewGame: true));
            StringAssert.Contains(Assert.ThrowsExactly<GameStartRefusedException>(() => second.BeginGame("Any", savesNewGame: true)).Message, "can't be saved now");
            StringAssert.Contains(second.Notices.Single().Text, "already being played");
        }

        using var next = StartGame();
        Assert.IsNotNull(next.Saves);
        Assert.IsEmpty(next.Notices);
    }

    /// <summary>Begins game and writes a line to it, so it is worth a save however short.</summary>
    private static void Begin(PlayedGame game, int seed)
    {
        game.Begin(new GameFacts(seed, "abc", new Dictionary<string, int>(), [], new Dictionary<string, string>()));
        game.Folder.Writer.Append(game.Folder.DefinitionsPathOf("Actions.jsonl"), "{}", "{}");
    }

    [TestMethod]
    public void AGame_IsSavedAsItCloses_AndTheNextCanGoOnFromIt()
    {
        string save;
        using (var first = StartGame())
        using (var game = first.BeginGame(null, savesNewGame: true)!)
        {
            Begin(game, seed: 5);
            save = game.Finish(TimeSpan.Zero)!;
        }

        using (var workshop = StartWorkshop())
        using (var copy = workshop.BeginGame(save, savesNewGame: false)!)
        {
            Assert.AreEqual(5, copy.Loaded!.Seed);
            Assert.IsFalse(Directory.Exists(workshop.Character!.Current));
        }

        using var second = StartGame();
        using var going = second.BeginGame(save, savesNewGame: true)!;
        Assert.AreEqual(5, going.Loaded!.Seed);
        Assert.AreEqual(second.Character!.Current, going.Folder.Directory);
        Assert.IsEmpty(second.Notices);
    }

    [TestMethod]
    public void AGameThatCrashed_IsToldAtTheNextStart_ExceptOneThatSavesNothing()
    {
        using (var first = StartGame())
        using (var game = first.BeginGame(null, savesNewGame: true)!)
        {
            Begin(game, seed: 5);
        }

        using (var benchmark = StartGame())
        {
            Assert.IsNull(benchmark.BeginGame(null, savesNewGame: false));
            Assert.IsTrue(Directory.Exists(benchmark.Character!.Current));
            Assert.IsEmpty(benchmark.Notices);
        }

        using var next = StartGame();
        using var nextGame = next.BeginGame(null, savesNewGame: true);
        StringAssert.Contains(next.Notices.Single().Text, "recovered");
        Assert.HasCount(1, next.Saves!.List());
    }

    [TestMethod]
    public void ASaveThatDoesNotExist_RefusesTheStart()
    {
        using var startup = StartGame();

        var refusal = Assert.ThrowsExactly<GameStartRefusedException>(() => startup.BeginGame("Missing", savesNewGame: true));

        StringAssert.Contains(refusal.Message, "Missing");
        Assert.IsFalse(Directory.Exists(startup.Character!.Current));
    }

    private List<string> PlayTwoGames_AndDamageTheNewer()
    {
        var names = new List<string>();
        foreach (var seed in new[] { 5, 6 })
        {
            using var startup = StartGame();
            using var game = startup.BeginGame(null, savesNewGame: true)!;
            Begin(game, seed);
            names.Add(game.Finish(TimeSpan.Zero)!);
            if (seed == 6)
            {
                File.Delete(Path.Combine(startup.Character!.Saves, names[1], "Definitions", "Actions.jsonl"));
            }
        }

        return names;
    }

    [TestMethod]
    public void ADamagedNewestSave_IsTold_AndTheGameGoesOnFromTheNextNewest()
    {
        var names = PlayTwoGames_AndDamageTheNewer();
        using var startup = StartGame();

        using var game = startup.BeginGame(names[1], savesNewGame: true)!;

        Assert.AreEqual((names[0], 5), (game.LoadedName, game.Loaded!.Seed));
        StringAssert.Contains(startup.Notices.Single().Text, names[1]);
        Assert.IsTrue(Directory.Exists(Path.Combine(startup.Character!.Damaged, names[1])));
    }

    [TestMethod]
    public void ABenchmark_NeverMeasuresAnOlderSaveInPlaceOfADamagedOne()
    {
        var names = PlayTwoGames_AndDamageTheNewer();
        using var startup = StartGame();

        StringAssert.Contains(Assert.ThrowsExactly<GameStartRefusedException>(() => startup.BeginGame(names[1], savesNewGame: false)).Message, "damaged");
    }

    [TestMethod]
    public void ALoadedSave_SaysWhichModsDiffer_AndWhatWasLeftOut()
    {
        Assert.IsNull(LoadedSaveNotice.For("One", ["Same"], ["same"], []));

        var mods = LoadedSaveNotice.For("One", ["Same", "Gone"], ["Same", "Added"], [])!.Text;
        StringAssert.Matches(mods, new System.Text.RegularExpressions.Regex("One.*are off now:\nGone\n.*weren't when the save was made:\nAdded$", System.Text.RegularExpressions.RegexOptions.Singleline));
        Assert.DoesNotContain("Same", mods);

        var lost = LoadedSaveNotice.For("One", [], [], [new Engine.Content.ContentFailure("Actions.jsonl", 3, null, "no such effect")])!.Text;
        StringAssert.Contains(lost, "Actions.jsonl:3: no such effect");
    }

    [TestMethod]
    public void ACharacterAskedFor_IsPlayed_AndOneThatDoesNotExistRefusesTheStart()
    {
        WriteCharacter(_home, "Older", playedOnDay: 1);
        WriteCharacter(_home, "Newer", playedOnDay: 2);
        var olderId = CharacterFolder.FindAll(_home.Characters).Characters.Single(static character => character.Identity.Name == "Older").Identity.Id;
        Assert.AreEqual(olderId, CharacterArgument.Parse(["--seed=1", $"--CHARACTER={olderId.ToUpperInvariant()}"]));
        Assert.IsNull(CharacterArgument.Parse(["--seed=1"]));

        using (var reading = PlayerStartup.ReadOnly(_home, static _ => { }, olderId))
        {
            Assert.AreEqual("Older", reading.Character!.Identity.Name);
        }

        var refusal = Assert.ThrowsExactly<GameStartRefusedException>(() => StartGame("00000000"));
        StringAssert.Contains(refusal.Message, olderId);
        Assert.HasCount(2, Directory.GetDirectories(_home.Characters));
        using (var game = StartGame(olderId))
        {
            Assert.AreEqual("Older", game.Character!.Identity.Name);
        }

        Directory.CreateDirectory(Path.Combine(_home.Characters, "Copy"));
        File.Copy(Path.Combine(_home.Characters, "Older", CharacterFolder.IdentityFileName), Path.Combine(_home.Characters, "Copy", CharacterFolder.IdentityFileName));
        StringAssert.Contains(Assert.ThrowsExactly<GameStartRefusedException>(() => StartGame(olderId)).Message, "More than one");
    }

    [TestMethod]
    public void TheWindowLayout_IsEachCharactersOwn_InAFileThatCanBeDeletedOrBroken()
    {
        WriteCharacter(_home, "One");
        WriteCharacter(_home, "Two");
        var ids = CharacterFolder.FindAll(_home.Characters).Characters.ToDictionary(static character => character.Identity.Name, static character => character.Identity.Id);
        using (var one = StartGame(ids["One"]))
        {
            one.UiLayout.Set(Layout, 7);
            one.CharacterSettings.Set(Count, 9);
        }

        using (var two = StartGame(ids["Two"]))
        {
            Assert.AreEqual(1, two.UiLayout.Get(Layout));
        }

        var path = Path.Combine(_home.Characters, "One", CharacterFolder.UiLayoutFileName);
        using (var again = StartGame(ids["One"]))
        {
            Assert.AreEqual(7, again.UiLayout.Get(Layout));
        }

        File.WriteAllText(path, "{ broken");
        using (var broken = StartGame(ids["One"]))
        {
            Assert.AreEqual(1, broken.UiLayout.Get(Layout));
            Assert.AreEqual(9, broken.CharacterSettings.Get(Count));
            StringAssert.Contains(broken.Notices.Single().Text, CharacterFolder.UiLayoutFileName);
        }
    }

    [TestMethod]
    [DataRow(PlayerFolderMove.CopyingSuffix)]
    [DataRow(PlayerFolderMove.MovedAwaySuffix)]
    public void ACharacterLeftHalfMoved_IsNotPlayed_NorToldOf(string suffix)
    {
        WriteCharacter(_home, "Half" + suffix, playedOnDay: 2);
        WriteCharacter(_home);

        using var startup = StartGame();

        Assert.AreEqual("One", startup.Character!.Identity.Name);
        Assert.IsEmpty(startup.Notices);
    }

    [TestMethod]
    public void AFolderThatSaysNoCharacter_IsNamed_AndLeftAlone()
    {
        var strange = Directory.CreateDirectory(Path.Combine(_home.Characters, "Strange")).FullName;
        File.WriteAllText(Path.Combine(strange, CharacterFolder.IdentityFileName), "{ broken");

        using var startup = StartGame();

        Assert.AreEqual("Test", startup.Character!.Identity.Name);
        StringAssert.Contains(startup.Notices.Single().Text, "Strange");
        Assert.AreEqual("{ broken", File.ReadAllText(Path.Combine(strange, CharacterFolder.IdentityFileName)));
        Assert.HasCount(1, Directory.GetFileSystemEntries(strange));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void ACharacterThatCannotBeOpenedThisTime_IsNotReplacedByANewOne()
    {
        WriteCharacter(_home);
        using (new FileStream(Path.Combine(_home.Characters, "One", CharacterFolder.IdentityFileName), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            using var startup = StartGame();

            Assert.IsNull(startup.Character);
            Assert.IsNull(startup.BeginGame(null, savesNewGame: true));
            Assert.IsTrue(startup.Notices.Any(static notice => notice.Text.Contains("no new one is made", StringComparison.Ordinal)));
        }

        Assert.HasCount(1, Directory.GetDirectories(_home.Characters));
        using var next = StartGame();
        Assert.AreEqual("One", next.Character!.Identity.Name);
    }

    [TestMethod]
    public void ARefusedSave_AlsoSaysThatTheLastGameWasRecovered()
    {
        using (var first = StartGame())
        using (var game = first.BeginGame(null, savesNewGame: true)!)
        {
            Begin(game, seed: 5);
        }

        using var next = StartGame();
        var refusal = Assert.ThrowsExactly<GameStartRefusedException>(() => next.BeginGame("Missing", savesNewGame: true));

        StringAssert.Contains(refusal.Message, "Missing");
        StringAssert.Contains(refusal.Message, "recovered");
    }

    [TestMethod]
    public void TheModuleSettings_AreTheApplicationsThenTheCharacters()
    {
        WriteCharacter(_home);
        Directory.CreateDirectory(_home.Root);
        File.WriteAllText(Path.Combine(_home.Root, FileSettingsSource.FileName), """{ "Some.Module": "1" }""");
        File.WriteAllText(Path.Combine(_home.Characters, "One", FileSettingsSource.FileName), """{ "Some.Module": "2" }""");

        using var startup = StartGame();

        CollectionAssert.AreEqual(
            new[] { (SettingsLayer.Application, "1"), (SettingsLayer.Profile, "2") },
            startup.ModuleSettings.Select(static source => (source.Layer, source.Overrides.Single().Value)).ToArray());
    }

    [TestMethod]
    public void WithNoCharacterPossible_TheGameStillStarts_AndSavesNothing()
    {
        Directory.CreateDirectory(_home.Root);
        File.WriteAllText(_home.Characters, "a file where the folder goes");

        using var startup = StartGame();
        startup.CharacterSettings.Set(Count, 7);

        Assert.IsNull(startup.Character);
        Assert.IsNull(startup.Saves);
        Assert.IsNull(startup.BeginGame(null, savesNewGame: true));
        Assert.AreEqual(7, startup.CharacterSettings.Get(Count));
        Assert.IsNotNull(startup.CharacterSettings.SaveProblem);
        StringAssert.Contains(startup.Notices.Single().Text, "won't be saved");
    }

    [TestMethod]
    public void ACharactersSettingsThatCannotBeRead_AreSetAside_AndTold()
    {
        WriteCharacter(_home);
        var settingsFile = Path.Combine(_home.Characters, "One", "settings.json");
        File.WriteAllText(settingsFile, "{ broken");

        using var startup = StartGame();

        StringAssert.Contains(startup.Notices.Single().Text, settingsFile);
        Assert.AreEqual("{ broken", File.ReadAllText(settingsFile + ".bad"));
    }

    [TestMethod]
    public void AProgramBesideTheGame_MakesNoCharacter()
    {
        using var workshop = StartWorkshop();

        Assert.IsNull(workshop.Character);
        Assert.IsNull(workshop.Saves);
        Assert.ThrowsExactly<GameStartRefusedException>(() => workshop.BeginGame("Any", savesNewGame: false));
        Assert.IsFalse(Directory.Exists(_home.Characters));
    }

    [TestMethod]
    public void AChosenFolder_IsUsedFromTheNextStart_LeavingTheFiles_WhichCanMoveLater()
    {
        WriteCharacter(_home);
        ChooseFolder(moves: false);

        using (var second = StartGame())
        {
            Assert.AreEqual(_chosen.Root, second.Folders.Root);
            Assert.IsTrue(HasCharacter(_home));
            Assert.IsEmpty(second.Notices);
        }

        using (var third = StartGame())
        {
            var location = third.CreateSaveLocation();
            Assert.AreEqual(_home.Root, location.PossibleMoveSources().Single());
            location.MoveAtNextStart(_home.Root);
        }

        using var fourth = StartGame();
        Assert.IsTrue(HasCharacter(_chosen));
        Assert.IsFalse(HasCharacter(_home));
    }

    [TestMethod]
    public void APendingMove_IsMadeOnce_AndTold()
    {
        WriteCharacter(_home);
        ChooseFolder(moves: true);

        using (var second = StartGame())
        {
            Assert.AreEqual(_chosen.Root, second.Folders.Root);
            Assert.IsTrue(HasCharacter(_chosen));
            Assert.IsFalse(Directory.Exists(_home.Characters));
            Assert.IsFalse(second.CreateSaveLocation().IsMovePending);
            StringAssert.StartsWith(second.Notices.Single().Text, "1 character, 0 mods and 0 log files moved");
        }

        using var third = StartGame();
        Assert.IsEmpty(third.Notices);
    }

    [TestMethod]
    public void ACancelledMove_AndOneToAFolderNoLongerChosen_MoveNothing()
    {
        WriteCharacter(_home);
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
        Assert.IsTrue(HasCharacter(_home));
        Assert.IsEmpty(next.Notices);
    }

    [TestMethod]
    public void WithAnotherProgramOpen_TheMoveWaits_AndTheOldFoldersStayInUse()
    {
        WriteCharacter(_home);
        ChooseFolder(moves: true);

        using (var workshop = StartWorkshop())
        {
            Assert.AreEqual(_home.Root, workshop.Folders.Root, "The files are still there.");
            using var game = StartGame();
            Assert.AreEqual(_home.Root, game.Folders.Root);
            Assert.IsTrue(HasCharacter(_home));
            StringAssert.Contains(game.Notices.Single().Text, "already open");
            Assert.IsTrue(game.CreateSaveLocation().IsMovePending);
        }

        using var next = StartGame();
        Assert.IsTrue(HasCharacter(_chosen));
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
            WriteCharacter(_home, "Made without it");
        }

        Directory.Move(unplugged, _chosen.Root);
        using var again = StartGame();
        Assert.AreEqual(_chosen.Root, again.Folders.Root);
        Assert.IsEmpty(again.Notices);
        Assert.AreEqual(_home.Root, again.CreateSaveLocation().PossibleMoveSources().Single(), "The character made meanwhile can move.");
    }

    [TestMethod]
    public void AMoveToAMissingFolder_Waits_WithTheOldFoldersInUse()
    {
        WriteCharacter(_home);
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
        Assert.IsTrue(HasCharacter(_chosen));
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
        WriteCharacter(_home, "Two");
        ChooseFolder(moves: true);
        WriteCharacter(_home, "One" + PlayerFolderMove.MovedAwaySuffix);
        WriteCharacter(_chosen, "One" + PlayerFolderMove.CopyingSuffix);
        File.Copy(Path.Combine(_home.Characters, "One" + PlayerFolderMove.MovedAwaySuffix, CharacterFolder.IdentityFileName), Path.Combine(_chosen.Characters, "One" + PlayerFolderMove.CopyingSuffix, CharacterFolder.IdentityFileName), overwrite: true);

        using (new FileStream(Path.Combine(_home.Characters, "One" + PlayerFolderMove.MovedAwaySuffix, CharacterFolder.IdentityFileName), FileMode.Open, FileAccess.Read, FileShare.None))
        using (var blocked = StartGame())
        {
            Assert.AreEqual(_chosen.Root, blocked.Folders.Root, "What did move is there.");
            Assert.IsTrue(HasCharacter(_chosen, "Two"));
            Assert.IsTrue(blocked.CreateSaveLocation().IsMovePending);
            StringAssert.Contains(blocked.Notices.Single().Text, "try again");
        }

        using var next = StartGame();
        Assert.IsTrue(HasCharacter(_chosen));
        Assert.IsFalse(next.CreateSaveLocation().IsMovePending);
        Assert.IsFalse(PlayerFolderMove.HoldsFiles(_home));
    }

    [TestMethod]
    public void SettingsThatCannotBeRead_AreTold_AndOnlyTheGameSetsThemAside()
    {
        ChooseFolder(moves: false);
        var settingsFile = Path.Combine(_home.Root, FileSettingsSource.FileName);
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
        var settingsFile = Path.Combine(_home.Root, FileSettingsSource.FileName);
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
