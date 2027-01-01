using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using UIEngine.Geometry;

namespace Presentation.UI.Options;

/// <summary>Where the options menu and the window beside it go.</summary>
public sealed record OptionsMenuLayoutPlan(Vector2 MenuPosition, Vector2 WindowPosition);

/// <summary>Plans the options menu's place on the screen: centred while alone, and moved left only as far as the window at its right needs.</summary>
public static class OptionsMenuLayout
{
    /// <summary>Where the menu opens: the middle of the screen.</summary>
    public static Vector2 Centre(Vector2 screenSize, Vector2 menuSize) =>
        Vector2.Max(Vector2.Zero, Rounded((screenSize - menuSize) / 2f));

    /// <summary>The widest a window can be and still fit beside the menu.</summary>
    public static float WidestBeside(Vector2 screenSize, Vector2 menuSize) =>
        screenSize.X - menuSize.X - OptionsMenuChrome.WindowGap - 2f * OptionsMenuChrome.ScreenMargin;

    /// <summary>Where the menu, now at menuPosition, and a window opening at its right go.</summary>
    /// <remarks>
    /// The window is centred on the menu vertically. On a screen too narrow for both, the menu stops at the left edge and the
    /// window, kept on the screen, covers part of it.
    /// </remarks>
    public static OptionsMenuLayoutPlan Plan(Vector2 screenSize, Vector2 menuPosition, Vector2 menuSize, Vector2 windowSize)
    {
        var margin = OptionsMenuChrome.ScreenMargin;
        var rightmostMenuX = screenSize.X - margin - windowSize.X - OptionsMenuChrome.WindowGap - menuSize.X;
        var menuX = System.Math.Max(margin, System.Math.Min(menuPosition.X, rightmostMenuX));
        var windowPosition = new Vector2(
            menuX + menuSize.X + OptionsMenuChrome.WindowGap,
            menuPosition.Y + (menuSize.Y - windowSize.Y) / 2f);
        return new OptionsMenuLayoutPlan(
            Rounded(new Vector2(menuX, menuPosition.Y)),
            RectangleClamp.ClampInside(Rounded(windowPosition), windowSize, screenSize));
    }

    private static Vector2 Rounded(Vector2 position) => new(MathF.Round(position.X), MathF.Round(position.Y));
}
