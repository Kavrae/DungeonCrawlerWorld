namespace Game.Modules.Sight;

/// <summary>How lit the tiles around the player are, as PlayerSight asks: worked out over a rectangle, then read per tile.</summary>
/// <remarks>LightField is the game's; a test of sight alone gives one that lights everything.</remarks>
public interface ILightLevels
{
    /// <summary>The light level a tile must have to be seen.</summary>
    float SeenLightLevel { get; }

    /// <summary>Works out the light over the rectangle on layer again if anything that decides it may have changed.</summary>
    /// <returns>Whether any tile's light may have changed.</returns>
    bool Refresh(int minX, int minY, int width, int height, int layer);

    /// <summary>Forgets the rectangle: nothing is lit until the next Refresh.</summary>
    void Clear();

    /// <summary>How lit the tile is, from 0 to 1.</summary>
    float LevelAt(int x, int y, int layer);

    /// <summary>The tile's level and the colour of its light, in one look.</summary>
    LightSample LightAt(int x, int y, int layer);

    /// <summary>Whether the tile is lit enough to be seen.</summary>
    bool IsLit(int x, int y, int layer);

    /// <summary>How far, in tiles of Chebyshev distance from the footprint, the farthest tile lit enough to be seen lies: int.MaxValue when every tile may be, -1 when none is.</summary>
    int LitReachFrom(int footprintMinX, int footprintMinY, int footprintWidth, int footprintHeight);
}
