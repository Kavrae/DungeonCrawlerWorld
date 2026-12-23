using Game.Views;
using SpriteFormat;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>The game's choice of how its map is seen: the projection and the scale it draws at.</summary>
/// <remarks>GameShell and the Workshop both read it from here, and nothing else names a concrete projection. A tile is DefaultTileScale pixels wide unless the game is started with another (MapTileScaleArgument).</remarks>
public static class GameMapView
{
    /// <summary>Pixels wide a tile the game draws at, unless it is asked for another.</summary>
    public const int DefaultTileScale = 64;

    public static ITileProjection Projection { get; } = new IsometricProjection();

    public static SpriteReachBox ReachBox => Projection.ReachBox;

    /// <summary>How the game's projection places sprites, which the manifest is checked against.</summary>
    public static SpritePlacementRules PlacementRules => Projection.PlacementRules;

    /// <summary>How the camera follows the player.</summary>
    public static TileMapCameraFollowOptions PlayerFollow { get; } = new(DelaySeconds: 0.2f, EaseSeconds: 0.3f, MarginTiles: 2, WalkGapSeconds: 0.75f);

    /// <summary>A camera over mapView in the game's projection, at tileScale pixels a tile.</summary>
    public static TileMapCamera CameraOver(IMapViewQuery mapView, int tileScale = DefaultTileScale) => new(new MapViewTileArea(mapView), Projection, tileScale);
}
