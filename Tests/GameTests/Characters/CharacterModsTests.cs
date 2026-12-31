using Game.Characters;

namespace Tests.GameTests.Characters;

/// <summary>A character's mods.json over a temporary folder: what is on, what is new or missing, and what happens when it can't be read or written.</summary>
[TestClass]
public sealed class CharacterModsTests
{
    private readonly string _directory = Directory.CreateTempSubdirectory("CharacterModsTests-").FullName;
    private readonly List<string> _reports = [];

    private string FilePath => Path.Combine(_directory, CharacterMods.FileName);

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(_directory);

    private CharacterMods Open(params string[] installed) => CharacterMods.Open(FilePath, installed, _reports.Add);

    [TestMethod]
    public void WithNoFile_EveryInstalledModIsOn_AndOneInstalledLaterIsNewAndOff()
    {
        var first = Open("A", "B.dll");
        CollectionAssert.AreEquivalent(new[] { "A", "B.dll" }, first.ModsToLoad.ToArray());
        Assert.IsEmpty(first.New);

        var second = Open("A", "B.dll", "C");
        CollectionAssert.AreEqual(new[] { "C" }, second.New.ToArray());
        CollectionAssert.AreEquivalent(new[] { "A", "B.dll" }, second.ModsToLoad.ToArray());

        var third = Open("A", "B.dll", "C");
        Assert.IsEmpty(third.New, "It is new once.");
        Assert.IsFalse(third.IsOn("C"));
        Assert.IsEmpty(_reports);
    }

    [TestMethod]
    public void AFirstStartWithNoMods_IsRecorded_SoTheFirstModInstalledIsOff()
    {
        Assert.IsEmpty(Open().Listed);

        CollectionAssert.AreEqual(new[] { "A" }, Open("A").New.ToArray());
    }

    [TestMethod]
    public void AChange_IsSavedAtOnce_AndLeavesWhatThisSessionLoaded()
    {
        var mods = Open("A", "B");

        mods.SetOn("A", false);

        Assert.IsFalse(mods.IsOn("A"));
        Assert.Contains("A", mods.ModsToLoad);
        CollectionAssert.AreEqual(new[] { "B" }, Open("A", "B").ModsToLoad.ToArray());
    }

    [TestMethod]
    public void AModThatIsOnButNotInstalled_IsMissing_AndStaysOnUntilSwitchedOff()
    {
        Open("A", "B");

        var without = Open("B");
        CollectionAssert.AreEqual(new[] { "A" }, without.Missing.ToArray());
        CollectionAssert.AreEqual(new[] { "A", "B" }, without.Listed.ToArray());
        CollectionAssert.AreEqual(new[] { "B" }, without.ModsToLoad.ToArray());
        CollectionAssert.AreEquivalent(new[] { "A", "B" }, Open("A", "B").ModsToLoad.ToArray(), "Putting it back is enough.");

        without.SetOn("A", false);
        Assert.IsEmpty(Open("B").Missing);
        CollectionAssert.AreEqual(new[] { "B" }, Open("B").Listed.ToArray());
        Assert.IsEmpty(Open("A", "B").New, "It has been seen.");
    }

    [TestMethod]
    public void AName_IsTheSameWhateverItsCase()
    {
        Open("Example").SetOn("Example", false);

        var renamed = Open("EXAMPLE");

        Assert.IsEmpty(renamed.New);
        Assert.IsEmpty(renamed.ModsToLoad);
    }

    [TestMethod]
    [DataRow("{ not json")]
    [DataRow("[]")]
    [DataRow("""{ "format": 1, "on": ["A"] }""")]
    [DataRow("""{ "format": 1, "on": [null], "off": [] }""")]
    [DataRow("""{ "format": 2, "on": ["A"], "off": [] }""")]
    public void AFileThatIsNotReadable_IsSetAside_WithNoModOnThenOrNextTime(string text)
    {
        File.WriteAllText(FilePath, text);

        var mods = Open("A");

        Assert.IsEmpty(mods.ModsToLoad);
        Assert.IsEmpty(mods.New);
        Assert.IsNotNull(mods.OpenProblem);
        Assert.AreEqual(text, File.ReadAllText(FilePath + Engine.Utilities.FileReplacement.UnreadableFileSuffix));
        var next = Open("A");
        Assert.IsNull(next.OpenProblem);
        Assert.IsEmpty(next.ModsToLoad);
    }

    [TestMethod]
    public void AFileAnotherProgramHolds_IsLeftAsItIs_WithNoModOn()
    {
        Open("A");
        var text = File.ReadAllText(FilePath);
        CharacterMods mods;
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            mods = Open("A", "B");
        }

        mods.SetOn("B", true);

        Assert.IsEmpty(mods.ModsToLoad);
        Assert.IsNotNull(mods.OpenProblem);
        Assert.IsNotNull(mods.SaveProblem);
        Assert.AreEqual(text, File.ReadAllText(FilePath));
    }

    [TestMethod]
    public void TwoGamesChangingDifferentMods_KeepBothChanges()
    {
        var one = Open("A", "B", "C");
        var other = Open("A", "B", "C");

        one.SetOn("A", false);
        other.SetOn("B", false);

        CollectionAssert.AreEqual(new[] { "C" }, Open("A", "B", "C").ModsToLoad.ToArray());
    }
}
