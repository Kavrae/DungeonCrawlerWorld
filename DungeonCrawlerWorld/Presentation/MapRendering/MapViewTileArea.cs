using Engine.Math;
using Engine.Tiles;
using Game.Views;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>A map view as a camera reads it: its bounds, and whether a tile is on it at the bottom layer.</summary>
public sealed class MapViewTileArea(IMapViewQuery mapView) : ITileMapArea
{
    public MapBounds Bounds => mapView.Bounds;

    public bool IsOnMap(int x, int y) => mapView.IsOnMap(new Vector3Int(x, y, 0));
}
