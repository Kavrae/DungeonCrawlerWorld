using Game.Views;
using Presentation.MapRendering;
using SpriteFormat;
using UIEngine.TileMaps;

namespace Tests.Fixtures;

/// <summary>The 3/4 view at 36 pixels a tile, which the input, camera and window tests are written in: what they check is the same in any view, and their pixel and step arithmetic is this one's.</summary>
internal static class ThreeQuarterTestView
{
    public const int TileScale = 36;

    public static ITileProjection Projection { get; } = new ThreeQuarterProjection();

    public static SpriteReachBox ReachBox => Projection.ReachBox;

    public static TileMapCamera CameraOver(IMapViewQuery mapView) => new(new MapViewTileArea(mapView), Projection, TileScale);
}
