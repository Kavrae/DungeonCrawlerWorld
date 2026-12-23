namespace Engine.ECS.Systems;

/// <summary>Registered with SystemManager.RegisterFrameScoped so ClearFrame runs once, automatically, at the end of every full Update() cycle -- see FrameEventBuffer's own doc comment for why.</summary>
/// <cleanupVersion>1</cleanupVersion>
public interface IFrameScoped
{
    void ClearFrame();
}

/// <summary> A single producer's per-frame batch of T, for one or more other systems to read within the same SystemManager.Update() cycle instead of each instance triggering a synchronous multicast event dispatch</summary>
/// <remarks>
/// The deferred-buffer alternative to per-instance events for
/// anything that fires at high frequency (e.g. a movement system's confirmed moves, striped
/// across a large population). The producer calls Record(item) as each item happens during
/// its own Update; every consumer reads Items (a stable view for the whole cycle) during its
/// own later Update within the same cycle. SystemManager clears every registered
/// IFrameScoped buffer once, after every system has had its turn that cycle (see
/// SystemManager.Update)  so anything written before this cycle's systems ran (not just the
/// producer's own writes) survives to be read by every consumer, regardless of registration
/// order relative to the write.
/// </remarks>
public sealed class FrameEventBuffer<T> : IFrameScoped
{
    private List<T> _items = [];
    private List<T> _lastFrameItems = [];
    private bool _hasBeenRead;

    /// <summary>What the last finished frame recorded, for a reader outside the simulation, which only runs between frames: valid until the next frame ends.</summary>
    public ReadOnlySpan<T> LastFrameItemSpan => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_lastFrameItems);

    /// <summary>Reading marks the buffer read for this cycle -- see Record's own doc comment for why.</summary>
    public IReadOnlyList<T> Items
    {
        get
        {
            _hasBeenRead = true;
            return _items;
        }
    }

    /// <summary>The same items as Items, as a span: the form a system reads every frame, since foreach over Items boxes an enumerator whenever the buffer isn't empty.</summary>
    /// <remarks>Marks the buffer read, as Items does, so nothing is recorded while the span is in use: it is valid until ClearFrame.</remarks>
    public ReadOnlySpan<T> ItemSpan
    {
        get
        {
            _hasBeenRead = true;
            return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_items);
        }
    }

    /// <summary>Records item for this cycle's consumers to read via Items.</summary>
    /// <remarks>
    /// Throws if Items has already been read this cycle -- SystemManager.Update runs every
    /// system strictly sequentially and single-threaded, so a Record call after any read this
    /// cycle unambiguously means whatever it just added will never be seen by a consumer and
    /// will be destroyed by the next ClearFrame, exactly the "silently and permanently lost"
    /// hazard this type's own doc comment warns about. Turns that silent corruption into a loud,
    /// attributable failure at the actual offending call -- a second producer, or a producer/
    /// consumer RunsAfter ordering regression -- instead of a consumer mysteriously never
    /// seeing an event it should have.
    /// </remarks>
    public void Record(T item)
    {
        if (_hasBeenRead)
        {
            throw new InvalidOperationException(
                $"FrameEventBuffer<{typeof(T).Name}>.Record called after Items was already read this frame -- " +
                "this entry would be silently lost. Likely a second producer, or a producer/consumer " +
                "RunsAfter ordering regression. See this type's own doc comment.");
        }

        _items.Add(item);
    }

    /// <summary>Records item for this cycle's consumers, or returns false without recording it when Items has already been read this cycle.</summary>
    /// <remarks>For a producer that can legitimately run at any point in the frame (a spawn from a system, or from Presentation between frames) and has somewhere else to put a late item -- see Record for why a late item is otherwise an error.</remarks>
    public bool TryRecord(T item)
    {
        if (_hasBeenRead)
        {
            return false;
        }

        _items.Add(item);
        return true;
    }

    /// <summary>Clears the buffer for the next frame, keeping this one's items as LastFrameItemSpan.</summary>
    public void ClearFrame()
    {
        (_items, _lastFrameItems) = (_lastFrameItems, _items);
        _items.Clear();
        _items.EnsureCapacity(_lastFrameItems.Capacity);
        _hasBeenRead = false;
    }
}
