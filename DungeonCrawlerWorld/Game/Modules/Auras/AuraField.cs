using System.Runtime.InteropServices;
using Engine.Diagnostics;
using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Floors;
using Game.Modules.Auras.Components;
using Game.Terrain;
using Game.World;

namespace Game.Modules.Auras;

/// <summary>Where every aura reaches: each cell's strongest power per aura, over every source.</summary>
/// <remarks>
/// <para>
/// The one structure that holds aura reach. Gameplay (AuraSystem) reads a cell's power for an
/// aura from it, and the map's glow (AuraView, blended in Presentation) is derived from the same values, so what is drawn
/// is what applies by construction.
/// </para>
/// <para>
/// <b>Strongest wins</b> (IMPLEMENTATION-NOTES "Aura scaling"): a cell holds the strongest single source's value there,
/// never a sum. Adding a source raises the cells it reaches. Removing or moving one clears each cell it was holding and
/// raises it again from the sources still reaching it: the entity sources (AuraSourceIndex) and the terrain around it,
/// read from the map. Field sources change rarely (terrain, stationary entities), so a removal pays that recompute.
/// </para>
/// <para>
/// <b>Walls stop every aura</b> (IMPLEMENTATION-NOTES "Field of view and darkness"): a source reaches only the tiles of its
/// reach it can see, by the sight rule (AuraGrid sweeps it; a single cell is asked with LineOfSight.IsVisible, which
/// always agrees). A wall written or removed raises again every source within reach of it (OnStructureChanged), and a
/// neighborhood that loads, the reach across its edges (OnNeighborhoodPopulated), so a source's reach is always swept over
/// the walls as they are.
/// </para>
/// <para>
/// Terrain auras are the field's own: terrain cells are not entities, so it scans the loaded terrain
/// once (EnsureBuilt, on first use -- startup population loads its neighborhoods without announcing
/// them, and hands over the cells its plans listed instead: EnsureBuiltFrom) and then follows TerrainChangedEvent and TerrainLoadedEvent. A neighborhood that unloads is recomputed once it
/// is gone (NeighborhoodUnloadedEvent): it and the band its sources reached are cleared and raised again from every
/// source still there. Entity sources are added and removed by AuraSystem, which knows where each one is.
/// </para>
/// </remarks>
public sealed class AuraField
{
    private readonly IMapQuery _map;
    private readonly ISightBlockers _walls;
    private readonly TerrainRegistry _terrain;
    private readonly AuraCatalog _auras;
    private readonly AuraGrid _auraGrid;
    private readonly HashSet<byte> _auraIdsEverInField = [];
    private readonly List<byte> _auraIdsInField = [];
    private readonly AuraSourceIndex _entitySources;

    /// <summary>For each aura id, the one terrain type radiating it (RadiatingTerrainTypeOf); null until first asked.</summary>
    private ushort[]? _radiatingTerrainTypeByAuraId;

    /// <summary>How many terrain types were registered when _radiatingTerrainTypeByAuraId was built: a type registered since rebuilds it.</summary>
    private int _radiatingTerrainTypesBuiltForCount;

    /// <summary>Each terrain type's auras, by type id, and the largest reach any terrain gives each aura; rebuilt when a terrain type is registered.</summary>
    private AuraSourceComponent[]?[] _terrainAurasByTypeId = [];
    private readonly int[] _maximumTerrainSizeByAuraId = new int[byte.MaxValue + 1];
    private int _terrainAurasBuiltForCount = -1;

    private readonly List<Vector3Int> _heldCellsScratch = [];
    private readonly List<(Vector3Int Position, ushort Power, byte Size)> _remainingSourcesScratch = [];

    private const ushort NoTerrainType = 0;
    private const ushort SeveralTerrainTypes = ushort.MaxValue;
    private bool _terrainScanned;

    /// <summary>Whether terrain changed, loaded or unloaded before the field was built: lists planned earlier may not match the map.</summary>
    private bool _terrainAnnouncedBeforeBuild;

    /// <param name="walls">What stops every aura: a source reaches only the tiles of its reach it can see.</param>
    public AuraField(IMapQuery map, ISightBlockers walls, TerrainRegistry terrain, AuraCatalog auras, EventBus eventBus)
    {
        _map = map;
        _walls = walls;
        _terrain = terrain;
        _auras = auras;
        _auraGrid = new AuraGrid(map, walls);
        _entitySources = new AuraSourceIndex(map.Bounds.Depth, walls);

        eventBus.Subscribe<TerrainChangedEvent>(OnTerrainChanged);
        eventBus.Subscribe<TerrainLoadedEvent>(OnTerrainLoaded);
        eventBus.Subscribe<NeighborhoodUnloadedEvent>(OnNeighborhoodUnloaded);
        eventBus.Subscribe<NeighborhoodPopulatedEvent>(OnNeighborhoodPopulated);
        eventBus.Subscribe<StructureChangedEvent>(OnStructureChanged);
    }

    /// <summary>A wall was written or removed at this position, and every source within this reach of it was raised again: an entity there may be reached now that wasn't.</summary>
    public event Action<Vector3Int, int>? ReachChangedAroundWall;

    /// <summary>A source of this aura was added at, or removed from, this position, with this reach: what reads the field near it may want to know (the light).</summary>
    public event Action<byte, Vector3Int, int>? SourceReachChanged;

    /// <summary>Bumped every time a source is added or removed, or a wall changes, so a cached rendering of the glow can tell whether anything changed since it was made.</summary>
    public int Version { get; private set; }

    /// <summary>How many tiles from itself a source reaches: its size.</summary>
    public static int ReachOf(AuraSourceComponent source) => source.Size;

    /// <summary>Every aura the field has held a source of -- the only auras that can reach anything. What each does and the colour it glows are read from the catalog by id, never kept here.</summary>
    public ReadOnlySpan<byte> AuraIdsInField => CollectionsMarshal.AsSpan(_auraIdsInField);

    /// <summary>A terrain cell at this position started radiating this source while the field was built.</summary>
    public event Action<Vector3Int, AuraSourceComponent>? TerrainAuraAdded;

    /// <summary>A terrain cell at this position stopped radiating this source while the field was built.</summary>
    public event Action<Vector3Int, AuraSourceComponent>? TerrainAuraRemoved;

    /// <summary>Scans the loaded terrain for auras unless the field is already built.</summary>
    public void EnsureBuilt() => Build(plannedAuraCells: null);

    /// <summary>EnsureBuilt from the lists made when every loaded neighborhood was planned (TestMapBuilder.Populate), without reading the map for them.</summary>
    /// <remarks>Terrain announced as changed, loaded or unloaded since the field was made may be missing from the lists, so the map is scanned after all.</remarks>
    public void EnsureBuiltFrom(IReadOnlyList<IReadOnlyList<TerrainAuraCell>> plannedAuraCells) =>
        Build(_terrainAnnouncedBeforeBuild ? null : plannedAuraCells);

    private void Build(IReadOnlyList<IReadOnlyList<TerrainAuraCell>>? plannedAuraCells)
    {
        if (_terrainScanned)
        {
            return;
        }

        _terrainScanned = true;

        using (EngineHooks.DiagnosticScope("Aura Field Build"))
        {
            if (plannedAuraCells is null)
            {
                TerrainAuraSources.ForEach(_map, _terrain, _auras, AddLoadedTerrainSource);
                return;
            }

            foreach (var auraCells in plannedAuraCells)
            {
                AddLoadedTerrainSources(auraCells);
            }
        }
    }

    /// <summary>PlaceEntitySources was asked for: AuraSystem, which knows where each source stands, puts them in.</summary>
    public event Action? EntitySourcePlacementRequested;

    /// <summary>Builds the field and puts in every source on an entity that can't move, where it stands now: for a build that is never simulated.</summary>
    /// <remarks>
    /// A simulated session never needs it: a spawned entity's sources go in on its spawn's move, which AuraSystem reads on the
    /// next frame. The Workshop's previews run no frame, so without this no torch lit them. A source already in stays as it is.
    /// </remarks>
    public void PlaceEntitySources()
    {
        EnsureBuilt();
        EntitySourcePlacementRequested?.Invoke();
    }

    /// <summary>Chunks of per-cell values in use, across every aura.</summary>
    public int TotalsChunkCount => _auraGrid.TotalsChunkCount;

    /// <summary>Bytes the per-cell values hold, in use or kept for reuse.</summary>
    public long TotalsAllocatedBytes => _auraGrid.TotalsAllocatedBytes;

    /// <summary>Whether any aura reaches position at all -- an array read, for ruling a cell out before asking about each aura.</summary>
    public bool AnyAuraReaches(Vector3Int position) => _auraGrid.IsCovered(position);

    /// <summary>The aura's power at position: the strongest source's value there, by its falloff.</summary>
    public int GetTotalPowerAt(Vector3Int position, byte auraId) => _auraGrid.GetTotalPowerAt(position, auraId);

    /// <summary>Adds one source's reach around sourcePosition: every cell it reaches is raised to its value there.</summary>
    /// <remarks>A source added here is known only by its cells: a wall changing near it raises only the sources the field can find again, an entity's (AddEntitySource) and terrain, so gameplay adds through those.</remarks>
    public void AddSource(Vector3Int sourcePosition, AuraSourceComponent source) => AddSource(sourcePosition, source, raisedSize: source.Size);

    private void AddSource(Vector3Int sourcePosition, AuraSourceComponent source, byte raisedSize)
    {
        if (_auraIdsEverInField.Add(source.AuraId))
        {
            _auraIdsInField.Add(source.AuraId);
        }

        _auraGrid.RaiseSource(sourcePosition, source.Power, raisedSize, FalloffOf(source.AuraId), source.AuraId);
        Version++;
        SourceReachChanged?.Invoke(source.AuraId, sourcePosition, source.Size);
    }

    /// <summary>Adds one of many terrain sources loaded together, raising only its own cell when the terrain around it covers the rest of its reach.</summary>
    /// <remarks>
    /// Any line of sight out of the source goes through one of the eight tiles around it, which sees everything further
    /// along that line from nearer. So where all eight radiate the aura with at least its power and size, the source holds
    /// no cell but its own, and its sweep is skipped. The four cardinal tiles are not enough: from size 11 a tile can be
    /// seen through a diagonal one alone. True only once those eight are raised too, so only a load that raises every
    /// terrain source uses it (Build, OnTerrainLoaded).
    /// </remarks>
    private void AddLoadedTerrainSource(Vector3Int sourcePosition, AuraSourceComponent source) =>
        AddSource(sourcePosition, source, IsSurroundedByAtLeastAsStrongTerrain(sourcePosition, source) ? (byte)0 : source.Size);

    private bool IsSurroundedByAtLeastAsStrongTerrain(Vector3Int sourcePosition, AuraSourceComponent source)
    {
        for (var y = sourcePosition.Y - 1; y <= sourcePosition.Y + 1; y++)
        {
            for (var x = sourcePosition.X - 1; x <= sourcePosition.X + 1; x++)
            {
                if ((x != sourcePosition.X || y != sourcePosition.Y) && !TerrainRadiatesAtLeast(new Vector3Int(x, y, sourcePosition.Z), source))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private bool TerrainRadiatesAtLeast(Vector3Int position, AuraSourceComponent source)
    {
        foreach (var aura in TerrainAurasOf(_map.GetTerrainAt(position).TypeId))
        {
            if (aura.AuraId == source.AuraId && aura.Power >= source.Power && aura.Size >= source.Size)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes one source's reach from around sourcePosition, which must be where it was added: each cell it was holding is raised again from the sources still reaching it.</summary>
    /// <remarks>An entity source is taken out of AuraSourceIndex first (RemoveEntitySource), so it is not one of the sources still reaching.</remarks>
    public void RemoveSource(Vector3Int sourcePosition, AuraSourceComponent source)
    {
        var auraId = source.AuraId;
        var falloff = FalloffOf(auraId);
        _heldCellsScratch.Clear();
        _auraGrid.CollectHeldCells(sourcePosition, source.Power, source.Size, falloff, auraId, _heldCellsScratch);
        foreach (var cell in _heldCellsScratch)
        {
            _auraGrid.ClearCell(cell, auraId);
        }

        if (_heldCellsScratch.Count > 0)
        {
            var reach = source.Size;
            CollectRemainingSources(auraId, sourcePosition.X - reach, sourcePosition.Y - reach, sourcePosition.X + reach + 1, sourcePosition.Y + reach + 1, sourcePosition.Z);
            foreach (var (position, power, size) in _remainingSourcesScratch)
            {
                _auraGrid.RaiseCells(position, power, size, falloff, auraId, _heldCellsScratch);
            }
        }

        Version++;
        SourceReachChanged?.Invoke(auraId, sourcePosition, source.Size);
    }

    /// <summary>The aura's falloff: its definition's, fixed for the session like the rest of it.</summary>
    private AuraFalloff FalloffOf(byte auraId) => _auras.Get(auraId).Falloff;

    /// <summary>Moves one source's reach from previousPosition, where it was added, to currentPosition.</summary>
    /// <remarks>Taken out and put in again whole, whatever its falloff: a tile in both reaches may be seen from one place and not the other.</remarks>
    public void MoveSource(Vector3Int previousPosition, Vector3Int currentPosition, AuraSourceComponent source)
    {
        RemoveSource(previousPosition, source);
        AddSource(currentPosition, source);
    }

    /// <summary>The largest size any entity source of auraId in the field has, or 0 when it has none.</summary>
    public int MaximumEntitySourceSizeOf(byte auraId) => _entitySources.MaximumSizeOf(auraId);

    /// <summary>Adds to sources every entity source of auraId in the field standing in the rectangle, on every layer.</summary>
    public void CollectEntitySourcesIn(byte auraId, int minX, int minY, int maxXExclusive, int maxYExclusive, List<(Vector3Int Position, ushort Power, byte Size)> sources) =>
        _entitySources.CollectIn(auraId, minX, minY, maxXExclusive, maxYExclusive, sources);

    /// <summary>Adds an entity's source around sourcePosition, credited to attribution: the entity, or for an anchor whoever placed it.</summary>
    public void AddEntitySource(int entityId, Vector3Int sourcePosition, AuraSourceComponent source, ActionSource attribution)
    {
        _entitySources.Add(entityId, sourcePosition, source, attribution);
        AddSource(sourcePosition, source);
    }

    /// <summary>Removes an entity's source from around sourcePosition, where it was added.</summary>
    public void RemoveEntitySource(int entityId, Vector3Int sourcePosition, AuraSourceComponent source)
    {
        _entitySources.Remove(entityId, sourcePosition, source);
        RemoveSource(sourcePosition, source);
    }

    /// <summary>Moves an entity's source from previousPosition, where it was added, to currentPosition, keeping whom it is credited to.</summary>
    /// <remarks>The index moves it first, so the cells it held where it was are raised again from it where it is now as well as from every other source.</remarks>
    public void MoveEntitySource(int entityId, Vector3Int previousPosition, Vector3Int currentPosition, AuraSourceComponent source)
    {
        _entitySources.Move(entityId, previousPosition, currentPosition, source);
        MoveSource(previousPosition, currentPosition, source);
    }

    /// <summary>The aura's power reaching entityId at position -- the strongest source there other than the ones the entity carries -- for whether it is exposed and how strongly.</summary>
    /// <remarks>A source never affects the entity carrying it. An aura it set down on a tile does reach it: one that shouldn't grants it an immunity first.</remarks>
    public int PowerReaching(Vector3Int position, byte auraId, int entityId)
    {
        var total = GetTotalPowerAt(position, auraId);
        if (total <= 0 || !_entitySources.HasEntitySources(auraId))
        {
            return Math.Max(0, total);
        }

        var hasOther = _entitySources.TryFindStrongest(auraId, position, entityId, FalloffOf(auraId), out _, out var strongestValue, out var ownValue);
        return ownValue < total ? total : Math.Max(hasOther ? strongestValue : 0, TerrainValueAt(position, auraId));
    }

    /// <summary>Whom the aura's effect reaching entityId at position is credited to: the strongest single contributor.</summary>
    /// <remarks>
    /// Credit only: the effect still has no source entity. The contributors are each entity source
    /// other than the ones the entity carries, credited to its entity or an anchor's placer (the placer included), and the
    /// terrain. An entity source wins a tie with the terrain, and ties between entity sources go to the lowest key. The
    /// terrain is credited to its terrain type, or to the aura itself when several terrain types radiate it, or when
    /// nothing contributes.
    /// </remarks>
    public ActionSource Attribute(Vector3Int position, byte auraId, int entityId)
    {
        PowerReaching(position, auraId, entityId, out var credit);
        return credit;
    }

    /// <summary>PowerReaching and Attribute from one look at the sources: the power reaching entityId, and whom it is credited to.</summary>
    /// <remarks>
    /// The cell holds the strongest value over every source. When it is the entity's own that holds it, the strongest of
    /// the others is the strongest other entity source or the terrain's value there, read from the map -- the only
    /// case that reads terrain, since anywhere else the cell's value already says.
    /// </remarks>
    public int PowerReaching(Vector3Int position, byte auraId, int entityId, out ActionSource credit)
    {
        var total = GetTotalPowerAt(position, auraId);
        if (total <= 0)
        {
            credit = ActionSource.FromAura(auraId);
            return 0;
        }

        if (!_entitySources.HasEntitySources(auraId))
        {
            credit = TerrainCreditOf(auraId);
            return total;
        }

        var hasOther = _entitySources.TryFindStrongest(auraId, position, entityId, FalloffOf(auraId), out var strongest, out var strongestValue, out var ownValue);
        if (ownValue < total)
        {
            credit = hasOther && strongestValue >= total ? strongest : TerrainCreditOf(auraId);
            return total;
        }

        var terrainValue = TerrainValueAt(position, auraId);
        credit = hasOther && strongestValue >= terrainValue ? strongest : terrainValue > 0 ? TerrainCreditOf(auraId) : ActionSource.FromAura(auraId);
        return Math.Max(hasOther ? strongestValue : 0, terrainValue);
    }

    /// <summary>The terrain's credit for an aura: its one radiating terrain type, or the aura itself when several or none radiate it.</summary>
    private ActionSource TerrainCreditOf(byte auraId) =>
        RadiatingTerrainTypeOf(auraId) is var terrainTypeId && terrainTypeId != NoTerrainType && terrainTypeId != SeveralTerrainTypes
            ? ActionSource.FromTerrain(terrainTypeId)
            : ActionSource.FromAura(auraId);

    /// <summary>The one terrain type radiating auraId, NoTerrainType for none, SeveralTerrainTypes for more than one.</summary>
    private ushort RadiatingTerrainTypeOf(byte auraId)
    {
        if (_radiatingTerrainTypeByAuraId is not { } byAuraId || _radiatingTerrainTypesBuiltForCount != _terrain.Count)
        {
            byAuraId = new ushort[byte.MaxValue + 1];
            for (var typeId = 1; typeId <= _terrain.Count; typeId++)
            {
                foreach (var aura in TerrainAuraSources.AurasOf(_terrain, _auras, (ushort)typeId))
                {
                    byAuraId[aura.AuraId] = byAuraId[aura.AuraId] == NoTerrainType ? (ushort)typeId : SeveralTerrainTypes;
                }
            }

            _radiatingTerrainTypeByAuraId = byAuraId;
            _radiatingTerrainTypesBuiltForCount = _terrain.Count;
        }

        return byAuraId[auraId];
    }

    /// <summary>The strongest value any terrain gives the aura at position, read from the map around it.</summary>
    private int TerrainValueAt(Vector3Int position, byte auraId)
    {
        var reach = MaximumTerrainSizeOf(auraId);
        if (reach == 0)
        {
            return 0;
        }

        _remainingSourcesScratch.Clear();
        CollectTerrainSources(auraId, position.X - reach, position.Y - reach, position.X + reach + 1, position.Y + reach + 1, position.Z);
        var falloff = FalloffOf(auraId);
        var strongest = 0;
        foreach (var (sourcePosition, power, size) in _remainingSourcesScratch)
        {
            var distance = GridDistance.ManhattanDistance(sourcePosition, position);
            if (distance <= size && falloff.ValueAt(power, size, distance) is var value && value > strongest && LineOfSight.IsVisible(sourcePosition, position, _walls))
            {
                strongest = value;
            }
        }

        return strongest;
    }

    /// <summary>Fills _remainingSourcesScratch with every field source of auraId that may reach a cell of the rectangle on layer: entity sources from the index, terrain from the map.</summary>
    private void CollectRemainingSources(byte auraId, int minX, int minY, int maxXExclusive, int maxYExclusive, int layer)
    {
        _remainingSourcesScratch.Clear();
        var entityReach = _entitySources.MaximumSizeOf(auraId);
        if (entityReach > 0)
        {
            _entitySources.CollectIn(auraId, minX - entityReach, minY - entityReach, maxXExclusive + entityReach, maxYExclusive + entityReach, _remainingSourcesScratch);
        }

        var terrainReach = MaximumTerrainSizeOf(auraId);
        if (terrainReach > 0)
        {
            CollectTerrainSources(auraId, minX - terrainReach, minY - terrainReach, maxXExclusive + terrainReach, maxYExclusive + terrainReach, layer);
        }
    }

    /// <summary>Adds to _remainingSourcesScratch every loaded terrain cell radiating auraId in the rectangle, on layer, or on every layer for a negative one.</summary>
    private void CollectTerrainSources(byte auraId, int minX, int minY, int maxXExclusive, int maxYExclusive, int layer)
    {
        var terrainAuras = TerrainAurasByTypeId();
        var bounds = _map.Bounds;
        var firstLayer = layer < 0 ? 0 : layer;
        var lastLayer = layer < 0 ? bounds.Depth - 1 : layer;
        minX = Math.Max(minX, bounds.MinX);
        minY = Math.Max(minY, bounds.MinY);
        maxXExclusive = Math.Min(maxXExclusive, bounds.MaxX);
        maxYExclusive = Math.Min(maxYExclusive, bounds.MaxY);

        for (var z = firstLayer; z <= lastLayer; z++)
        {
            if (Map.TerrainLayerFor(z) is null)
            {
                continue;
            }

            for (var y = minY; y < maxYExclusive; y++)
            {
                for (var x = minX; x < maxXExclusive; x++)
                {
                    var position = new Vector3Int(x, y, z);
                    if (!_map.IsOnMap(position))
                    {
                        x = Math.Min(maxXExclusive, Neighborhoods.OriginOf(Neighborhoods.CellOf(x) + 1)) - 1;
                        continue;
                    }

                    var typeId = _map.GetTerrainAt(position).TypeId;
                    if (typeId < terrainAuras.Length && terrainAuras[typeId] is { } typeAuras)
                    {
                        foreach (var aura in typeAuras)
                        {
                            if (aura.AuraId == auraId)
                            {
                                _remainingSourcesScratch.Add((position, aura.Power, aura.Size));
                            }
                        }
                    }
                }
            }
        }
    }

    /// <summary>The largest reach any terrain type gives auraId, or 0 when no terrain radiates it.</summary>
    private int MaximumTerrainSizeOf(byte auraId)
    {
        TerrainAurasByTypeId();
        return _maximumTerrainSizeByAuraId[auraId];
    }

    private AuraSourceComponent[]?[] TerrainAurasByTypeId()
    {
        if (_terrainAurasBuiltForCount == _terrain.Count)
        {
            return _terrainAurasByTypeId;
        }

        var byTypeId = TerrainAuraSources.AurasByTypeId(_terrain, _auras) ?? new AuraSourceComponent[]?[_terrain.Count + 1];
        Array.Clear(_maximumTerrainSizeByAuraId);
        foreach (var typeAuras in byTypeId)
        {
            foreach (var aura in typeAuras ?? [])
            {
                _maximumTerrainSizeByAuraId[aura.AuraId] = Math.Max(_maximumTerrainSizeByAuraId[aura.AuraId], aura.Size);
            }
        }

        _terrainAurasByTypeId = byTypeId;
        _terrainAurasBuiltForCount = _terrain.Count;
        return byTypeId;
    }

    /// <summary>The auras typeId radiates, from the table built once per registration count; empty for None or an unknown id.</summary>
    private AuraSourceComponent[] TerrainAurasOf(ushort typeId)
    {
        var byTypeId = TerrainAurasByTypeId();
        return typeId < byTypeId.Length && byTypeId[typeId] is { } typeAuras ? typeAuras : [];
    }

    /// <summary>Swaps a changed cell's terrain auras: the previous terrain's out, the new terrain's in. Before the terrain is scanned there is nothing to update; the scan will see the new terrain.</summary>
    private void OnTerrainChanged(TerrainChangedEvent changed)
    {
        if (!_terrainScanned)
        {
            _terrainAnnouncedBeforeBuild = true;
            return;
        }

        var position = new Vector3Int(changed.X, changed.Y, (int)changed.TerrainLayer);

        foreach (var previousAura in TerrainAurasOf(changed.PreviousTypeId))
        {
            RemoveSource(position, previousAura);
            TerrainAuraRemoved?.Invoke(position, previousAura);
        }

        foreach (var aura in TerrainAurasOf(changed.TypeId))
        {
            AddSource(position, aura);
            TerrainAuraAdded?.Invoke(position, aura);
        }
    }

    /// <summary>Adds a newly loaded area's terrain auras, from the list made when the neighborhood was planned.</summary>
    private void OnTerrainLoaded(TerrainLoadedEvent loaded)
    {
        if (!_terrainScanned)
        {
            _terrainAnnouncedBeforeBuild = true;
            return;
        }

        AddLoadedTerrainSources(loaded.AuraCells);
    }

    private void AddLoadedTerrainSources(IReadOnlyList<TerrainAuraCell> auraCells)
    {
        foreach (var auraCell in auraCells)
        {
            AddLoadedTerrainSource(auraCell.Position, auraCell.Aura);
        }
    }

    /// <summary>Recomputes what an unloaded neighborhood's terrain reached: it and the band around it, one reach wide, are cleared and raised again from every source still there.</summary>
    /// <remarks>
    /// Runs once the neighborhood is off the map, so its own terrain is no longer read. Its entities' sources left with
    /// them. A source outside it still writes its reach into it, as it does into any unloaded neighbor.
    /// </remarks>
    private void OnNeighborhoodUnloaded(NeighborhoodUnloadedEvent unloaded)
    {
        if (!_terrainScanned)
        {
            _terrainAnnouncedBeforeBuild = true;
            return;
        }

        var reach = MaximumFieldReach();
        var minX = Neighborhoods.OriginOf(unloaded.CellX);
        var minY = Neighborhoods.OriginOf(unloaded.CellY);
        var maxX = minX + Neighborhoods.SizeTiles;
        var maxY = minY + Neighborhoods.SizeTiles;
        var depth = _map.Bounds.Depth;

        _auraGrid.ClearNeighborhood(unloaded.CellX, unloaded.CellY);
        _auraGrid.ClearArea(new MapBounds(minX - reach, minY - reach, maxX + reach, minY, depth));
        _auraGrid.ClearArea(new MapBounds(minX - reach, maxY, maxX + reach, maxY + reach, depth));
        _auraGrid.ClearArea(new MapBounds(minX - reach, minY, minX, maxY, depth));
        _auraGrid.ClearArea(new MapBounds(maxX, minY, maxX + reach, maxY, depth));

        RaiseSourcesReaching(minX - reach, minY - reach, maxX + reach, maxY + reach);
        Version++;
    }

    /// <summary>Raises again the reach that sources outside a newly populated neighborhood have across its edges: off the map blocked it, and the neighborhood is on the map now.</summary>
    /// <remarks>
    /// Loading only opens sight -- off the map blocked every line through it -- so no cell's value can fall, and raising is
    /// enough: nothing is cleared. A line between a source and a tile it reaches stays inside the rectangle they span, so a
    /// source whose reach a line through the neighborhood adds to stands within its reach of the neighborhood: only the
    /// sources standing in the strips one reach wide outside each edge are raised again. The neighborhood's own sources
    /// were raised as it loaded (TerrainLoadedEvent, its spawns), with the map already holding it. Startup population is
    /// covered by the field's first scan.
    /// </remarks>
    private void OnNeighborhoodPopulated(NeighborhoodPopulatedEvent populated)
    {
        if (!_terrainScanned)
        {
            return;
        }

        var minX = Neighborhoods.OriginOf(populated.CellX);
        var minY = Neighborhoods.OriginOf(populated.CellY);
        var maxX = minX + Neighborhoods.SizeTiles;
        var maxY = minY + Neighborhoods.SizeTiles;
        var raised = false;
        foreach (var auraId in _auraIdsInField)
        {
            var reach = Math.Max(_entitySources.MaximumSizeOf(auraId), MaximumTerrainSizeOf(auraId));
            if (reach == 0)
            {
                continue;
            }

            _remainingSourcesScratch.Clear();
            CollectSourcesStandingIn(auraId, minX - reach, minY - reach, maxX + reach, minY);
            CollectSourcesStandingIn(auraId, minX - reach, maxY, maxX + reach, maxY + reach);
            CollectSourcesStandingIn(auraId, minX - reach, minY, minX, maxY);
            CollectSourcesStandingIn(auraId, maxX, minY, maxX + reach, maxY);
            var falloff = FalloffOf(auraId);
            foreach (var (position, power, size) in _remainingSourcesScratch)
            {
                if (DistanceToRectangle(position, minX, minY, maxX, maxY) <= size)
                {
                    _auraGrid.RaiseSource(position, power, size, falloff, auraId);
                    raised = true;
                }
            }
        }

        if (raised)
        {
            Version++;
        }
    }

    /// <summary>Adds to _remainingSourcesScratch every field source of auraId standing in the rectangle, on any layer: entity sources from the index, terrain from the map.</summary>
    private void CollectSourcesStandingIn(byte auraId, int minX, int minY, int maxXExclusive, int maxYExclusive)
    {
        if (_entitySources.MaximumSizeOf(auraId) > 0)
        {
            _entitySources.CollectIn(auraId, minX, minY, maxXExclusive, maxYExclusive, _remainingSourcesScratch);
        }

        if (MaximumTerrainSizeOf(auraId) > 0)
        {
            CollectTerrainSources(auraId, minX, minY, maxXExclusive, maxYExclusive, layer: -1);
        }
    }

    /// <summary>The Manhattan distance from position to the nearest tile of the rectangle; 0 inside it.</summary>
    private static int DistanceToRectangle(Vector3Int position, int minX, int minY, int maxXExclusive, int maxYExclusive) =>
        Math.Max(Math.Max(minX - position.X, position.X - (maxXExclusive - 1)), 0) + Math.Max(Math.Max(minY - position.Y, position.Y - (maxYExclusive - 1)), 0);

    /// <summary>Raises again every source within reach of a wall written or removed, over the walls as they are now.</summary>
    /// <remarks>
    /// A tile whose sight of a source the wall changes has the wall on a line between them, inside the rectangle they span, so
    /// it is within the source's reach of the wall: clearing the square one reach around the wall, on every layer, and raising
    /// every source reaching it again leaves every cell as the walls now say. Then ReachChangedAroundWall, for the occupants
    /// an opened wall now lets an aura reach.
    /// </remarks>
    private void OnStructureChanged(StructureChangedEvent changed)
    {
        Version++;
        var reach = MaximumFieldReach();
        if (reach == 0)
        {
            return;
        }

        var position = changed.Position;
        RecomputeArea(position.X - reach, position.Y - reach, position.X + reach + 1, position.Y + reach + 1);
        ReachChangedAroundWall?.Invoke(position, reach);
    }

    /// <summary>The largest reach any field source of any aura has: how far a change to the map can move a value.</summary>
    private int MaximumFieldReach()
    {
        var reach = 0;
        foreach (var auraId in _auraGrid.AuraIdsWithTotals)
        {
            reach = Math.Max(reach, Math.Max(_entitySources.MaximumSizeOf(auraId), MaximumTerrainSizeOf(auraId)));
        }

        return reach;
    }

    /// <summary>Clears every aura over the rectangle, every layer, and raises every source reaching it again.</summary>
    private void RecomputeArea(int minX, int minY, int maxXExclusive, int maxYExclusive)
    {
        if (minX >= maxXExclusive || minY >= maxYExclusive)
        {
            return;
        }

        _auraGrid.ClearArea(new MapBounds(minX, minY, maxXExclusive, maxYExclusive, _map.Bounds.Depth));
        RaiseSourcesReaching(minX, minY, maxXExclusive, maxYExclusive);
    }

    /// <summary>Raises every field source of every aura that may reach a cell of the rectangle, on any layer.</summary>
    private void RaiseSourcesReaching(int minX, int minY, int maxXExclusive, int maxYExclusive)
    {
        foreach (var auraId in _auraIdsInField)
        {
            CollectRemainingSources(auraId, minX, minY, maxXExclusive, maxYExclusive, layer: -1);
            var falloff = FalloffOf(auraId);
            foreach (var (position, power, size) in _remainingSourcesScratch)
            {
                _auraGrid.RaiseSource(position, power, size, falloff, auraId);
            }
        }
    }
}
