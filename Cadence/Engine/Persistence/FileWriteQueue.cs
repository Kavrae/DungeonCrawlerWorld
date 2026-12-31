using System.Collections.Concurrent;

namespace Engine.Persistence;

/// <summary>Runs file writes on a thread of its own, in the order they were asked for, so the caller never waits on the disk.</summary>
/// <remarks>Disposing it runs everything still waiting. One asked for after that runs at once, on the caller's thread.</remarks>
public sealed class FileWriteQueue : IDisposable
{
    private readonly BlockingCollection<Action> _writes = [];
    private readonly Thread _writer;
    private bool _isDisposed;

    public FileWriteQueue()
    {
        _writer = new Thread(RunQueued) { IsBackground = true, Name = nameof(FileWriteQueue) };
        _writer.Start();
    }

    /// <param name="write">Handles its own failures: nobody is there to catch one.</param>
    public void Enqueue(Action write)
    {
        if (_isDisposed)
        {
            write();
            return;
        }

        _writes.Add(write);
    }

    /// <summary>Waits until every write asked for before this call has run.</summary>
    public void Flush()
    {
        if (_isDisposed)
        {
            return;
        }

        using var written = new ManualResetEventSlim();
        _writes.Add(written.Set);
        written.Wait();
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

    private void RunQueued()
    {
        foreach (var write in _writes.GetConsumingEnumerable())
        {
            write();
        }
    }
}
