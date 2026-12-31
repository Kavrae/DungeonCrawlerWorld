using System.Runtime.InteropServices;
using Engine.Persistence;
using Engine.Utilities;

namespace Game.Bootstrap;

/// <summary>What a move would do: how much would go, what would stay because its name is taken, and why there can be no move at all.</summary>
/// <param name="Staying">The items whose name is already in the new folder ("Mods\Example").</param>
/// <param name="Refusal">Null when the move can be made.</param>
public sealed record PlayerFolderMovePlan(int CharacterCount, int ModCount, int LogFileCount, long ByteCount, IReadOnlyList<string> Staying, string? Refusal);

/// <summary>One item a move left where it was, and why.</summary>
public sealed record PlayerFolderItemLeft(string Item, string Reason);

/// <summary>What a move did: the items now in the new folder, and those that aren't.</summary>
/// <param name="CleanupProblems">Old copies that couldn't be deleted, of items that did move.</param>
/// <param name="IsUnfinished">Whether an item in Left is stuck between the folders under a name the game doesn't read, which another run finishes.</param>
public sealed record PlayerFolderMoveResult(int CharacterCount, int ModCount, int LogFileCount, IReadOnlyList<PlayerFolderItemLeft> Left, IReadOnlyList<string> CleanupProblems, bool IsUnfinished)
{
    public int MovedCount => CharacterCount + ModCount + LogFileCount;
}

/// <summary>Moves the player's characters, mods and logs from one root to another, an item -- a whole character, a mod, a log file -- at a time.</summary>
/// <remarks>
/// Nothing is overwritten, and no item is ever without a whole copy, so stopping anywhere loses nothing and running again
/// carries on. On one drive an item is renamed. To another drive it is copied beside its place under CopyingSuffix and
/// compared; the original is renamed with MovedAwaySuffix, which says the copy is whole; the copy takes its name; and the
/// original is deleted. Only run while no program has the files open (FilesInUseLock).
/// A linked folder can be on another drive than its path says, so by default two folders are on one drive only when an
/// empty folder can be renamed from one to the other.
/// </remarks>
/// <param name="isSameDrive">Whether two folders that exist are on one drive; found by trying when null.</param>
/// <param name="freeBytesAt">The room at a root, or null when it can't be told; the drive's when null.</param>
public sealed class PlayerFolderMove(PlayerFolders from, PlayerFolders to, Func<string, string, bool>? isSameDrive = null, Func<string, long?>? freeBytesAt = null)
{
    /// <summary>Ends the name of a copy not yet known to be whole, at the new root.</summary>
    public const string CopyingSuffix = ".being-copied";

    /// <summary>Ends the name of an original whose copy is whole, at the old root.</summary>
    public const string MovedAwaySuffix = ".moved-away";

    private readonly Func<string, string, bool> _isSameDrive = isSameDrive ?? CanRenameBetween;

    /// <summary>Whether path is what an interrupted move left of an item, rather than an item: the same one may be whole beside it, or under the other root.</summary>
    internal static bool IsUnfinishedItem(string path) =>
        path.EndsWith(MovedAwaySuffix, StringComparison.OrdinalIgnoreCase) || path.EndsWith(CopyingSuffix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether folders holds any character, mod or log, one an interrupted move left there included.</summary>
    public static bool HoldsFiles(PlayerFolders folders)
    {
        try
        {
            return PlayerFolders.Names.Select(name => Path.Combine(folders.Root, name)).Any(static folder => ItemsIn(folder).Any() || MovedAwayIn(folder).Any());
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            return false;
        }
    }

    /// <summary>Whether an earlier run was stopped after copying something and before deleting the original, which Run finishes.</summary>
    public bool WasInterrupted => PlayerFolders.Names.Any(name => MovedAwayIn(Path.Combine(from.Root, name)).Any());

    /// <summary>Works out the move without making it, though it tests that both folders can be written to.</summary>
    public PlayerFolderMovePlan Plan()
    {
        var staying = new List<string>();
        var counts = new int[PlayerFolders.Names.Count];
        var bytes = 0L;
        var copiedBytes = 0L;
        try
        {
            for (var index = 0; index < PlayerFolders.Names.Count; index++)
            {
                var name = PlayerFolders.Names[index];
                var oldFolder = Path.Combine(from.Root, name);
                var newFolder = Path.Combine(to.Root, name);
                var folderBytes = 0L;
                foreach (var movedAway in MovedAwayIn(oldFolder))
                {
                    counts[index]++;
                    var destination = Path.Combine(newFolder, Path.GetFileName(OriginalOf(movedAway)));
                    folderBytes += Path.Exists(destination) || Path.Exists(destination + CopyingSuffix) ? 0 : BytesIn(movedAway);
                }

                foreach (var item in ItemsIn(oldFolder))
                {
                    var itemName = Path.GetFileName(item);
                    if (Path.Exists(Path.Combine(newFolder, itemName)))
                    {
                        staying.Add(Path.Combine(name, itemName));
                        continue;
                    }

                    counts[index]++;
                    folderBytes += BytesIn(item);
                }

                bytes += folderBytes;
                if (folderBytes > 0 && !_isSameDrive(oldFolder, Directory.Exists(newFolder) ? newFolder : to.Root))
                {
                    copiedBytes += folderBytes;
                }
            }
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            return PlanOf($"The files in {from.Root} can't be read: {exception.Message}");
        }

        return PlanOf(RefusalOf(counts.Sum(), staying.Count, copiedBytes));

        PlayerFolderMovePlan PlanOf(string? refusal) => new(counts[0], counts[1], counts[2], bytes, staying, refusal);
    }

    /// <summary>Moves everything whose name isn't taken, first finishing what an earlier run was stopped in.</summary>
    public PlayerFolderMoveResult Run()
    {
        var counts = new int[PlayerFolders.Names.Count];
        var left = new List<PlayerFolderItemLeft>();
        var cleanupProblems = new List<string>();
        for (var index = 0; index < PlayerFolders.Names.Count; index++)
        {
            var name = PlayerFolders.Names[index];
            var oldFolder = Path.Combine(from.Root, name);
            var newFolder = Path.Combine(to.Root, name);
            try
            {
                if (!Directory.Exists(oldFolder))
                {
                    continue;
                }

                Directory.CreateDirectory(newFolder);
                counts[index] += FinishInterrupted(name, oldFolder, newFolder, left, cleanupProblems);
                var isSameDrive = _isSameDrive(oldFolder, newFolder);
                foreach (var item in ItemsIn(oldFolder).ToArray())
                {
                    if (MoveItem(item, Path.Combine(newFolder, Path.GetFileName(item)), isSameDrive, cleanupProblems) is { } reason)
                    {
                        left.Add(new PlayerFolderItemLeft(Path.Combine(name, Path.GetFileName(item)), reason));
                    }
                    else
                    {
                        counts[index]++;
                    }
                }

                DeleteIfEmpty(oldFolder);
            }
            catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
            {
                left.Add(new PlayerFolderItemLeft(name, exception.Message));
            }
        }

        return new PlayerFolderMoveResult(counts[0], counts[1], counts[2], left, cleanupProblems, IsUnfinished: left.Count > 0 && (!Directory.Exists(from.Root) || left.Any(item => Path.Exists(Path.Combine(from.Root, item.Item) + MovedAwaySuffix))));
    }

    private string? RefusalOf(int movingCount, int stayingCount, long copiedBytes)
    {
        if (PlayerFolders.Names.FirstOrDefault(name => IsInside(to.Root, Path.Combine(from.Root, name))) is { } containingName)
        {
            return $"The new folder is inside the old {containingName} folder.";
        }

        if (movingCount == 0)
        {
            return stayingCount == 0
                ? $"There are no files in {from.Root} to move."
                : $"Everything in {from.Root} has the same name as something already in {to.Root}.";
        }

        if (FolderAccessCheck.ProblemWith(from.Root, PlayerFolders.Names, createsFolder: false) is { } oldProblem)
        {
            return $"{from.Root}: {oldProblem}";
        }

        if (FolderAccessCheck.ProblemWith(to.Root, PlayerFolders.Names, createsFolder: false) is { } newProblem)
        {
            return $"{to.Root}: {newProblem}";
        }

        return copiedBytes > 0 && (freeBytesAt ?? DriveFreeBytes)(to.Root) is { } freeBytes && freeBytes < copiedBytes
            ? $"There isn't enough room: {FormatBytes(copiedBytes)} to move, {FormatBytes(freeBytes)} free."
            : null;
    }

    /// <summary>Settles each original an earlier run had copied in full: the copy takes its name, or the original gets its name back when there is no whole copy.</summary>
    /// <returns>How many items that finished moving.</returns>
    private static int FinishInterrupted(string folderName, string oldFolder, string newFolder, List<PlayerFolderItemLeft> left, List<string> cleanupProblems)
    {
        var finished = 0;
        foreach (var movedAway in MovedAwayIn(oldFolder).ToArray())
        {
            var original = OriginalOf(movedAway);
            var destination = Path.Combine(newFolder, Path.GetFileName(original));
            var copy = destination + CopyingSuffix;
            try
            {
                if (!Path.Exists(destination) && Path.Exists(copy) && HoldsAllOf(copy, movedAway))
                {
                    Rename(copy, destination);
                }

                if (Path.Exists(destination) && HoldsAllOf(destination, movedAway))
                {
                    DeleteOldCopy(movedAway, cleanupProblems);
                    finished++;
                }
                else
                {
                    Rename(movedAway, original);
                }
            }
            catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
            {
                left.Add(new PlayerFolderItemLeft(Path.Combine(folderName, Path.GetFileName(original)), exception.Message));
            }
        }

        return finished;
    }

    /// <summary>Null when item is now at destination, otherwise why it is still where it was.</summary>
    private static string? MoveItem(string item, string destination, bool isSameDrive, List<string> cleanupProblems)
    {
        if (Path.Exists(destination))
        {
            return "Something with the same name is already there.";
        }

        if (isSameDrive)
        {
            try
            {
                Rename(item, destination);
                return null;
            }
            catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
            {
                return exception.Message;
            }
        }

        var copy = destination + CopyingSuffix;
        var movedAway = item + MovedAwaySuffix;
        try
        {
            Copy(item, copy);
            if (!HoldsAllOf(copy, item))
            {
                throw new IOException("The copy didn't match the original.");
            }

            Rename(item, movedAway);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            TryDelete(copy);
            return exception.Message;
        }

        try
        {
            Rename(copy, destination);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            if (TryRename(movedAway, item))
            {
                TryDelete(copy);
            }

            return exception.Message;
        }

        DeleteOldCopy(movedAway, cleanupProblems);
        return null;
    }

    /// <summary>The items of one of the player's folders, leaving out what an interrupted move left behind.</summary>
    private static IEnumerable<string> ItemsIn(string folder) =>
        Directory.Exists(folder)
            ? Directory.EnumerateFileSystemEntries(folder).Where(static path => !IsUnfinishedItem(path))
            : [];

    /// <summary>The originals in folder an interrupted move had copied in full.</summary>
    private static IEnumerable<string> MovedAwayIn(string folder) =>
        Directory.Exists(folder) ? Directory.EnumerateFileSystemEntries(folder, "*" + MovedAwaySuffix) : [];

    private static string OriginalOf(string movedAway) => movedAway[..^MovedAwaySuffix.Length];

    private static bool IsLink(FileSystemInfo entry) => entry.LinkTarget is not null;

    /// <summary>A linked folder counts nothing: its files are somewhere else.</summary>
    private static long BytesIn(string path)
    {
        if (File.Exists(path))
        {
            return new FileInfo(path).Length;
        }

        var directory = new DirectoryInfo(path);
        return IsLink(directory) ? 0 : directory.EnumerateFileSystemInfos().Sum(static entry => BytesIn(entry.FullName));
    }

    /// <summary>Makes destination hold what source does, on the disk itself, keeping each file an earlier run had copied whole.</summary>
    /// <exception cref="IOException">source is or holds a link, which a copy would turn into the files it points at.</exception>
    private static void Copy(string source, string destination)
    {
        FileSystemInfo entry = Directory.Exists(source) ? new DirectoryInfo(source) : new FileInfo(source);
        if (IsLink(entry))
        {
            throw new IOException($"{source} is a link, which can't be moved to another drive.");
        }

        if (entry is not DirectoryInfo directory)
        {
            if (!File.Exists(destination) || !HaveSameBytes(destination, source))
            {
                Delete(destination);
                File.Copy(source, destination);
            }

            FileReplacement.FlushToDisk(destination);
            return;
        }

        if (File.Exists(destination))
        {
            Delete(destination);
        }

        Directory.CreateDirectory(destination);
        var children = directory.GetFileSystemInfos();
        foreach (var gone in Directory.GetFileSystemEntries(destination).Where(copied => !children.Any(child => string.Equals(child.Name, Path.GetFileName(copied), StringComparison.OrdinalIgnoreCase))))
        {
            Delete(gone);
        }

        foreach (var child in children)
        {
            Copy(child.FullName, Path.Combine(destination, child.Name));
        }
    }

    /// <summary>Whether everything in original is in copy, byte for byte.</summary>
    private static bool HoldsAllOf(string copy, string original)
    {
        if (File.Exists(original))
        {
            return File.Exists(copy) && HaveSameBytes(copy, original);
        }

        return Directory.Exists(copy)
            && Directory.EnumerateFileSystemEntries(original).All(child => HoldsAllOf(Path.Combine(copy, Path.GetFileName(child)), child));
    }

    private static bool HaveSameBytes(string firstPath, string secondPath)
    {
        using var first = File.OpenRead(firstPath);
        using var second = File.OpenRead(secondPath);
        if (first.Length != second.Length)
        {
            return false;
        }

        var firstBuffer = new byte[81920];
        var secondBuffer = new byte[firstBuffer.Length];
        while (true)
        {
            var count = first.ReadAtLeast(firstBuffer, firstBuffer.Length, throwOnEndOfStream: false);
            if (second.ReadAtLeast(secondBuffer, secondBuffer.Length, throwOnEndOfStream: false) != count || !firstBuffer.AsSpan(0, count).SequenceEqual(secondBuffer.AsSpan(0, count)))
            {
                return false;
            }

            if (count == 0)
            {
                return true;
            }
        }
    }

    private static void Rename(string path, string newPath)
    {
        if (Directory.Exists(path))
        {
            Directory.Move(path, newPath);
        }
        else
        {
            File.Move(path, newPath);
        }
    }

    private static bool TryRename(string path, string newPath)
    {
        try
        {
            Rename(path, newPath);
            return true;
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            return false;
        }
    }

    private static void DeleteOldCopy(string movedAway, List<string> cleanupProblems)
    {
        try
        {
            Delete(movedAway);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            cleanupProblems.Add($"{movedAway} can be deleted; the game couldn't: {exception.Message}");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            Delete(path);
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
        }
    }

    /// <summary>Deletes path, read-only files in it too; nothing when it doesn't exist.</summary>
    private static void Delete(string path)
    {
        if (File.Exists(path))
        {
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
        else if (Directory.Exists(path))
        {
            var directory = new DirectoryInfo(path);
            if (!IsLink(directory))
            {
                foreach (var child in directory.GetFileSystemInfos())
                {
                    Delete(child.FullName);
                }
            }

            directory.Attributes &= ~FileAttributes.ReadOnly;
            directory.Delete();
        }
    }

    private static void DeleteIfEmpty(string folder)
    {
        if (!IsLink(new DirectoryInfo(folder)) && !Directory.EnumerateFileSystemEntries(folder).Any())
        {
            Directory.Delete(folder);
        }
    }

    private static bool IsInside(string path, string folder) =>
        PlayerFolders.IsSameFolder(path, folder)
        || Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static bool HaveSamePathRoot(string first, string second) =>
        string.Equals(Path.GetPathRoot(first), Path.GetPathRoot(second), StringComparison.OrdinalIgnoreCase);

    private static bool CanRenameBetween(string oldFolder, string newFolder)
    {
        if (!HaveSamePathRoot(oldFolder, newFolder))
        {
            return false;
        }

        var probeName = $".move-check-{Guid.NewGuid():N}";
        var probe = Path.Combine(oldFolder, probeName);
        var movedProbe = Path.Combine(newFolder, probeName);
        try
        {
            Directory.CreateDirectory(probe);
            Directory.Move(probe, movedProbe);
            return true;
        }
        catch (Exception exception) when (FileReplacement.IsFileProblem(exception))
        {
            return false;
        }
        finally
        {
            TryDelete(probe);
            TryDelete(movedProbe);
        }
    }

    /// <summary>The room in the folder root really is, wherever a link leads; null when it isn't known.</summary>
    private static long? DriveFreeBytes(string root)
    {
        if (OperatingSystem.IsWindows())
        {
            return GetDiskFreeSpaceEx(Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar, out var freeBytes, out _, out _) ? (long)freeBytes : null;
        }

        try
        {
            return new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception exception) when (exception is ArgumentException || FileReplacement.IsFileProblem(exception))
        {
            return null;
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceEx(string folder, out ulong freeBytes, out ulong totalBytes, out ulong totalFreeBytes);

    /// <summary>A size as the player reads it: "12.3 MB".</summary>
    public static string FormatBytes(long bytes) => bytes switch
    {
        >= 1L << 30 => FormattableString.Invariant($"{bytes / (double)(1L << 30):F1} GB"),
        >= 1L << 20 => FormattableString.Invariant($"{bytes / (double)(1L << 20):F1} MB"),
        _ => FormattableString.Invariant($"{Math.Ceiling(bytes / 1024d):F0} KB"),
    };
}
