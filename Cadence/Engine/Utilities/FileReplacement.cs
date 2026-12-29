using System.Text;

namespace Engine.Utilities;

/// <summary>Writes a temporary file whole, and moves it over the file it replaces.</summary>
/// <remarks>
/// The temporary file is on the disk itself before it is moved (WriteTemporary), so a power cut leaves the old content or the
/// new, never a file whose old content is gone and whose new content was still in memory.
/// Windows refuses to replace a file while any other handle is open on it, and a virus scanner or the search indexer opens one
/// it has just seen written, so the move is tried again for a short while before the refusal is passed on.
/// </remarks>
public static class FileReplacement
{
    private const int Attempts = 10;

    private const int RetryDelayMilliseconds = 50;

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
    public static void Replace(string temporaryPath, string path)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temporaryPath, path, overwrite: true);
                return;
            }
            catch (Exception exception) when (exception is UnauthorizedAccessException or IOException && attempt < Attempts)
            {
                Thread.Sleep(RetryDelayMilliseconds);
            }
        }
    }
}
