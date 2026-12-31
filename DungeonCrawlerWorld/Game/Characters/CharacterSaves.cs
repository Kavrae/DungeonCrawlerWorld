using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using Engine.Persistence;
using Engine.Utilities;

namespace Game.Characters;

public enum SaveState
{
    Loadable,

    /// <summary>Its save.json is gone or broken.</summary>
    Damaged,

    /// <summary>Nothing says it is damaged, but it can't be read now, or not by this version of the game.</summary>
    Unavailable,

    /// <summary>Not a finished save of this character's.</summary>
    NotTheirs,
}

/// <summary>A folder among a character's saves: what its save.json holds, or why it isn't a save of theirs that can be loaded.</summary>
/// <param name="Header">Null unless State is Loadable. Its files aren't checked before it is loaded.</param>
public sealed record SaveFound(string Name, SaveState State, SaveHeader? Header, string? Problem);

/// <summary>One character's saves, each a finished copy, and the game being played, which becomes the next one.</summary>
/// <remarks>
/// Play writes only to the current folder. A save is made under a temporary name and given its own when it is whole, and
/// is never written to again, so going back to one always finds it as it was. Loading copies it into the current folder,
/// checking every file against save.json. A game that closes becomes an auto-save by renaming; one that didn't close is
/// still there at the next start, and becomes one then. One too short to matter (ShortestGameKept) is dropped instead.
/// Only the newest AutoSavesKept auto-saves are kept: a manual save, one that can't be read, another character's, and one
/// holding a file it doesn't list are never deleted. Newest is by SaveHeader.Sequence, so a clock set back deletes nothing.
/// A save found damaged as it is loaded is moved out to damagedDirectory with a note of what was wrong, and nothing there is
/// ever read or deleted.
/// Everything that writes is only for the game holding the character's lock.
/// </remarks>
/// <param name="report">Told what couldn't be done and stops nothing.</param>
public sealed class CharacterSaves(string savesDirectory, string currentDirectory, string damagedDirectory, CharacterIdentity character, Action<string> report, TimeProvider? timeProvider = null)
{
    /// <summary>What was wrong, put beside a damaged save's files.</summary>
    public const string DamageNoteFileName = "damage.txt";

    /// <summary>Begins the name of every save the game makes.</summary>
    private const string NameTimeFormat = "yyyyMMdd-HHmmss";

    public const int AutoSavesKept = 10;

    /// <summary>A game played for less than this, holding only what the save it went on from held, is not made a save: it would push out a real one.</summary>
    public static readonly TimeSpan ShortestGameKept = TimeSpan.FromSeconds(30);

    /// <summary>Ends the name of a folder that isn't whole yet.</summary>
    public const string BeingMadeSuffix = ".being-made";

    /// <summary>Ends the name of a save whose files are being deleted.</summary>
    public const string BeingDeletedSuffix = ".being-deleted";

    private const int CopyBufferBytes = 1 << 17;

    private readonly TimeProvider _time = timeProvider ?? TimeProvider.System;

    /// <summary>Every save, newest first, then every folder that isn't one of this character's.</summary>
    /// <remarks>One whose save.json can't be read has no sequence, so the time in its name places it: a damaged newest save is still the newest. With no such name it comes last.</remarks>
    /// <exception cref="IOException">The saves can't be listed; UnauthorizedAccessException likewise.</exception>
    public IReadOnlyList<SaveFound> List()
    {
        if (!Directory.Exists(savesDirectory))
        {
            return [];
        }

        var found = Directory.GetDirectories(savesDirectory)
            .Where(static directory => !IsUnfinished(directory))
            .Select(directory => Find(Path.GetFileName(directory)))
            .OrderByDescending(static save => save.Header?.Sequence ?? -1)
            .ThenByDescending(static save => save.Header?.SavedUtc ?? DateTimeOffset.MinValue)
            .ThenByDescending(static save => save.Name, StringComparer.Ordinal)
            .ToLookup(static save => save.State == SaveState.Loadable ? 0 : save.State != SaveState.NotTheirs && HasSaveName(save.Name) ? 1 : 2);
        var saves = found[0].ToList();
        foreach (var unread in found[1])
        {
            var older = saves.FindIndex(save => string.CompareOrdinal(save.Name, unread.Name) < 0);
            saves.Insert(older < 0 ? saves.Count : older, unread);
        }

        return [.. saves, .. found[2]];
    }

    /// <summary>Makes a save of a game that didn't close, and clears away what an interrupted save left. First of all, before a game begins.</summary>
    /// <param name="keptName">A save about to be loaded, which isn't deleted however old it is; null for none.</param>
    /// <returns>What to tell the player; null when the last game closed whole.</returns>
    /// <exception cref="IOException">The last game is still in the current folder, so no other can begin; UnauthorizedAccessException likewise.</exception>
    public string? Recover(string? keptName = null)
    {
        DeleteUnfinished();
        var recovered = RecoverCurrent();
        DeleteOldAutoSaves(keptName);
        var newest = List().FirstOrDefault(static save => save.State == SaveState.Loadable);
        var unwritten = newest?.Header is { Unwritten.Count: > 0 } header
            ? $"The last save, {newest.Name}, is missing some of what was made in it, because these files couldn't be written: {string.Join(", ", header.Unwritten)}."
            : null;
        return (recovered, unwritten) is (not null, not null) ? $"{recovered}\n\n{unwritten}" : recovered ?? unwritten;
    }

    private string? RecoverCurrent()
    {
        if (!Directory.Exists(currentDirectory))
        {
            return null;
        }

        var header = ReadCurrentHeader(out var problem);
        if (header is null || header.CharacterId != character.Id)
        {
            if (FilesIn(currentDirectory).Count == 0 && !File.Exists(Path.Combine(currentDirectory, SaveHeader.FileName)))
            {
                Directory.Delete(currentDirectory, recursive: true);
                return null;
            }

            var name = NameFor(_time.GetUtcNow(), "unreadable");
            var kept = problem is null ? Path.Combine(savesDirectory, MoveIntoSaves(currentDirectory, name)) : MoveToDamaged(currentDirectory, name, problem);
            return $"The last game didn't close, and can't be loaded because its {SaveHeader.FileName} can't be used. Its files are kept in {kept}.";
        }

        if (header.Kind != SaveKind.Auto)
        {
            var files = Describe(currentDirectory);
            if (IsTooShortToKeep(header, files))
            {
                DropCurrent();
                return null;
            }

            header = header with { Kind = SaveKind.Auto, WasRecovered = true, SavedUtc = LastWrittenUtc(currentDirectory), Sequence = NextSequence(), Files = files };
            WriteHeader(currentDirectory, header);
        }

        var recoveredName = MoveIntoSaves(currentDirectory, NameFor(header.SavedUtc, "auto"));
        return header.WasRecovered ? $"The last game didn't close normally, so it was recovered as the save {recoveredName}." : null;
    }

    /// <summary>A new game in the current folder, which Recover has emptied.</summary>
    /// <exception cref="IOException">The folder can't be made; UnauthorizedAccessException likewise.</exception>
    public PlayedGame StartNew() => new(this, OpenCurrent(), loadedName: null, loaded: null);

    /// <summary>Goes on from the save named name, copied into the current folder, which Recover has emptied. A damaged one is moved out of the saves, and when it was the newest, the next newest is tried.</summary>
    /// <remarks>Only damage goes back to an older save: one that can't be opened now, or is another version's, may be whole. A damaged save that wasn't the newest was asked for by name, so no other is guessed at.</remarks>
    /// <param name="triesOlder">Whether to go back to an older save at all.</param>
    /// <param name="told">What to tell the player, damaged saves and all; empty when the save named was loaded.</param>
    /// <returns>Null when no save was loaded.</returns>
    /// <exception cref="IOException">The saves can't be listed, or the current folder can't be opened; UnauthorizedAccessException likewise.</exception>
    public PlayedGame? Load(string name, bool triesOlder, out string told)
    {
        var lines = new List<string>();
        var tried = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var next = name;
        while (true)
        {
            var wasNewest = string.Equals(NewestExcept(tried), next, StringComparison.OrdinalIgnoreCase);
            if (TryCopy(next, currentDirectory, out var problem, out var isDamaged) is { } header)
            {
                if (lines.Count > 0)
                {
                    lines.Add($"This game goes on from the save '{next}' instead.");
                }

                told = string.Join("\n\n", lines);
                return new PlayedGame(this, OpenCurrent(), next, header);
            }

            lines.Add($"The save '{next}' can't be loaded. {problem}{(isDamaged ? $" {SetAside(next, problem)}" : string.Empty)}");
            tried.Add(next);
            if (!isDamaged || !triesOlder)
            {
                break;
            }

            if (!wasNewest)
            {
                lines.Add("It isn't the newest save, so no other was loaded in its place.");
                break;
            }

            if (NewestExcept(tried) is not { } older)
            {
                lines.Add("There is no older save to go on from.");
                break;
            }

            next = older;
        }

        told = string.Join("\n\n", lines);
        return null;
    }

    private string? NewestExcept(HashSet<string> names) =>
        List().FirstOrDefault(save => save.State != SaveState.NotTheirs && !names.Contains(save.Name) && (save.State == SaveState.Loadable || HasSaveName(save.Name)))?.Name;

    /// <summary>Moves a damaged save out of the saves, and says where it is.</summary>
    private string SetAside(string name, string problem)
    {
        try
        {
            return $"It is kept in {MoveToDamaged(Path.Combine(savesDirectory, name), name, problem)}, and won't be loaded again.";
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            return $"It couldn't be moved to {damagedDirectory}, so it is still among the saves. {exception.Message}";
        }
    }

    /// <summary>Moves directory into the damaged saves as it is, with a note beside its files of what is wrong with it.</summary>
    /// <returns>Its new path.</returns>
    /// <exception cref="IOException">It can't be moved, and is where it was; UnauthorizedAccessException likewise.</exception>
    private string MoveToDamaged(string directory, string name, string problem)
    {
        var kept = Path.Combine(damagedDirectory, MoveInto(damagedDirectory, directory, name));
        try
        {
            FileReplacement.Write(Path.Combine(kept, DamageNoteFileName), $"{_time.GetUtcNow().ToString("O", CultureInfo.InvariantCulture)}\n{problem}\n");
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            report($"[Save] What is wrong with {kept} wasn't noted beside it: {problem} {exception.Message}");
        }

        return kept;
    }

    /// <summary>The save named name copied into a folder of its own in the temporary files, deleted when the game is disposed, which saves nothing; null, with why, when it can't be loaded. A damaged save is left where it is.</summary>
    public PlayedGame? LoadCopy(string name, out string problem)
    {
        string parent;
        try
        {
            parent = Directory.CreateTempSubdirectory("DungeonCrawlerWorld-save-").FullName;
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            problem = $"No folder can be made to copy it to. {exception.Message}";
            return null;
        }

        if (TryCopy(name, Path.Combine(parent, name), out problem, out _) is { } header)
        {
            return new PlayedGame(saves: null, SaveFolder.OpenOrCreate(parent, name), name, header, temporaryDirectory: parent);
        }

        TryDeleteDirectory(parent);
        return null;
    }

    /// <summary>Writes header into the current folder, to recover the game from if it doesn't close.</summary>
    internal void WriteCurrentHeader(SaveHeader header) => WriteHeader(currentDirectory, header);

    /// <summary>WriteCurrentHeader, reporting what goes wrong.</summary>
    internal void TryWriteCurrentHeader(SaveHeader header)
    {
        try
        {
            WriteCurrentHeader(header);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            report($"[Save] The time played wasn't recorded. {exception.Message}");
        }
    }

    /// <summary>Puts what the current folder was loaded with on the disk itself, which loading leaves to the system. Runs in its writer's queue.</summary>
    internal void FlushCurrentFiles()
    {
        foreach (var path in FilesIn(currentDirectory))
        {
            TryFlushToDisk(FullPathOf(currentDirectory, path));
        }
    }

    /// <summary>The current folder's files as they are now. Runs in its writer's queue, so none is half written.</summary>
    /// <exception cref="IOException">One can't be opened; UnauthorizedAccessException likewise.</exception>
    internal OpenedSaveFiles OpenCurrentFiles() => new(currentDirectory, FilesIn(currentDirectory));

    /// <summary>Makes a finished save of openedFiles, one at a time.</summary>
    /// <param name="replacedName">A manual save to delete once the new one is whole; null for none.</param>
    /// <returns>The save's name.</returns>
    /// <exception cref="IOException">The save couldn't be made, and nothing of it is left; UnauthorizedAccessException likewise.</exception>
    internal string WriteManual(SaveHeader header, OpenedSaveFiles openedFiles, string? replacedName)
    {
        var replaced = replacedName is null ? null : Find(replacedName);
        if (replaced is not null && replaced.Header is not { Kind: SaveKind.Manual })
        {
            throw new IOException($"{replacedName} can't be replaced. {replaced.Problem ?? "It isn't one the player made."}");
        }

        var name = UniqueName(savesDirectory, NameFor(header.SavedUtc, "manual"));
        var beingMade = Path.Combine(savesDirectory, name + BeingMadeSuffix);
        try
        {
            CreateContentFolders(beingMade);
            var files = new List<SavedFile>();
            foreach (var (path, content, byteCount) in openedFiles.Files)
            {
                files.Add(CopyFile(content, byteCount, beingMade, path, flushesToDisk: true));
            }

            WriteHeader(beingMade, header with { Kind = SaveKind.Manual, Sequence = NextSequence(), Files = files });
            FileReplacement.MoveDirectory(beingMade, Path.Combine(savesDirectory, name));
        }
        catch
        {
            TryDeleteDirectory(beingMade);
            throw;
        }

        if (replaced?.Header is { } replacedHeader)
        {
            Delete(replaced.Name, replacedHeader);
        }

        return name;
    }

    /// <summary>Makes the current folder the newest auto-save, once nothing writes to it.</summary>
    /// <param name="unwrittenPaths">The files something asked for couldn't be written to.</param>
    /// <returns>The save's name; null when the game was too short to keep, and is gone.</returns>
    /// <exception cref="IOException">The game is still in the current folder, for Recover at the next start; UnauthorizedAccessException likewise.</exception>
    internal string? FinishCurrent(SaveHeader header, IReadOnlyList<string> unwrittenPaths)
    {
        var files = Describe(currentDirectory);
        if (unwrittenPaths.Count == 0 && IsTooShortToKeep(header, files))
        {
            DropCurrent();
            return null;
        }

        WriteHeader(currentDirectory, header with { Kind = SaveKind.Auto, Sequence = NextSequence(), Files = files, Unwritten = [.. unwrittenPaths.Select(path => RelativePathOf(currentDirectory, path))] });
        var name = MoveIntoSaves(currentDirectory, NameFor(header.SavedUtc, "auto"));
        DeleteOldAutoSaves(keptName: null);
        return name;
    }

    /// <summary>Whether the game header was written for did nothing worth a save: files are those it began with, and it was hardly played.</summary>
    private static bool IsTooShortToKeep(SaveHeader header, IReadOnlyList<SavedFile> files) =>
        header.TimePlayed - header.TimePlayedBefore < ShortestGameKept && files.ToHashSet().SetEquals(header.Files);

    private void DropCurrent()
    {
        var beingDeleted = currentDirectory + BeingDeletedSuffix;
        FileReplacement.MoveDirectory(currentDirectory, beingDeleted);
        TryDeleteDirectory(beingDeleted);
    }

    private long NextSequence() => Math.Min(List().Max(static save => save.Header?.Sequence) ?? 0, long.MaxValue - 1) + 1;

    internal DateTimeOffset UtcNow => _time.GetUtcNow();

    internal CharacterIdentity Character => character;

    private SaveFolder OpenCurrent() => SaveFolder.OpenOrCreate(Path.GetDirectoryName(currentDirectory)!, Path.GetFileName(currentDirectory));

    private SaveFound Find(string name)
    {
        if (!SaveFolder.IsValidName(name) || IsUnfinished(name) || !Directory.Exists(Path.Combine(savesDirectory, name)))
        {
            return new SaveFound(name, SaveState.NotTheirs, null, $"{character.Name} has no save named '{name}'.");
        }

        if (ReadHeader(Path.Combine(savesDirectory, name), out var state, out var problem) is not { } header)
        {
            return new SaveFound(name, state, null, problem);
        }

        if (header.CharacterId != character.Id)
        {
            return new SaveFound(name, SaveState.NotTheirs, null, $"It is {header.CharacterName}'s ({header.CharacterId}), not {character.Name}'s.");
        }

        return header.Kind == SaveKind.Playing ? new SaveFound(name, SaveState.NotTheirs, null, "It was never finished.") : new SaveFound(name, SaveState.Loadable, header, null);
    }

    /// <summary>Copies a save to directory, which appears only once every file has been checked; null, with why, when it can't be.</summary>
    /// <param name="isDamaged">Whether the save itself is what is wrong, rather than reading or copying it now.</param>
    private SaveHeader? TryCopy(string name, string directory, out string problem, out bool isDamaged)
    {
        var found = Find(name);
        isDamaged = found.State == SaveState.Damaged;
        if (found.Header is not { } header)
        {
            problem = found.Problem!;
            return null;
        }

        var beingMade = directory + BeingMadeSuffix;
        try
        {
            CreateContentFolders(beingMade);
            foreach (var file in header.Files)
            {
                var source = FullPathOf(Path.Combine(savesDirectory, name), file.Path);
                if (!File.Exists(source))
                {
                    isDamaged = true;
                    throw new IOException($"It is damaged: {file.Path} is missing.");
                }

                using var content = File.OpenRead(source);
                if (CopyFile(content, content.Length, beingMade, file.Path, flushesToDisk: false) != file)
                {
                    isDamaged = true;
                    throw new IOException($"It is damaged: {file.Path} isn't as it was saved.");
                }
            }

            WriteHeader(beingMade, header with { Kind = SaveKind.Playing, WasRecovered = false, Label = null, TimePlayedBefore = header.TimePlayed, Unwritten = [] });
            FileReplacement.MoveDirectory(beingMade, directory);
            problem = string.Empty;
            return header;
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            TryDeleteDirectory(beingMade);
            problem = exception.Message;
            return null;
        }
    }

    private void DeleteOldAutoSaves(string? keptName)
    {
        try
        {
            foreach (var save in List().Where(static save => save.Header is { Kind: SaveKind.Auto }).Skip(AutoSavesKept).Where(save => !string.Equals(save.Name, keptName, StringComparison.OrdinalIgnoreCase)))
            {
                Delete(save.Name, save.Header!);
            }
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            report($"[Save] Old auto-saves weren't cleaned up. {exception.Message}");
        }
    }

    /// <summary>Deletes a save, unless it holds a file it doesn't list, which someone else put there.</summary>
    private void Delete(string name, SaveHeader header)
    {
        var directory = Path.Combine(savesDirectory, name);
        try
        {
            if (FilesIn(directory).Except(header.Files.Select(static file => file.Path), StringComparer.OrdinalIgnoreCase).FirstOrDefault() is { } unlisted)
            {
                report($"[Save] {directory} is kept, because {unlisted} isn't part of the save.");
                return;
            }

            FileReplacement.MoveDirectory(directory, directory + BeingDeletedSuffix);
            Directory.Delete(directory + BeingDeletedSuffix, recursive: true);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            report($"[Save] {directory} wasn't deleted. {exception.Message}");
        }
    }

    private void DeleteUnfinished()
    {
        TryDeleteDirectory(currentDirectory + BeingMadeSuffix);
        TryDeleteDirectory(currentDirectory + BeingDeletedSuffix);
        if (!Directory.Exists(savesDirectory))
        {
            return;
        }

        foreach (var directory in Directory.GetDirectories(savesDirectory).Where(IsUnfinished))
        {
            TryDeleteDirectory(directory);
        }
    }

    private void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            report($"[Save] {directory} wasn't deleted. {exception.Message}");
        }
    }

    private string MoveIntoSaves(string directory, string name) => MoveInto(savesDirectory, directory, name);

    private static string MoveInto(string parentDirectory, string directory, string name)
    {
        Directory.CreateDirectory(parentDirectory);
        var uniqueName = UniqueName(parentDirectory, name);
        FileReplacement.MoveDirectory(directory, Path.Combine(parentDirectory, uniqueName));
        return uniqueName;
    }

    /// <summary>"20261230-184710-auto", in the player's own time.</summary>
    private string NameFor(DateTimeOffset savedUtc, string ending) =>
        $"{TimeZoneInfo.ConvertTime(savedUtc, _time.LocalTimeZone).ToString(NameTimeFormat, CultureInfo.InvariantCulture)}-{ending}";

    /// <summary>Whether name begins as NameFor's do, with a time.</summary>
    private static bool HasSaveName(string name) =>
        name.Length > NameTimeFormat.Length && DateTime.TryParseExact(name.AsSpan(0, NameTimeFormat.Length), NameTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _);

    private static string UniqueName(string parentDirectory, string name)
    {
        var uniqueName = name;
        for (var number = 2; Path.Exists(Path.Combine(parentDirectory, uniqueName)); number++)
        {
            uniqueName = $"{name}-{number}";
        }

        return uniqueName;
    }

    private static bool IsUnfinished(string directory) =>
        directory.EndsWith(BeingMadeSuffix, StringComparison.OrdinalIgnoreCase) || directory.EndsWith(BeingDeletedSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Every file under directory but save.json, by its path with '/' between folders, in order.</summary>
    private static List<string> FilesIn(string directory) =>
        [.. Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Select(path => RelativePathOf(directory, path))
            .Where(static path => !IsHeaderFile(path))
            .Order(StringComparer.Ordinal)];

    /// <summary>Whether path is save.json, or what an interrupted write of it left.</summary>
    private static bool IsHeaderFile(string path) =>
        path == SaveHeader.FileName || (path.StartsWith(SaveHeader.FileName + ".", StringComparison.Ordinal) && path.EndsWith(FileReplacement.TemporaryFileSuffix, StringComparison.Ordinal));

    private static string RelativePathOf(string directory, string path) => Path.GetRelativePath(directory, path).Replace(Path.DirectorySeparatorChar, '/');

    /// <summary>Every file under directory with its size and hash, once it is on the disk itself, so a header that lists it is never there without it.</summary>
    private static List<SavedFile> Describe(string directory)
    {
        var files = new List<SavedFile>();
        foreach (var path in FilesIn(directory))
        {
            var fullPath = FullPathOf(directory, path);
            TryFlushToDisk(fullPath);
            using var content = File.OpenRead(fullPath);
            files.Add(new SavedFile(path, content.Length, Convert.ToHexStringLower(SHA256.HashData(content))));
        }

        return files;
    }

    /// <summary>A file that can't be flushed is still saved: only a power cut in the next moments could harm it.</summary>
    private static void TryFlushToDisk(string path)
    {
        try
        {
            FileReplacement.FlushToDisk(path);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
        }
    }

    /// <summary>Copies the first byteCount bytes of content to path under directory, hashing them on the way.</summary>
    /// <param name="flushesToDisk">Whether the copy must outlast a power cut: not when what it is copied from is still there.</param>
    private static SavedFile CopyFile(Stream content, long byteCount, string directory, string path, bool flushesToDisk)
    {
        var fullPath = FullPathOf(directory, path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var copy = new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.Read, bufferSize: 0);
        var buffer = ArrayPool<byte>.Shared.Rent(CopyBufferBytes);
        try
        {
            for (var remaining = byteCount; remaining > 0;)
            {
                var read = content.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (read == 0)
                {
                    throw new IOException($"{path} ended before all of it was read.");
                }

                hash.AppendData(buffer, 0, read);
                copy.Write(buffer, 0, read);
                remaining -= read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        if (flushesToDisk)
        {
            copy.Flush(flushToDisk: true);
        }

        return new SavedFile(path, byteCount, Convert.ToHexStringLower(hash.GetHashAndReset()));
    }

    internal static string FullPathOf(string directory, string path) => Path.Combine(directory, path.Replace('/', Path.DirectorySeparatorChar));

    private static void CreateContentFolders(string directory)
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }

        SaveFolder.CreateFolders(directory);
    }

    private static DateTimeOffset LastWrittenUtc(string directory) =>
        Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Max(static path => new DateTimeOffset(File.GetLastWriteTimeUtc(path), TimeSpan.Zero));

    private static void WriteHeader(string directory, SaveHeader header) => FileReplacement.Write(Path.Combine(directory, SaveHeader.FileName), header.Write());

    /// <summary>The current folder's header; null when it has none, or not one this build can read.</summary>
    /// <param name="damage">What is wrong with it; null when it is whole, or only another version's.</param>
    /// <exception cref="IOException">It can't be opened, which says nothing about whether it can be read later; UnauthorizedAccessException likewise.</exception>
    private SaveHeader? ReadCurrentHeader(out string? damage)
    {
        damage = null;
        try
        {
            if (SaveHeader.TryRead(FileReplacement.ReadText(Path.Combine(currentDirectory, SaveHeader.FileName)), out var header, out var problem, out var isOtherFormat))
            {
                return header;
            }

            damage = isOtherFormat ? null : $"Its {SaveHeader.FileName} can't be read. {problem}";
        }
        catch (FileNotFoundException)
        {
            damage = $"It has no {SaveHeader.FileName}.";
        }

        return null;
    }

    /// <param name="state">Loadable when there is a header, and otherwise what its lack says of the save.</param>
    private static SaveHeader? ReadHeader(string directory, out SaveState state, out string problem)
    {
        try
        {
            if (SaveHeader.TryRead(FileReplacement.ReadText(Path.Combine(directory, SaveHeader.FileName)), out var header, out var readProblem, out var isOtherFormat))
            {
                state = SaveState.Loadable;
                problem = string.Empty;
                return header;
            }

            state = isOtherFormat ? SaveState.Unavailable : SaveState.Damaged;
            problem = isOtherFormat ? readProblem : $"It is damaged: its {SaveHeader.FileName} can't be read. {readProblem}";
        }
        catch (FileNotFoundException)
        {
            // Every save the game makes has one, under a name of its own; any other folder is the player's.
            state = HasSaveName(Path.GetFileName(directory)) ? SaveState.Damaged : SaveState.NotTheirs;
            problem = state == SaveState.Damaged ? $"It is damaged: its {SaveHeader.FileName} is missing." : $"It has no {SaveHeader.FileName}.";
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            state = SaveState.Unavailable;
            problem = $"Its {SaveHeader.FileName} can't be opened. {exception.Message}";
        }

        return null;
    }
}
