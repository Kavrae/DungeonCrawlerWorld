namespace SpriteFormat;

/// <summary>Where a placed sprite draws relative to its footprint, in tiles: sized by its pixels per tile, scaled with its footprint, its pivot on the footprint's bottom-centre, and kept inside the reach box.</summary>
/// <remarks>
/// Placement is authored for a 1x1 footprint (manifest load checks it fits the reach box there), and a larger footprint draws
/// the same art scaled per axis -- what stretching already does -- so a 2x2 or 3x3 creature is the same picture, bigger, and a
/// 1x2 ghost keeps its shape. Scaling up can carry a sprite out of the reach box, which the map's row walk overscans by exactly,
/// so it is then shrunk uniformly about its pivot until it fits: never clipped, never drawn where the walk can't reach. A sprite
/// with no placement fills its footprint. At 1x1 nothing is shrunk: an entry must already fit there, so a tool's preview shows a
/// breach at its true size instead of hiding it inside the box.
/// </remarks>
public static class SpritePlacementTiles
{
    /// <summary>Where the sprite draws, in frame's units.</summary>
    /// <param name="placement">Null fills the footprint.</param>
    public static SpriteTileArea DrawnTiles(SpritePlacementFrame frame, int sourceWidth, int sourceHeight, SpritePlacement? placement)
    {
        if (placement is not { } placed)
        {
            return frame.Footprint;
        }

        var scaleX = frame.ScaleX / placed.PixelsPerTile;
        var scaleY = frame.ScaleY / placed.PixelsPerTile;

        var extentLeft = placed.PivotX * scaleX;
        var extentRight = (sourceWidth - placed.PivotX) * scaleX;
        var extentAbove = placed.PivotY * scaleY;
        var extentBelow = (sourceHeight - placed.PivotY) * scaleY;

        var shrink = 1f;
        if (frame.ShrinksToFit)
        {
            shrink = Fit(shrink, extentLeft, frame.PivotX - frame.Room.Left);
            shrink = Fit(shrink, extentRight, frame.Room.Right - frame.PivotX);
            shrink = Fit(shrink, extentAbove, frame.PivotY - frame.Room.Top);
            shrink = Fit(shrink, extentBelow, frame.Room.Bottom - frame.PivotY);
        }

        return new SpriteTileArea(frame.PivotX - extentLeft * shrink, frame.PivotY - extentAbove * shrink, frame.PivotX + extentRight * shrink, frame.PivotY + extentBelow * shrink);
    }

    private static float Fit(float shrink, float extent, float room) =>
        extent > 0 && extent > room ? Math.Min(shrink, Math.Max(0, room) / extent) : shrink;
}
