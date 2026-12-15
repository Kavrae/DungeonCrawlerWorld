using Engine.Tiles;

namespace UIEngine.TileMaps;

/// <summary>What a tile map camera reads of the map it shows: the rectangle around it and which tiles are on it.</summary>
public interface ITileMapArea
{
    MapBounds Bounds { get; }

    bool IsOnMap(int x, int y);
}
