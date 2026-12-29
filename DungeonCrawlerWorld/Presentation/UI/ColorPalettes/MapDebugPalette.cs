using Microsoft.Xna.Framework;

namespace Presentation.UI.ColorPalettes;

/// <summary>Admin Mode's debug lines on the map, in colours the map gives no other meaning.</summary>
internal static class MapDebugPalette
{
    public static readonly Color NeighborhoodBorderColor = new(180, 140, 255);
    public static readonly Color LocalAreaColor = new(255, 235, 60);
    public static readonly Color LocalExitAreaColor = LocalAreaColor * 0.5f;
}
