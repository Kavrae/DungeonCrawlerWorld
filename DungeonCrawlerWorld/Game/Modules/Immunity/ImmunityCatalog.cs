namespace Game.Modules.Immunity;

/// <summary>Every immunity the build's content holds, by session-local id and by Guid.</summary>
/// <remarks>
/// Filled once, the first time it is read, from the content's winning record of every immunity
/// (GameContent.Immunities), and never changed after: an immunity's definition is fixed for the session, and a save's
/// override of one takes effect when the next session loads. A disabled immunity that names a replacement
/// (GameContent.ImmunityRedirects) resolves to it. Ids are assigned in table order and differ between sessions, so
/// nothing saves or orders by one; the Guid is the identity that lasts.
/// </remarks>
public sealed class ImmunityCatalog
{
    /// <summary>The most immunities a session can hold: ids are bytes.</summary>
    public const int Capacity = byte.MaxValue + 1;

    private readonly Lazy<Contents> _contents;

    /// <param name="definitions">Read the first time the catalog is.</param>
    /// <param name="redirects">Each disabled immunity's replacement, read with definitions.</param>
    public ImmunityCatalog(Func<IEnumerable<ImmunityDefinition>> definitions, Func<IReadOnlyDictionary<Guid, Guid>>? redirects = null) =>
        _contents = new(() => Fill(definitions(), redirects?.Invoke() ?? new Dictionary<Guid, Guid>()));

    /// <summary>A catalog of definitions, with no redirects.</summary>
    public ImmunityCatalog(IEnumerable<ImmunityDefinition> definitions)
        : this(() => definitions)
    {
    }

    public int Count => _contents.Value.Definitions.Length;

    public ImmunityDefinition Get(byte immunityId) => _contents.Value.Definitions[immunityId];

    /// <summary>The id of immunityGuid, or of what its redirects lead to.</summary>
    public bool TryGetId(Guid immunityGuid, out byte immunityId)
    {
        var contents = _contents.Value;
        for (var hop = 0; hop <= contents.Redirects.Count; hop++)
        {
            if (contents.IdsByGuid.TryGetValue(immunityGuid, out immunityId))
            {
                return true;
            }

            if (!contents.Redirects.TryGetValue(immunityGuid, out immunityGuid))
            {
                break;
            }
        }

        immunityId = 0;
        return false;
    }

    /// <summary>The definition of immunityGuid, or of what its redirects lead to.</summary>
    public bool TryGet(Guid immunityGuid, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out ImmunityDefinition definition)
    {
        definition = TryGetId(immunityGuid, out var immunityId) ? Get(immunityId) : null;
        return definition is not null;
    }

    /// <summary>The id of immunityGuid; throws if the content holds no such immunity.</summary>
    public byte GetId(Guid immunityGuid) =>
        TryGetId(immunityGuid, out var immunityId) ? immunityId : throw new KeyNotFoundException($"No immunity '{immunityGuid}' in the content's Immunities table.");

    /// <exception cref="InvalidOperationException">More than Capacity definitions, or two sharing a Guid.</exception>
    private static Contents Fill(IEnumerable<ImmunityDefinition> source, IReadOnlyDictionary<Guid, Guid> redirects)
    {
        ImmunityDefinition[] definitions = [.. source];
        if (definitions.Length > Capacity)
        {
            throw new InvalidOperationException($"More than {Capacity} immunity definitions.");
        }

        var idsByGuid = new Dictionary<Guid, byte>(definitions.Length);
        for (var index = 0; index < definitions.Length; index++)
        {
            if (!idsByGuid.TryAdd(definitions[index].Id, (byte)index))
            {
                throw new InvalidOperationException($"Immunities '{definitions[idsByGuid[definitions[index].Id]].Name}' and '{definitions[index].Name}' share the Guid {definitions[index].Id}.");
            }
        }

        return new Contents(definitions, idsByGuid, redirects);
    }

    private sealed record Contents(ImmunityDefinition[] Definitions, Dictionary<Guid, byte> IdsByGuid, IReadOnlyDictionary<Guid, Guid> Redirects);
}
