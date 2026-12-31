namespace Engine.Persistence;

/// <summary>Held by every program that has a set of files open, for as long as it runs, so one that wants to move them can tell whether it is the only one.</summary>
/// <remarks>The lock is the operating system's, on an empty file, so a program that crashes lets go of it.</remarks>
public sealed class FilesInUseLock : IDisposable
{
    private const int RetryDelayMilliseconds = 100;

    /// <summary>The error codes opening a file another program has locked gives, by system.</summary>
    private const int SharingViolation = 32;
    private const int LinuxWouldBlock = 11;
    private const int MacWouldBlock = 35;

    private readonly FileStream _file;

    private FilesInUseLock(FileStream file) => _file = file;

    /// <summary>Shares the lock at path with the other programs using the files, waiting up to patience for one moving them to finish.</summary>
    /// <returns>Null when the lock couldn't be had, at once if it isn't because of another program: this one can go on, but nothing tells the others it is there.</returns>
    public static FilesInUseLock? Share(string path, TimeSpan patience)
    {
        var givesUpAt = Environment.TickCount64 + (long)patience.TotalMilliseconds;
        while (true)
        {
            if (TryOpen(path, FileAccess.Read, FileShare.Read, out var isHeldByAnother) is { } shared)
            {
                return shared;
            }

            if (!isHeldByAnother || Environment.TickCount64 >= givesUpAt)
            {
                return null;
            }

            Thread.Sleep(RetryDelayMilliseconds);
        }
    }

    /// <summary>Takes the lock at path alone, so no other program can use the files until it is disposed; null while one does.</summary>
    public static FilesInUseLock? TryTakeAlone(string path) => TryTakeAlone(path, out _);

    /// <param name="isHeldByAnother">Whether another program having it is why the lock couldn't be had.</param>
    public static FilesInUseLock? TryTakeAlone(string path, out bool isHeldByAnother) => TryOpen(path, FileAccess.ReadWrite, FileShare.None, out isHeldByAnother);

    public void Dispose() => _file.Dispose();

    private static FilesInUseLock? TryOpen(string path, FileAccess access, FileShare share, out bool isHeldByAnother)
    {
        isHeldByAnother = false;
        try
        {
            if (Path.GetDirectoryName(path) is { Length: > 0 } directory)
            {
                Directory.CreateDirectory(directory);
            }

            return new FilesInUseLock(new FileStream(path, FileMode.OpenOrCreate, access, share));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            isHeldByAnother = (exception.HResult & 0xFFFF) is SharingViolation or LinuxWouldBlock or MacWouldBlock;
            return null;
        }
    }
}
