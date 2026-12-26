using Engine.Modules;
using Game.Content;

namespace Game.Modules.Actions;

/// <summary>Collects every ActionDefinition registered during IGameModule.Configure, keyed by Id.</summary>
/// <remarks>An id that isn't registered is offered to each definition source in turn (LoadingCatalog), so a game that loads content by id (Game.Content.ContentCatalogLoader) registers an action the first time anything asks for it.</remarks>
public sealed class ActionCatalog() : LoadingCatalog<ActionDefinition, DefinitionSummary>(static definition => definition.Id, DefinitionSummaries.Of, static summary => summary.Id)
{
    private readonly Dictionary<string, ActionDefinition> _derivedDefinitionsByKey = new(StringComparer.Ordinal);
    private IReadOnlyList<Guid> _coreActionIds = [];
    private IReadOnlyList<DefinitionSummary>? _coreActionIdsBuiltFrom;

    /// <summary>The definition key names: derive applied to the action registered as baseActionId, made the first time it's asked for and the same instance every time after.</summary>
    /// <remarks>
    /// For a definition derived from a registered one that many entities share (a race's override of an action): one
    /// instance per session, as a static field once gave, but made from this session's definitions. A per-entity copy
    /// would allocate for every creature built, and asking again allocates nothing. key must be unique to what derive
    /// makes (e.g. "Goblin.QuickAttack").
    /// </remarks>
    public ActionDefinition GetOrCreateDerived(string key, Guid baseActionId, Func<ActionDefinition, ActionDefinition> derive)
    {
        if (!_derivedDefinitionsByKey.TryGetValue(key, out var definition))
        {
            definition = derive(Get(baseActionId));
            _derivedDefinitionsByKey[key] = definition;
        }

        return definition;
    }

    /// <summary>Every Core action this session can name, by Guid, from Summaries.</summary>
    public IReadOnlyList<Guid> CoreActionIds
    {
        get
        {
            var summaries = Summaries;
            if (!ReferenceEquals(summaries, _coreActionIdsBuiltFrom))
            {
                _coreActionIds = [.. summaries.Where(static summary => summary.IsCore).Select(static summary => summary.Id)];
                _coreActionIdsBuiltFrom = summaries;
            }

            return _coreActionIds;
        }
    }

    /// <summary>Whether actionId is a Core action (CoreActionIds).</summary>
    public bool IsCore(Guid actionId)
    {
        foreach (var coreActionId in CoreActionIds)
        {
            if (coreActionId == actionId)
            {
                return true;
            }
        }

        return false;
    }
}
