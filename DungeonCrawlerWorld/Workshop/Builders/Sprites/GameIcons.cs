using Microsoft.Xna.Framework;

namespace Builders.Sprites;

/// <summary>How the game shows icons: the sizes it draws them at, and the greys they stand on, for previewing a sprite's sizes.</summary>
public static class GameIcons
{
    /// <summary>The sizes in pixels, smallest first: text, characteristics, currency, the HUD, framed and plain grid cells, details, the hotbar, and the container and inspection windows.</summary>
    public static IReadOnlyList<int> DrawnPixels { get; } = [14, 20, 21, 24, 27, 32, 36, 44, 48, 80];

    /// <summary>A panel's grey, then a cell's.</summary>
    public static IReadOnlyList<Color> Backgrounds { get; } = [new(45, 45, 45), new(90, 90, 90)];
}
