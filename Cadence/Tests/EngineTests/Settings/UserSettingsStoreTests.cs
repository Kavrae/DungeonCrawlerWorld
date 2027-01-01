using System.Text.Json;
using Engine.Settings;

namespace Cadence.Tests.EngineTests.Settings;

/// <summary>UserSettingsStore over a file in the test's own folder.</summary>
[TestClass]
public sealed class UserSettingsStoreTests
{
    private enum Fruit
    {
        Apple,
        Pear,
    }

    private static readonly UserSetting<int> Count = UserSetting.Of("Test", "Count", 5, static value => value is >= 0 and <= 10 ? null : "From 0 to 10.");
    private static readonly UserSetting<double> Delay = UserSetting.Of("Test", "Delay", 1d);
    private static readonly UserSetting<bool> IsOn = UserSetting.Of("Test", "IsOn", true);
    private static readonly UserSetting<Fruit> Favourite = UserSetting.OfEnum("Test", "Favourite", Fruit.Apple);
    private static readonly UserSetting[] All = [Count, Delay, IsOn, Favourite];

    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"UserSettingsStoreTests-{Guid.NewGuid():N}");
    private readonly List<string> _reports = [];

    private string FilePath => Path.Combine(_directory, "settings.json");

    [TestCleanup]
    public void DeleteDirectory()
    {
        if (Directory.Exists(_directory))
        {
            TestDirectory.TryDelete(_directory);
        }
    }

    private UserSettingsStore Open() => UserSettingsStore.Open(FilePath, All, _reports.Add);

    private void WriteFile(string text)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(FilePath, text);
    }

    private Dictionary<string, string> ReadFile() => JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(FilePath))!;

    [TestMethod]
    public void WithNoFile_EverySettingIsItsDefault_AndNoneIsMade()
    {
        var store = Open();

        Assert.AreEqual(5, store.Get(Count));
        Assert.IsTrue(All.All(store.IsDefault));
        Assert.IsFalse(File.Exists(FilePath));
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void AModulesSetting_InTheFile_IsGivenToTheBuild_AndKeptByASave()
    {
        WriteFile("""{ "SomeModule.Capacity": "32" }""");
        var store = Open();

        var source = store.ModuleSettings(SettingsLayer.Application);
        store.Set(Count, 7);

        Assert.AreEqual(SettingsLayer.Application, source.Layer);
        Assert.AreEqual(new SettingOverride("SomeModule", "Capacity", "32"), Assert.ContainsSingle(source.Overrides));
        Assert.AreEqual("32", ReadFile()["SomeModule.Capacity"]);
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void AStoreWithNoFile_AppliesChanges_AndSaysWhyTheyAreNotSaved()
    {
        var store = UserSettingsStore.Unsaved([Count], "There is no file.", _reports.Add);

        store.Set(Count, 7);

        Assert.AreEqual(7, store.Get(Count));
        Assert.AreEqual("There is no file.", store.SaveProblem);
        Assert.HasCount(1, _reports);
        Assert.IsEmpty(store.ModuleSettings(SettingsLayer.Profile).Overrides);
    }

    private string OverFilePath => Path.Combine(_directory, "over.json");

    private UserSettingsStore OpenOver(UserSettingsStore below) => UserSettingsStore.Open(OverFilePath, [Count, Delay], _reports.Add, below: below);

    [TestMethod]
    public void OverAnotherStore_ASettingNotSet_IsTheOneBelows_AndFollowsIt()
    {
        var below = UserSettingsStore.Open(FilePath, [Count], _reports.Add);
        below.Set(Count, 7);
        var store = OpenOver(below);
        var changed = new List<UserSetting>();
        store.Changed += changed.Add;
        Assert.AreEqual(7, store.Get(Count));
        Assert.IsFalse(store.IsSet(Count));

        below.Set(Count, 8);

        Assert.AreEqual(8, store.Get(Count));
        CollectionAssert.AreEqual(new UserSetting[] { Count }, changed);
        Assert.IsFalse(File.Exists(OverFilePath));
    }

    [TestMethod]
    [DataRow(7)]
    [DataRow(5)]
    public void OverAnotherStore_AValueEqualToTheOneBelowsOrTheDefault_IsKept_AndStopsFollowing(int value)
    {
        var below = UserSettingsStore.Open(FilePath, [Count], _reports.Add);
        below.Set(Count, 7);
        var store = OpenOver(below);
        store.Set(Count, value);
        var changed = new List<UserSetting>();
        store.Changed += changed.Add;

        below.Set(Count, 8);

        Assert.AreEqual(value, store.Get(Count));
        Assert.IsTrue(store.IsSet(Count));
        Assert.IsEmpty(changed);
        Assert.AreEqual(value, OpenOver(below).Get(Count));
        Assert.AreEqual(8, below.Get(Count));
    }

    [TestMethod]
    public void OverAnotherStore_AReset_RemovesTheEntry_AndFollowsAgain()
    {
        var below = UserSettingsStore.Open(FilePath, [Count], _reports.Add);
        below.Set(Count, 7);
        var store = OpenOver(below);
        store.Set(Count, 2);

        store.Reset([Count]);

        Assert.AreEqual(7, store.Get(Count));
        Assert.IsFalse(OpenOver(below).IsSet(Count));
        Assert.AreEqual(7, UserSettingsStore.Open(FilePath, [Count], _reports.Add).Get(Count));
    }

    [TestMethod]
    public void OverAnotherStore_ASettingItDoesNotHold_IsAsWithNone()
    {
        var store = OpenOver(UserSettingsStore.Open(FilePath, [Count], _reports.Add));

        store.Set(Delay, 2d);
        Assert.IsTrue(store.IsSet(Delay));
        store.Set(Delay, Delay.DefaultValue);

        Assert.IsFalse(store.IsSet(Delay));
        Assert.IsTrue(store.IsDefault(Delay));
    }

    [TestMethod]
    public void OverAnotherStore_AnEntryThatCannotBeRead_IsReported_AndTheOneBelowsUsed()
    {
        var below = UserSettingsStore.Open(FilePath, [Count], _reports.Add);
        below.Set(Count, 7);
        File.WriteAllText(OverFilePath, """{ "Test.Count": "many" }""");

        Assert.AreEqual(7, OpenOver(below).Get(Count));
        Assert.HasCount(1, _reports);
    }

    [TestMethod]
    public void ChangesAndResets_AreOneSave()
    {
        var below = UserSettingsStore.Open(FilePath, [Count, Delay], _reports.Add);
        var store = OpenOver(below);
        store.Set(Count, 2);

        store.Set([(Delay, 3d)], resets: [Count]);

        Assert.AreEqual(5, store.Get(Count));
        Assert.AreEqual(3d, OpenOver(below).Get(Delay));
        Assert.IsFalse(OpenOver(below).IsSet(Count));
    }

    [TestMethod]
    public void EveryChangeIsSavedAtOnce_AndReadBack()
    {
        var store = Open();
        store.Set(Count, 7);
        store.Set(Delay, 0.3);
        store.Set(IsOn, false);
        store.Set(Favourite, Fruit.Pear);

        var reopened = Open();

        Assert.AreEqual(7, reopened.Get(Count));
        Assert.AreEqual(0.3, reopened.Get(Delay));
        Assert.IsFalse(reopened.Get(IsOn));
        Assert.AreEqual(Fruit.Pear, reopened.Get(Favourite));
        Assert.IsNull(store.SaveProblem);
        Assert.IsEmpty(_reports);
        Assert.HasCount(1, Directory.GetFiles(_directory), "No temporary file is left.");
    }

    [TestMethod]
    public void OnlyWhatDiffersFromItsDefaultIsWritten()
    {
        var store = Open();
        store.Set(Count, 7);
        store.Set(IsOn, false);

        store.Set(Count, 5);

        CollectionAssert.AreEquivalent(new[] { "Test.IsOn" }, ReadFile().Keys);
    }

    [TestMethod]
    public void Reset_PutsBackThoseGiven_AndTellsOnlyOfThoseThatChanged()
    {
        var store = Open();
        store.Set(Count, 7);
        store.Set(IsOn, false);
        var changed = new List<UserSetting>();
        store.Changed += changed.Add;

        store.Reset([Count, Delay]);

        CollectionAssert.AreEqual(new UserSetting[] { Count }, changed);
        Assert.AreEqual(5, store.Get(Count));
        CollectionAssert.AreEquivalent(new[] { "Test.IsOn" }, ReadFile().Keys);
    }

    [TestMethod]
    public void SeveralChanges_AreAllMadeBeforeAnyIsTold_AndNoneWhenOneIsRefused()
    {
        var other = UserSetting.Of("Test", "Other", 1);
        var store = UserSettingsStore.Open(FilePath, [Count, other], _reports.Add);
        var seen = new List<(int, int)>();
        store.Changed += _ => seen.Add((store.Get(Count), store.Get(other)));

        Assert.ThrowsExactly<ArgumentException>(() => store.Set([(other, 9), (Count, 99)]));
        Assert.AreEqual(1, store.Get(other));

        store.Set([(Count, 7), (other, 2)]);
        CollectionAssert.AreEqual(new[] { (7, 2), (7, 2) }, seen);
        CollectionAssert.AreEquivalent(new[] { "Test.Count", "Test.Other" }, ReadFile().Keys);
    }

    [TestMethod]
    public void Changed_IsRaisedOnceTheValueIsHeld_AndNotForTheSameValue()
    {
        var store = Open();
        var seen = new List<int>();
        store.Changed += _ => seen.Add(store.Get(Count));

        store.Set(Count, 7);
        store.Set(Count, 7);

        CollectionAssert.AreEqual(new[] { 7 }, seen);
    }

    [TestMethod]
    public void AValueTheSettingDoesNotAllow_IsRefused()
    {
        var store = Open();

        Assert.ThrowsExactly<ArgumentException>(() => store.Set(Count, 11));

        Assert.AreEqual(5, store.Get(Count));
    }

    [TestMethod]
    [DataRow("Test.Count", "many")]
    [DataRow("Test.Count", "11")]
    [DataRow("Test.Favourite", "Plum")]
    [DataRow("Test.Favourite", "7")]
    public void AnEntryThatCannotBeRead_LeavesItsDefault_AndIsReported_WhileTheRestIsRead(string name, string text)
    {
        WriteFile(JsonSerializer.Serialize(new Dictionary<string, string> { [name] = text, ["Test.IsOn"] = "False" }));

        var store = Open();

        Assert.AreEqual(5, store.Get(Count));
        Assert.AreEqual(Fruit.Apple, store.Get(Favourite));
        Assert.IsFalse(store.Get(IsOn));
        StringAssert.Contains(Assert.ContainsSingle(_reports), name);
    }

    [TestMethod]
    public void AnEntryNoSettingReads_IsKept()
    {
        WriteFile("""{ "Later.Setting": "x" }""");

        Open().Set(Count, 7);

        Assert.AreEqual("x", ReadFile()["Later.Setting"]);
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    [DataRow("{ \"Test.Count\": ")]
    [DataRow("[1]")]
    [DataRow("")]
    public void AFileThatCannotBeRead_IsKeptBesideTheNextSave(string text)
    {
        WriteFile(text);

        var store = Open();
        store.Set(Count, 7);

        Assert.HasCount(1, _reports);
        Assert.AreEqual(text, File.ReadAllText(FilePath + ".bad"));
        Assert.AreEqual(7, Open().Get(Count));
    }

    [TestMethod]
    public void AFileHeldByAnotherProgramAtStart_IsNeverWrittenOver()
    {
        WriteFile("""{ "Test.IsOn": "False" }""");
        UserSettingsStore store;
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store = Open();
        }

        store.Set(Count, 7);

        Assert.AreEqual(7, store.Get(Count));
        Assert.IsNotNull(store.SaveProblem);
        CollectionAssert.AreEquivalent(new[] { "Test.IsOn" }, ReadFile().Keys);
    }

    [TestMethod]
    public void TwoProgramsWithTheFileOpen_KeepEachOthersChanges()
    {
        var first = Open();
        first.Set(IsOn, false);
        var second = Open();

        first.Set(Count, 7);
        first.Reset([IsOn]);
        second.Set(Favourite, Fruit.Pear);

        CollectionAssert.AreEquivalent(new[] { "Test.Count", "Test.Favourite" }, ReadFile().Keys);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void AChangeThatWasNotSaved_IsSavedWithTheNext()
    {
        var store = Open();
        store.Set(IsOn, false);
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            store.Set(Count, 7);
            Assert.IsNotNull(store.SaveProblem);
        }

        store.Set(Favourite, Fruit.Pear);

        Assert.IsNull(store.SaveProblem);
        CollectionAssert.AreEquivalent(new[] { "Test.IsOn", "Test.Count", "Test.Favourite" }, ReadFile().Keys);
    }

    [TestMethod]
    public void AFileMadeUnreadableWhileOpen_IsSetAside_AndWhatWasReadIsSavedAgain()
    {
        var store = Open();
        store.Set(IsOn, false);
        WriteFile("{ broken");

        store.Set(Count, 7);

        Assert.AreEqual("{ broken", File.ReadAllText(FilePath + ".bad"));
        CollectionAssert.AreEquivalent(new[] { "Test.IsOn", "Test.Count" }, ReadFile().Keys);
    }

    [TestMethod]
    public void AChangeThatCannotBeSaved_StillApplies_AndSaysWhy()
    {
        WriteFile("{}");
        var store = UserSettingsStore.Open(Path.Combine(FilePath, "settings.json"), All, _reports.Add);

        store.Set(Count, 7);

        Assert.AreEqual(7, store.Get(Count));
        Assert.IsNotNull(store.SaveProblem);
        Assert.HasCount(1, _reports);
    }
}
