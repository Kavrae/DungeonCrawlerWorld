using Game.Characters;

namespace Tests.GameTests.Characters;

/// <summary>Characters' folders in a temporary folder: made, named, found again and taken.</summary>
[TestClass]
public sealed class CharacterFolderTests
{
    private const string FirstId = "0000000a";
    private const string SecondId = "0000000b";

    private static readonly DateTimeOffset Start = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    private readonly string _characters = Path.Combine(Directory.CreateTempSubdirectory("CharacterFolderTests-").FullName, "Characters");

    [TestCleanup]
    public void Delete() => TestDirectory.TryDelete(Path.GetDirectoryName(_characters)!);

    private static string IdentityPathOf(CharacterFolder character) => Path.Combine(character.Directory, CharacterFolder.IdentityFileName);

    [TestMethod]
    public void ANewCharacter_IsFoundAsItWasMade()
    {
        var made = CharacterFolder.Create(_characters, "Test", Start);

        var found = CharacterFolder.FindAll(_characters);

        Assert.IsEmpty(found.Unreadable);
        Assert.AreEqual(made.Identity, found.Characters.Single().Identity);
        Assert.AreEqual(made.Directory, found.Characters.Single().Directory);
        Assert.AreEqual($"Test-{made.Identity.Id}", Path.GetFileName(made.Directory));
        Assert.AreEqual(IdentityPathOf(made), Directory.GetFileSystemEntries(made.Directory).Single());
    }

    [TestMethod]
    [DataRow("Test", "Test-0000000a")]
    [DataRow("  A/B:C  ", "A_B_C-0000000a")]
    [DataRow("CON.old", "_CON.old-0000000a")]
    [DataRow("0123456789012345678901234567890123456789END", "0123456789012345678901234567890123456789-0000000a")]
    [DataRow("012345678901234567890123456789012345678\U0001F409", "012345678901234567890123456789012345678-0000000a")]
    [OSCondition(OperatingSystems.Windows)]
    public void AName_IsMadeOneAFolderCanHave(string name, string expected) =>
        Assert.AreEqual(expected, CharacterFolder.FolderNameOf(name, FirstId));

    [TestMethod]
    public void ANameAFolderCannotHold_IsKeptWhole()
    {
        const string name = "Sir \"Rex\" / the <3rd>: \U0001F409, of a very long line of very long names";

        CharacterFolder.Create(_characters, name, Start);

        Assert.AreEqual(name, CharacterFolder.FindAll(_characters).Characters.Single().Identity.Name);
    }

    [TestMethod]
    public void AnIdAlreadyTaken_IsNotUsedAgain_EvenUnderAnotherNameOrARenamedFolder()
    {
        var first = CharacterFolder.Create(_characters, "One", Start, static () => FirstId);
        Directory.Move(first.Directory, Path.Combine(_characters, "Renamed"));
        var ids = new Queue<string>([FirstId, SecondId]);

        var second = CharacterFolder.Create(_characters, "Two", Start, ids.Dequeue);

        Assert.AreEqual(SecondId, second.Identity.Id);
    }

    [TestMethod]
    public void ARenamedFolder_IsStillTheSameCharacter()
    {
        var made = CharacterFolder.Create(_characters, "Test", Start);
        var renamed = Path.Combine(_characters, "My favourite");
        Directory.Move(made.Directory, renamed);

        var found = CharacterFolder.FindAll(_characters).Characters.Single();

        Assert.AreEqual(made.Identity, found.Identity);
        Assert.AreEqual(renamed, found.Directory);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("[]")]
    [DataRow("""{ "format": 2, "id": "0000000a", "name": "A", "created": "2026-01-01T00:00:00Z", "lastPlayed": "2026-01-01T00:00:00Z" }""")]
    [DataRow("""{ "format": 1, "id": "..\\..", "name": "A", "created": "2026-01-01T00:00:00Z", "lastPlayed": "2026-01-01T00:00:00Z" }""")]
    [DataRow("""{ "format": 1, "id": "0000000a", "name": " ", "created": "2026-01-01T00:00:00Z", "lastPlayed": "2026-01-01T00:00:00Z" }""")]
    [DataRow("""{ "format": 1, "id": "0000000a", "name": "A", "created": "yesterday", "lastPlayed": "2026-01-01T00:00:00Z" }""")]
    [DataRow("""{ "format": 1, "id": "0000000a", "name": "A" }""")]
    public void AFolderWithoutAReadableIdentity_IsReported_AndIsNoCharacter(string? identityText)
    {
        var directory = Directory.CreateDirectory(Path.Combine(_characters, "Strange")).FullName;
        if (identityText is not null)
        {
            File.WriteAllText(Path.Combine(directory, CharacterFolder.IdentityFileName), identityText);
        }

        var found = CharacterFolder.FindAll(_characters);

        Assert.IsEmpty(found.Characters);
        Assert.AreEqual(directory, found.Unreadable.Single().Directory);
        Assert.AreNotEqual(string.Empty, found.Unreadable.Single().Problem);
    }

    [TestMethod]
    public void AFolderLeftHalfMade_OrLeftOutByTheCaller_IsNeitherACharacterNorAProblem()
    {
        foreach (var suffix in new[] { ".being-made", ".left-out" })
        {
            var made = CharacterFolder.Create(_characters, "Test", Start);
            Directory.Move(made.Directory, made.Directory + suffix);
        }

        var found = CharacterFolder.FindAll(_characters, static path => path.EndsWith(".left-out", StringComparison.Ordinal));

        Assert.IsEmpty(found.Characters);
        Assert.IsEmpty(found.Unreadable);
    }

    [TestMethod]
    public void WhatAStoppedStartLeft_IsClearedAwayByTheNextCharacterMade_OnceItIsOld()
    {
        var old = Directory.CreateDirectory(Path.Combine(_characters, "Old.being-made")).FullName;
        var recent = Directory.CreateDirectory(Path.Combine(_characters, "Recent.being-made")).FullName;
        Directory.SetLastWriteTimeUtc(old, Start.UtcDateTime.AddDays(-2));
        Directory.SetLastWriteTimeUtc(recent, Start.UtcDateTime.AddMinutes(-1));

        CharacterFolder.Create(_characters, "Test", Start);

        Assert.IsFalse(Directory.Exists(old));
        Assert.IsTrue(Directory.Exists(recent));
    }

    [TestMethod]
    public void MarkPlayed_MakesACharacterTheMostRecent()
    {
        var first = CharacterFolder.Create(_characters, "One", Start);
        CharacterFolder.Create(_characters, "Two", Start.AddDays(1));
        Assert.AreEqual("Two", CharacterFolder.FindAll(_characters).MostRecentlyPlayed!.Identity.Name);

        first.MarkPlayed(Start.AddDays(2));

        var found = CharacterFolder.FindAll(_characters).MostRecentlyPlayed!;
        Assert.AreEqual(first.Identity, found.Identity);
        Assert.AreEqual(Start, found.Identity.CreatedUtc);
    }

    [TestMethod]
    [OSCondition(OperatingSystems.Windows)]
    public void ACharacter_IsTakenByOneGameAtATime()
    {
        var character = CharacterFolder.Create(_characters, "Test", Start);
        using (character.TryTake(out var isHeldByAnother))
        {
            Assert.IsFalse(isHeldByAnother);
            Assert.IsNull(character.TryTake(out isHeldByAnother));
            Assert.IsTrue(isHeldByAnother);
        }

        using var again = character.TryTake(out _);
        Assert.IsNotNull(again);
    }
}
