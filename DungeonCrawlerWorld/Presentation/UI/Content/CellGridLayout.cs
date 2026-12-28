using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Presentation.UI.Content;

/// <summary>What the inventory and Actions grids share: cells laid out in reading order as many across as fit, the one under the pointer, the name search, and the window a grid closes with.</summary>
internal readonly record struct CellGridLayout(int Columns, Vector2 CellSize, float Gap)
{
    /// <summary>As many columns of cellSize as fit width, and never fewer than one.</summary>
    public static CellGridLayout Fitting(float width, Vector2 cellSize, float gap) =>
        new(System.Math.Max(1, (int)((width + gap) / (cellSize.X + gap))), cellSize, gap);

    /// <summary>Where the index-th cell goes.</summary>
    public Vector2 PositionOf(int index) => new(index % Columns * (CellSize.X + Gap), index / Columns * (CellSize.Y + Gap));

    /// <summary>The cell under the pointer, or null.</summary>
    public static TCell? HoveredOf<TCell>(List<TCell> cells)
        where TCell : Element
    {
        foreach (var cell in cells)
        {
            if (cell.IsPointerOver)
            {
                return cell;
            }
        }

        return null;
    }

    /// <summary>Whether name contains nameFilter, whatever the case; an empty filter matches everything.</summary>
    public static bool MatchesName(string nameFilter, string name) =>
        nameFilter.Length == 0 || name.Contains(nameFilter, StringComparison.OrdinalIgnoreCase);

    /// <summary>The outermost window holding hostWindow: the one actually closed, and so the only one whose Closed is raised.</summary>
    /// <remarks>A window torn down with its parent (ElementPoolService.CloseAllChildren) never raises its own.</remarks>
    public static Window RootWindowOf(Window hostWindow)
    {
        var root = hostWindow;
        while (root.ParentElement is Window parentWindow)
        {
            root = parentWindow;
        }

        return root;
    }
}
