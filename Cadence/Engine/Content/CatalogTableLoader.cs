using System.Diagnostics.CodeAnalysis;
using Engine.Modules;

namespace Engine.Content;

/// <summary>Loads one table's records into a catalog as they are needed: a record is decoded, checked and registered the first time its Guid is asked for.</summary>
/// <remarks>
/// The catalog's definition source once Serve is called, so whatever resolves an id through the catalog finds it whether
/// or not it was loaded. A load known to be coming is decoded ahead, from any thread (IndexedContentTable.Prefetch), and
/// only registered on the main thread (Register); a lookup that has to decode on the spot missed the plan, and is counted.
/// </remarks>
/// <param name="table">The table, opened the first time it is asked for.</param>
/// <param name="problemsOf">Every check a record fails; empty when it passes.</param>
/// <param name="reportFailure">Where a save's record that fails its checks is reported.</param>
/// <param name="registerWhatItHolds">Registers what a record holds that has a catalog of its own, before the record is registered.</param>
public sealed class CatalogTableLoader<T, TSummary>(Func<IndexedContentTable<T, TSummary>> table, LoadingCatalog<T, TSummary> catalog, Func<T, IReadOnlyList<string>> problemsOf, Action<ContentFailure> reportFailure, Action<T> registerWhatItHolds) : ICatalogDefinitionSource<T>
    where T : class
{
    private long _missedPlanLoads;

    /// <summary>How many records had to be decoded on the spot, because nothing loaded them ahead.</summary>
    public long MissedPlanLoads => Interlocked.Read(ref _missedPlanLoads);

    /// <summary>Starts serving the catalog: it asks this for every id it doesn't hold, follows the table's redirects, and reads its summaries from the table.</summary>
    public void Serve()
    {
        catalog.AddDefinitionSource(this);
        catalog.UseSummaries(() => table().Summaries);
        foreach (var (from, to) in table().Redirects)
        {
            catalog.AddRedirect(from, to);
        }
    }

    /// <summary>Registers each of ids not yet in the catalog, decoding any that aren't yet. Main thread only.</summary>
    public void Register(IEnumerable<Guid> ids)
    {
        foreach (var id in ids)
        {
            catalog.TryGet(id, out _);
        }
    }

    public bool TryResolve(Guid id, [MaybeNullWhen(false)] out T definition)
    {
        var records = table();
        if (!records.IsDecoded(id) && records.Has(id))
        {
            Interlocked.Increment(ref _missedPlanLoads);
        }

        if (!records.TryLoadChecked(id, problemsOf, reportFailure, out definition))
        {
            return false;
        }

        registerWhatItHolds(definition);
        catalog.RegisterSummarized(definition);
        return true;
    }
}
