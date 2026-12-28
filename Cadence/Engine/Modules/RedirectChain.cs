using System.Diagnostics.CodeAnalysis;

namespace Engine.Modules;

/// <summary>The one rule for following redirects from a Guid nothing is registered under to the one it stands for.</summary>
/// <remarks>Redirects chain, and each is followed at most once: a cycle resolves to nothing.</remarks>
public static class RedirectChain
{
    /// <summary>Finds what is registered under id, or under the first registered Guid its redirects lead to.</summary>
    /// <param name="resolvedId">The Guid it was found under, or the last one a cycle or a dead end left.</param>
    public static bool TryFollow<TValue>(Guid id, IReadOnlyDictionary<Guid, Guid> redirects, Dictionary<Guid, TValue> registered, out Guid resolvedId, [MaybeNullWhen(false)] out TValue value)
    {
        resolvedId = id;
        for (var hops = 0; hops <= redirects.Count; hops++)
        {
            if (registered.TryGetValue(resolvedId, out value))
            {
                return true;
            }

            if (!redirects.TryGetValue(resolvedId, out var next))
            {
                return false;
            }

            resolvedId = next;
        }

        value = default;
        return false;
    }
}
