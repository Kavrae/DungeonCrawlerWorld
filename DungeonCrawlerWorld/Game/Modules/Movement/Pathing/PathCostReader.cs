using Engine.Math;
using Engine.Tiles;
using Game.Modules.Auras;
using Game.World;

namespace Game.Modules.Movement.Pathing;

/// <summary>What entering a tile costs a path: its floor's PathCost times that of every aura the field holds there, never below PathCosts.Minimum.</summary>
/// <remarks>
/// <para>
/// Only the field's auras count: a pulse source moves with its carrier, which will be elsewhere by the time the walker
/// arrives (IMPLEMENTATION-NOTES "Pathfinding and click-to-move").
/// </para>
/// <para>
/// PrepareForSearch is called with each search's area before it: it gathers the auras that came into the field since the
/// last, finds the cheapest tile there, and starts a cost cache over the area, so a tile's cost is worked out once per
/// search however many footprints cover it. One reader serves one search at a time.
/// </para>
/// </remarks>
public sealed class PathCostReader(Game.World.World world, AuraField auraField, AuraCatalog auras)
{
    private readonly List<(byte AuraId, float Cost)> _aurasWithCost = [];
    private float[] _cachedCosts = [];
    private uint[] _cachedGenerations = [];
    private uint _generation;
    private GridPathArea _area;

    /// <summary>The least a tile in the coming search's area can cost: never more than neutral, never less than PathCosts.Minimum.</summary>
    public float CheapestCost { get; private set; } = PathCosts.Neutral;

    /// <summary>Gathers the auras in the field whose cost isn't neutral, finds the cheapest a tile in area costs, and starts the area's cost cache.</summary>
    /// <remarks>
    /// The search's estimate is scaled by CheapestCost (GridPathSearch), so one cheap tile anywhere would weaken every
    /// search: the area's own tiles are read for it, and only when a cheap terrain or aura is in the session at all.
    /// </remarks>
    public void PrepareForSearch(GridPathArea area)
    {
        StartCache(area);
        GatherAurasWithCost();
        if (CheapestCost < PathCosts.Neutral)
        {
            CheapestCost = CheapestTileInArea();
        }
    }

    /// <summary>What entering tile costs, before the floor at PathCosts.Minimum: its floor's cost times every field aura's reaching it, read once per search inside its area.</summary>
    public float CostOfTile(Vector3Int tile)
    {
        if (!_area.Contains(tile))
        {
            return ReadCostOfTile(tile);
        }

        var index = ((tile.Y - _area.MinY) * _area.Width) + (tile.X - _area.MinX);
        if (_cachedGenerations[index] != _generation)
        {
            _cachedCosts[index] = ReadCostOfTile(tile);
            _cachedGenerations[index] = _generation;
        }

        return _cachedCosts[index];
    }

    private void StartCache(GridPathArea area)
    {
        _area = area;
        if (_cachedCosts.Length < area.TileCount)
        {
            var capacity = System.Math.Max(area.TileCount, _cachedCosts.Length * 2);
            _cachedCosts = new float[capacity];
            _cachedGenerations = new uint[capacity];
            _generation = 0;
        }

        _generation++;
        if (_generation == 0)
        {
            Array.Clear(_cachedGenerations);
            _generation = 1;
        }
    }

    private void GatherAurasWithCost()
    {
        _aurasWithCost.Clear();
        var cheapestAuraProduct = PathCosts.Neutral;
        foreach (var auraId in auraField.AuraIdsInField)
        {
            var cost = auras.Get(auraId).PathCost;
            if (cost != PathCosts.Neutral)
            {
                _aurasWithCost.Add((auraId, cost));
                cheapestAuraProduct *= System.Math.Min(cost, PathCosts.Neutral);
            }
        }

        CheapestCost = System.Math.Max(PathCosts.Minimum, System.Math.Min(PathCosts.Neutral, world.Terrain.CheapestPathCost) * cheapestAuraProduct);
    }

    private float CheapestTileInArea()
    {
        var cheapest = PathCosts.Neutral;
        for (var y = _area.MinY; y < _area.MinY + _area.Height; y++)
        {
            for (var x = _area.MinX; x < _area.MinX + _area.Width; x++)
            {
                var tile = new Vector3Int(x, y, _area.Layer);
                if (world.IsOnMap(tile))
                {
                    cheapest = System.Math.Min(cheapest, CostOfTile(tile));
                }
            }
        }

        return System.Math.Max(PathCosts.Minimum, cheapest);
    }

    private float ReadCostOfTile(Vector3Int tile)
    {
        var cost = Map.TerrainLayerFor(tile.Z) is { } terrainLayer
            ? world.Terrain.PathCost(world.Map.GetTerrain(tile.X, tile.Y, terrainLayer).TypeId)
            : PathCosts.Neutral;

        if (_aurasWithCost.Count == 0 || !auraField.AnyAuraReaches(tile))
        {
            return cost;
        }

        foreach (var (auraId, auraCost) in _aurasWithCost)
        {
            if (auraField.GetTotalPowerAt(tile, auraId) > 0)
            {
                cost *= auraCost;
            }
        }

        return cost;
    }
}
