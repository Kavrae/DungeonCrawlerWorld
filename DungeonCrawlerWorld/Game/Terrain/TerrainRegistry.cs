using System.Diagnostics.CodeAnalysis;
using Game.World;

namespace Game.Terrain;

/// <summary>Every terrain definition in the session, by runtime id and by Guid.</summary>
/// <remarks>
/// Filled once from the content's Terrain table, while TerrainModule configures (TerrainModule.Configure), before
/// population and before any system reads it. Every terrain is content and no code registers one: the content's
/// layers have already decided each Guid's winning record, so a Guid is registered once, and a definition is fixed
/// for the session. A disabled terrain that names a replacement resolves to it (AddRedirect), so code holding a
/// built-in's Guid lays the replacement. Id 0 is reserved for "no terrain", so a zeroed cell array means an empty map.
/// Ids are given in registration order and differ between sessions, so nothing saves or orders by one.
/// </remarks>
public sealed class TerrainRegistry
{
    /// <summary>The TypeId of a cell with no terrain.</summary>
    public const ushort None = 0;

    private readonly List<TerrainDefinition?> _definitions = [null];
    private readonly Dictionary<Guid, ushort> _idsByGuid = [];
    private readonly Dictionary<Guid, Guid> _redirects = [];

    /// <summary>Each id's link group as an int (see GetLinkGroup); 0 until first asked for.</summary>
    private readonly List<int> _linkGroups = [0];

    private readonly Dictionary<string, int> _linkGroupIdsByName = [];

    /// <summary>Each id's BlocksMovement, flattened out of its definition for the movement hot path.</summary>
    private readonly List<bool> _blocksMovement = [false];

    /// <summary>Each id's PathCost, flattened out of its definition for path searches.</summary>
    private readonly List<float> _pathCosts = [PathCosts.Neutral];

    /// <summary>Registers definition and returns its runtime id.</summary>
    /// <exception cref="InvalidOperationException">Its Guid is registered already: content gives one definition per Guid, so only a test or tool registering twice can.</exception>
    public ushort Register(TerrainDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);

        if (_idsByGuid.ContainsKey(definition.Id))
        {
            throw new InvalidOperationException($"Terrain {definition.Id} ('{definition.Name}') is registered already: a terrain's definition is fixed once registered.");
        }

        if (_definitions.Count > ushort.MaxValue)
        {
            throw new InvalidOperationException($"More than {ushort.MaxValue} terrain definitions registered.");
        }

        var id = (ushort)_definitions.Count;
        _definitions.Add(definition);
        _linkGroups.Add(0);
        _blocksMovement.Add(definition.BlocksMovement);
        _pathCosts.Add(definition.PathCost);
        CheapestPathCost = System.Math.Min(CheapestPathCost, definition.PathCost);
        _idsByGuid.Add(definition.Id, id);
        return id;
    }

    /// <summary>Makes from resolve to to's terrain: from is disabled, naming to as its replacement.</summary>
    public void AddRedirect(Guid from, Guid to) => _redirects[from] = to;

    /// <summary>Whether typeId's definition blocks movement; false for None or an unknown id.</summary>
    public bool BlocksMovement(ushort typeId) => typeId < _blocksMovement.Count && _blocksMovement[typeId];

    /// <summary>What entering a tile of typeId's floor multiplies a path's step by (TerrainDefinition.PathCost); neutral for None or an unknown id.</summary>
    public float PathCost(ushort typeId) => typeId < _pathCosts.Count ? _pathCosts[typeId] : PathCosts.Neutral;

    /// <summary>Whether typeId's floor is one to keep off: its PathCost is above neutral, the content's own mark for ground a path goes around.</summary>
    public bool IsHazardous(ushort typeId) => PathCost(typeId) > PathCosts.Neutral;

    /// <summary>The least PathCost of any registered terrain, and never more than neutral.</summary>
    public float CheapestPathCost { get; private set; } = PathCosts.Neutral;

    /// <summary>typeId's definition, when it has a contact (see TerrainDefinition.HasContact); false for None, an unknown id, or terrain that does nothing to what stands on it.</summary>
    public bool TryGetContact(ushort typeId, [NotNullWhen(true)] out TerrainDefinition? definition)
    {
        if (TryGet(typeId, out var found) && found.HasContact)
        {
            definition = found;
            return true;
        }

        definition = null;
        return false;
    }

    /// <summary>The number of registered definitions, not counting None.</summary>
    public int Count => _definitions.Count - 1;

    public bool TryGet(ushort typeId, out TerrainDefinition definition)
    {
        if (typeId < _definitions.Count && _definitions[typeId] is { } found)
        {
            definition = found;
            return true;
        }

        definition = null!;
        return false;
    }

    /// <summary>The id of terrainId, or of what its redirects lead to.</summary>
    public bool TryGetId(Guid terrainId, out ushort typeId)
    {
        for (var hop = 0; hop <= _redirects.Count; hop++)
        {
            if (_idsByGuid.TryGetValue(terrainId, out typeId))
            {
                return true;
            }

            if (!_redirects.TryGetValue(terrainId, out terrainId))
            {
                break;
            }
        }

        typeId = None;
        return false;
    }

    /// <summary>The id registered under terrainId, following its redirects; throws if nothing is.</summary>
    public ushort GetId(Guid terrainId) =>
        TryGetId(terrainId, out var typeId) ? typeId : throw new KeyNotFoundException($"No terrain registered under {terrainId}.");

    /// <summary>The definition registered under terrainId, following its redirects.</summary>
    public bool TryGet(Guid terrainId, [NotNullWhen(true)] out TerrainDefinition? definition)
    {
        if (TryGetId(terrainId, out var typeId) && TryGet(typeId, out var found))
        {
            definition = found;
            return true;
        }

        definition = null;
        return false;
    }

    /// <summary>
    /// typeId's link group as an int: structures with the same one join each other. Read from the definition (its LinkGroup,
    /// else its SpriteId, else its own Guid), so a door frame joins a stone wall by sharing its group; a definition with
    /// neither joins only itself. Comparing ints keeps the neighbour test free of string lookups.
    /// </summary>
    public int GetLinkGroup(ushort typeId)
    {
        if (typeId >= _linkGroups.Count || typeId == None)
        {
            return 0;
        }

        if (_linkGroups[typeId] != 0)
        {
            return _linkGroups[typeId];
        }

        var definition = _definitions[typeId]!;
        var name = NonEmpty(definition.LinkGroup) ?? (definition.SpriteId is { } spriteId ? $"sprite:{spriteId}" : null) ?? $"terrain:{definition.Id}";
        if (!_linkGroupIdsByName.TryGetValue(name, out var linkGroup))
        {
            linkGroup = _linkGroupIdsByName.Count + 1;
            _linkGroupIdsByName.Add(name, linkGroup);
        }

        return _linkGroups[typeId] = linkGroup;
    }

    /// <summary>text, or null when it is empty: an empty link group or sprite name names nothing.</summary>
    private static string? NonEmpty(string? text) => string.IsNullOrEmpty(text) ? null : text;
}
