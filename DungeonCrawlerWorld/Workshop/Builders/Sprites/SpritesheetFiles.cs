using System.Buffers.Binary;
using SpriteFormat;

namespace Builders.Sprites;

/// <summary>The PNG files under the spritesheets folder, each by its path relative to it with '/' between folders -- as a sheet record names its file.</summary>
/// <remarks>
/// What is wrong with a sheet's file (ProblemOf) and its size (SizeOf) are read once per path, from the PNG's header, and kept
/// until something under the folder changes: a watcher on the folder notes the change on its own thread, and the next
/// TakeChanged on the main thread clears what was kept and says so, so whoever draws or checks sheets looks again.
/// </remarks>
public sealed class SpritesheetFiles : IDisposable
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The signature, the header chunk's length and type, then its width and height, 4 bytes each, big-endian.</summary>
    private const int HeaderBytes = 24;

    private readonly string _folder;
    private readonly Dictionary<string, SheetFile> _filesByPath = new(StringComparer.Ordinal);
    private readonly FileSystemWatcher? _watcher;
    private int _changes;
    private int _takenChanges;

    public SpritesheetFiles(string spritesheetsFolder)
    {
        _folder = spritesheetsFolder;
        if (Directory.Exists(spritesheetsFolder))
        {
            _watcher = new FileSystemWatcher(spritesheetsFolder) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size };
            _watcher.Changed += OnFolderChanged;
            _watcher.Created += OnFolderChanged;
            _watcher.Deleted += OnFolderChanged;
            _watcher.Renamed += OnFolderChanged;
            _watcher.Error += OnWatcherError;
            _watcher.EnableRaisingEvents = true;
        }
    }

    /// <summary>The spritesheets folder itself, where the file picker opens.</summary>
    public string Folder => _folder;

    /// <summary>Whether sheetPath names a PNG under the folder that can be drawn: ProblemOf has nothing to say.</summary>
    public bool Exists(string sheetPath) => ProblemOf(sheetPath) is null;

    /// <summary>Why sheetPath's file can't be drawn -- a path that leaves the folder, no such file, or a file that isn't a PNG -- or null when it can.</summary>
    public string? ProblemOf(string sheetPath) => FileOf(sheetPath).Problem;

    /// <summary>The pixel width and height of sheetPath's image, from its PNG header; null when ProblemOf has something to say.</summary>
    public (int Width, int Height)? SizeOf(string sheetPath) => FileOf(sheetPath).Size;

    /// <summary>Whether anything under the folder changed since the last call; clears what was kept when it did. Main thread only.</summary>
    public bool TakeChanged()
    {
        var changes = Volatile.Read(ref _changes);
        if (changes == _takenChanges)
        {
            return false;
        }

        _takenChanges = changes;
        _filesByPath.Clear();
        return true;
    }

    /// <summary>Every PNG under the folder, in ordinal order of path; none when the folder isn't there.</summary>
    public IReadOnlyList<string> All() =>
        Directory.Exists(_folder)
            ? [.. Directory.EnumerateFiles(_folder, "*.png", SearchOption.AllDirectories)
                .Select(file => Path.GetRelativePath(_folder, file).Replace('\\', '/'))
                .Order(StringComparer.Ordinal)]
            : [];

    /// <summary>The sheet path a file on disk is under the folder; null for a file outside it.</summary>
    public string? SheetPathOf(string file)
    {
        var relative = Path.GetRelativePath(_folder, Path.GetFullPath(file));
        return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
            ? null
            : relative.Replace('\\', '/');
    }

    public void Dispose() => _watcher?.Dispose();

    private SheetFile FileOf(string sheetPath)
    {
        if (!_filesByPath.TryGetValue(sheetPath, out var file))
        {
            file = Read(sheetPath);
            _filesByPath[sheetPath] = file;
        }

        return file;
    }

    private SheetFile Read(string sheetPath)
    {
        if (SpriteSheetRecord.PathProblemOf(sheetPath) is { } pathProblem)
        {
            return new SheetFile(pathProblem, null);
        }

        var file = Path.Combine(_folder, sheetPath);
        try
        {
            if (!File.Exists(file))
            {
                return new SheetFile($"{sheetPath} isn't in the spritesheets folder.", null);
            }

            Span<byte> header = stackalloc byte[HeaderBytes];
            using var stream = File.OpenRead(file);
            var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            if (read < PngSignature.Length || !header[..PngSignature.Length].SequenceEqual(PngSignature))
            {
                return new SheetFile($"{sheetPath} isn't a PNG image.", null);
            }

            return read == HeaderBytes && header.Slice(12, 4).SequenceEqual("IHDR"u8)
                ? new SheetFile(null, (BinaryPrimitives.ReadInt32BigEndian(header.Slice(16, 4)), BinaryPrimitives.ReadInt32BigEndian(header.Slice(20, 4))))
                : new SheetFile($"{sheetPath} is cut short: its PNG header is incomplete.", null);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return new SheetFile($"{sheetPath} can't be read: {exception.Message}", null);
        }
    }

    private void OnFolderChanged(object sender, FileSystemEventArgs change) => Interlocked.Increment(ref _changes);

    private void OnWatcherError(object sender, ErrorEventArgs error) => Interlocked.Increment(ref _changes);

    /// <summary>What was read of one sheet's file: why it can't be drawn, or its size.</summary>
    private readonly record struct SheetFile(string? Problem, (int Width, int Height)? Size);
}
