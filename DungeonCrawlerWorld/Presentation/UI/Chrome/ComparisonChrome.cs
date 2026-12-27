using Microsoft.Xna.Framework;
using Presentation.UI.Content;

namespace Presentation.UI.Chrome;

/// <summary>How a comparison lays the screen out: the grid windows shrunk in a row along the top, the Comparison window below (ComparisonLayout).</summary>
/// <remarks>The numbers come from measuring every built-in pair (IMPLEMENTATION-NOTES "Comparison window").</remarks>
public static class ComparisonChrome
{
    /// <summary>Between the row of grid windows and the Comparison window, and between the grid windows.</summary>
    public const float Gap = 8f;

    /// <summary>Above the row of grid windows: less than the HUD's margin, so that three rows of cells leave the Comparison window HeightBudget's worst pair on a 900 pixel tall screen.</summary>
    public const float TopMargin = 24f;

    /// <summary>One column's width: two of them fit a 1600 pixel wide screen, which two of the inventory's width would not.</summary>
    public const float ColumnWidth = 613f;

    /// <summary>The narrowest a grid window is made so that the rest fit in the row beside it.</summary>
    public const float MinimumNarrowedGridWindowWidth = 613f;

    /// <summary>The height kept for the Comparison window when the grid windows are sized: the tallest built-in pair with its top row, and a little more.</summary>
    public const float HeightBudget = 500f;

    /// <summary>The fewest rows of cells a shrunk grid window shows.</summary>
    public const int MinimumGridRows = 3;

    /// <summary>What a grid window holds besides its rows of cells: title, toolbar, filter row, currency row and padding.</summary>
    public const float GridWindowFixedHeight = 118f;

    /// <summary>One row of icon cells and the gap below it.</summary>
    public static float GridRowHeight => InventoryGridContent.CellSize.Y + InventoryGridContent.CellGap;

    /// <summary>A grid window's height showing rows rows of cells.</summary>
    public static float GridWindowHeight(int rows) => GridWindowFixedHeight + rows * GridRowHeight;

    /// <summary>The part of a screen of screenSize a comparison may cover: below TopMargin, right of the menu sidebar, left of the right margin, and above the space kept for the hotbar fully expanded.</summary>
    public static Rectangle UsableArea(Vector2 screenSize)
    {
        var left = MenuSidebarChrome.Position.X + HotbarContent.MenuSidebarSize.X + Gap;
        var top = TopMargin;
        var right = screenSize.X - HudChrome.Margin.X;
        var bottom = HotbarContent.ComputeBottomCenteredPosition(HotbarContent.MaximumSize, screenSize).Y;
        return new Rectangle((int)MathF.Ceiling(left), (int)top, (int)System.Math.Max(0f, right - left), (int)System.Math.Max(0f, bottom - top));
    }
}
