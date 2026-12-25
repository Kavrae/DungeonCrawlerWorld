using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using UIEngine.Geometry;

namespace Presentation.UI.Details;

/// <summary>Where a comparison puts things: each grid window shrunk into one row along the top, null for one the row has no room for.</summary>
/// <param name="ComparisonMaximumHeight">How tall the Comparison window may grow before it scrolls: down to the bottom of the usable area.</param>
public sealed record ComparisonLayoutPlan(IReadOnlyList<Rectangle?> GridWindows, Vector2 ComparisonPosition, float ComparisonMaximumHeight);

/// <summary>Plans a comparison's screen: the grid windows shrunk side by side along the top, centred, and the Comparison window centred below them.</summary>
/// <remarks>
/// The grid windows take the height left once the Comparison window's budget (ComparisonChrome.HeightBudget) is kept
/// below them, in whole rows of cells and never fewer than ComparisonChrome.MinimumGridRows, nor taller than they are
/// now. Their widths are kept, except that the widest is narrowed as far as ComparisonChrome.MinimumNarrowedGridWindowWidth
/// when that lets every window into the row. The row takes the required window first, then the rest in the order given, while they fit
/// across the usable area; a window that doesn't fit is left where it is (null). The row keeps the order given, whichever
/// were taken. Everything is centred across the screen and kept inside the usable area, which leaves out the HUD the
/// comparison must not cover (the hotbar below, the sidebar at the side).
/// </remarks>
public static class ComparisonLayout
{
    /// <param name="requiredIndex">The window the row takes before any other (the one holding what is compared), or -1 for none.</param>
    public static ComparisonLayoutPlan Plan(Vector2 screenSize, Rectangle usableArea, float comparisonWidth, IReadOnlyList<Vector2> gridWindowSizes, int requiredIndex = -1)
    {
        gridWindowSizes = NarrowedToFit(gridWindowSizes, usableArea.Width);
        var taken = new bool[gridWindowSizes.Count];
        var takenCount = 0;
        var rowWidth = 0f;
        foreach (var index in TakingOrder(gridWindowSizes.Count, requiredIndex))
        {
            var widthWithThis = rowWidth + (takenCount == 0 ? 0f : ComparisonChrome.Gap) + gridWindowSizes[index].X;
            if (widthWithThis <= usableArea.Width)
            {
                taken[index] = true;
                takenCount++;
                rowWidth = widthWithThis;
            }
        }

        var gridHeight = GridHeightFor(usableArea);
        var gridWindows = new Rectangle?[gridWindowSizes.Count];
        var x = CentredX(screenSize, usableArea, rowWidth);
        var tallestGridWindow = 0f;
        for (var index = 0; index < gridWindowSizes.Count; index++)
        {
            if (!taken[index])
            {
                continue;
            }

            var size = new Vector2(gridWindowSizes[index].X, System.Math.Min(gridHeight, gridWindowSizes[index].Y));
            gridWindows[index] = new Rectangle((int)MathF.Round(x), usableArea.Top, (int)size.X, (int)size.Y);
            tallestGridWindow = System.Math.Max(tallestGridWindow, size.Y);
            x += size.X + ComparisonChrome.Gap;
        }

        var comparisonTop = takenCount == 0 ? usableArea.Top : usableArea.Top + tallestGridWindow + ComparisonChrome.Gap;
        var comparisonPosition = new Vector2(MathF.Round(CentredX(screenSize, usableArea, comparisonWidth)), comparisonTop);
        return new ComparisonLayoutPlan(gridWindows, comparisonPosition, System.Math.Max(0f, usableArea.Bottom - comparisonTop));
    }

    /// <summary>sizes with the widest narrowed by what the row is short of, or sizes as they are when they fit or that would make it too narrow.</summary>
    private static IReadOnlyList<Vector2> NarrowedToFit(IReadOnlyList<Vector2> sizes, float usableWidth)
    {
        var excess = sizes.Sum(static size => size.X) + System.Math.Max(0, sizes.Count - 1) * ComparisonChrome.Gap - usableWidth;
        if (excess <= 0f)
        {
            return sizes;
        }

        var narrowed = sizes.ToArray();
        var widest = Array.FindIndex(narrowed, size => size.X == narrowed.Max(static other => other.X));
        var width = MathF.Floor(narrowed[widest].X - excess);
        if (width < ComparisonChrome.MinimumNarrowedGridWindowWidth)
        {
            return sizes;
        }

        narrowed[widest].X = width;
        return narrowed;
    }

    /// <summary>The indexes in the order the row considers them: requiredIndex first, then the rest in order.</summary>
    private static IEnumerable<int> TakingOrder(int count, int requiredIndex)
    {
        if (requiredIndex >= 0 && requiredIndex < count)
        {
            yield return requiredIndex;
        }

        for (var index = 0; index < count; index++)
        {
            if (index != requiredIndex)
            {
                yield return index;
            }
        }
    }

    /// <summary>The grid windows' height: what is left above the Comparison window's budget, in whole rows, never under the minimum.</summary>
    private static float GridHeightFor(Rectangle usableArea)
    {
        var heightLeft = usableArea.Height - ComparisonChrome.Gap - ComparisonChrome.HeightBudget;
        var rows = (int)MathF.Floor((heightLeft - ComparisonChrome.GridWindowFixedHeight) / ComparisonChrome.GridRowHeight);
        return ComparisonChrome.GridWindowHeight(System.Math.Max(ComparisonChrome.MinimumGridRows, rows));
    }

    /// <summary>The left of something width wide centred across the screen, moved inside the usable area.</summary>
    private static float CentredX(Vector2 screenSize, Rectangle usableArea, float width) =>
        RectangleClamp.ClampInside(new Vector2((screenSize.X - width) / 2f, usableArea.Top), new Vector2(width, 0f), usableArea).X;
}
