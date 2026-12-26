namespace UIEngine.UI.Selection;

/// <summary>The move up, move down and remove buttons of an editable list's row, kept to what a press on them would do.</summary>
public static class EditableRowButtons
{
    /// <summary>Enables the buttons as rows, those a press acts on (EditableRowSelection.RowsActedOnFrom), allow in a list of count, with a tooltip counting them when there are several.</summary>
    public static void Show(IReadOnlyList<int> rows, int count, Button moveUp, Button moveDown, Button remove)
    {
        moveUp.Enabled = ListRowMoves.CanMove(rows, count, -1);
        moveDown.Enabled = ListRowMoves.CanMove(rows, count, 1);
        var isSeveral = rows.Count > 1;
        moveUp.TooltipText = isSeveral ? $"Move the {rows.Count} selected rows up" : null;
        moveDown.TooltipText = isSeveral ? $"Move the {rows.Count} selected rows down" : null;
        remove.TooltipText = isSeveral ? $"Remove the {rows.Count} selected rows" : null;
    }
}
