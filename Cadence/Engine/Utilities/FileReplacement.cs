using System.Text;

namespace Engine.Utilities;

/// <summary>Writes, replaces, renames and reads files so that a power cut or another program's short hold on one loses nothing.</summary>
/// <remarks>
/// A temporary file is on the disk itself before it is moved (WriteTemporary), so a power cut leaves the old content or the
/// new, never a file whose old content is gone and whose new content was still in memory.
/// Windows refuses to replace a file, or rename a folder, while any other handle is open on it or in it, and a virus scanner or the
/// search indexer opens one it has just seen written, so each is tried again for a short while before the refusal is passed on.
/// </remarks>
public static class FileReplacement
{
    /// <summary>Added to the name of a file that can't be read, which SetAside keeps beside the new one.</summary>
    public const string UnreadableFileSuffix = ".bad";

    /// <summary>Ends the name of the file Write writes before it takes the name it is for.</summary>
    public const string TemporaryFileSuffix = ".tmp";

    private const int Attempts = 10;

    private const int RetryDelayMilliseconds = 50;

    /// <summary>Whether exception says a file or folder couldn't be opened, written, moved or deleted.</summary>
    public static bool IsFileProblem(Exception exception) => exception is IOException or UnauthorizedAccessException;

    /// <summary>Puts text, UTF-8 with no byte order mark, in path, replacing what it held only once all of it is on the disk.</summary>
    /// <remarks>The temporary file is this process's own, so two programs writing path at once each write a whole file.</remarks>
    public static void Write(string path, string text)
    {
        var temporaryPath = $"{path}.{Environment.ProcessId}{TemporaryFileSuffix}";
        try
        {
            WriteTemporary(temporaryPath, text);
            Replace(temporaryPath, path);
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            TryDeleteFile(temporaryPath);
            throw;
        }
    }

    /// <summary>Writes text to temporaryPath, UTF-8 with no byte order mark, and flushes it to the disk.</summary>
    public static void WriteTemporary(string temporaryPath, string text) =>
        WriteTemporary(temporaryPath, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(text));

    /// <summary>Writes bytes to temporaryPath and flushes them to the disk.</summary>
    public static void WriteTemporary(string temporaryPath, ReadOnlySpan<byte> bytes)
    {
        using var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.Read);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    /// <summary>Moves temporaryPath over path, replacing it.</summary>
    public static void Replace(string temporaryPath, string path) =>
        Retry(() =>
        {
            File.Move(temporaryPath, path, overwrite: true);
            return true;
        });

    /// <summary>Renames a folder.</summary>
    public static void MoveDirectory(string from, string to) =>
        Retry(() =>
        {
            Directory.Move(from, to);
            return true;
        });

    /// <summary>The text of path.</summary>
    /// <exception cref="FileNotFoundException">There is no such file; DirectoryNotFoundException likewise. Neither is tried again.</exception>
    public static string ReadText(string path) => Retry(() => File.ReadAllText(path));

    /// <summary>Renames a file that can't be read, so the next one written doesn't destroy it, nor this one an earlier one.</summary>
    /// <returns>Its new path.</returns>
    public static string SetAside(string path)
    {
        var keptPath = path + UnreadableFileSuffix;
        for (var number = 2; Path.Exists(keptPath); number++)
        {
            keptPath = $"{path}{UnreadableFileSuffix}-{number}";
        }

        File.Move(path, keptPath);
        return keptPath;
    }

    /// <summary>Has the system put what it holds of path on the disk itself, a read-only file's too.</summary>
    public static void FlushToDisk(string path)
    {
        var attributes = File.GetAttributes(path);
        var isReadOnly = attributes.HasFlag(FileAttributes.ReadOnly);
        if (isReadOnly)
        {
            File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            stream.Flush(flushToDisk: true);
        }
        finally
        {
            if (isReadOnly)
            {
                File.SetAttributes(path, attributes);
            }
        }
    }

    private static T Retry<T>(Func<T> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return action();
            }
            catch (Exception exception) when (IsFileProblem(exception) && exception is not (FileNotFoundException or DirectoryNotFoundException) && attempt < Attempts)
            {
                Thread.Sleep(RetryDelayMilliseconds);
            }
        }
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
        }
    }
}
