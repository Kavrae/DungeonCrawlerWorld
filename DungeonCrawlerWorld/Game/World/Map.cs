using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Game.Terrain;
using System.Runtime.CompilerServices;

namespace Game.World;

/// <summary> The in-memory map grid.</summary>
/// <remarks>
/// Every per-cell store is split by neighborhood (see Neighborhoods and MapNeighborhood): a
/// position picks its neighborhood with a shift and its cell within it with a mask, so a whole
/// neighborhood's state is loaded and dropped in one step. Positions
/// stay world coordinates throughout, negative included. A bounded map covers a declared rectangle that
/// starts on a neighborhood boundary; an unbounded one (the sliding window) holds whichever whole
/// neighborhoods are loaded, found through a small grid of slots centred on the window, falling back
/// to a dictionary for anything outside it.
///
/// The stores:
///     Blocking creature occupancy (one Blocking entity per (x,y,MapLayer) ) -- an O(1)
///         fast-path index doubling as the movement-collision "is this cell blocked, and by
///         whom" answer, kept even though every Blocking entity is also in the occupant store
///         below, precisely because that O(1) read matters on the movement hot path.
///     Occupant creature index (any number of entities per (x,y,MapLayer), Blocking entities
///         included) -- the "who is actually standing here" answer. Split across a per-cell
///         slot array and a dense list-of-lists, plus a per-column layer bitmask answering "is
///         any other layer of this column occupied" without a query per layer.
///     Terrain (the floor beneath UnderGround/Ground -- Flying has none): a TerrainCell per
///         (x, y, TerrainLayer), 3 bytes each, not an entity -- see TerrainDefinition.
///     Structures (walls standing on a MapLayer): a TerrainCell per (x, y, MapLayer), the same
///         definitions as terrain, independent of both the floor and the creatures.
///
/// The occupant index is a per-cell int array rather than a Dictionary&lt;int, List&lt;int&gt;&gt;: a slot
/// holds its cell's one occupant itself, and only a cell holding several points into a dense
/// list-of-lists, so a cell with one occupant -- nearly every occupied cell -- costs no object.
/// The dictionary charged a full hash lookup for every query,
/// including the overwhelming majority that find nothing; MapWindow issues one per visible tile
/// per frame (measured at ~9ms of a 1000ms/sec budget), and MovementSystem,
/// AuraSystem, ActivationEffectResolver and NpcDecisionSystem all query it on hot
/// paths. The array makes the empty-cell case a single read: measured 63-74ns per dictionary
/// lookup against 29-32ns per array lookup over scattered whole-map lookups. It is a primitive
/// array rather than List&lt;int&gt;?[] because an array of millions of references is scanned in full
/// by every gen2 GC. Emptied list slots are recycled with their backing arrays, since a wandering
/// population takes cells through empty-then-repopulate constantly.
///
/// The per-column layer mask is what the occupied-cell and occupied-column scans (OccupiedCellScan,
/// OccupiedColumnScan) read a row of at a time, so an empty column costs one byte; the map draw order's
/// layer badges ask it which layers above and below the one shown are occupied.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
public sealed class Map
{
    /// <summary>Maximum map depth the per-column layer mask's byte encoding can represent -- one bit per MapLayer. MapLayer has three values today, so this is deliberately generous headroom rather than a live constraint; the constructor enforces it so a genuinely deeper map fails loudly here instead of silently losing its upper layers' badges.</summary>
    private const int MaximumMaskableLayers = 8;

    private const int NoOccupant = -1;

    internal const int CellMask = Neighborhoods.SizeTiles - 1;

    /// <summary>The tiles the map covers: a bounded map's declared rectangle, or the smallest rectangle holding every loaded neighborhood of an unbounded one.</summary>
    /// <remarks>A rectangle, so it can hold unloaded neighborhoods too; Contains is the authoritative on-the-map test.</remarks>
    public MapBounds Bounds { get; private set; }

    /// <summary>The declared rectangle of a bounded map; null for an unbounded one, which loads whole neighborhoods anywhere.</summary>
    private readonly MapBounds? _declaredBounds;

    private readonly int _depth;

    /// <summary>The registry the sight-blocking bits were built from, so SetStructure can keep them current.</summary>
    private TerrainRegistry? _sightBlockingTerrain;

    private readonly Dictionary<(int CellX, int CellY), MapNeighborhood> _loadedNeighborhoods = [];

    /// <summary>A square of neighborhood slots mirroring _loadedNeighborhoods around one origin, so the neighborhoods queries hit most are an array read rather than a dictionary lookup.</summary>
    private readonly MapNeighborhood?[] _lookupGrid;

    private readonly int _lookupGridSide;

    private int _lookupGridOriginCellX;

    private int _lookupGridOriginCellY;

    /// <summary>A map covering size's extent from (0, 0).</summary>
    public Map(Vector3Int size)
        : this(MapBounds.FromSize(size))
    {
    }

    /// <summary>A bounded map covering bounds, every neighborhood loaded.</summary>
    /// <remarks>Bounds must start on a neighborhood boundary; a neighborhood the far edges cut off is only as large as its part inside them.</remarks>
    public Map(MapBounds bounds)
        : this(bounds.Depth, bounds, System.Math.Max(NeighborhoodsToCover(bounds.Width), NeighborhoodsToCover(bounds.Height)), Neighborhoods.CellOf(bounds.MinX), Neighborhoods.CellOf(bounds.MinY))
    {
        if ((bounds.MinX & CellMask) != 0 || (bounds.MinY & CellMask) != 0)
        {
            throw new ArgumentException($"Bounds must start on a neighborhood boundary, not ({bounds.MinX}, {bounds.MinY}).", nameof(bounds));
        }

        for (var cellY = Neighborhoods.CellOf(bounds.MinY); cellY < Neighborhoods.CellOf(bounds.MinY) + NeighborhoodsToCover(bounds.Height); cellY++)
        {
            for (var cellX = Neighborhoods.CellOf(bounds.MinX); cellX < Neighborhoods.CellOf(bounds.MinX) + NeighborhoodsToCover(bounds.Width); cellX++)
            {
                LoadNeighborhood(cellX, cellY);
            }
        }
    }

    private Map(int depth, MapBounds? declaredBounds, int lookupGridSide, int lookupGridOriginCellX, int lookupGridOriginCellY)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(depth, MaximumMaskableLayers, nameof(depth));

        _depth = depth;
        _declaredBounds = declaredBounds;
        _lookupGridSide = lookupGridSide;
        _lookupGrid = new MapNeighborhood?[lookupGridSide * lookupGridSide];
        _lookupGridOriginCellX = lookupGridOriginCellX;
        _lookupGridOriginCellY = lookupGridOriginCellY;
        Bounds = declaredBounds ?? new MapBounds(0, 0, 0, 0, depth);
    }

    /// <summary>An unbounded map with no neighborhoods loaded: LoadNeighborhood takes whole neighborhoods at any coordinate, and Bounds follows what is loaded.</summary>
    /// <param name="lookupGridSide">How many neighborhoods square the fast lookup covers around CenterLookupOn's cell; neighborhoods outside it still work, through a dictionary.</param>
    public static Map Unbounded(int depth, int lookupGridSide = 5) => new(depth, declaredBounds: null, lookupGridSide, -lookupGridSide / 2, -lookupGridSide / 2);

    private static int NeighborhoodsToCover(int tiles) => (tiles + Neighborhoods.SizeTiles - 1) >> Neighborhoods.SizeShift;

    /// <summary>Whether position is in a loaded neighborhood, inside its part of a bounded map, on one of the map's layers.</summary>
    public bool Contains(Vector3Int position) =>
        (uint)position.Z < (uint)_depth &&
        NeighborhoodAt(position.X, position.Y) is { } neighborhood &&
        (position.X & CellMask) < neighborhood.Width &&
        (position.Y & CellMask) < neighborhood.Height;

    /// <summary>Whether the map covers a fixed, declared rectangle rather than sliding with whatever is loaded.</summary>
    public bool IsBounded => _declaredBounds is not null;

    /// <summary>Changes whenever a structure is written or a neighborhood loads or unloads: everything that can move a wall or the map's edge.</summary>
    /// <remarks>Only ever goes up, so a reader that kept the value it last saw knows its answer may be stale when they differ.</remarks>
    public int StructureVersion { get; private set; }

    /// <summary>Whether neighborhood (cellX, cellY) could be loaded: anywhere on an unbounded map, inside the declared rectangle of a bounded one.</summary>
    public bool CanHold(int cellX, int cellY) =>
        _declaredBounds is not { } declared ||
        (Neighborhoods.OriginOf(cellX) >= declared.MinX && Neighborhoods.OriginOf(cellX) < declared.MaxX && Neighborhoods.OriginOf(cellY) >= declared.MinY && Neighborhoods.OriginOf(cellY) < declared.MaxY);

    /// <summary>Whether neighborhood (cellX, cellY) is loaded.</summary>
    public bool IsNeighborhoodLoaded(int cellX, int cellY) => _loadedNeighborhoods.ContainsKey((cellX, cellY));

    /// <summary>Every loaded neighborhood's coordinate, in no particular order.</summary>
    public IEnumerable<(int CellX, int CellY)> LoadedNeighborhoods => _loadedNeighborhoods.Keys;

    /// <summary>Allocates neighborhood (cellX, cellY)'s stores, empty: no terrain, structures or occupants.</summary>
    /// <remarks>On a bounded map, only a neighborhood inside the declared rectangle, and only as large as its part inside it.</remarks>
    public void LoadNeighborhood(int cellX, int cellY)
    {
        if (_loadedNeighborhoods.ContainsKey((cellX, cellY)))
        {
            throw new InvalidOperationException($"Neighborhood ({cellX}, {cellY}) is already loaded.");
        }

        LoadNeighborhood(CreateLayout(cellX, cellY, layoutSeed: 0));
    }

    /// <summary>New, empty stores for neighborhood (cellX, cellY), not yet part of the map -- to be filled, on any thread, and handed to LoadNeighborhood.</summary>
    /// <remarks>Reads only what never changes about the map (its depth and declared rectangle), so it is safe off the main thread.</remarks>
    /// <param name="layoutSeed">The seed the layout is generated from, which every cell's look is picked from (CellSeeds).</param>
    public NeighborhoodLayout CreateLayout(int cellX, int cellY, int layoutSeed)
    {
        var neighborhoodWidth = Neighborhoods.SizeTiles;
        var neighborhoodHeight = Neighborhoods.SizeTiles;
        if (_declaredBounds is { } declaredBounds)
        {
            neighborhoodWidth = System.Math.Min(neighborhoodWidth, declaredBounds.MaxX - Neighborhoods.OriginOf(cellX));
            neighborhoodHeight = System.Math.Min(neighborhoodHeight, declaredBounds.MaxY - Neighborhoods.OriginOf(cellY));
            if (!CanHold(cellX, cellY))
            {
                throw new ArgumentOutOfRangeException(nameof(cellX), $"Neighborhood ({cellX}, {cellY}) is outside the map's bounds.");
            }
        }

        return new NeighborhoodLayout(cellX, cellY, new MapNeighborhood(neighborhoodWidth, neighborhoodHeight, _depth, layoutSeed));
    }

    /// <summary>Loads layout's neighborhood with layout's terrain and structures.</summary>
    /// <remarks>
    /// An unloaded neighborhood takes layout's stores as they are. An already loaded one -- every
    /// neighborhood of a bounded map, and the startup window -- copies layout's terrain and structures in
    /// and keeps its occupants, which may include a neighbor's multi-tile creature reaching across the
    /// border. Either way layout must not be used afterwards.
    /// </remarks>
    public void LoadNeighborhood(NeighborhoodLayout layout)
    {
        var neighborhoodCoordinate = (layout.CellX, layout.CellY);
        var layoutCellStores = layout.NeighborhoodCellStores;
        if (_loadedNeighborhoods.TryGetValue(neighborhoodCoordinate, out var loadedCellStores))
        {
            if (layoutCellStores.Width != loadedCellStores.Width || layoutCellStores.Height != loadedCellStores.Height || layoutCellStores.StructureTypeIds.Length != loadedCellStores.StructureTypeIds.Length)
            {
                throw new ArgumentException($"The layout for neighborhood {neighborhoodCoordinate} doesn't match its stores.", nameof(layout));
            }

            layoutCellStores.TerrainTypeIds.CopyTo(loadedCellStores.TerrainTypeIds, 0);
            layoutCellStores.StructureTypeIds.CopyTo(loadedCellStores.StructureTypeIds, 0);
            loadedCellStores.SightBlockingBits = layoutCellStores.SightBlockingBits;
            _sightBlockingTerrain ??= layout.SightBlockingTerrain;
            loadedCellStores.LayoutSeed = layoutCellStores.LayoutSeed;
            StructureVersion++;
            return;
        }

        _sightBlockingTerrain ??= layout.SightBlockingTerrain;
        _loadedNeighborhoods.Add(neighborhoodCoordinate, layoutCellStores);
        SetLookupSlot(layout.CellX, layout.CellY, layoutCellStores);
        RecomputeBounds();
        StructureVersion++;
    }

    /// <summary>Drops neighborhood (cellX, cellY)'s stores, so its positions are no longer on the map.</summary>
    /// <remarks>Everything placed there must already have been removed; nothing it held is kept.</remarks>
    public void UnloadNeighborhood(int cellX, int cellY)
    {
        if (!_loadedNeighborhoods.Remove((cellX, cellY)))
        {
            throw new ArgumentOutOfRangeException(nameof(cellX), $"Neighborhood ({cellX}, {cellY}) isn't loaded.");
        }

        SetLookupSlot(cellX, cellY, null);
        RecomputeBounds();
        StructureVersion++;
    }

    /// <summary>Moves the fast lookup to the square of neighborhoods centred on (cellX, cellY) -- where the window is. What is loaded doesn't change.</summary>
    public void CenterLookupOn(int cellX, int cellY)
    {
        _lookupGridOriginCellX = cellX - _lookupGridSide / 2;
        _lookupGridOriginCellY = cellY - _lookupGridSide / 2;
        Array.Clear(_lookupGrid);
        foreach (var ((loadedCellX, loadedCellY), neighborhood) in _loadedNeighborhoods)
        {
            SetLookupSlot(loadedCellX, loadedCellY, neighborhood);
        }
    }

    private void SetLookupSlot(int cellX, int cellY, MapNeighborhood? neighborhood)
    {
        var column = cellX - _lookupGridOriginCellX;
        var row = cellY - _lookupGridOriginCellY;
        if ((uint)column < (uint)_lookupGridSide && (uint)row < (uint)_lookupGridSide)
        {
            _lookupGrid[column + row * _lookupGridSide] = neighborhood;
        }
    }

    /// <summary>A bounded map keeps its declared rectangle; an unbounded one takes the smallest rectangle around what is loaded.</summary>
    private void RecomputeBounds()
    {
        if (_declaredBounds is not null)
        {
            return;
        }

        if (_loadedNeighborhoods.Count == 0)
        {
            Bounds = new MapBounds(0, 0, 0, 0, _depth);
            return;
        }

        int minCellX = int.MaxValue, minCellY = int.MaxValue, maxCellX = int.MinValue, maxCellY = int.MinValue;
        foreach (var (cellX, cellY) in _loadedNeighborhoods.Keys)
        {
            minCellX = System.Math.Min(minCellX, cellX);
            minCellY = System.Math.Min(minCellY, cellY);
            maxCellX = System.Math.Max(maxCellX, cellX);
            maxCellY = System.Math.Max(maxCellY, cellY);
        }

        Bounds = new MapBounds(Neighborhoods.OriginOf(minCellX), Neighborhoods.OriginOf(minCellY), Neighborhoods.OriginOf(maxCellX + 1), Neighborhoods.OriginOf(maxCellY + 1), _depth);
    }

    /// <summary>The neighborhood holding (x, y), or null where it is unloaded.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal MapNeighborhood? NeighborhoodAt(int x, int y)
    {
        var column = Neighborhoods.CellOf(x) - _lookupGridOriginCellX;
        var row = Neighborhoods.CellOf(y) - _lookupGridOriginCellY;
        return (uint)column < (uint)_lookupGridSide && (uint)row < (uint)_lookupGridSide
            ? _lookupGrid[column + row * _lookupGridSide]
            : _loadedNeighborhoods.GetValueOrDefault((Neighborhoods.CellOf(x), Neighborhoods.CellOf(y)));
    }

    /// <summary>The loaded neighborhood holding (x, y), for writers: callers guarantee the position is on the map.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private MapNeighborhood LoadedNeighborhoodAt(int x, int y) =>
        NeighborhoodAt(x, y) ?? throw new InvalidOperationException($"({x}, {y}) is in an unloaded neighborhood.");

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int ColumnIndex(MapNeighborhood neighborhood, int x, int y) => (x & CellMask) + (y & CellMask) * neighborhood.Width;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int CellIndex(MapNeighborhood neighborhood, Vector3Int position) =>
        ColumnIndex(neighborhood, position.X, position.Y) + position.Z * neighborhood.PlaneSize;

    /// <summary>The Blocking occupant at coordinates, or -1, including where its neighborhood is unloaded..</summary>
    public int GetBlockingEntityId(Vector3Int coordinates)
    {
        var neighborhood = NeighborhoodAt(coordinates.X, coordinates.Y);
        if (neighborhood is null)
        {
            return -1;
        }

        return neighborhood.BlockingEntityIds[CellIndex(neighborhood, coordinates)];
    }

    public void SetBlockingEntityId(Vector3Int position, int entityId)
    {
        var neighborhood = LoadedNeighborhoodAt(position.X, position.Y);
        neighborhood.BlockingEntityIds[CellIndex(neighborhood, position)] = entityId;
    }

    /// <summary>Clears the cell only if it still records entityId. Returns whether it cleared anything; an unloaded cell records nothing.</summary>
    public bool ClearBlockingIfOccupiedBy(Vector3Int position, int entityId)
    {
        var neighborhood = NeighborhoodAt(position.X, position.Y);
        if (neighborhood is null)
        {
            return false;
        }

        ref var occupantEntityId = ref neighborhood.BlockingEntityIds[CellIndex(neighborhood, position)];
        if (occupantEntityId != entityId)
        {
            return false;
        }

        occupantEntityId = -1;
        return true;
    }

    /// <summary>A copy of every entity occupying position, Blocking or not -- empty if none.</summary>
    /// <remarks>
    /// Includes the (at most one) Blocking entity GetBlockingEntityId also answers for the same position -- this is the "who is actually standing here" answer, GetBlockingEntityId is the O(1) fast-path "is this cell blocked" one.
    /// Allocates the copy, so it is for tools, inspection and tests; anything that runs per frame reads GetOccupantEntityIdSpanAt.
    /// </remarks>
    /// <param name="position">The position to query.</param>
    public IReadOnlyList<int> GetOccupantEntityIdsAt(Vector3Int position) => GetOccupantEntityIdSpanAt(position).ToArray();

    /// <summary>Every entity occupying position, Blocking or not, in the order they arrived -- empty if none or off the map.</summary>
    /// <remarks>
    /// A cell's one occupant is read straight from the cell's slot and several from the cell's list, so
    /// nothing is allocated and no interface is dispatched through.
    ///
    /// The span is only valid until the next change to this cell's occupants (Add/Remove
    /// OccupantEntityId, TryMoveSoleOccupant): a reader that may move, place or remove an entity
    /// while walking it copies it first.
    /// </remarks>
    /// <param name="position">The position to query.</param>
    public ReadOnlySpan<int> GetOccupantEntityIdSpanAt(Vector3Int position)
    {
        if (!TryGetOccupiedCell(position, out var neighborhood, out var cellIndex))
        {
            return ReadOnlySpan<int>.Empty;
        }

        return OccupantsInCell(neighborhood, cellIndex);
    }

    /// <summary>The occupants of a cell known to hold at least one.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ReadOnlySpan<int> OccupantsInCell(MapNeighborhood neighborhood, int cellIndex)
    {
        ref var slot = ref neighborhood.OccupantSlotByCell[cellIndex];
        if (slot >= 0)
        {
            return System.Runtime.InteropServices.MemoryMarshal.CreateReadOnlySpan(ref slot, 1);
        }

        return System.Runtime.InteropServices.CollectionsMarshal.AsSpan(neighborhood.OccupantLists[OccupantListIndexOf(slot)]);
    }

    /// <summary>A scan of the occupied cells in the rectangle, Y ascending and then X ascending.</summary>
    /// <remarks>Cells off the map are skipped, and a layer off the map or an empty rectangle scans nothing. Nothing may change occupants while the scan is open.</remarks>
    public OccupiedCellScan GetOccupiedCellsIn(int minX, int minY, int maxXExclusive, int maxYExclusive, int mapLayer) =>
        (uint)mapLayer < (uint)_depth && minX < maxXExclusive && minY < maxYExclusive
            ? new OccupiedCellScan(this, minX, minY, maxXExclusive, maxYExclusive, mapLayer)
            : default;

    /// <summary>A scan of the columns in the rectangle where any MapLayer in layerMask is occupied, Y ascending and then X ascending.</summary>
    /// <remarks>Cells off the map are skipped, and an empty layerMask or rectangle scans nothing.</remarks>
    public OccupiedColumnScan GetOccupiedColumnsIn(int minX, int minY, int maxXExclusive, int maxYExclusive, byte layerMask) =>
        layerMask != 0 && minX < maxXExclusive && minY < maxYExclusive
            ? new OccupiedColumnScan(this, minX, minY, maxXExclusive, maxYExclusive, layerMask, cellLayer: 0)
            : default;

    /// <summary>True if any entity occupies position.</summary>
    /// <param name="position">The position to test.</param>
    public bool HasOccupantAt(Vector3Int position) => TryGetOccupiedCell(position, out _, out _);

    /// <summary>Resolves position to its neighborhood and cell, or false when the cell is empty or off the map.</summary>
    /// <remarks>
    /// The off-map check is deliberate rather than incidental: callers rely on an off-map position
    /// answering as empty (ActivationEffectResolver and NpcDecisionSystem both walk resolved
    /// target tiles without re-checking bounds first). Each coordinate is checked on its own, so an
    /// out-of-range coordinate never aliases into some other valid cell. Most cells asked about are
    /// empty, so the column's layer mask -- a byte per column, a twelfth the size of the per-cell slots
    /// and so far more often in cache -- answers those before a slot is read.
    /// </remarks>
    private bool TryGetOccupiedCell(Vector3Int position, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out MapNeighborhood? neighborhood, out int cellIndex)
    {
        cellIndex = 0;
        neighborhood = (uint)position.Z < (uint)_depth ? NeighborhoodAt(position.X, position.Y) : null;
        if (neighborhood is null ||
            (position.X & CellMask) >= neighborhood.Width ||
            (position.Y & CellMask) >= neighborhood.Height ||
            (neighborhood.OccupiedLayerMaskByColumn[ColumnIndex(neighborhood, position.X, position.Y)] & LayerBit(position.Z)) == 0)
        {
            neighborhood = null;
            return false;
        }

        cellIndex = CellIndex(neighborhood, position);
        return neighborhood.OccupantSlotByCell[cellIndex] != NoOccupant;
    }

    /// <summary>The slot value of a cell whose occupants are OccupantLists[listIndex].</summary>
    private static int OccupantListSlot(int listIndex) => -2 - listIndex;

    /// <summary>The OccupantLists index a slot below NoOccupant holds.</summary>
    private static int OccupantListIndexOf(int slot) => -2 - slot;

    /// <summary>Adds an entity to the occupant index at the specified position.</summary>
    /// <param name="position">The position to add the entity to.</param>
    /// <param name="entityId">The ID of the entity to add.</param>
    public void AddOccupantEntityId(Vector3Int position, int entityId)
    {
        var neighborhood = LoadedNeighborhoodAt(position.X, position.Y);
        ref var slot = ref neighborhood.OccupantSlotByCell[CellIndex(neighborhood, position)];

        if (slot == NoOccupant)
        {
            slot = entityId;
            neighborhood.OccupiedLayerMaskByColumn[ColumnIndex(neighborhood, position.X, position.Y)] |= LayerBit(position.Z);
            return;
        }

        if (slot >= 0)
        {
            int listIndex;
            if (neighborhood.FreeOccupantListIndices.Count > 0)
            {
                listIndex = neighborhood.FreeOccupantListIndices.Pop();
            }
            else
            {
                listIndex = neighborhood.OccupantLists.Count;
                neighborhood.OccupantLists.Add([]);
            }

            var sharedCellEntityIds = neighborhood.OccupantLists[listIndex];
            sharedCellEntityIds.Add(slot);
            sharedCellEntityIds.Add(entityId);
            slot = OccupantListSlot(listIndex);
            return;
        }

        neighborhood.OccupantLists[OccupantListIndexOf(slot)].Add(entityId);
    }

    /// <summary>Moves entityId from oldPosition to newPosition in one step when it is oldPosition's only occupant, newPosition holds nobody, and both are in the same loaded neighborhood -- a lone creature's step. Returns false, changing nothing, otherwise.</summary>
    /// <remarks>
    /// Leaves the state RemoveOccupantEntityId then AddOccupantEntityId would, and moves the Blocking
    /// slot and layer bits with it. A Blocking slot at oldPosition is cleared only if it records
    /// entityId, as ClearBlockingIfOccupiedBy does.
    /// </remarks>
    public bool TryMoveSoleOccupant(Vector3Int oldPosition, Vector3Int newPosition, int entityId, bool isBlocking)
    {
        if (NeighborhoodAt(oldPosition.X, oldPosition.Y) is not { } neighborhood ||
            NeighborhoodAt(newPosition.X, newPosition.Y) != neighborhood)
        {
            return false;
        }

        var oldCellIndex = CellIndex(neighborhood, oldPosition);
        var newCellIndex = CellIndex(neighborhood, newPosition);
        if (neighborhood.OccupantSlotByCell[oldCellIndex] != entityId || neighborhood.OccupantSlotByCell[newCellIndex] != NoOccupant)
        {
            return false;
        }

        neighborhood.OccupantSlotByCell[oldCellIndex] = NoOccupant;
        neighborhood.OccupantSlotByCell[newCellIndex] = entityId;
        neighborhood.OccupiedLayerMaskByColumn[ColumnIndex(neighborhood, oldPosition.X, oldPosition.Y)] &= (byte)~LayerBit(oldPosition.Z);
        neighborhood.OccupiedLayerMaskByColumn[ColumnIndex(neighborhood, newPosition.X, newPosition.Y)] |= LayerBit(newPosition.Z);

        ref var oldBlockingEntityId = ref neighborhood.BlockingEntityIds[oldCellIndex];
        if (oldBlockingEntityId == entityId)
        {
            oldBlockingEntityId = -1;
        }

        if (isBlocking)
        {
            neighborhood.BlockingEntityIds[newCellIndex] = entityId;
        }

        return true;
    }

    /// <summary>Removes an entity from the occupant index at the specified position.</summary>
    /// <remarks>No-ops if entityId isn't actually recorded at position, including where the neighborhood is unloaded -- mirrors ClearIfOccupiedBy's own tolerance.</remarks>
    /// <param name="position">The position from which to remove the entity.</param>
    /// <param name="entityId">The ID of the entity to remove.</param>
    public void RemoveOccupantEntityId(Vector3Int position, int entityId)
    {
        var neighborhood = NeighborhoodAt(position.X, position.Y);
        if (neighborhood is null)
        {
            return;
        }

        ref var slot = ref neighborhood.OccupantSlotByCell[CellIndex(neighborhood, position)];
        if (slot == NoOccupant)
        {
            return;
        }

        if (slot >= 0)
        {
            if (slot == entityId)
            {
                slot = NoOccupant;
                neighborhood.OccupiedLayerMaskByColumn[ColumnIndex(neighborhood, position.X, position.Y)] &= (byte)~LayerBit(position.Z);
            }

            return;
        }

        var listIndex = OccupantListIndexOf(slot);
        var entityIds = neighborhood.OccupantLists[listIndex];
        entityIds.Remove(entityId);
        if (entityIds.Count == 1)
        {
            // The emptied list stays in its slot, so the next cell to gain a second occupant
            // inherits its backing array.
            slot = entityIds[0];
            entityIds.Clear();
            neighborhood.FreeOccupantListIndices.Push(listIndex);
        }
    }


    private static byte LayerBit(int layer) => (byte)(1 << layer);

    /// <summary>The terrain at (x, y) on terrainLayer -- an empty cell where nothing was set or the neighborhood is unloaded.</summary>
    public TerrainCell GetTerrain(int x, int y, TerrainLayer terrainLayer)
    {
        var neighborhood = NeighborhoodAt(x, y);
        if (neighborhood is null)
        {
            return default;
        }

        var index = TerrainIndex(neighborhood, x, y, terrainLayer);
        return new TerrainCell(neighborhood.TerrainTypeIds[index]);
    }

    /// <summary>Writes the terrain at (x, y) on terrainLayer. Map stores only; World.SetTerrain is what tells anyone.</summary>
    public void SetTerrain(int x, int y, TerrainLayer terrainLayer, TerrainCell cell)
    {
        var neighborhood = LoadedNeighborhoodAt(x, y);
        var index = TerrainIndex(neighborhood, x, y, terrainLayer);
        neighborhood.TerrainTypeIds[index] = cell.TypeId;
    }

    /// <summary>The seed the look of the terrain at (x, y) on terrainLayer is picked from (CellSeeds); 0 where the neighborhood is unloaded.</summary>
    public uint GetTerrainSeed(int x, int y, TerrainLayer terrainLayer) =>
        NeighborhoodAt(x, y) is { } neighborhood ? CellSeeds.ForTerrain(neighborhood.LayoutSeed, x, y, terrainLayer) : 0;

    /// <summary>The structure at position -- an empty cell where nothing was set or the neighborhood is unloaded.</summary>
    public TerrainCell GetStructure(Vector3Int position)
    {
        var neighborhood = NeighborhoodAt(position.X, position.Y);
        if (neighborhood is null)
        {
            return default;
        }

        var index = CellIndex(neighborhood, position);
        return new TerrainCell(neighborhood.StructureTypeIds[index]);
    }

    /// <summary>Whether (x, y) on layer z blocks sight: off the map (Contains), or a structure terrain says blocks movement.</summary>
    /// <remarks>
    /// For the sight rule, which asks this of every tile along every line it tries. Each neighborhood keeps a bit per
    /// cell, built by the worker that planned it (NeighborhoodLayout.BuildSightBlockingBits), or else from its structures the
    /// first time it is asked, and kept up as SetStructure writes: a sixteenth of the structure ids' size, so a line's
    /// tiles mostly hit cache. A neighborhood loaded again takes its layout's bits. terrain must be the same registry on every call: definitions are fixed for the
    /// session, so a type's blocking never changes under the bits.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool BlocksSight(int x, int y, int z, TerrainRegistry terrain)
    {
        if ((uint)z >= (uint)_depth ||
            NeighborhoodAt(x, y) is not { } neighborhood ||
            (x & CellMask) >= neighborhood.Width ||
            (y & CellMask) >= neighborhood.Height)
        {
            return true;
        }

        var bits = neighborhood.SightBlockingBits ?? BuildSightBlockingBits(neighborhood, terrain);
        var index = CellIndex(neighborhood, new Vector3Int(x, y, z));
        return (bits[index >> 6] & (1UL << index)) != 0;
    }

    private ulong[] BuildSightBlockingBits(MapNeighborhood neighborhood, TerrainRegistry terrain)
    {
        _sightBlockingTerrain = terrain;
        var bits = SightBlockingBitsOf(neighborhood, terrain);
        neighborhood.SightBlockingBits = bits;
        return bits;
    }

    /// <summary>A bit per cell of neighborhood, set where its structure blocks movement and so sight; reads only the neighborhood's own stores, so any thread may build them for stores not yet on the map.</summary>
    internal static ulong[] SightBlockingBitsOf(MapNeighborhood neighborhood, TerrainRegistry terrain)
    {
        var structureTypeIds = neighborhood.StructureTypeIds;
        var bits = new ulong[(structureTypeIds.Length + 63) >> 6];
        for (var index = 0; index < structureTypeIds.Length; index++)
        {
            var typeId = structureTypeIds[index];
            if (typeId != 0 && terrain.BlocksMovement(typeId))
            {
                bits[index >> 6] |= 1UL << index;
            }
        }

        return bits;
    }

    /// <summary>The structure's type id at position, for the blocking check.</summary>
    public ushort GetStructureTypeId(Vector3Int position)
    {
        var neighborhood = NeighborhoodAt(position.X, position.Y);
        if (neighborhood is null)
        {
            return 0;
        }

        return neighborhood.StructureTypeIds[CellIndex(neighborhood, position)];
    }

    /// <summary>Writes the structure at position. Map stores only; World.SetStructure is what tells anyone.</summary>
    public void SetStructure(Vector3Int position, TerrainCell cell)
    {
        var neighborhood = LoadedNeighborhoodAt(position.X, position.Y);
        var index = CellIndex(neighborhood, position);
        neighborhood.StructureTypeIds[index] = cell.TypeId;
        if (neighborhood.SightBlockingBits is { } bits && _sightBlockingTerrain is { } terrain)
        {
            if (cell.TypeId != 0 && terrain.BlocksMovement(cell.TypeId))
            {
                bits[index >> 6] |= 1UL << index;
            }
            else
            {
                bits[index >> 6] &= ~(1UL << index);
            }
        }

        StructureVersion++;
    }

    /// <summary>The seed the look of the structure at position is picked from (CellSeeds), its face and top alike; 0 where the neighborhood is unloaded.</summary>
    public uint GetStructureSeed(Vector3Int position) =>
        NeighborhoodAt(position.X, position.Y) is { } neighborhood ? CellSeeds.ForStructure(neighborhood.LayoutSeed, position.X, position.Y, position.Z) : 0;

    /// <summary>Copies the cells of a rectangle on mapLayer into cells: terrain and structure type ids, their seeds, and which cells are on the map.</summary>
    /// <remarks>Finds each neighborhood once per row segment it covers rather than once per cell, and allocates nothing once cells is as large as the rectangle.</remarks>
    public void CopyCells(int minX, int minY, int width, int height, int mapLayer, MapCellBuffer cells)
    {
        cells.Reset(minX, minY, width, height, mapLayer);
        if ((uint)mapLayer >= (uint)_depth)
        {
            return;
        }

        var terrainLayer = TerrainLayerFor(mapLayer);
        var maxX = minX + width;
        for (var row = 0; row < height; row++)
        {
            var y = minY + row;
            var x = minX;
            while (x < maxX)
            {
                var segmentEnd = System.Math.Min(maxX, Neighborhoods.OriginOf(Neighborhoods.CellOf(x) + 1));
                if (NeighborhoodAt(x, y) is { } neighborhood && (y & CellMask) < neighborhood.Height)
                {
                    var neighborhoodEnd = System.Math.Min(segmentEnd, Neighborhoods.OriginOf(Neighborhoods.CellOf(x)) + neighborhood.Width);
                    var structureBase = mapLayer * neighborhood.PlaneSize;
                    for (; x < neighborhoodEnd; x++)
                    {
                        var columnIndex = ColumnIndex(neighborhood, x, y);
                        var terrainTypeId = terrainLayer is { } floor ? neighborhood.TerrainTypeIds[columnIndex + (int)floor * neighborhood.PlaneSize] : (ushort)0;
                        var terrainSeed = terrainLayer is { } seededFloor ? CellSeeds.ForTerrain(neighborhood.LayoutSeed, x, y, seededFloor) : 0;
                        cells.Write(
                            (x - minX) + row * width,
                            terrainTypeId,
                            terrainSeed,
                            neighborhood.StructureTypeIds[columnIndex + structureBase],
                            CellSeeds.ForStructure(neighborhood.LayoutSeed, x, y, mapLayer));
                    }
                }

                x = segmentEnd;
            }
        }
    }

    /// <summary>Maps a MapLayer to its corresponding TerrainLayer, if any.</summary>
    /// <remarks> Ground and UnderGround each have a terrain floor beneath them; Flying is open air with none. </remarks>
    public static TerrainLayer? TerrainLayerFor(int mapLayer) => mapLayer switch
    {
        (int)MapLayer.UnderGround => TerrainLayer.UnderGround,
        (int)MapLayer.Ground => TerrainLayer.Ground,
        _ => null,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static int TerrainIndex(MapNeighborhood neighborhood, int x, int y, TerrainLayer terrainLayer) =>
        ColumnIndex(neighborhood, x, y) + (int)terrainLayer * neighborhood.PlaneSize;
}
