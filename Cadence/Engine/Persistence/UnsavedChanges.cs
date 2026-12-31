namespace Engine.Persistence;

/// <summary>The changes made to a small file's named entries that aren't in the file yet, and how saving them went.</summary>
/// <remarks>
/// With a queue, a save returns at once and is made on the queue's thread; every change made before it starts goes in one write. One that
/// fails keeps its changes for the next save, except any changed again since. Without a queue a save is made before it returns.
/// </remarks>
/// <param name="write">Makes the changes to the file; null when it was written, otherwise why it wasn't. Runs on the queue's thread.</param>
/// <param name="report">Told each save's problem, on the thread it was made on.</param>
/// <param name="queue">Null to save on the caller's thread.</param>
public sealed class UnsavedChanges<TValue>(Func<IReadOnlyDictionary<string, TValue>, string?> write, Action<string> report, StringComparer nameComparer, FileWriteQueue? queue)
{
    private readonly Lock _lock = new();
    private Dictionary<string, TValue> _changes = new(nameComparer);
    private bool _isQueued;
    private bool _isWriting;
    private volatile string? _problem;

    /// <summary>Why nothing can be saved this session, so no write is tried; null when it can.</summary>
    public string? WhyNeverSaved { get; set; }

    /// <summary>Why the last save finished wasn't made; null when it was.</summary>
    public string? Problem => _problem;

    /// <summary>Whether a save asked for hasn't finished, so Problem may still change.</summary>
    public bool IsSaving
    {
        get
        {
            lock (_lock)
            {
                return _isQueued || _isWriting;
            }
        }
    }

    public void Set(string name, TValue value)
    {
        lock (_lock)
        {
            _changes[name] = value;
        }
    }

    public void Save()
    {
        if (WhyNeverSaved is { } reason)
        {
            _problem = reason;
            report(reason);
            return;
        }

        lock (_lock)
        {
            if (_isQueued)
            {
                return;
            }

            _isQueued = true;
        }

        if (queue is null)
        {
            WriteNow();
        }
        else
        {
            queue.Enqueue(WriteNow);
        }
    }

    private void WriteNow()
    {
        Dictionary<string, TValue> changes;
        lock (_lock)
        {
            _isQueued = false;
            _isWriting = true;
            changes = _changes;
            _changes = new Dictionary<string, TValue>(nameComparer);
        }

        var problem = write(changes);
        lock (_lock)
        {
            if (problem is not null)
            {
                foreach (var (name, value) in changes)
                {
                    _changes.TryAdd(name, value);
                }
            }

            _problem = problem;
            _isWriting = false;
        }

        if (problem is not null)
        {
            report(problem);
        }
    }
}
