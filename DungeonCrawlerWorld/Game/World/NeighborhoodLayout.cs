using Engine.Math;
using Game.Modules.Core.Components;
using Game.Terrain;

namespace Game.World;

/// <summary>One neighborhood's terrain and structures, written before the neighborhood is part of the map, then handed to Map.LoadNeighborhood whole.</summary>
/// <remarks>
/// Made by Map.CreateLayout. It is its own set of stores, not a view onto the map, so it can be filled
/// on a worker thread while the map is in use. Positions are world coordinates inside the neighborhood.
/// </remarks>
public sealed class NeighborhoodLayout
{
    internal NeighborhoodLayout(int cellX, int cellY, MapNeighborhood neighborhoodCellStores)
    {
        CellX = cellX;
        CellY = cellY;
        NeighborhoodCellStores = neighborhoodCellStores;
    }

    public int CellX { get; }

    public int CellY { get; }

    /// <summary>The first column it covers.</summary>
    public int MinX => Neighborhoods.OriginOf(CellX);

    /// <summary>The first row it covers.</summary>
    public int MinY => Neighborhoods.OriginOf(CellY);

    /// <summary>One past the last column: a neighborhood cut off by a bounded map's edge is narrower.</summary>
    public int MaxX => MinX + NeighborhoodCellStores.Width;

    /// <summary>One past the last row.</summary>
    public int MaxY => MinY + NeighborhoodCellStores.Height;

    /// <summary>The seed it is generated from, which every cell's look is picked from (CellSeeds).</summary>
    public int LayoutSeed => NeighborhoodCellStores.LayoutSeed;

    /// <summary>How many MapLayers it covers: the map's depth.</summary>
    public int Depth => NeighborhoodCellStores.StructureTypeIds.Length / NeighborhoodCellStores.PlaneSize;

    /// <summary>The per-cell stores (terrain, structures, and the still-empty occupant indexes) this layout writes and the map takes over when the neighborhood loads.</summary>
    internal MapNeighborhood NeighborhoodCellStores { get; }

    public TerrainCell GetTerrain(int x, int y, TerrainLayer terrainLayer)
    {
        var terrainIndex = Map.TerrainIndex(NeighborhoodCellStores, x, y, terrainLayer);
        return new TerrainCell(NeighborhoodCellStores.TerrainTypeIds[terrainIndex]);
    }

    public void SetTerrain(int x, int y, TerrainLayer terrainLayer, TerrainCell terrainCell)
    {
        var terrainIndex = Map.TerrainIndex(NeighborhoodCellStores, x, y, terrainLayer);
        NeighborhoodCellStores.TerrainTypeIds[terrainIndex] = terrainCell.TypeId;
    }

    public void SetStructure(Vector3Int position, TerrainCell structureCell)
    {
        var structureIndex = Map.CellIndex(NeighborhoodCellStores, position);
        NeighborhoodCellStores.StructureTypeIds[structureIndex] = structureCell.TypeId;
        NeighborhoodCellStores.SightBlockingBits = null;
    }

    /// <summary>The registry the sight-blocking bits were built with, if BuildSightBlockingBits has run.</summary>
    internal TerrainRegistry? SightBlockingTerrain { get; private set; }

    /// <summary>Builds the bit per cell Map.BlocksSight reads, from the structures as they are now: on the worker that planned the layout, so loading it builds nothing on the main thread.</summary>
    /// <remarks>Call it once the structures are final; a structure set after it is not in the bits.</remarks>
    public void BuildSightBlockingBits(TerrainRegistry terrain)
    {
        NeighborhoodCellStores.SightBlockingBits = Map.SightBlockingBitsOf(NeighborhoodCellStores, terrain);
        SightBlockingTerrain = terrain;
    }
}
