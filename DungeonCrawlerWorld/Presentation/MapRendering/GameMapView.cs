using Game.Views;
using SpriteFormat;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>The game's choice of how its map is seen: the projection and the scale it draws at.</summary>
/// <remarks>GameShell and the Workshop both read it from here, and nothing else names a concrete projection.</remarks>
public static class GameMapView
{
    /// <summary>Pixels a tile the game draws at.</summary>
    public const int TileScale = 36;

    public static ITileProjection Projection { get; } = new ThreeQuarterProjection();

    public static SpriteReachBox ReachBox => Projection.ReachBox;

    /// <summary>A camera over mapView in the game's projection, at the game's scale.</summary>
    public static TileMapCamera CameraOver(IMapViewQuery mapView) => new(new MapViewTileArea(mapView), Projection, TileScale);
}
