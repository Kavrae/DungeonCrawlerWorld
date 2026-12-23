namespace UIEngine.TileMaps;

/// <summary>What a wall tile is drawn as in a view: which of a wall's pictures it uses.</summary>
public enum TileWallStyle : byte
{
    /// <summary>A face standing on the wall's tile and a top over the tiles above it.</summary>
    FacesAndTops,

    /// <summary>Slabs and pillars just inside the wall's open sides (TileWallLayout), on a tile with no floor of its own.</summary>
    SlabsOnOpenSides,
}
