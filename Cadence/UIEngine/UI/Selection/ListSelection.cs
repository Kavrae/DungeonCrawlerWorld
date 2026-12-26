using System.Diagnostics.CodeAnalysis;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;

namespace UIEngine.UI.Selection;

/// <summary>Whether a list selects one item at a time or several.</summary>
public enum SelectionMode
{
    Single,
    Multiple,
}

/// <summary>What a list has selected: the items, the anchor a range starts from and the focused item keys move from, changed by the standard list gestures.</summary>
/// <remarks>
/// <para>
/// The selection holds no list: each gesture is given the items in the order shown, so a filter, a search or a sort never
/// leaves it out of date, and an item the list no longer shows stays selected until the owner lets it go (Keep).
/// </para>
/// <para>
/// The gestures (Click, TryMoveByKey, SelectAll, ToggleFocused, CollapseToFocused, ContextClick) are those of Windows
/// Explorer and the WPF and WinForms lists: a click selects one item; Ctrl+click toggles one, keeping the rest; Shift+click
/// selects the range from the anchor, replacing the selection; Ctrl+Shift+click adds it. The list's keys move as
/// ListKeyNavigation says, selecting only the item reached; with Shift they select the range from the anchor, with Ctrl
/// they move the focus only, with both they add the range. In Single mode every gesture selects one item, whatever is held.
/// </para>
/// <para>
/// The anchor is the last item a gesture chose without Shift. Changed is raised once per gesture that changed anything,
/// never per item.
/// </para>
/// </remarks>
public sealed class ListSelection<TItem>(IEqualityComparer<TItem>? comparer = null)
    where TItem : notnull
{
    private readonly IEqualityComparer<TItem> _comparer = comparer ?? EqualityComparer<TItem>.Default;

    private readonly HashSet<TItem> _selected = new(comparer ?? EqualityComparer<TItem>.Default);

    private bool _changed;

    /// <summary>Whether Focused is an item: a value type's default can't be told from one.</summary>
    private bool _hasFocus;

    /// <summary>Whether Anchor is an item, as _hasFocus is for Focused.</summary>
    private bool _hasAnchor;

    /// <summary>Raised once after a gesture or call that changed the selected items, the focus or the anchor.</summary>
    public event Action? Changed;

    /// <summary>Single by default; turning to Single keeps only the focused item, when it is selected.</summary>
    public SelectionMode Mode
    {
        get;
        set
        {
            field = value;
            if (value == SelectionMode.Single && _selected.Count > 1)
            {
                Collapse(TryGetFocused(out var focused) && _selected.Contains(focused) ? focused : _selected.First());
                RaiseIfChanged();
            }
        }
    }

    /// <summary>Whether Mode is Multiple.</summary>
    public bool IsMultiple => Mode == SelectionMode.Multiple;

    /// <summary>The item keys move from: the one the last gesture landed on, selected or not (a Ctrl+click can unselect it); default for none.</summary>
    public TItem? Focused { get; private set; }

    /// <summary>Whether Focused is an item -- what tells a value type's default from none.</summary>
    public bool HasFocused => _hasFocus;

    /// <summary>Where a Shift gesture's range starts: the last item chosen without Shift; default for none.</summary>
    public TItem? Anchor { get; private set; }

    /// <summary>How many items are selected, whether or not the list shows them.</summary>
    public int Count => _selected.Count;

    /// <summary>The selected items, in no order; SelectedInOrder gives the order shown.</summary>
    public IReadOnlyCollection<TItem> Selected => _selected;

    /// <summary>The focused item when it is selected; default otherwise -- what a list shows as its one selected item.</summary>
    public TItem? FocusedIfSelected => TryGetFocused(out var focused) && _selected.Contains(focused) ? focused : default;

    public bool IsSelected(TItem item) => _selected.Contains(item);

    /// <summary>The selected items displayOrder holds, in its order; those it doesn't hold are left out (Count less this is how many are hidden).</summary>
    public IEnumerable<TItem> SelectedInOrder(IReadOnlyList<TItem> displayOrder)
    {
        for (var index = 0; index < displayOrder.Count; index++)
        {
            if (_selected.Contains(displayOrder[index]))
            {
                yield return displayOrder[index];
            }
        }
    }

    /// <summary>How many selected items displayOrder doesn't hold.</summary>
    public int HiddenCount(IReadOnlyList<TItem> displayOrder)
    {
        var listed = 0;
        for (var index = 0; index < displayOrder.Count; index++)
        {
            if (_selected.Contains(displayOrder[index]))
            {
                listed++;
            }
        }

        return _selected.Count - listed;
    }

    /// <summary>Selects only item, as anchor and focus; default clears the selection.</summary>
    public void SelectOnly(TItem? item)
    {
        if (item is null)
        {
            Clear();
            return;
        }

        Collapse(item);
        RaiseIfChanged();
    }

    /// <summary>Selects nothing, with no anchor or focus.</summary>
    public void Clear()
    {
        if (_selected.Count > 0)
        {
            _selected.Clear();
            _changed = true;
        }

        ClearFocus();
        ClearAnchor();
        RaiseIfChanged();
    }

    /// <summary>Selects exactly items, focused the anchor and the focus; in Single mode only focused.</summary>
    public void Replace(IEnumerable<TItem> items, TItem focused)
    {
        if (!IsMultiple)
        {
            SelectOnly(focused);
            return;
        }

        var wanted = new HashSet<TItem>(items, _comparer) { focused };
        if (!_selected.SetEquals(wanted))
        {
            _selected.Clear();
            _selected.UnionWith(wanted);
            _changed = true;
        }

        SetFocus(focused);
        SetAnchor(focused);
        RaiseIfChanged();
    }

    /// <summary>Lets go of every selected item keep refuses -- an owner whose items are gone, not merely hidden; the focus and anchor go with theirs.</summary>
    public void Keep(Func<TItem, bool> keep)
    {
        if (_selected.RemoveWhere(item => !keep(item)) > 0)
        {
            _changed = true;
        }

        if (TryGetFocused(out var focused) && !keep(focused))
        {
            ClearFocus();
        }

        if (TryGetAnchor(out var anchor) && !keep(anchor))
        {
            ClearAnchor();
        }

        RaiseIfChanged();
    }

    /// <summary>Unselects item, leaving the focus and anchor where they are.</summary>
    public void Unselect(TItem item)
    {
        if (_selected.Remove(item))
        {
            _changed = true;
        }

        RaiseIfChanged();
    }

    /// <summary>A click on item with modifiers held, over the items shown in displayOrder.</summary>
    public void Click(TItem item, KeyModifiers modifiers, IReadOnlyList<TItem> displayOrder)
    {
        var control = IsMultiple && (modifiers & KeyModifiers.Control) != 0;
        var shift = IsMultiple && (modifiers & KeyModifiers.Shift) != 0;
        if (shift)
        {
            SelectRange(item, displayOrder, adding: control);
        }
        else if (control)
        {
            if (!_selected.Remove(item))
            {
                _selected.Add(item);
            }

            _changed = true;
            SetFocus(item);
            SetAnchor(item);
        }
        else
        {
            Collapse(item);
        }

        RaiseIfChanged();
    }

    /// <summary>A right-click on item, before its menu opens: a selected item keeps the selection (focused), any other is selected alone.</summary>
    public void ContextClick(TItem item)
    {
        if (IsMultiple && _selected.Contains(item))
        {
            SetFocus(item);
        }
        else
        {
            Collapse(item);
        }

        RaiseIfChanged();
    }

    /// <summary>
    /// Whether key is one of the list's moves (ListKeyNavigation) over displayOrder, a page being rowsPerPage; if so it is
    /// applied from the focused item, with modifiers deciding what it selects, and target is the item reached (default for
    /// an empty list).
    /// </summary>
    public bool TryMoveByKey(Keys key, KeyModifiers modifiers, IReadOnlyList<TItem> displayOrder, int rowsPerPage, out TItem? target)
    {
        target = default;
        if (!ListKeyNavigation.TryMove(key, TryGetFocused(out var focused) ? IndexOf(focused, displayOrder) : -1, displayOrder.Count, rowsPerPage, out var targetIndex))
        {
            return false;
        }

        if (targetIndex < 0)
        {
            return true;
        }

        var reached = displayOrder[targetIndex];
        target = reached;
        var control = IsMultiple && (modifiers & KeyModifiers.Control) != 0;
        var shift = IsMultiple && (modifiers & KeyModifiers.Shift) != 0;
        if (shift)
        {
            SelectRange(reached, displayOrder, adding: control);
        }
        else if (control)
        {
            SetFocus(reached);
        }
        else
        {
            Collapse(reached);
        }

        RaiseIfChanged();
        return true;
    }

    /// <summary>Ctrl+A: adds every item displayOrder holds, keeping anchor and focus; nothing in Single mode. Returns whether it is a multiple list.</summary>
    public bool SelectAll(IReadOnlyList<TItem> displayOrder)
    {
        if (!IsMultiple)
        {
            return false;
        }

        for (var index = 0; index < displayOrder.Count; index++)
        {
            if (_selected.Add(displayOrder[index]))
            {
                _changed = true;
            }
        }

        if (!_hasFocus && displayOrder.Count > 0)
        {
            SetFocus(displayOrder[0]);
            SetAnchor(displayOrder[0]);
        }

        RaiseIfChanged();
        return true;
    }

    /// <summary>Ctrl+Space: selects or unselects the focused item, making it the anchor; false when nothing is focused or the list is Single.</summary>
    public bool ToggleFocused()
    {
        if (!IsMultiple || !TryGetFocused(out var focused))
        {
            return false;
        }

        if (!_selected.Remove(focused))
        {
            _selected.Add(focused);
        }

        _changed = true;
        SetAnchor(focused);
        RaiseIfChanged();
        return true;
    }

    /// <summary>Escape: selects only the focused item; false, changing nothing, when the list is Single, nothing is selected, or the focused item is already all that is.</summary>
    public bool CollapseToFocused()
    {
        if (!IsMultiple || !TryGetFocused(out var focused) || _selected.Count == 0 || _selected.Count == 1 && _selected.Contains(focused))
        {
            return false;
        }

        Collapse(focused);
        RaiseIfChanged();
        return true;
    }

    private void SelectRange(TItem item, IReadOnlyList<TItem> displayOrder, bool adding)
    {
        var itemIndex = IndexOf(item, displayOrder);
        var anchorIndex = TryGetAnchor(out var anchor) ? IndexOf(anchor, displayOrder) : -1;
        if (anchorIndex < 0)
        {
            anchorIndex = itemIndex;
            SetAnchor(item);
        }

        var range = new HashSet<TItem>(_comparer);
        if (itemIndex < 0)
        {
            range.Add(item);
        }
        else
        {
            for (var index = System.Math.Min(anchorIndex, itemIndex); index <= System.Math.Max(anchorIndex, itemIndex); index++)
            {
                range.Add(displayOrder[index]);
            }
        }

        if (adding)
        {
            var before = _selected.Count;
            _selected.UnionWith(range);
            _changed |= _selected.Count != before;
        }
        else if (!_selected.SetEquals(range))
        {
            _selected.Clear();
            _selected.UnionWith(range);
            _changed = true;
        }

        SetFocus(item);
    }

    private void Collapse(TItem item)
    {
        if (_selected.Count != 1 || !_selected.Contains(item))
        {
            _selected.Clear();
            _selected.Add(item);
            _changed = true;
        }

        SetFocus(item);
        SetAnchor(item);
    }

    private int IndexOf(TItem item, IReadOnlyList<TItem> displayOrder)
    {
        for (var index = 0; index < displayOrder.Count; index++)
        {
            if (_comparer.Equals(displayOrder[index], item))
            {
                return index;
            }
        }

        return -1;
    }

    private bool TryGetFocused([MaybeNullWhen(false)] out TItem focused)
    {
        focused = Focused;
        return _hasFocus;
    }

    private bool TryGetAnchor([MaybeNullWhen(false)] out TItem anchor)
    {
        anchor = Anchor;
        return _hasAnchor;
    }

    private void SetFocus(TItem item)
    {
        if (!TryGetFocused(out var focused) || !_comparer.Equals(focused, item))
        {
            Focused = item;
            _hasFocus = true;
            _changed = true;
        }
    }

    private void SetAnchor(TItem item)
    {
        if (!TryGetAnchor(out var anchor) || !_comparer.Equals(anchor, item))
        {
            Anchor = item;
            _hasAnchor = true;
            _changed = true;
        }
    }

    private void ClearFocus()
    {
        _changed |= _hasFocus;
        Focused = default;
        _hasFocus = false;
    }

    private void ClearAnchor()
    {
        _changed |= _hasAnchor;
        Anchor = default;
        _hasAnchor = false;
    }

    private void RaiseIfChanged()
    {
        if (!_changed)
        {
            return;
        }

        _changed = false;
        Changed?.Invoke();
    }
}
