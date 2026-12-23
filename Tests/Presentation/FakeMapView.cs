using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Game.Modules.ItemPiles;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.Presentation;

/// <summary>
/// A map view over a handful of occupants and walls, for the map's draw planners. An occupant occupies every tile of its
/// footprint, a Blocking one as that tile's Blocking occupant. A wall is a structure drawn with the named sprite, every cell's seed 0.
/// Everything inside 0..1023 is on the map; occupants are kept on their MapLayer (0 unless given) of a real Map 256 tiles square, which the scans read.
/// </summary>
internal sealed class FakeMapView : IMapViewQuery
{
    private const int MapSize = 1024;

    private const int OccupancySize = 256;

    private readonly Dictionary<int, OccupantView> _occupants = [];
    private readonly Dictionary<(int X, int Y, int Layer), List<int>> _occupantsByTile = [];
    private readonly Dictionary<(int X, int Y, int Layer), int> _blockingByTile = [];
    private readonly Dictionary<(int X, int Y), ushort> _walls = [];
    private readonly Dictionary<(int X, int Y), ushort> _floors = [];
    private readonly Dictionary<int, EntityVisualView> _visuals = [];
    private readonly Dictionary<int, EntityStatusView> _statuses = [];
    private readonly Dictionary<int, ChargingActionView> _chargingActions = [];
    private readonly Map _occupancy = new(new MapBounds(0, 0, OccupancySize, OccupancySize, 3));
    private int _nextLayerMarkerId = 1_000_000;

    public MapBounds Bounds => new(0, 0, MapSize, MapSize, 3);

    public int PlayerEntityId { get; set; } = -1;

    public int AddBlocking(int x, int y, Vector2Byte? size = null, int layer = 0) => Add(x, y, size ?? new Vector2Byte(1, 1), NonBlockingKind.None, isDead: false, isBlocking: true, layer);

    public int AddNonBlocking(int x, int y, Vector2Byte size, NonBlockingKind kind, bool isDead = false, int layer = 0) => Add(x, y, size, kind, isDead, isBlocking: false, layer);

    /// <summary>Marks layer N occupied at (x, y) for each bit N of mask, with an occupant that has no OccupantView.</summary>
    public void SetOccupiedLayers(int x, int y, byte mask)
    {
        for (var layer = 0; layer < _occupancy.Bounds.Depth; layer++)
        {
            if ((mask & (1 << layer)) != 0)
            {
                _occupancy.AddOccupantEntityId(new Vector3Int(x, y, layer), _nextLayerMarkerId++);
            }
        }
    }

    public TerrainRegistry Terrain { get; } = new();

    /// <summary>A wall at (x, y) drawn with the sprite manifest entry named spriteName (its Guid derived from the name, as the shipped table's are); walls of one name are one terrain type, and so join each other, as do walls of one linkGroup.</summary>
    public void AddWall(int x, int y, string spriteName, string? linkGroup = null)
    {
        var key = $"test:{spriteName}";
        _walls[(x, y)] = Terrain.TryGetId(TestTerrain.IdOf(key), out var typeId) ? typeId : Terrain.Register(TestTerrain.Define(key, spriteName, "", "#", Color.Gray, SpriteId: SpriteFormat.SpriteManifestEntry.IdFor(spriteName), BlocksMovement: true, LinkGroup: linkGroup));
    }

    /// <summary>A floor at every tile of the rectangle, drawn with the sprite manifest entry named spriteName.</summary>
    public void AddFloors(int minX, int minY, int width, int height, string spriteName)
    {
        var key = $"test-floor:{spriteName}";
        var typeId = Terrain.TryGetId(TestTerrain.IdOf(key), out var existing) ? existing : Terrain.Register(TestTerrain.Define(key, spriteName, "", ".", Color.Gray, SpriteId: SpriteFormat.SpriteManifestEntry.IdFor(spriteName)));
        for (var x = minX; x < minX + width; x++)
        {
            for (var y = minY; y < minY + height; y++)
            {
                _floors[(x, y)] = typeId;
            }
        }
    }

    public void SetVisual(int entityId, EntityVisualView visual) => _visuals[entityId] = visual;

    public void SetStatus(int entityId, EntityStatusView status) => _statuses[entityId] = status;

    public void SetChargingAction(int entityId, ChargingActionView action) => _chargingActions[entityId] = action;

    public void CopyCells(int minX, int minY, int width, int height, int mapLayer, MapCellBuffer cells)
    {
        cells.Reset(minX, minY, width, height, mapLayer);
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                var position = new Vector3Int(minX + column, minY + row, mapLayer);
                if (IsOnMap(position))
                {
                    cells.Write(column + row * width, _floors.TryGetValue((position.X, position.Y), out var floor) ? floor : (ushort)0, 0, _walls.TryGetValue((position.X, position.Y), out var wall) ? wall : (ushort)0, 0);
                }
            }
        }
    }

    public bool IsOnMap(Vector3Int position) => position.X >= 0 && position.Y >= 0 && position.X < MapSize && position.Y < MapSize;

    public int GetBlockingEntityId(Vector3Int position) => _blockingByTile.TryGetValue((position.X, position.Y, position.Z), out var entityId) ? entityId : -1;

    public ReadOnlySpan<int> GetOccupants(Vector3Int position) =>
        _occupantsByTile.TryGetValue((position.X, position.Y, position.Z), out var occupants) ? occupants.ToArray() : [];

    public OccupiedCellScan GetOccupiedCellsIn(int minX, int minY, int maxXExclusive, int maxYExclusive, int mapLayer) =>
        _occupancy.GetOccupiedCellsIn(minX, minY, maxXExclusive, maxYExclusive, mapLayer);

    public OccupiedColumnScan GetOccupiedColumnsIn(int minX, int minY, int maxXExclusive, int maxYExclusive, byte layerMask) =>
        _occupancy.GetOccupiedColumnsIn(minX, minY, maxXExclusive, maxYExclusive, layerMask);

    public bool TryGetOccupant(int entityId, out OccupantView occupant) => _occupants.TryGetValue(entityId, out occupant);

    public bool TryGetTerrain(int x, int y, int layer, out TerrainView terrain) => throw new NotSupportedException();

    public bool TryGetStructure(int x, int y, int layer, out TerrainView structure) => throw new NotSupportedException();

    public bool TryGetVisual(int entityId, out EntityVisualView visual) => _visuals.TryGetValue(entityId, out visual);

    public EntityStatusView GetStatus(int entityId) => _statuses.TryGetValue(entityId, out var status) ? status : default;

    public bool TryGetChargingAction(int entityId, out ChargingActionView action) => _chargingActions.TryGetValue(entityId, out action);

    public float GetChargeFraction(int entityId) => throw new NotSupportedException();

    public EntityInteractionView GetInteraction(int entityId) => throw new NotSupportedException();

    public bool HasBeenOpened(int entityId) => throw new NotSupportedException();

    public DropReceiverKind FindDropReceiverAt(Vector3Int tile, out int receiverEntityId) => throw new NotSupportedException();

    /// <summary>Moves a 1x1 blocking occupant straight to (x, y).</summary>
    public void MoveBlocking(int entityId, int x, int y)
    {
        var occupant = _occupants[entityId];
        var from = occupant.Position;
        var to = new Vector3Int(x, y, from.Z);
        _occupants[entityId] = occupant with { Position = to };
        _occupantsByTile[(from.X, from.Y, from.Z)].Remove(entityId);
        _occupancy.RemoveOccupantEntityId(from, entityId);
        _blockingByTile.Remove((from.X, from.Y, from.Z));
        _occupancy.SetBlockingEntityId(from, -1);
        _occupantsByTile[(x, y, from.Z)] = [entityId];
        _occupancy.AddOccupantEntityId(to, entityId);
        _blockingByTile[(x, y, from.Z)] = entityId;
        _occupancy.SetBlockingEntityId(to, entityId);
    }

    private int Add(int x, int y, Vector2Byte size, NonBlockingKind kind, bool isDead, bool isBlocking, int layer)
    {
        var entityId = _occupants.Count + 1;
        _occupants[entityId] = new OccupantView(new Vector3Int(x, y, layer), size, kind, isDead);

        for (var tileX = x; tileX < x + size.X; tileX++)
        {
            for (var tileY = y; tileY < y + size.Y; tileY++)
            {
                if (!_occupantsByTile.TryGetValue((tileX, tileY, layer), out var occupants))
                {
                    _occupantsByTile[(tileX, tileY, layer)] = occupants = [];
                }

                occupants.Add(entityId);
                _occupancy.AddOccupantEntityId(new Vector3Int(tileX, tileY, layer), entityId);
                if (isBlocking)
                {
                    _blockingByTile[(tileX, tileY, layer)] = entityId;
                    _occupancy.SetBlockingEntityId(new Vector3Int(tileX, tileY, layer), entityId);
                }
            }
        }

        return entityId;
    }
}
