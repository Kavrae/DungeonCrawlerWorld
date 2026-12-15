using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Tests.UIEngine.TileMaps;

/// <summary>Footprints as the 3/4 view draws them, for tests of what is placed on one.</summary>
internal static class TestFootprints
{
    private static readonly ThreeQuarterProjection Projection = new();

    public static TileFootprintScreen At(Vector2 topLeft, Point tiles, float tilePixels) =>
        Projection.FootprintOnScreen(Projection.TransformFor(tilePixels).Translated(topLeft), Point.Zero, tiles);
}
