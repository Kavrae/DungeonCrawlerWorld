using Microsoft.Xna.Framework;

namespace UIEngine.UI;

/// <summary>How fast a list scrolls while a drag is held near its top or bottom edge.</summary>
public static class EdgeScroll
{
    /// <summary>How near an edge scrolling starts, and how far past it scrolling goes on; at most a quarter of a short list's height inside.</summary>
    public const float ZoneHeight = 32f;

    private const float SlowestPixelsPerSecond = 120f;
    private const float FastestPixelsPerSecond = 900f;

    /// <summary>The speed at y in a list from top to bottom: negative up, positive down, 0 away from the edges. Fastest at the edge and past it.</summary>
    public static float PixelsPerSecond(float y, float top, float bottom)
    {
        var zoneHeight = MathF.Min(ZoneHeight, (bottom - top) / 4f);
        if (zoneHeight <= 0f || y < top - ZoneHeight || y > bottom + ZoneHeight)
        {
            return 0f;
        }

        return SpeedAt((top + zoneHeight - y) / zoneHeight) * -1f + SpeedAt((y - (bottom - zoneHeight)) / zoneHeight);
    }

    private static float SpeedAt(float depth) =>
        depth <= 0f ? 0f : MathHelper.Lerp(SlowestPixelsPerSecond, FastestPixelsPerSecond, MathF.Min(depth, 1f));
}
