using System.Diagnostics.CodeAnalysis;
using System.Collections.Concurrent;

namespace Engine.Content;

/// <summary>An IndexedContentTable asked about by name, whatever its records decode to.</summary>
public interface IIndexedContentTable
{
    string TableName { get; }

    /// <summary>Where record id was read from, a redirect not followed; false for a Guid no layer holds enabled.</summary>
    bool TryGetLocation(Guid id, [MaybeNullWhen(false)] out ContentRecordLocation location);

    /// <summary>In layer: how many records it wins, how many of those are decoded so far, and how many of its lines failed and were left out.</summary>
    ContentTableCounts CountIn(ContentLayer layer);
}

/// <summary>One JSON Lines table across the content's layers, its records decoded one at a time, each the first time it is asked for.</summary>
/// <remarks>
/// A whole-table question is answered from the index and its summaries, never from what happens to have been decoded. A
/// record's references are decoded with it, and the same instance is returned every time after. A record that fails to
/// decode is left out for the lower layer's it replaced, or, with none, for the replacement a lower layer disabled its Guid
/// for. Every member is safe from any thread: a decoded record is read
/// without a lock, and decoding is done under the read's one lock (ContentReadState).
/// </remarks>
/// <param name="index">The table's index, waiting for it if it is still being made; it throws when a record that must load couldn't be indexed.</param>
/// <param name="references">What a record's references resolve through.</param>
public sealed class IndexedContentTable<T, TSummary>(ContentReadState state, string tableName, string fileName, Func<ContentIndex<TSummary>> index, IContentReferences references) : IIndexedContentTable
    where T : class
{
    /// <summary>Each record decoded so far by Guid, or null for one that failed to, so neither is tried again.</summary>
    private readonly ConcurrentDictionary<Guid, T?> _valuesById = new();

    /// <summary>The entry each decoded record came from: the index's, or a lower layer's it fell back to.</summary>
    private readonly ConcurrentDictionary<Guid, ContentIndexEntry<TSummary>> _entriesById = new();
    private IReadOnlyList<TSummary>? _summaries;
    private int _loadedCount;

    public string TableName => tableName;

    /// <summary>How many records are decoded so far.</summary>
    public int LoadedCount => _loadedCount;

    /// <summary>Each disabled record that names a replacement, from its Guid to the replacement's.</summary>
    public IReadOnlyDictionary<Guid, Guid> Redirects => index().Redirects;

    /// <summary>The winning record of every enabled Guid, in the order each first appeared, without decoding any.</summary>
    public IReadOnlyList<ContentIndexEntry<TSummary>> Entries => index().Entries;

    /// <summary>Every enabled record's summary, in Guid order, without decoding any.</summary>
    public IReadOnlyList<TSummary> Summaries => _summaries ??= [.. index().Entries.OrderBy(entry => entry.Id).Select(entry => entry.Summary)];

    /// <summary>Every enabled record, decoded now if it wasn't already, in index order.</summary>
    public IReadOnlyList<T> LoadAll()
    {
        var entries = index().Entries;
        var values = new List<T>(entries.Count);
        foreach (var entry in entries)
        {
            if (TryLoad(entry.Id, out var value))
            {
                values.Add(value);
            }
        }

        return values;
    }

    /// <summary>Whether a layer holds id (or what its redirects lead to) enabled, without decoding it.</summary>
    public bool Has(Guid id) => index().TryResolve(id, out _);

    /// <summary>Whether id (or what its redirects lead to) has been decoded or failed to be; false for a Guid no layer holds.</summary>
    public bool IsDecoded(Guid id) => index().TryResolve(id, out var entry) && _valuesById.ContainsKey(entry.Id);

    /// <summary>The Guid of every record layer wins, in index order, without decoding any.</summary>
    public IReadOnlyList<Guid> RecordIdsIn(ContentLayer layer) =>
        [.. index().Entries.Where(entry => ReferenceEquals(entry.Layer, layer)).Select(entry => entry.Id)];

    /// <summary>The Guid of every record layer wins over a lower layer's record of the same Guid, in index order, without decoding any.</summary>
    public IReadOnlyList<Guid> OverridingRecordIdsIn(ContentLayer layer) =>
        [.. index().Entries.Where(entry => ReferenceEquals(entry.Layer, layer) && entry.Beneath is not null).Select(entry => entry.Id)];

    /// <summary>The record id names -- itself, or what its redirects lead to -- decoded the first time and the same instance after; a record that fails to decode is left out for the lower layer's it replaced; false when no layer holds it enabled or none of those decodes.</summary>
    public bool TryLoad(Guid id, [MaybeNullWhen(false)] out T value)
    {
        HashSet<Guid>? tried = null;
        while (index().TryResolve(id, out var entry))
        {
            if (TryLoadEntry(entry, out value))
            {
                return true;
            }

            if (!TryFollowReplacementBeneath(entry, ref tried, out id))
            {
                break;
            }
        }

        value = null;
        return false;
    }

    /// <summary>TryLoad for a record nothing checked whole before play: one from a save that fails problemsOf is reported and left out for the lower layer's it replaced, that one checked in turn.</summary>
    /// <param name="problemsOf">Every check a record fails; empty when it passes.</param>
    /// <param name="reportFailure">Where each problem of a save's record goes.</param>
    /// <exception cref="InvalidOperationException">A master or mod record fails its checks: those are checked before a game starts, so it can't be left out quietly.</exception>
    public bool TryLoadChecked(Guid id, Func<T, IReadOnlyList<string>> problemsOf, Action<ContentFailure> reportFailure, [MaybeNullWhen(false)] out T value)
    {
        HashSet<Guid>? tried = null;
        while (index().TryResolve(id, out var entry))
        {
            // One lock over the checks and the replacement: the entry in use is read again after the checks, and another
            // thread leaving the same record out in between would have this one blame the record beneath it.
            lock (state.LoadLock)
            {
                for (var found = TryLoadEntry(entry, out value); found && value is not null; found = TryLoadBeneath(entry, out value))
                {
                    if (PassesChecks(entry, problemsOf(value), reportFailure))
                    {
                        return true;
                    }
                }
            }

            if (!TryFollowReplacementBeneath(entry, ref tried, out id))
            {
                break;
            }
        }

        value = null;
        return false;
    }

    /// <summary>What stands for entry's Guid once no layer's record of it loads: the replacement a lower layer disabled it for. False when there is none, or it leads back to a Guid already in tried.</summary>
    private static bool TryFollowReplacementBeneath(ContentIndexEntry<TSummary> entry, ref HashSet<Guid>? tried, out Guid replacement)
    {
        replacement = entry.ReplacementWhenNoneLoads.GetValueOrDefault();
        tried ??= [];
        tried.Add(entry.Id);
        return entry.ReplacementWhenNoneLoads is not null && !tried.Contains(replacement);
    }

    /// <summary>Decodes each of ids that isn't yet, so a later TryLoad finds it at once.</summary>
    public void Prefetch(IEnumerable<Guid> ids)
    {
        foreach (var id in ids)
        {
            TryLoad(id, out _);
        }
    }

    public bool TryGetLocation(Guid id, [MaybeNullWhen(false)] out ContentRecordLocation location)
    {
        if (!index().TryGet(id, out var entry))
        {
            location = null;
            return false;
        }

        var used = UsedEntryOf(entry);
        location = new ContentRecordLocation(used.Layer, used.File, used.Line);
        return true;
    }

    public ContentTableCounts CountIn(ContentLayer layer)
    {
        var entries = index().Entries.Where(entry => ReferenceEquals(UsedEntryOf(entry).Layer, layer)).ToList();
        var leftOut = state.Failures.Count(failure => failure.Layer == layer.Name && failure.File == fileName);
        return new ContentTableCounts(entries.Count, entries.Count(entry => IsLoaded(entry.Id)), leftOut);
    }

    /// <remarks>A record already found not to load is refused without the lock, as a loaded one is given: neither waits for another thread's decode.</remarks>
    private bool TryLoadEntry(ContentIndexEntry<TSummary> entry, [MaybeNullWhen(false)] out T value)
    {
        if (_valuesById.TryGetValue(entry.Id, out value))
        {
            return value is not null;
        }

        lock (state.LoadLock)
        {
            if (_valuesById.TryGetValue(entry.Id, out value))
            {
                return value is not null;
            }

            return TryDecodeDownFrom(entry, out value);
        }
    }

    /// <summary>Leaves out the record loaded for entry so far and loads in its place the lower layer's it replaced; false when there is none that decodes.</summary>
    private bool TryLoadBeneath(ContentIndexEntry<TSummary> entry, [MaybeNullWhen(false)] out T value)
    {
        lock (state.LoadLock)
        {
            if (UsedEntryOf(entry).Beneath is { } beneath)
            {
                return TryDecodeDownFrom(beneath, out value);
            }

            MarkFailed(entry.Id);
            value = null;
            return false;
        }
    }

    /// <summary>Decodes entry, else each lower layer's record it replaced in turn, as a whole-table read does; called under the load lock.</summary>
    private bool TryDecodeDownFrom(ContentIndexEntry<TSummary> entry, [MaybeNullWhen(false)] out T value)
    {
        for (ContentIndexEntry<TSummary>? candidate = entry; candidate is not null; candidate = candidate.Beneath)
        {
            var failures = new List<ContentFailure>();
            var decoded = ContentLayers.Load<T, TSummary>(candidate, state.Types, references, failures);
            state.AddFailures(failures);

            if (decoded is not null)
            {
                MarkLoaded(candidate, decoded);
                value = decoded;
                return true;
            }

            state.ThrowIfStopping();
        }

        MarkFailed(entry.Id);
        value = null;
        return false;
    }

    private bool PassesChecks(ContentIndexEntry<TSummary> entry, IReadOnlyList<string> problems, Action<ContentFailure> reportFailure)
    {
        if (problems.Count == 0)
        {
            return true;
        }

        var used = UsedEntryOf(entry);
        if (used.Layer.Kind is not ContentLayerKind.Save)
        {
            throw new InvalidOperationException($"{tableName} record {entry.Id} fails its checks:{Environment.NewLine}{string.Join(Environment.NewLine, problems)}");
        }

        foreach (var problem in problems)
        {
            reportFailure(new ContentFailure(used.File, used.Line, entry.Id, problem, Layer: used.Layer.Name));
        }

        return false;
    }

    /// <summary>The entry entry's record was decoded from: itself, or a lower layer's it fell back to.</summary>
    private ContentIndexEntry<TSummary> UsedEntryOf(ContentIndexEntry<TSummary> entry) =>
        _entriesById.TryGetValue(entry.Id, out var used) ? used : entry;

    private bool IsLoaded(Guid id) => _valuesById.TryGetValue(id, out var value) && value is not null;

    private void MarkLoaded(ContentIndexEntry<TSummary> entry, T value)
    {
        var wasLoaded = IsLoaded(entry.Id);
        _entriesById[entry.Id] = entry;
        _valuesById[entry.Id] = value;
        if (!wasLoaded)
        {
            Interlocked.Increment(ref _loadedCount);
        }
    }

    private void MarkFailed(Guid id)
    {
        if (IsLoaded(id))
        {
            Interlocked.Decrement(ref _loadedCount);
        }

        _valuesById[id] = null;
    }
}

/// <summary>One table's count in one layer: the records the layer wins, how many are decoded so far, and how many of its lines failed and were left out.</summary>
public readonly record struct ContentTableCounts(int Records, int Loaded, int LeftOut);
