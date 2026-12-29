using System.Diagnostics.CodeAnalysis;

namespace Engine.Modules;

/// <summary>A source of definitions that aren't registered up front, asked when an id isn't in the catalog.</summary>
public interface ICatalogDefinitionSource<T>
{
    /// <summary>Creates and registers the definition for id, if this source knows it.</summary>
    bool TryResolve(Guid id, [MaybeNullWhen(false)] out T definition);
}

/// <summary>A catalog whose definitions may be registered the first time they are asked for, with a summary of every one it can name.</summary>
/// <remarks>
/// <para>
/// An id that isn't registered is offered to each source in the order they were added, so a definition can be loaded or
/// made on demand. What is registered is then whatever happens to have been asked for, so a whole-catalog question reads
/// Summaries, never Definitions.
/// </para>
/// <para>
/// The summaries are a source's -- every definition the content holds, loaded or not -- and those of the definitions
/// registered beside it. A source's summaries are fixed for a session, so they are merged once and again only when a
/// registration changes them (Version).
/// </para>
/// </remarks>
/// <param name="idSelector">A definition's Guid.</param>
/// <param name="summarize">A registered definition's summary.</param>
/// <param name="summaryIdSelector">The Guid of the definition a summary is of.</param>
public class LoadingCatalog<T, TSummary>(Func<T, Guid> idSelector, Func<T, TSummary> summarize, Func<TSummary, Guid> summaryIdSelector) : Catalog<T>(idSelector)
{
    private readonly List<ICatalogDefinitionSource<T>> _definitionSources = [];
    private Func<IReadOnlyList<TSummary>>? _summarySource;
    private IReadOnlyList<TSummary>? _summaries;
    private int _summariesBuiltAtVersion;

    /// <summary>Adds a source asked for any id this catalog doesn't hold, after those added before it.</summary>
    public void AddDefinitionSource(ICatalogDefinitionSource<T> definitionSource) => _definitionSources.Add(definitionSource);

    /// <summary>Makes Summaries read summaries from source -- every definition the content holds, loaded or not -- as well as from what is registered.</summary>
    public void UseSummaries(Func<IReadOnlyList<TSummary>> source)
    {
        _summarySource = source;
        _summaries = null;
    }

    /// <summary>Every definition this session can name, by Guid: the source's summaries, if there is one, and every registered definition beside them.</summary>
    /// <remarks>The same list until a registration adds to it.</remarks>
    public IReadOnlyList<TSummary> Summaries
    {
        get
        {
            if (_summaries is null || _summariesBuiltAtVersion != Version)
            {
                _summaries = BuildSummaries();
                _summariesBuiltAtVersion = Version;
            }

            return _summaries;
        }
    }

    /// <summary>Registers a definition whose summary the summary source already gives, so Summaries stays the list it is.</summary>
    /// <remarks>Register alone has Summaries merged again, which costs every summary each time one record loads.</remarks>
    public void RegisterSummarized(T definition)
    {
        var summariesAreCurrent = _summariesBuiltAtVersion == Version;
        Register(definition);
        if (summariesAreCurrent)
        {
            _summariesBuiltAtVersion = Version;
        }
    }

    /// <summary>The definition registered under id, or that a source makes for it, else the same for each Guid its redirects lead to, in order.</summary>
    public override bool TryGet(Guid id, [MaybeNullWhen(false)] out T definition)
    {
        for (var hops = 0; hops <= RedirectCount; hops++)
        {
            if (TryGetRegistered(id, out definition) || TryResolveFromSources(id, out definition))
            {
                return true;
            }

            if (!TryGetRedirect(id, out id))
            {
                return false;
            }
        }

        definition = default;
        return false;
    }

    private bool TryResolveFromSources(Guid id, [MaybeNullWhen(false)] out T definition)
    {
        foreach (var definitionSource in _definitionSources)
        {
            if (definitionSource.TryResolve(id, out definition))
            {
                return true;
            }
        }

        definition = default;
        return false;
    }

    private IReadOnlyList<TSummary> BuildSummaries()
    {
        if (_summarySource is null)
        {
            return [.. Definitions.Select(summarize).OrderBy(summaryIdSelector)];
        }

        var summaries = _summarySource();
        var named = summaries.Select(summaryIdSelector).ToHashSet();
        var beside = Definitions.Select(summarize).Where(summary => !named.Contains(summaryIdSelector(summary))).ToList();
        return beside.Count == 0 ? summaries : [.. summaries.Concat(beside).OrderBy(summaryIdSelector)];
    }
}
