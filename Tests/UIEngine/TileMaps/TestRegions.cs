using Microsoft.Xna.Framework;
using UIEngine.TileMaps;

namespace Tests.UIEngine.TileMaps;

/// <summary>Regions as the 3/4 view fills them, for tests of what walks one.</summary>
internal static class TestRegions
{
    /// <summary>The grid of columns by rows whose top-left tile is scroll, widened by overscan.</summary>
    public static TileRegion Around(Point scroll, int columns, int rows, TileOverscan overscan = default)
    {
        var region = new TileRegion();
        region.SetRectangle(scroll.X - overscan.Left, scroll.Y - overscan.Above, scroll.X + columns + overscan.Right, scroll.Y + rows + overscan.Below);
        return region;
    }
}
