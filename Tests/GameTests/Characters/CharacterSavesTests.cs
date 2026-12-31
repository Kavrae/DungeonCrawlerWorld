using Engine.Persistence;
using Game.Characters;

namespace Tests.GameTests.Characters;

/// <summary>A character's saves over a temporary folder: games that close, crash, are saved by hand and are gone back to, and saves something is wrong with.</summary>
[TestClass]
public sealed class CharacterSavesTests
{
    private const string TableHeader = "{\"fmt\":1,\"table\":\"Actions\"}";
    private static readonly DateTimeOffset Start = new(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly CharacterIdentity Test = new("3f9a1c7e", "Test", Start, Start);

    private readonly string _directory = Directory.CreateTempSubdirectory("CharacterSavesTests-").FullName;
    private readonly List<string> _reports = [];
    private readonly StepClock _clock = new() { Now = Start };

    private sealed class StepClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; }

        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private string SavesDirectory => Path.Combine(_directory, "Saves");

    private string Current => Path.Combine(_directory, "Current");

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(_directory);

    private string DamagedDirectory => Path.Combine(_directory, "Damaged");

    private CharacterSaves Saves(CharacterIdentity? character = null) => new(SavesDirectory, Current, DamagedDirectory, character ?? Test, _reports.Add, _clock);

    private static GameFacts Facts(int seed = 42) => new(seed, "abc", new Dictionary<string, int> { ["Core"] = 1 }, ["Mod"], new Dictionary<string, string> { ["A.B"] = "1" });

    private PlayedGame BeginNew(int seed = 42)
    {
        Assert.IsNull(Saves().Recover());
        var game = Saves().StartNew();
        game.Begin(Facts(seed));
        return game;
    }

    private static void Write(PlayedGame game, string line) => game.Folder.Writer.Append(game.Folder.DefinitionsPathOf("Actions.jsonl"), TableHeader, line);

    /// <summary>A game that wrote line and closed.</summary>
    private string PlayAndClose(string line = "{\"a\":1}", int seed = 42)
    {
        using var game = BeginNew(seed);
        Write(game, line);
        _clock.Now += TimeSpan.FromMinutes(1);
        return game.Finish(TimeSpan.FromMinutes(1))!;
    }

    private string[] LinesOf(string name) => File.ReadAllLines(Path.Combine(SavesDirectory, name, "Definitions", "Actions.jsonl"));

    private Dictionary<string, string> BytesUnder(string name) =>
        Directory.EnumerateFiles(Path.Combine(SavesDirectory, name), "*", SearchOption.AllDirectories).ToDictionary(static path => path, static path => Convert.ToHexString(File.ReadAllBytes(path)));

    private void CheckSame(Dictionary<string, string> before, string name) => CollectionAssert.AreEquivalent(before.ToArray(), BytesUnder(name).ToArray());

    private PlayedGame Load(string name)
    {
        var game = Saves().Load(name, triesOlder: true, out var told);
        Assert.IsNotNull(game, told);
        Assert.AreEqual(string.Empty, told);
        return game;
    }

    private string Refused(string name)
    {
        Assert.IsNull(Saves().Load(name, triesOlder: true, out var told));
        Assert.IsFalse(Directory.Exists(Current));
        Assert.IsFalse(Directory.Exists(Current + CharacterSaves.BeingMadeSuffix));
        return told;
    }

    private string TablePathOf(string name) => Path.Combine(SavesDirectory, name, "Definitions", "Actions.jsonl");

    private string HeaderPathOf(string name) => Path.Combine(SavesDirectory, name, SaveHeader.FileName);

    [TestMethod]
    public void AGameThatCloses_BecomesAnAutoSave_AndLeavesNoCurrentFolder()
    {
        var name = PlayAndClose();

        Assert.AreEqual("20261230-120100-auto", name);
        Assert.IsFalse(Directory.Exists(Current));
        var header = Saves().List().Single().Header!;
        Assert.AreEqual(("3f9a1c7e", "Test", SaveKind.Auto, false), (header.CharacterId, header.CharacterName, header.Kind, header.WasRecovered));
        Assert.AreEqual((42, TimeSpan.FromMinutes(1), Start), (header.Seed, header.TimePlayed, header.CreatedUtc));
        CollectionAssert.AreEqual(new[] { "Mod" }, header.Mods.ToArray());
        Assert.AreEqual("1", header.Settings["A.B"]);
        Assert.AreEqual("Definitions/Actions.jsonl", header.Files.Single().Path);
        CollectionAssert.AreEqual(new[] { TableHeader, "{\"a\":1}" }, LinesOf(name));
    }

    [TestMethod]
    public void GoingOnFromASave_LeavesItAsItWas_AndMakesAnother()
    {
        var first = PlayAndClose(seed: 7);
        var before = BytesUnder(first);

        using (var game = Load(first))
        {
            Assert.AreEqual(7, game.Loaded!.Seed);
            game.Begin(Facts(seed: 7));
            Write(game, "{\"a\":2}");
            _clock.Now += TimeSpan.FromMinutes(5);
            var second = game.Finish(TimeSpan.FromMinutes(5))!;
            CollectionAssert.AreEqual(new[] { TableHeader, "{\"a\":1}", "{\"a\":2}" }, LinesOf(second));
        }

        CheckSame(before, first);
        var newest = Saves().List()[0].Header!;
        Assert.AreEqual((TimeSpan.FromMinutes(6), Start), (newest.TimePlayed, newest.CreatedUtc));
    }

    [TestMethod]
    public void AGameThatCrashed_IsRecovered_WithAllItWrote()
    {
        using (var game = BeginNew(seed: 9))
        {
            Write(game, "{\"a\":1}");
        }

        var told = Saves().Recover();

        StringAssert.Contains(told, "recovered");
        var save = Saves().List().Single();
        Assert.IsTrue(save.Header!.WasRecovered);
        Assert.AreEqual((SaveKind.Auto, 9), (save.Header.Kind, save.Header.Seed));
        Assert.HasCount(1, save.Header.Files);
        Assert.IsFalse(Directory.Exists(Current));
        Load(save.Name).Dispose();
    }

    [TestMethod]
    public void AGameStoppedWhileItWasLoadedOrBeforeItBegan_LeavesTheSaveAlone()
    {
        var name = PlayAndClose(seed: 5);
        var before = BytesUnder(name);

        Load(name).Dispose();
        Assert.IsNull(Saves().Recover());

        CheckSame(before, name);
        Assert.HasCount(1, Saves().List(), "A copy of it nothing was done with is no save.");

        Saves().StartNew().Dispose();
        Assert.IsNull(Saves().Recover(), "It never began and holds nothing.");
        Assert.IsFalse(Directory.Exists(Current));
    }

    [TestMethod]
    public void AGameStoppedJustBeforeItsRename_IsFinished_AndNotCalledRecovered()
    {
        var name = PlayAndClose();
        Directory.Move(Path.Combine(SavesDirectory, name), Current);

        Assert.IsNull(Saves().Recover());

        var save = Saves().List().Single();
        Assert.AreEqual(name, save.Name);
        Assert.IsFalse(save.Header!.WasRecovered);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("{ broken")]
    public void ACurrentFolderNothingSaysTheOwnerOf_IsKeptAmongTheDamaged_AndNeverLoaded(string? headerText)
    {
        using (var game = BeginNew())
        {
            Write(game, "{\"a\":1}");
        }

        File.Delete(Path.Combine(Current, SaveHeader.FileName));
        if (headerText is not null)
        {
            File.WriteAllText(Path.Combine(Current, SaveHeader.FileName), headerText);
        }

        StringAssert.Contains(Saves().Recover(), "can't be loaded");

        Assert.IsEmpty(Saves().List());
        var kept = Directory.GetDirectories(DamagedDirectory).Single();
        CollectionAssert.Contains(File.ReadAllLines(Path.Combine(kept, "Definitions", "Actions.jsonl")), "{\"a\":1}");
        StringAssert.Contains(File.ReadAllText(Path.Combine(kept, CharacterSaves.DamageNoteFileName)), SaveHeader.FileName);
    }

    [TestMethod]
    public void ACurrentFolderOfAnotherVersions_IsNotCalledDamaged()
    {
        BeginNew().Dispose();
        var headerPath = Path.Combine(Current, SaveHeader.FileName);
        File.WriteAllText(headerPath, InOtherFormat(File.ReadAllText(headerPath)));

        StringAssert.Contains(Saves().Recover(), "can't be loaded");

        Assert.AreEqual(SaveState.Unavailable, Saves().List().Single().State);
        Assert.IsFalse(Directory.Exists(DamagedDirectory));
    }

    private static string InOtherFormat(string headerText) => headerText.Replace($"\"fmt\": {SaveHeader.CurrentFormatVersion}", $"\"fmt\": {SaveHeader.CurrentFormatVersion + 1}");

    [TestMethod]
    public async Task AManualSave_HoldsWhatWasAskedForBeforeIt_AndNothingAfter()
    {
        using var game = BeginNew();
        Write(game, "{\"a\":1}");
        var saving = game.SaveManually("Before the boss", TimeSpan.FromSeconds(30));
        Write(game, "{\"a\":2}");

        var name = await saving;

        CollectionAssert.AreEqual(new[] { TableHeader, "{\"a\":1}" }, LinesOf(name));
        var header = Saves().List().Single().Header!;
        Assert.AreEqual((SaveKind.Manual, "Before the boss", TimeSpan.FromSeconds(30)), (header.Kind, header.Label, header.TimePlayed));
        var auto = game.Finish(TimeSpan.FromMinutes(1))!;
        Assert.HasCount(3, LinesOf(auto));
        Assert.IsNull(Saves().List().Single(save => save.Name == auto).Header!.Label);
    }

    [TestMethod]
    public async Task ReplacingAManualSave_WritesTheNewOneFirst_AndRefusesAnAutoSave()
    {
        var auto = PlayAndClose();
        using var game = BeginNew();
        var first = await game.SaveManually(null, TimeSpan.Zero);
        _clock.Now += TimeSpan.FromMinutes(1);

        var second = await game.SaveManually(null, TimeSpan.Zero, replacedName: first);

        CollectionAssert.AreEquivalent(new[] { auto, second }, Saves().List().Select(static save => save.Name).ToArray());
        await Assert.ThrowsExactlyAsync<IOException>(() => game.SaveManually(null, TimeSpan.Zero, replacedName: auto));
        Assert.HasCount(2, Saves().List());
    }

    [TestMethod]
    public async Task AManualSaveThatCannotBeWritten_LeavesNothing_AndTheOneItReplaces()
    {
        using var game = BeginNew();
        Write(game, "{\"a\":1}");
        var kept = await game.SaveManually(null, TimeSpan.Zero);
        var before = BytesUnder(kept);
        _clock.Now += TimeSpan.FromMinutes(1);

        using (new FileStream(game.Folder.DefinitionsPathOf("Actions.jsonl"), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            await Assert.ThrowsExactlyAsync<IOException>(() => game.SaveManually(null, TimeSpan.Zero, replacedName: kept));
        }

        Assert.AreEqual(kept, Path.GetFileName(Directory.GetDirectories(SavesDirectory).Single()));
        CheckSame(before, kept);
        Assert.IsNotNull(await game.SaveManually(null, TimeSpan.Zero), "The game goes on, and can be saved again.");
    }

    [TestMethod]
    public void AGameThatCannotBeFinished_IsStillThere_AndRecoveredNextTime()
    {
        using (var game = BeginNew())
        {
            Write(game, "{\"a\":1}");
            game.Folder.Writer.Flush();
            using var held = new FileStream(game.Folder.DefinitionsPathOf("Actions.jsonl"), FileMode.Open, FileAccess.Read, FileShare.None);
            Assert.ThrowsExactly<IOException>(() => game.Finish(TimeSpan.Zero));
        }

        Assert.IsNotNull(Saves().Recover());
        Assert.HasCount(1, Saves().List());
    }

    private static readonly Dictionary<string, Action<string>> Damages = new()
    {
        ["longer"] = static save => File.AppendAllText(Path.Combine(save, "Definitions", "Actions.jsonl"), "x"),
        ["changed"] = static save => File.WriteAllText(Path.Combine(save, "Definitions", "Actions.jsonl"), File.ReadAllText(Path.Combine(save, "Definitions", "Actions.jsonl")).Replace("\"a\":", "\"b\":")),
        ["missing"] = static save => File.Delete(Path.Combine(save, "Definitions", "Actions.jsonl")),
        ["header broken"] = static save => File.WriteAllText(Path.Combine(save, SaveHeader.FileName), "{ broken"),
        ["header missing"] = static save => File.Delete(Path.Combine(save, SaveHeader.FileName)),
    };

    [TestMethod]
    [DataRow("longer")]
    [DataRow("changed")]
    [DataRow("missing")]
    [DataRow("header broken")]
    [DataRow("header missing")]
    public void ADamagedNewestSave_IsKeptApartAsItIs_AndTheNextNewestIsPlayed(string damage)
    {
        PlayAndClose(seed: 1);
        var older = PlayAndClose(seed: 2);
        var newest = PlayAndClose(seed: 3);
        Damages[damage](Path.Combine(SavesDirectory, newest));
        var before = BytesUnder(newest).Values.ToArray();

        using var game = Saves().Load(newest, triesOlder: true, out var told)!;

        Assert.AreEqual((older, 2), (game.LoadedName, game.Loaded!.Seed));
        StringAssert.Contains(told, newest);
        StringAssert.Contains(told, $"goes on from the save '{older}'");
        Assert.IsFalse(Saves().List().Any(save => save.Name == newest));
        var kept = Path.Combine(DamagedDirectory, newest);
        StringAssert.Contains(told, kept);
        StringAssert.Contains(File.ReadAllText(Path.Combine(kept, CharacterSaves.DamageNoteFileName)), "damaged");
        File.Delete(Path.Combine(kept, CharacterSaves.DamageNoteFileName));
        CollectionAssert.AreEquivalent(before, Directory.EnumerateFiles(kept, "*", SearchOption.AllDirectories).Select(static path => Convert.ToHexString(File.ReadAllBytes(path))).ToArray());
    }

    [TestMethod]
    public void EveryDamagedSaveOnTheWayBack_IsKeptApart_WhateverIsWrongWithIt()
    {
        var oldest = PlayAndClose(seed: 1);
        var names = Damages.Keys.Select(_ => PlayAndClose()).ToList();
        foreach (var (name, damage) in names.Zip(Damages.Values))
        {
            damage(Path.Combine(SavesDirectory, name));
        }

        using var game = Saves().Load(names[^1], triesOlder: true, out var told)!;

        Assert.AreEqual(oldest, game.LoadedName);
        Assert.IsTrue(names.All(told.Contains));
        CollectionAssert.AreEquivalent(names, Directory.GetDirectories(DamagedDirectory).Select(static path => Path.GetFileName(path)).ToArray());
    }

    [TestMethod]
    public void ADamagedSave_WithNoneToGoBackTo_IsRefused_AndKeptApart()
    {
        var name = PlayAndClose();
        File.Delete(TablePathOf(name));

        StringAssert.Contains(Refused(name), "no older save");

        Assert.IsTrue(Directory.Exists(Path.Combine(DamagedDirectory, name)));
        StringAssert.Contains(Refused(name), "no save named");
    }

    [TestMethod]
    public void ADamagedSaveThatIsNotTheNewest_IsRefused_AndNoOtherIsPlayedInItsPlace()
    {
        PlayAndClose();
        var damaged = PlayAndClose();
        var newest = PlayAndClose();
        File.Delete(TablePathOf(damaged));

        StringAssert.Contains(Refused(damaged), "isn't the newest");

        Assert.AreEqual(newest, Saves().List()[0].Name);
        Assert.HasCount(2, Saves().List());
        Assert.IsTrue(Directory.Exists(Path.Combine(DamagedDirectory, damaged)));
    }

    [TestMethod]
    public void ADamagedSave_IsRefused_WhenNoOlderOneMayBeTried()
    {
        PlayAndClose();
        var newest = PlayAndClose();
        File.Delete(TablePathOf(newest));

        Assert.IsNull(Saves().Load(newest, triesOlder: false, out var told));

        StringAssert.Contains(told, "damaged");
        Assert.IsFalse(Directory.Exists(Current));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void ANewestSaveThatOnlyCannotBeReadNow_IsRefused_AndStaysWhereItIs()
    {
        PlayAndClose();
        var newest = PlayAndClose();
        foreach (var path in new[] { TablePathOf(newest), HeaderPathOf(newest) })
        {
            using var held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
            StringAssert.Contains(Refused(newest), newest);
        }

        File.WriteAllText(HeaderPathOf(newest), InOtherFormat(File.ReadAllText(HeaderPathOf(newest))));
        StringAssert.Contains(Refused(newest), "in format");

        Assert.AreEqual(newest, Saves().List()[0].Name);
        Assert.IsFalse(Directory.Exists(DamagedDirectory));
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void ADamagedSaveThatCannotBeMoved_IsStillGoneBackFrom()
    {
        var older = PlayAndClose();
        var newest = PlayAndClose();
        File.Delete(TablePathOf(newest));
        File.WriteAllText(DamagedDirectory, "a file where the folder should be");

        using var game = Saves().Load(newest, triesOlder: true, out var told)!;

        Assert.AreEqual(older, game.LoadedName);
        StringAssert.Contains(told, "couldn't be moved");
        Assert.IsTrue(Directory.Exists(Path.Combine(SavesDirectory, newest)));
    }

    [TestMethod]
    public void ACopyOfADamagedSave_IsRefused_AndMovesNothing()
    {
        var name = PlayAndClose();
        File.Delete(TablePathOf(name));

        Assert.IsNull(Saves().LoadCopy(name, out var problem));

        StringAssert.Contains(problem, "damaged");
        Assert.IsTrue(Directory.Exists(Path.Combine(SavesDirectory, name)));
        Assert.IsFalse(Directory.Exists(DamagedDirectory));
    }

    [TestMethod]
    public void AFolderThePlayerPutAmongTheSaves_IsNeverMoved_NorTheNewest()
    {
        var older = PlayAndClose();
        var newest = PlayAndClose();
        var backup = Path.Combine(SavesDirectory, "backup of everything");
        Directory.CreateDirectory(backup);
        File.Delete(TablePathOf(newest));

        using var game = Saves().Load(newest, triesOlder: true, out _)!;

        Assert.AreEqual(older, game.LoadedName);
        Assert.IsTrue(Directory.Exists(backup));
        Assert.AreEqual(SaveState.NotTheirs, Saves().List()[^1].State);
    }

    [TestMethod]
    [DataRow("../escaped.txt")]
    [DataRow("Definitions/../../escaped.txt")]
    [DataRow("C:/escaped.txt")]
    [DataRow("Definitions\\\\..\\\\escaped.txt")]
    public void ASaveNamingAFileOutsideItself_IsNotRead(string path)
    {
        var name = PlayAndClose();
        var headerPath = Path.Combine(SavesDirectory, name, SaveHeader.FileName);
        File.WriteAllText(headerPath, File.ReadAllText(headerPath).Replace("Definitions/Actions.jsonl", path));

        StringAssert.Contains(Refused(name), "can't be a file of a save");
    }

    [TestMethod]
    public void ANameThatIsNoSave_IsRefused()
    {
        PlayAndClose();
        foreach (var name in new[] { "Missing", "..", "", "a/b", "Half" + CharacterSaves.BeingMadeSuffix })
        {
            Directory.CreateDirectory(Path.Combine(SavesDirectory, "Half" + CharacterSaves.BeingMadeSuffix));
            StringAssert.Contains(Refused(name), "no save named", name);
        }
    }

    [TestMethod]
    public async Task OnlyTheNewestAutoSavesAreKept_AndNothingElseIsEverDeleted()
    {
        string manual;
        using (var game = BeginNew())
        {
            manual = await game.SaveManually(null, TimeSpan.Zero);
            Assert.IsNull(game.Finish(TimeSpan.Zero));
        }

        var withANote = PlayAndClose();
        File.WriteAllText(Path.Combine(SavesDirectory, withANote, "my notes.txt"), "text");
        var foreign = PlayAndClose();
        var foreignHeader = Path.Combine(SavesDirectory, foreign, SaveHeader.FileName);
        File.WriteAllText(foreignHeader, File.ReadAllText(foreignHeader).Replace(Test.Id, "00000000"));
        var unreadable = PlayAndClose();
        File.WriteAllText(Path.Combine(SavesDirectory, unreadable, SaveHeader.FileName), "{ broken");

        var names = Enumerable.Range(0, CharacterSaves.AutoSavesKept + 2).Select(_ => PlayAndClose()).ToList();

        var expected = names.Skip(2).Append(manual).Append(withANote).Append(foreign).Append(unreadable);
        CollectionAssert.AreEquivalent(expected.ToArray(), Directory.GetDirectories(SavesDirectory).Select(static path => Path.GetFileName(path)).ToArray());
        Assert.IsTrue(_reports.Any(report => report.Contains("my notes.txt", StringComparison.Ordinal)));
        StringAssert.Contains(Refused(foreign), "not Test's");
        Assert.IsTrue(Directory.Exists(Path.Combine(SavesDirectory, foreign)));
    }

    [TestMethod]
    public void WhatAnInterruptedSaveLeft_IsClearedAway_AndNeverListed()
    {
        PlayAndClose();
        Directory.CreateDirectory(Path.Combine(SavesDirectory, "A" + CharacterSaves.BeingMadeSuffix, "Definitions"));
        Directory.CreateDirectory(Path.Combine(SavesDirectory, "B" + CharacterSaves.BeingDeletedSuffix));
        Directory.CreateDirectory(Current + CharacterSaves.BeingMadeSuffix);
        Assert.HasCount(1, Saves().List());

        Assert.IsNull(Saves().Recover());

        Assert.HasCount(1, Directory.GetDirectories(SavesDirectory));
        Assert.IsFalse(Directory.Exists(Current + CharacterSaves.BeingMadeSuffix));
    }

    [TestMethod]
    public void SavesOfTheSameSecond_EachKeepTheirOwnFolder()
    {
        for (var index = 0; index < 3; index++)
        {
            using var game = BeginNew();
            game.Finish(CharacterSaves.ShortestGameKept);
        }

        CollectionAssert.AreEquivalent(new[] { "20261230-120000-auto", "20261230-120000-auto-2", "20261230-120000-auto-3" }, Saves().List().Select(static save => save.Name).ToArray());
    }

    [TestMethod]
    public void ACopyToRead_IsApartFromTheGameBeingPlayed_AndIsDeleted()
    {
        var name = PlayAndClose();
        var before = BytesUnder(name);
        using var playing = BeginNew();
        string copied;
        using (var copy = Saves().LoadCopy(name, out _)!)
        {
            copied = copy.Folder.Directory;
            copy.Begin(Facts());
            Write(copy, "{\"a\":2}");
            Assert.IsNull(copy.Finish(TimeSpan.Zero));
            Assert.IsTrue(File.Exists(copy.Folder.DefinitionsPathOf("Actions.jsonl")));
        }

        Assert.IsFalse(Directory.Exists(copied));
        CheckSame(before, name);
        Assert.HasCount(1, Saves().List());
        Assert.IsTrue(Directory.Exists(Current));
    }

    [TestMethod]
    public void AHeader_IsReadBackAsWritten_AndSaysHowAGameDiffers()
    {
        var facts = Facts();
        var header = new SaveHeader
        {
            CharacterId = "3f9a1c7e",
            CharacterName = "Tëst",
            Kind = SaveKind.Manual,
            CreatedUtc = Start,
            SavedUtc = Start,
            Label = "One",
            TimePlayed = TimeSpan.FromSeconds(90),
            TimePlayedBefore = TimeSpan.FromSeconds(60),
            Sequence = 7,
            WasRecovered = true,
            Seed = facts.Seed,
            MasterContentHash = facts.MasterContentHash,
            ModuleContentVersions = facts.ModuleContentVersions,
            Mods = facts.Mods,
            Settings = facts.Settings,
            Files = [new SavedFile("Definitions/A.jsonl", 3, "ff")],
            Unwritten = ["Drafts/B.jsonl"],
        };

        Assert.IsTrue(SaveHeader.TryRead(header.Write(), out var read, out _, out _));

        Assert.AreEqual(header.Write(), read.Write());
        Assert.IsEmpty(read.DifferencesFrom(facts with { Seed = 1 }));
        Assert.HasCount(6, read.DifferencesFrom(facts with
        {
            MasterContentHash = "def",
            ModuleContentVersions = new Dictionary<string, int> { ["Core"] = 2, ["New"] = 1 },
            Mods = ["Other"],
            Settings = new Dictionary<string, string>(),
        }));
        Assert.IsFalse(SaveHeader.TryRead("""{ "fmt": 1, "seed": 4 }""", out _, out var problem, out var isOtherFormat));
        StringAssert.Contains(problem, "format 1");
        Assert.IsTrue(isOtherFormat);
        Assert.IsFalse(SaveHeader.TryRead($$"""{ "fmt": {{SaveHeader.CurrentFormatVersion}} }""", out _, out _, out isOtherFormat));
        Assert.IsFalse(isOtherFormat);
    }

    [TestMethod]
    public void TheSaveAboutToBeLoaded_OutlivesTheRecoveryThatWouldPushItOut()
    {
        var names = Enumerable.Range(0, CharacterSaves.AutoSavesKept).Select(_ => PlayAndClose()).ToList();
        using (var game = BeginNew())
        {
            Write(game, "{\"a\":2}");
        }

        Assert.IsNotNull(Saves().Recover(keptName: names[0]));

        Load(names[0]).Dispose();
        Assert.HasCount(CharacterSaves.AutoSavesKept + 1, Saves().List());
    }

    [TestMethod]
    public void AClockSetBack_NeverMakesTheNewestSaveTheOldest()
    {
        for (var index = 0; index < CharacterSaves.AutoSavesKept; index++)
        {
            PlayAndClose();
        }

        _clock.Now = Start.AddYears(-1);
        var newest = PlayAndClose();

        Assert.AreEqual(newest, Saves().List()[0].Name);
        Assert.HasCount(CharacterSaves.AutoSavesKept, Saves().List());
    }

    [TestMethod]
    public void AGameHardlyPlayed_IsNoSave_UnlessItWroteSomething()
    {
        var almost = CharacterSaves.ShortestGameKept - TimeSpan.FromSeconds(1);
        using (var game = BeginNew())
        {
            Assert.IsNull(game.Finish(almost));
        }

        BeginNew().Dispose();
        Assert.IsNull(Saves().Recover());
        Assert.IsEmpty(Saves().List());
        Assert.IsFalse(Directory.Exists(Current));

        var name = PlayAndClose();
        using (var game = Load(name))
        {
            game.Begin(Facts());
            Assert.IsNull(game.Finish(almost));
        }

        using (var game = Load(name))
        {
            game.Begin(Facts());
            Write(game, "{\"a\":2}");
            Assert.IsNotNull(game.Finish(TimeSpan.Zero));
        }

        Assert.HasCount(2, Saves().List());
    }

    [TestMethod]
    public void AGameThatCrashed_KeepsTheTimeItWasPlayed_AddedToItsSaves()
    {
        var name = PlayAndClose();
        using (var game = Load(name))
        {
            game.Begin(Facts());
            game.RecordTimePlayed(PlayedGame.TimeRecordInterval - TimeSpan.FromSeconds(1));
            game.RecordTimePlayed(PlayedGame.TimeRecordInterval);
            game.RecordTimePlayed(PlayedGame.TimeRecordInterval * 2);
            game.RecordTimePlayed(PlayedGame.TimeRecordInterval * 2 + TimeSpan.FromSeconds(1));
        }

        Assert.IsNotNull(Saves().Recover());

        var recovered = Saves().List()[0].Header!;
        Assert.IsTrue(recovered.WasRecovered);
        Assert.AreEqual(TimeSpan.FromMinutes(1) + PlayedGame.TimeRecordInterval * 2, recovered.TimePlayed);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void ASaveMissingAWriteThatFailed_SaysSo_AtTheNextStart()
    {
        using (var game = BeginNew())
        {
            Write(game, "{\"a\":1}");
            game.Folder.Writer.Flush();
            var draftsPath = game.Folder.DraftsPathOf("Actions.jsonl");
            Directory.CreateDirectory(draftsPath);
            game.Folder.Writer.Append(draftsPath, TableHeader, "{\"a\":2}");

            var name = game.Finish(TimeSpan.FromMinutes(1));

            Assert.AreEqual("Drafts/Actions.jsonl", Saves().List().Single(save => save.Name == name).Header!.Unwritten.Single());
        }

        StringAssert.Contains(Saves().Recover(), "Drafts/Actions.jsonl");
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void ACurrentFolderWhoseHeaderIsHeldOpen_StaysForTheNextStart()
    {
        using (var game = BeginNew())
        {
            Write(game, "{\"a\":1}");
        }

        using (new FileStream(Path.Combine(Current, SaveHeader.FileName), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.ThrowsExactly<IOException>(() => Saves().Recover());
        }

        Assert.IsTrue(Directory.Exists(Current));
        Assert.IsNotNull(Saves().Recover());
        Assert.IsTrue(Saves().List().Single().Header!.WasRecovered);
    }

    [TestMethod]
    public void ARecoveryStoppedJustBeforeItsRename_IsStillTold()
    {
        using (var game = BeginNew())
        {
            Write(game, "{\"a\":1}");
        }

        Saves().Recover();
        Directory.Move(Path.Combine(SavesDirectory, Saves().List().Single().Name), Current);

        StringAssert.Contains(Saves().Recover(), "recovered");
    }
}
