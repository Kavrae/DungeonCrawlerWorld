namespace UIEngine.UI.Selection;

/// <summary>Moving and removing several rows of a list as one change: rows are their indexes, ascending, and a move takes every one of them a row up (step -1) or down (step 1).</summary>
/// <remarks>The rows move as a block: they keep their order and the gaps between them, and when any one of them has no room none moves.</remarks>
public static class ListRowMoves
{
    /// <summary>Whether every one of rows can move by step in a list of count; false for no rows.</summary>
    public static bool CanMove(IReadOnlyList<int> rows, int count, int step) =>
        rows.Count > 0 && rows[0] + step >= 0 && rows[^1] + step < count;

    /// <summary>Moves rows of items by step; nothing when they can't (CanMove).</summary>
    public static void Move<T>(IList<T> items, IReadOnlyList<int> rows, int step)
    {
        if (step is not (-1 or 1))
        {
            throw new ArgumentOutOfRangeException(nameof(step), step, "Rows move one place at a time: -1 or 1.");
        }

        if (!CanMove(rows, items.Count, step))
        {
            return;
        }

        for (var position = 0; position < rows.Count; position++)
        {
            var from = rows[step < 0 ? position : rows.Count - 1 - position];
            var item = items[from];
            items.RemoveAt(from);
            items.Insert(from + step, item);
        }
    }

    /// <summary>Takes rows out of items.</summary>
    public static void Remove<T>(IList<T> items, IReadOnlyList<int> rows)
    {
        for (var position = rows.Count - 1; position >= 0; position--)
        {
            items.RemoveAt(rows[position]);
        }
    }
}
