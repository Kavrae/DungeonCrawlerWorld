using System.Diagnostics.CodeAnalysis;

namespace Engine.Modules;

/// <summary>Collects content definitions keyed by Guid.</summary>
/// <remarks>
/// A redirect makes a Guid nothing is registered under resolve to another (a disabled record's replacement), so
/// content and code that still name the old Guid get the new definition. Redirects chain; a cycle resolves to nothing.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public class Catalog<T>(Func<T, Guid> idSelector)
{
    private readonly Dictionary<Guid, T> _definitionsById = [];
    private readonly Dictionary<Guid, Guid> _redirects = [];

    /// <summary>How many definitions are registered.</summary>
    public int Count => _definitionsById.Count;

    /// <summary>Changes whenever a definition is registered or removed, for anything that caches what it built from Definitions.</summary>
    public int Version { get; private set; }

    /// <summary>Every registered definition, in registration order.</summary>
    /// <remarks>Re-registering an id replaces its definition in place, keeping its position.</remarks>
    public IEnumerable<T> Definitions => _definitionsById.Values;

    /// <summary>Registers a definition in the catalog.</summary>
    /// <param name="definition">The definition to register.</param>
    public void Register(T definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        _definitionsById[idSelector(definition)] = definition;
        Version++;
    }

    /// <summary>Removes the definition registered under id; false when there is none.</summary>
    /// <remarks>Redirects are left as they are: id and every redirect to it then resolve as if id had never been registered -- to nothing, or onward through a redirect of id's own.</remarks>
    public bool Remove(Guid id)
    {
        var removed = _definitionsById.Remove(id);
        if (removed)
        {
            Version++;
        }

        return removed;
    }

    /// <summary>Makes from resolve to whatever to resolves to, whenever nothing is registered under from.</summary>
    public void AddRedirect(Guid from, Guid to) => _redirects[from] = to;

    /// <summary>The definition registered under id itself, following no redirect.</summary>
    protected bool TryGetRegistered(Guid id, [MaybeNullWhen(false)] out T definition) => _definitionsById.TryGetValue(id, out definition);

    /// <summary>How many redirects there are, so how many hops a chain of them can take before it is a cycle.</summary>
    protected int RedirectCount => _redirects.Count;

    /// <summary>The Guid id redirects to, one hop.</summary>
    protected bool TryGetRedirect(Guid id, out Guid target) => _redirects.TryGetValue(id, out target);

    /// <summary>Whether any Guid redirects to another: with none, every Guid resolves to itself (ResolveId).</summary>
    public bool HasRedirects => _redirects.Count > 0;

    /// <summary>The Guid id stands for: itself while it is registered or has no redirect, else the end of its redirects -- the first registered Guid on the way, or the last one a cycle or a dead end leaves.</summary>
    /// <remarks>Follows redirects alone, so it answers for a Guid a definition source hasn't registered yet (a by-id game's): two Guids that resolve to one are one definition wherever they are named.</remarks>
    public Guid ResolveId(Guid id)
    {
        if (_redirects.Count == 0)
        {
            return id;
        }

        RedirectChain.TryFollow(id, _redirects, _definitionsById, out var resolvedId, out _);
        return resolvedId;
    }

    /// <summary>Tries to get a definition by its ID, following redirects.</summary>
    /// <param name="id">The ID of the definition to retrieve.</param>
    /// <param name="definition">The retrieved definition, or default if not found.</param>
    /// <returns>True if the definition was found; otherwise, false.</returns>
    public virtual bool TryGet(Guid id, [MaybeNullWhen(false)] out T definition) =>
        _definitionsById.TryGetValue(id, out definition) || RedirectChain.TryFollow(id, _redirects, _definitionsById, out _, out definition);

    /// <summary>The definition registered under id (or redirected to from it); throws when there is none.</summary>
    public T Get(Guid id) =>
        TryGet(id, out var definition)
            ? definition
            : throw new InvalidOperationException($"No {typeof(T).Name} is registered as {id}.");
}
