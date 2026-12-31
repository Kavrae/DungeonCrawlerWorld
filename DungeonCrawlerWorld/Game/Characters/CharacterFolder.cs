using System.Security.Cryptography;
using Engine.Persistence;
using Engine.Settings;
using Engine.Utilities;

namespace Game.Characters;

/// <summary>A folder among the characters whose character.json is missing or can't be read, so nothing says whose it is.</summary>
/// <param name="MayBeReadableLater">Whether character.json is there and only couldn't be opened, as while another program holds it.</param>
public sealed record UnreadableCharacterFolder(string Directory, string Problem, bool MayBeReadableLater);

/// <summary>The characters in a folder of them, and the folders there that may be one.</summary>
public sealed record CharactersFound(IReadOnlyList<CharacterFolder> Characters, IReadOnlyList<UnreadableCharacterFolder> Unreadable)
{
    /// <summary>Null when there are none.</summary>
    public CharacterFolder? MostRecentlyPlayed =>
        Characters.OrderByDescending(static character => character.Identity.LastPlayedUtc).ThenBy(static character => character.Directory, StringComparer.Ordinal).FirstOrDefault();
}

/// <summary>One character's folder, which holds everything of theirs and nothing of anyone else's: character.json, their settings, their window layout, their mods and their saves.</summary>
/// <remarks>
/// character.json says whose the folder is, never its name, so a player can rename it. A folder without one that can be
/// read is reported and otherwise left alone: never played, written to or cleaned up.
/// </remarks>
public sealed class CharacterFolder
{
    public const string IdentityFileName = "character.json";
    public const string LockFileName = "in-use.lock";
    public const string UiLayoutFileName = "ui.json";
    public const string SavesName = "Saves";
    public const string CurrentName = "Current";
    public const string DamagedName = "Damaged";

    /// <summary>The longest a name is in a folder's name.</summary>
    public const int MostNameCharacters = 40;

    /// <summary>Ends the name of a folder whose character.json isn't written yet.</summary>
    private const string BeingMadeSuffix = ".being-made";

    private static readonly TimeSpan AbandonedAfter = TimeSpan.FromDays(1);

    private CharacterFolder(string directory, CharacterIdentity identity)
    {
        Directory = directory;
        Identity = identity;
    }

    public string Directory { get; }

    public CharacterIdentity Identity { get; private set; }

    public string SettingsPath => Path.Combine(Directory, FileSettingsSource.FileName);

    /// <summary>How they leave the windows, apart from their settings so it can be deleted or copied to another character on its own.</summary>
    public string UiLayoutPath => Path.Combine(Directory, UiLayoutFileName);

    /// <summary>Which mods are on for the character (CharacterMods).</summary>
    public string ModsPath => Path.Combine(Directory, CharacterMods.FileName);

    /// <summary>One folder per finished save (CharacterSaves).</summary>
    public string Saves => Path.Combine(Directory, SavesName);

    /// <summary>The game being played; gone once it closed.</summary>
    public string Current => Path.Combine(Directory, CurrentName);

    /// <summary>The saves found damaged, kept to find out why and never loaded or deleted.</summary>
    public string Damaged => Path.Combine(Directory, DamagedName);

    /// <summary>Every character in charactersDirectory, which need not exist.</summary>
    /// <param name="isLeftOut">Whether a folder there is neither a character nor a problem, as what an interrupted move left is; null for none.</param>
    /// <exception cref="IOException">charactersDirectory can't be listed; UnauthorizedAccessException likewise.</exception>
    public static CharactersFound FindAll(string charactersDirectory, Func<string, bool>? isLeftOut = null)
    {
        var characters = new List<CharacterFolder>();
        var unreadable = new List<UnreadableCharacterFolder>();
        if (!System.IO.Directory.Exists(charactersDirectory))
        {
            return new CharactersFound(characters, unreadable);
        }

        foreach (var directory in System.IO.Directory.GetDirectories(charactersDirectory).Where(directory => !IsUnfinished(directory) && isLeftOut?.Invoke(directory) != true).Order(StringComparer.Ordinal))
        {
            if (TryReadIdentity(directory, out var problem, out var mayBeReadableLater) is { } identity)
            {
                characters.Add(new CharacterFolder(directory, identity));
            }
            else
            {
                unreadable.Add(new UnreadableCharacterFolder(directory, problem, mayBeReadableLater));
            }
        }

        return new CharactersFound(characters, unreadable);
    }

    /// <summary>Makes a new character's folder in charactersDirectory, which is made too when it doesn't exist.</summary>
    /// <param name="newId">Gives an ID to try; random when null.</param>
    /// <exception cref="IOException">The folder can't be made; UnauthorizedAccessException likewise.</exception>
    public static CharacterFolder Create(string charactersDirectory, string name, DateTimeOffset nowUtc, Func<string>? newId = null)
    {
        System.IO.Directory.CreateDirectory(charactersDirectory);
        DeleteAbandoned(charactersDirectory, nowUtc);
        var takenIds = FindAll(charactersDirectory).Characters.Select(static character => character.Identity.Id).ToHashSet(StringComparer.Ordinal);
        while (true)
        {
            var id = newId is null ? RandomNumberGenerator.GetHexString(CharacterIdentity.IdLength, lowercase: true) : newId();
            var directory = Path.Combine(charactersDirectory, FolderNameOf(name, id));
            if (takenIds.Contains(id) || Path.Exists(directory))
            {
                continue;
            }

            var identity = new CharacterIdentity(id, name, nowUtc, nowUtc);
            var beingMade = directory + BeingMadeSuffix;
            try
            {
                System.IO.Directory.CreateDirectory(beingMade);
                WriteIdentity(beingMade, identity);
                FileReplacement.MoveDirectory(beingMade, directory);
            }
            catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
            {
                TryDelete(beingMade);
                throw;
            }

            return new CharacterFolder(directory, identity);
        }
    }

    /// <summary>Deletes the folders a start was stopped in the middle of making, once no program can still be making them.</summary>
    private static void DeleteAbandoned(string charactersDirectory, DateTimeOffset nowUtc)
    {
        foreach (var directory in System.IO.Directory.GetDirectories(charactersDirectory).Where(IsUnfinished))
        {
            if (nowUtc.UtcDateTime - System.IO.Directory.GetLastWriteTimeUtc(directory) > AbandonedAfter)
            {
                TryDelete(directory);
            }
        }
    }

    private static void TryDelete(string directory)
    {
        try
        {
            System.IO.Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
        }
    }

    /// <summary>"Test-3f9a1c7e": name, with whatever a folder's name can't hold replaced and its end cut off, then id.</summary>
    public static string FolderNameOf(string name, string id)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var readable = string.Concat(name.Trim().Select(character => invalid.Contains(character) ? '_' : character));
        if (readable.Length > MostNameCharacters)
        {
            readable = readable[..(char.IsHighSurrogate(readable[MostNameCharacters - 1]) ? MostNameCharacters - 1 : MostNameCharacters)];
        }

        var folderName = $"{readable}-{id}";
        return SaveFolder.IsValidName(folderName) ? folderName : $"_{folderName}";
    }

    /// <summary>Takes the character for one game, until the lock is disposed; null when it can't be.</summary>
    /// <param name="isHeldByAnother">Whether that is because another game is playing the character.</param>
    public FilesInUseLock? TryTake(out bool isHeldByAnother) => FilesInUseLock.TryTakeAlone(Path.Combine(Directory, LockFileName), out isHeldByAnother);

    /// <summary>Records that the character is being played; only while holding its lock.</summary>
    /// <exception cref="IOException">character.json can't be written; UnauthorizedAccessException likewise.</exception>
    public void MarkPlayed(DateTimeOffset nowUtc)
    {
        var identity = Identity with { LastPlayedUtc = nowUtc };
        WriteIdentity(Directory, identity);
        Identity = identity;
    }

    private static bool IsUnfinished(string directory) =>
        directory.EndsWith(BeingMadeSuffix, StringComparison.OrdinalIgnoreCase);

    private static void WriteIdentity(string directory, CharacterIdentity identity) =>
        FileReplacement.Write(Path.Combine(directory, IdentityFileName), identity.Write());

    /// <summary>Null, with why, when directory's character.json can't be read. One another program has open is tried again for a short while.</summary>
    private static CharacterIdentity? TryReadIdentity(string directory, out string problem, out bool mayBeReadableLater)
    {
        mayBeReadableLater = false;
        try
        {
            if (CharacterIdentity.TryRead(FileReplacement.ReadText(Path.Combine(directory, IdentityFileName)), out var identity, out var readProblem))
            {
                problem = string.Empty;
                return identity;
            }

            problem = $"Its {IdentityFileName} can't be read. {readProblem}";
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            problem = $"It has no {IdentityFileName}.";
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            problem = $"Its {IdentityFileName} can't be opened. {exception.Message}";
            mayBeReadableLater = true;
        }

        return null;
    }
}
