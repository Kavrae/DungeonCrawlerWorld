using Microsoft.Xna.Framework.Input;
using UIEngine.Input;

namespace UIEngine.UI.Selection;

/// <summary>The selected rows of a list whose rows can be moved and removed, by index: ListSelection's gestures, and the keys that act on every selected row.</summary>
/// <remarks>
/// <para>
/// Delete asks for the selected rows to be removed (RemoveRequested) and Ctrl+Up/Down for them to be moved
/// (MoveRequested), in place of ListSelection's Ctrl+Up/Down, which moves only the focus. With none selected they do
/// nothing, and are still taken, so neither ever acts on what is around the list.
/// </para>
/// <para>
/// A row is its index, so the owner says what became of the rows whenever they change: Moved, Removed, or SetRows when it
/// can't tell, which selects nothing rather than whatever now stands at the same index.
/// </para>
/// </remarks>
public sealed class EditableRowSelection
{
    private readonly ListSelection<int> _selection = new() { Mode = SelectionMode.Multiple };

    private IReadOnlyList<int> _shownRows = [];

    public EditableRowSelection()
    {
        _selection.Changed += () => Changed?.Invoke();
    }

    /// <summary>Raised after the selected rows or the focused row changed.</summary>
    public event Action? Changed;

    /// <summary>Raised by Delete with the selected rows, ascending.</summary>
    public event Action<IReadOnlyList<int>>? RemoveRequested;

    /// <summary>Raised by Ctrl+Up (-1) and Ctrl+Down (1) with the selected rows, ascending, when they can all move.</summary>
    public event Action<IReadOnlyList<int>, int>? MoveRequested;

    /// <summary>How many rows the list has, shown or not.</summary>
    public int RowCount { get; private set; }

    /// <summary>The selected rows, ascending.</summary>
    public IReadOnlyList<int> SelectedRows => [.. _selection.Selected.Order()];

    /// <summary>The row keys move from, selected or not; null for none.</summary>
    public int? FocusedRow => _selection.HasFocused ? _selection.Focused : null;

    public bool IsSelected(int row) => _selection.IsSelected(row);

    /// <summary>Whether row's focus needs a mark of its own: it is focused, and isn't simply the one selected row.</summary>
    public bool ShowsFocusOn(int row) => FocusedRow == row && !(_selection.Count == 1 && _selection.IsSelected(row));

    /// <summary>Starts again over count rows, none selected.</summary>
    public void SetRows(int count)
    {
        RowCount = count;
        _shownRows = [.. Enumerable.Range(0, count)];
        _selection.Clear();
    }

    /// <summary>Limits the gestures to rows, ascending -- those the list shows -- and lets go of any other; a focus let go moves to the first row still selected.</summary>
    public void ShowOnly(IReadOnlyList<int> rows)
    {
        _shownRows = rows;
        _selection.Keep(rows.Contains);
        if (!_selection.HasFocused && _selection.Count > 0)
        {
            _selection.ContextClick(_selection.Selected.Min());
        }
    }

    /// <summary>What a button on row acts on: every selected row when row is one of them, else row alone.</summary>
    public IReadOnlyList<int> RowsActedOnFrom(int row) => IsSelected(row) ? SelectedRows : [row];

    public void Click(int row, KeyModifiers modifiers) => _selection.Click(row, modifiers, _shownRows);

    /// <summary>Whether key, pressed with modifiers on the focused list, is one of its keys; if so it is done.</summary>
    public bool HandleKey(Keys key, KeyModifiers modifiers, int rowsPerPage)
    {
        switch (key)
        {
            case Keys.Delete:
                if (_selection.Count > 0)
                {
                    RemoveRequested?.Invoke(SelectedRows);
                }

                return true;
            case Keys.Up or Keys.Down when modifiers == KeyModifiers.Control:
                var step = key == Keys.Up ? -1 : 1;
                var rows = SelectedRows;
                if (ListRowMoves.CanMove(rows, RowCount, step))
                {
                    MoveRequested?.Invoke(rows, step);
                }

                return true;
            case Keys.A when modifiers == KeyModifiers.Control:
                return _selection.SelectAll(_shownRows);
            case Keys.Space when modifiers == KeyModifiers.Control:
                _selection.ToggleFocused();
                return true;
            case Keys.Escape:
                return _selection.CollapseToFocused();
            default:
                return _selection.TryMoveByKey(key, modifiers, _shownRows, rowsPerPage, out _);
        }
    }

    /// <summary>Follows rows moved by step (ListRowMoves): what was selected and focused still is, where it now stands.</summary>
    public void Moved(IReadOnlyList<int> rows, int step)
    {
        var oldRows = Enumerable.Range(0, RowCount).ToList();
        ListRowMoves.Move(oldRows, rows, step);
        Follow(oldRows, FocusedRow is { } focused ? oldRows.IndexOf(focused) : null);
    }

    /// <summary>Follows rows removed: what else was selected still is, and a removed focused row leaves the focus, selecting nothing, on the row now in its place.</summary>
    public void Removed(IReadOnlyList<int> rows)
    {
        var oldRows = Enumerable.Range(0, RowCount).ToList();
        ListRowMoves.Remove(oldRows, rows);
        int? newFocus = null;
        if (FocusedRow is { } focused && oldRows.Count > 0)
        {
            newFocus = System.Math.Min(oldRows.Count(row => row < focused), oldRows.Count - 1);
        }

        Follow(oldRows, newFocus);
    }

    /// <param name="oldRows">The row each row now shown was before.</param>
    private void Follow(IReadOnlyList<int> oldRows, int? newFocus)
    {
        var selected = Enumerable.Range(0, oldRows.Count).Where(row => _selection.IsSelected(oldRows[row])).ToList();
        SetRows(oldRows.Count);
        if (newFocus is not { } focus)
        {
            return;
        }

        _selection.Replace(selected, focus);
        if (!selected.Contains(focus))
        {
            _selection.Unselect(focus);
        }
    }
}
