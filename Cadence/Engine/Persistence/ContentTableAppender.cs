using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Engine.Content;
using Engine.Json;
using Engine.Utilities;

namespace Engine.Persistence;

/// <summary>Appends lines to content table files on a thread of its own, in the order they were asked for, so the caller never waits on the disk.</summary>
/// <remarks>
/// A line is queued the moment it is appended; the writer opens the file, writes, and closes it, so whatever is on disk
/// is whole up to the last line written. A file that doesn't exist yet gets its header first, and one whose last line was
/// cut short (a crash mid-write) gets a line break before the next line, so the broken line stays a line of its own that
/// the reader ignores; one whose header was cut short is given its header again, every line after it kept. Flush waits for
/// everything queued so far; Dispose flushes and stops the writer. A write that fails (another program has the file open)
/// is tried again for a short while, then reported on the error output and kept, with everything asked of the same file
/// after it, to be tried again before the next write, at each Flush and at Dispose; other files' writes still go ahead.
/// </remarks>
public sealed class ContentTableAppender : IDisposable
{
    private static readonly UTF8Encoding Utf8WithoutMark = new(encoderShouldEmitUTF8Identifier: false);

    private const int Attempts = 10;

    private const int RetryDelayMilliseconds = 50;

    private readonly BlockingCollection<(string? Path, Action Write)> _writes = [];

    /// <summary>The writes that failed, by file, in the order they were asked for; the writer thread's alone.</summary>
    private readonly Dictionary<string, Queue<Action>> _failedWritesByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Thread _writer;
    private bool _isDisposed;

    /// <summary>The files a line asked for never got into, however often it was tried; known once disposed, empty until then.</summary>
    public IReadOnlyList<string> UnwrittenPaths { get; private set; } = [];

    public ContentTableAppender()
    {
        _writer = new Thread(WriteQueued) { IsBackground = true, Name = nameof(ContentTableAppender) };
        _writer.Start();
    }

    /// <summary>Queues line for the end of path, after header when the file doesn't exist yet.</summary>
    public void Append(string path, string header, string line) => Enqueue(path, () => AppendNow(path, header, line));

    /// <summary>Queues taking every record line holding id out of path, keeping the header and every other line as written.</summary>
    /// <remarks>The file is rewritten, so the lines after them move: never for a file a content layer is read from while a session runs, whose index holds where each line is.</remarks>
    public void RemoveRecords(string path, Guid id) => Enqueue(path, () => RemoveLinesNow(path, id));

    /// <summary>Waits until everything queued before this call is on disk, or has failed once more.</summary>
    public void Flush()
    {
        if (_isDisposed)
        {
            return;
        }

        using var written = new ManualResetEventSlim();
        Enqueue(null, written.Set);
        written.Wait();
    }

    /// <summary>Queues action to run on the writer's thread, once everything queued before it is on disk and before anything after it, so it reads files nothing is writing.</summary>
    /// <returns>What action returns; faulted, action not run, when a write before it failed, and with whatever action throws.</returns>
    public Task<T> RunWhenWritten<T>(Func<T> action)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        Enqueue(null, () =>
        {
            if (_failedWritesByPath.Count > 0)
            {
                completion.SetException(new IOException($"{string.Join(", ", _failedWritesByPath.Keys)} couldn't be written."));
                return;
            }

            try
            {
                completion.SetResult(action());
            }
            catch (Exception exception)
            {
                completion.SetException(exception);
            }
        });
        return completion.Task;
    }

    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _writes.CompleteAdding();
        _writer.Join();
        _writes.Dispose();
    }

    /// <param name="path">The file write is for; null for one that marks a place in the queue.</param>
    private void Enqueue(string? path, Action write)
    {
        ObjectDisposedException.ThrowIf(_isDisposed, this);
        _writes.Add((path, write));
    }

    private void WriteQueued()
    {
        foreach (var (path, write) in _writes.GetConsumingEnumerable())
        {
            if (path is null)
            {
                RetryFailedWrites();
                write();
                continue;
            }

            if (_failedWritesByPath.TryGetValue(path, out var failedWrites))
            {
                failedWrites.Enqueue(write);
                RetryFailedWritesOf(path, failedWrites);
            }
            else if (!TryWrite(write))
            {
                _failedWritesByPath[path] = new Queue<Action>([write]);
            }
        }

        RetryFailedWrites();
        UnwrittenPaths = [.. _failedWritesByPath.Keys];
    }

    private void RetryFailedWrites()
    {
        foreach (var (path, failedWrites) in _failedWritesByPath.ToList())
        {
            RetryFailedWritesOf(path, failedWrites);
        }
    }

    /// <summary>Tries path's failed writes in order, stopping at the first that fails again.</summary>
    private void RetryFailedWritesOf(string path, Queue<Action> failedWrites)
    {
        while (failedWrites.TryPeek(out var write))
        {
            if (!TryWrite(write))
            {
                return;
            }

            failedWrites.Dequeue();
        }

        _failedWritesByPath.Remove(path);
    }

    private static bool TryWrite(Action write)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                write();
                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt == Attempts)
                {
                    Console.Error.WriteLine($"[Save] A content write failed: {exception.Message}");
                    return false;
                }

                Thread.Sleep(RetryDelayMilliseconds);
            }
        }
    }

    private static void AppendNow(string path, string header, string line)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        RestoreBrokenHeader(path, header);
        using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        var text = new StringBuilder();
        if (stream.Length == 0)
        {
            text.Append(header).Append('\n');
        }
        else
        {
            stream.Seek(-1, SeekOrigin.End);
            if (stream.ReadByte() != '\n')
            {
                text.Append('\n');
            }
        }

        text.Append(line).Append('\n');
        stream.Seek(0, SeekOrigin.End);
        stream.Write(Utf8WithoutMark.GetBytes(text.ToString()));
    }

    /// <summary>Puts header in place of path's first line when that line isn't JSON -- the first write was cut short --, keeping every line after it.</summary>
    private static void RestoreBrokenHeader(string path, string header)
    {
        if (!File.Exists(path) || StartsWithJsonLine(path))
        {
            return;
        }

        var bytes = File.ReadAllBytes(path);
        var lines = JsonLines.Split(bytes).ToList();
        if (lines.Count > 0 && JsonLines.TryParse(bytes, lines[0], out var document, out _))
        {
            document.Dispose();
            return;
        }

        using var restored = new MemoryStream(bytes.Length + header.Length);
        restored.Write(Utf8WithoutMark.GetBytes(header));
        restored.WriteByte((byte)'\n');
        foreach (var line in lines.Skip(1))
        {
            restored.Write(bytes, line.Offset, line.Length);
            restored.WriteByte((byte)'\n');
        }

        var replacement = path + ".tmp";
        FileReplacement.WriteTemporary(replacement, restored.ToArray());
        FileReplacement.Replace(replacement, path);
    }

    private static bool StartsWithJsonLine(string path)
    {
        var firstLine = File.ReadLines(path, Encoding.UTF8).FirstOrDefault();
        if (firstLine is null)
        {
            return true;
        }

        try
        {
            using var document = JsonDocument.Parse(firstLine);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static void RemoveLinesNow(string path, Guid id)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var lines = File.ReadAllText(path, Encoding.UTF8).Split('\n');
        var kept = new StringBuilder();
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index].TrimEnd('\r');
            if (index == lines.Length - 1 && line.Length == 0)
            {
                break;
            }

            if (index > 0 && ContentTable.TryReadId(line, out var lineId) && lineId == id)
            {
                continue;
            }

            kept.Append(line).Append('\n');
        }

        var replacement = path + ".tmp";
        FileReplacement.WriteTemporary(replacement, kept.ToString());
        FileReplacement.Replace(replacement, path);
    }
}
