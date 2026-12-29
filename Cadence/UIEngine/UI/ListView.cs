using System.Globalization;
using Engine.Text;
using FontStashSharp;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.Fonts;
using UIEngine.Rendering;
using UIEngine.UI.Chrome;
using UIEngine.Input;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Selection;

namespace UIEngine.UI;

/// <summary>A ListView column: its header, its width, and whether clicking the header sorts by it. The last column fills whatever width is left, never less than its own.</summary>
public sealed record ListViewColumn(FormattedText Header, float Width, bool Sortable = true);

/// <summary>A ListView row: one text per column, an optional icon glyph and its colour, and whatever the owner wants back when it is selected or activated.</summary>
public sealed record ListViewRow(IReadOnlyList<FormattedText> Cells, string? IconGlyph = null, Color? IconColor = null, object? Tag = null);

/// <summary>
/// Rows under column headers -- the Error List, Dependents, a record picker. Clicking a sortable header sorts by it, and
/// again reverses it; a click selects a row and a second click on it within the double-click window activates it, as do
/// Enter and a double-click. Focused, Up/Down, Page Up/Down and Home/End move the selection (ListKeyNavigation), typing
/// selects the row the typed text finds (TypeAheadSearch) and Ctrl+C copies the selected rows. The header stays put while
/// the rows scroll, and the row under the pointer is highlighted. A Multiple list (SelectionMode) selects several rows by
/// the gestures of ListSelection -- Ctrl and Shift with a click or a key, Ctrl+A, Ctrl+Space, Escape back to one -- and
/// outlines its focused row while more than one is selected.
/// </summary>
/// <remarks>
/// Drawn by itself rather than from child elements, so a list of thousands costs only the rows on screen. A cell too long
/// for its column ends in an ellipsis, cut once when the rows or the widths change, never per frame. Sorting and copying
/// ignore formatting. Sorting compares two cells as numbers when both read as one, and as text otherwise; rows that
/// compare equal keep the order SetRows gave.
/// The selection is the row itself, so it survives a sort, and SetRows keeps it when the new rows still hold it.
/// Typing searches the rows in the order shown by their TypeAheadColumnIndex cell, from the selected row, and selects
/// as Up/Down do -- never activating or clicking a row. The search starts again when the rows, the columns or the sort
/// change, when a navigation key moves the selection, and when the list loses focus.
/// </remarks>
public sealed class ListView(ElementServices services)
    : Element(services), ITypeAheadItems
{
    public const float RowHeight = 20f;
    public const float HeaderHeight = 22f;
    public const float IconColumnWidth = 20f;

    private const float CellInset = 4f;

    private static Color HeaderColor => WindowPalette.ControlBackground;
    private static Color HeaderTextColor => WindowPalette.ControlLabelTextColor;
    private static Color SelectedRowColor => WindowPalette.HighlightColor;
    private static Color AlternateRowColor => WindowPalette.ListAlternateRowColor;
    private static Color HoveredRowColor => WindowPalette.HighlightColor * 0.45f;

    private readonly SpriteFontBase _font = services.FontService.GetFont(FontChrome.DefaultFontSize);

    private readonly FontStashTextMeasurer _textMeasurer = services.FontService.GetTextMeasurer(services.FontService.GetFont(FontChrome.DefaultFontSize));

    private IReadOnlyList<ListViewColumn> _columns = [];
    private bool _showIconColumn;
    private IReadOnlyList<ListViewRow> _rows = [];

    /// <summary>Indices into _rows in the order shown.</summary>
    private int[] _order = [];

    /// <summary>Each row's cells as drawn -- cut to its column's width -- indexed like _rows; null until the row is first drawn.</summary>
    private TextLayout[]?[] _cellLayouts = [];

    /// <summary>The headers as drawn, each cut to leave room for the sort marker after it.</summary>
    private TextLayout[] _headerLayouts = [];
    private float[] _columnWidths = [];

    private int _sortColumnIndex = -1;
    private bool _sortAscending = true;

    /// <summary>The row the last click selected, which a double-click must land on to activate it.</summary>
    private ListViewRow? _lastClickedRow;

    /// <summary>Rows drawn on a colour of their owner's choosing, by the row itself; the selected row's highlight wins.</summary>
    private readonly Dictionary<ListViewRow, Color> _rowColors = new(ReferenceEqualityComparer.Instance);

    private readonly TypeAheadSearch _typeAhead = new();

    private readonly ListSelection<ListViewRow> _selection = new(ReferenceEqualityComparer.Instance);

    private DisplayOrderRows? _displayOrder;

    /// <summary>The rows in the order shown, as the selection's gestures read them.</summary>
    private DisplayOrderRows DisplayOrder => _displayOrder ??= new DisplayOrderRows(this);

    /// <summary>The focused row when it is selected -- the one selected row of a Single list; null for none.</summary>
    public ListViewRow? SelectedRow => _selection.FocusedIfSelected;

    /// <summary>Every selected row, in the order shown.</summary>
    public IEnumerable<ListViewRow> SelectedRows => _selection.SelectedInOrder(DisplayOrder);

    /// <summary>The row keys move from, selected or not; null for none.</summary>
    public ListViewRow? FocusedRow => _selection.Focused;

    /// <summary>Single (the default) or Multiple: whether Ctrl and Shift with a click or a key select several rows.</summary>
    public SelectionMode SelectionMode
    {
        get => _selection.Mode;
        set => _selection.Mode = value;
    }

    /// <summary>The column whose cells typing searches; the first by default.</summary>
    public int TypeAheadColumnIndex
    {
        get;
        set
        {
            ArgumentOutOfRangeException.ThrowIfNegative(value);
            field = value;
            _typeAhead.Reset();
        }
    }

    /// <summary>The column the rows are sorted by, or -1 for SetRows's order.</summary>
    public int SortColumnIndex => _sortColumnIndex;

    public bool SortAscending => _sortAscending;

    /// <summary>The rows in the order shown.</summary>
    public IEnumerable<ListViewRow> RowsInDisplayOrder => _order.Select(rowIndex => _rows[rowIndex]);

    /// <summary>Raised once per gesture or call that changed the selection, with SelectedRow -- null when no focused row is selected.</summary>
    public event Action<ListViewRow?>? SelectionChanged;

    /// <summary>Raised by a double-click on a row or Enter on the selected one.</summary>
    public event Action<ListViewRow>? RowActivated;

    /// <summary>Raised by every click on a row, after it is selected -- for a list where one click goes to the row (the Error List).</summary>
    public event Action<ListViewRow>? RowClicked;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        _columns = [];
        _showIconColumn = false;
        _rows = [];
        _order = [];
        _cellLayouts = [];
        _headerLayouts = [];
        _columnWidths = [];
        _sortColumnIndex = -1;
        _sortAscending = true;
        _lastClickedRow = null;
        _rowColors.Clear();
        _selection.Changed -= RaiseSelectionChanged;
        _selection.Mode = SelectionMode.Single;
        _selection.Clear();
        _selection.Changed += RaiseSelectionChanged;
        TypeAheadColumnIndex = 0;
        CanUserScrollVertical = true;
        _contentState.BackgroundColor = options.Content?.ContentColor ?? WindowPalette.ListBackgroundColor;
        FocusChanged += ResetTypeAheadOnFocusLost;
    }

    public void SetColumns(IReadOnlyList<ListViewColumn> columns, bool showIconColumn)
    {
        _columns = columns;
        _showIconColumn = showIconColumn;
        _sortColumnIndex = -1;
        _sortAscending = true;
        RecalculateColumns();
        Sort();
    }

    /// <summary>Replaces the rows, keeping the sort, and every selected row the new rows still hold.</summary>
    public void SetRows(IReadOnlyList<ListViewRow> rows)
    {
        _rows = rows;
        _lastClickedRow = null;
        ClearCellLayouts();
        Sort();
        UpdateScrollBounds();
        SettleScrollbarsOutsideMeasure();

        if (_selection.Count > 0 || _selection.Focused is not null)
        {
            var held = new HashSet<ListViewRow>(rows, ReferenceEqualityComparer.Instance);
            _selection.Keep(held.Contains);
        }
    }

    /// <summary>Draws each of colors' rows on its colour, replacing the colours set before; the selected row keeps the selection's highlight.</summary>
    public void SetRowColors(IEnumerable<KeyValuePair<ListViewRow, Color>> colors)
    {
        _rowColors.Clear();
        foreach (var (row, color) in colors)
        {
            _rowColors[row] = color;
        }
    }

    /// <summary>The row under screenPosition; null over the header, past the last row, or outside the list.</summary>
    public ListViewRow? RowAt(Point screenPosition)
    {
        if (!ContentRectangle.Contains(screenPosition))
        {
            return null;
        }

        var localY = screenPosition.Y - ContentAbsolutePosition.Y;
        if (localY < HeaderHeight)
        {
            return null;
        }

        var displayIndex = (int)((localY - HeaderHeight + ScrollOffset.Y) / RowHeight);
        return displayIndex >= 0 && displayIndex < _order.Length ? _rows[_order[displayIndex]] : null;
    }

    /// <summary>The colour SetRowColors gave row, if any.</summary>
    public Color? RowColorOf(ListViewRow row) => _rowColors.TryGetValue(row, out var color) ? color : null;

    /// <summary>Sorts by columnIndex -- ascending when it isn't already the sort column, reversed when it is.</summary>
    public void SortBy(int columnIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(columnIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(columnIndex, _columns.Count);

        _sortAscending = columnIndex != _sortColumnIndex || !_sortAscending;
        _sortColumnIndex = columnIndex;
        Sort();
    }

    /// <summary>Selects only row (null clears the selection), scrolling it into view unless scrollIntoView is false -- for an owner restoring a selection the user may have scrolled away from.</summary>
    public void Select(ListViewRow? row, bool scrollIntoView = true)
    {
        _selection.SelectOnly(row);
        if (row is not null && scrollIntoView)
        {
            ScrollRowIntoView(DisplayIndexOf(row));
        }
    }

    /// <summary>Selects exactly rows, focused the one keys move from, scrolled into view; only focused in a Single list.</summary>
    public void SelectRows(IEnumerable<ListViewRow> rows, ListViewRow focused)
    {
        _selection.Replace(rows, focused);
        ScrollRowIntoView(DisplayIndexOf(focused));
    }

    public bool IsRowSelected(ListViewRow row) => _selection.IsSelected(row);

    private void RaiseSelectionChanged() => SelectionChanged?.Invoke(SelectedRow);

    private int DisplayIndexOf(ListViewRow row) => Array.IndexOf(_order, IndexOfRow(row));

    private int IndexOfRow(ListViewRow row)
    {
        for (var rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
        {
            if (ReferenceEquals(_rows[rowIndex], row))
            {
                return rowIndex;
            }
        }

        return -1;
    }

    private void Sort()
    {
        _typeAhead.Reset();
        _order = [.. Enumerable.Range(0, _rows.Count)];
        if (_sortColumnIndex < 0 || _sortColumnIndex >= _columns.Count)
        {
            return;
        }

        var column = _sortColumnIndex;
        var direction = _sortAscending ? 1 : -1;
        Array.Sort(_order, (left, right) =>
        {
            var comparison = CompareCells(CellOf(_rows[left], column).Text, CellOf(_rows[right], column).Text);
            return comparison != 0 ? comparison * direction : left.CompareTo(right);
        });
    }

    private static FormattedText CellOf(ListViewRow row, int columnIndex) => columnIndex < row.Cells.Count ? row.Cells[columnIndex] : FormattedText.Empty;

    /// <summary>Numbers first, by value, then everything else as text.</summary>
    private static int CompareCells(string left, string right)
    {
        var isLeftNumber = double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out var leftNumber);
        var isRightNumber = double.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out var rightNumber);
        if (isLeftNumber != isRightNumber)
        {
            return isLeftNumber ? -1 : 1;
        }

        return isLeftNumber ? leftNumber.CompareTo(rightNumber) : string.Compare(left, right, StringComparison.OrdinalIgnoreCase);
    }

    protected override void RecalculateFixedSize()
    {
        var previousWidth = ContentSize.X;
        base.RecalculateFixedSize();

        if (ContentSize.X != previousWidth)
        {
            RecalculateColumns();
        }

        UpdateScrollBounds();
    }

    private void RecalculateColumns()
    {
        _columnWidths = new float[_columns.Count];
        var used = _showIconColumn ? IconColumnWidth : 0f;
        for (var columnIndex = 0; columnIndex < _columns.Count; columnIndex++)
        {
            _columnWidths[columnIndex] = _columns[columnIndex].Width;
            used += _columns[columnIndex].Width;
        }

        if (_columns.Count > 0)
        {
            _columnWidths[^1] += System.Math.Max(0f, ContentSize.X - used);
        }

        _headerLayouts = new TextLayout[_columns.Count];
        for (var columnIndex = 0; columnIndex < _columns.Count; columnIndex++)
        {
            _headerLayouts[columnIndex] = LayOutCut(_columns[columnIndex].Header, _columnWidths[columnIndex] - CellInset * 2 - SortMarkerWidth);
        }

        ClearCellLayouts();
    }

    /// <summary>What follows the sort column's header, sorted ascending and descending.</summary>
    private const string AscendingSortMarker = " ^";
    private const string DescendingSortMarker = " v";

    private float SortMarkerWidth => _font.MeasureString(DescendingSortMarker).X;

    private void ClearCellLayouts() => _cellLayouts = new TextLayout[]?[_rows.Count];

    private TextLayout[] CellLayoutsOf(int rowIndex) => _cellLayouts[rowIndex] ??= LayOutCells(_rows[rowIndex]);

    private TextLayout[] LayOutCells(ListViewRow row)
    {
        var cellLayouts = new TextLayout[_columns.Count];
        for (var columnIndex = 0; columnIndex < cellLayouts.Length; columnIndex++)
        {
            cellLayouts[columnIndex] = LayOutCut(CellOf(row, columnIndex), _columnWidths[columnIndex] - CellInset * 2);
        }

        return cellLayouts;
    }

    private TextLayout LayOutCut(FormattedText text, float width) => _textMeasurer.LayOut(text, width, TextLayoutMode.SingleLineEllipsis);

    private void UpdateScrollBounds() => SetMaxScrollOffset(new Vector2(0, System.Math.Max(0, HeaderHeight + _rows.Count * RowHeight - ContentSize.Y)));

    private void ScrollRowIntoView(int displayIndex)
    {
        if (displayIndex < 0)
        {
            return;
        }

        var rowTop = HeaderHeight + displayIndex * RowHeight;
        ScrollIntoView(rowTop, rowTop + RowHeight, pinnedTopHeight: HeaderHeight);
    }

    protected override bool OnContentClickAction(Point mousePosition)
    {
        if (mousePosition.Y - ContentAbsolutePosition.Y < HeaderHeight)
        {
            _lastClickedRow = null;
            ClickHeader(mousePosition.X - ContentAbsolutePosition.X);
            return true;
        }

        _lastClickedRow = RowAt(mousePosition);
        if (_lastClickedRow is { } row)
        {
            _selection.Click(row, InputModifiers, DisplayOrder);
            RowClicked?.Invoke(row);
        }

        return true;
    }

    /// <summary>A double-click on the row the first click selected activates it; anywhere else it is a second click.</summary>
    protected override bool OnContentDoubleClickAction(Point mousePosition)
    {
        if (_lastClickedRow is not { } firstRow || !ReferenceEquals(RowAt(mousePosition), firstRow))
        {
            return false;
        }

        _lastClickedRow = null;
        RowActivated?.Invoke(firstRow);
        return true;
    }

    private void ClickHeader(float localX)
    {
        var x = _showIconColumn ? IconColumnWidth : 0f;
        for (var columnIndex = 0; columnIndex < _columns.Count; columnIndex++)
        {
            x += _columnWidths[columnIndex];
            if (localX < x)
            {
                if (_columns[columnIndex].Sortable)
                {
                    SortBy(columnIndex);
                }

                return;
            }
        }
    }

    /// <summary>The text Ctrl+C puts on the clipboard for row: its cells in column order, a tab between each.</summary>
    public static string ClipboardTextOf(ListViewRow row) => string.Join('\t', row.Cells.Select(static cell => cell.Text));

    /// <summary>The text Ctrl+C puts on the clipboard for rows: each row's (ClipboardTextOf) on a line of its own, in the order given.</summary>
    public static string ClipboardTextOf(IEnumerable<ListViewRow> rows) => string.Join('\n', rows.Select(ClipboardTextOf));

    protected override void OnHotkeysAction(KeyboardState keyboardState, KeyboardState previousKeyboardState)
    {
        var isControlHeld = keyboardState.IsKeyDown(Keys.LeftControl) || keyboardState.IsKeyDown(Keys.RightControl);
        if (isControlHeld && _selection.Count > 0 && WasKeyPressed(keyboardState, previousKeyboardState, Keys.C))
        {
            SystemClipboard.Instance.SetText(ClipboardTextOf(SelectedRows));
        }
    }

    public override bool IsTabStart => Enabled;

    /// <summary>Typed characters search its rows while it is focused and enabled and has some.</summary>
    public override bool TakesTypedText => Enabled && _order.Length > 0;

    int ITypeAheadItems.TypeAheadItemCount => _order.Length;

    string ITypeAheadItems.TypeAheadTextOf(int index) => CellOf(_rows[_order[index]], TypeAheadColumnIndex).Text;

    bool ITypeAheadItems.CanTypeAheadMoveTo(int index) => true;

    /// <summary>Selects the row the typed text finds, as Up/Down select.</summary>
    protected override void OnTextInputAction(string text)
    {
        if (!TakesTypedText)
        {
            return;
        }

        var found = _typeAhead.Type(text, Environment.TickCount64, this, FocusedDisplayIndex);
        if (found >= 0)
        {
            Select(_rows[_order[found]]);
        }
    }

    private void ResetTypeAheadOnFocusLost(Element element)
    {
        if (!IsFocused)
        {
            _typeAhead.Reset();
        }
    }

    /// <summary>The focused row's place in the order shown, or -1 for none.</summary>
    private int FocusedDisplayIndex => _selection.Focused is { } focused ? DisplayIndexOf(focused) : -1;

    /// <summary>
    /// The list's moves (ListKeyNavigation), a page being the rows the list shows at once, with Shift and Ctrl as
    /// ListSelection says; Enter activates the focused row; in a Multiple list Ctrl+A selects every row, Ctrl+Space
    /// toggles the focused one and Escape keeps only it; Space during a type-ahead search is part of it.
    /// </summary>
    protected override bool OnKeyPressAction(Keys key)
    {
        var control = (InputModifiers & KeyModifiers.Control) != 0;
        if (key == Keys.Enter && _selection.Focused is { } activated)
        {
            RowActivated?.Invoke(activated);
            return true;
        }

        if (_selection.IsMultiple && TryMultipleSelectionKey(key, control))
        {
            return true;
        }

        if (key == Keys.Space && _typeAhead.IsSearchingAt(Environment.TickCount64))
        {
            return true;
        }

        var rowsPerPage = (int)((ContentSize.Y - HeaderHeight) / RowHeight);
        if (!_selection.TryMoveByKey(key, InputModifiers, DisplayOrder, rowsPerPage, out var target))
        {
            return base.OnKeyPressAction(key);
        }

        _typeAhead.Reset();
        if (target is not null)
        {
            ScrollRowIntoView(DisplayIndexOf(target));
        }

        return true;
    }

    private bool TryMultipleSelectionKey(Keys key, bool control)
    {
        switch (key)
        {
            case Keys.A when control:
                _typeAhead.Reset();
                return _selection.SelectAll(DisplayOrder);
            case Keys.Space when control:
                _typeAhead.Reset();
                return _selection.ToggleFocused();
            case Keys.Escape:
                return _selection.CollapseToFocused();
            default:
                return false;
        }
    }

    public override void DrawContent(GameTime gameTime)
    {
        var spriteBatch = Render.Batch;
        var width = ContentSize.X;

        var hoveredRow = IsPointerOver ? RowAt(PointerOverPosition) : null;
        var firstVisible = System.Math.Max(0, (int)(ScrollOffset.Y / RowHeight));
        var lastVisible = System.Math.Min(_order.Length - 1, (int)((ScrollOffset.Y + ContentSize.Y - HeaderHeight) / RowHeight));
        for (var displayIndex = firstVisible; displayIndex <= lastVisible; displayIndex++)
        {
            var rowIndex = _order[displayIndex];
            var row = _rows[rowIndex];
            var top = HeaderHeight + displayIndex * RowHeight;
            var isSelected = _selection.IsSelected(row);
            if (ReferenceEquals(row, hoveredRow) && !isSelected)
            {
                spriteBatch.FillRectangle(new Rectangle(0, (int)top, (int)width, (int)RowHeight), HoveredRowColor);
            }
            else if (isSelected)
            {
                spriteBatch.FillRectangle(new Rectangle(0, (int)top, (int)width, (int)RowHeight), SelectedRowColor);
                spriteBatch.FillRectangle(new Rectangle(0, (int)top, WindowPalette.ListSelectionMarkerWidth, (int)RowHeight), WindowPalette.ListSelectionMarkerColor);
            }
            else if (_rowColors.TryGetValue(row, out var rowColor))
            {
                spriteBatch.FillRectangle(new Rectangle(0, (int)top, (int)width, (int)RowHeight), rowColor);
            }
            else if (displayIndex % 2 == 1)
            {
                spriteBatch.FillRectangle(new Rectangle(0, (int)top, (int)width, (int)RowHeight), AlternateRowColor);
            }

            var x = 0f;
            if (_showIconColumn)
            {
                if (row.IconGlyph is { Length: > 0 } glyph)
                {
                    LabelRenderer.DrawCentered(spriteBatch, _textMeasurer, glyph, new Vector2(x, top), new Vector2(IconColumnWidth, RowHeight), row.IconColor ?? WindowPalette.BodyTextColor);
                }

                x += IconColumnWidth;
            }

            var cellLayouts = CellLayoutsOf(rowIndex);
            for (var columnIndex = 0; columnIndex < cellLayouts.Length; columnIndex++)
            {
                var columnWidth = _columnWidths[columnIndex];
                var cellPosition = LabelRenderer.GetLeftAlignedPosition(_font, new Vector2(x + CellInset, top), new Vector2(columnWidth - CellInset * 2, RowHeight));
                DrawTextLayout(_textMeasurer, cellLayouts[columnIndex], cellPosition, WindowPalette.BodyTextColor);
                x += columnWidth;
            }

            if (ShowsFocusOutline && ReferenceEquals(row, _selection.Focused))
            {
                DrawFocusOutline(spriteBatch, new Rectangle(0, (int)top, (int)width, (int)RowHeight));
            }
        }

        DrawHeader(spriteBatch, width);
    }

    /// <summary>Whether the focused row is outlined: in a Multiple list, while more than one row is selected or the focused row isn't.</summary>
    private bool ShowsFocusOutline => _selection.IsMultiple && _selection.Focused is { } focused && (_selection.Count > 1 || !_selection.IsSelected(focused));

    private static void DrawFocusOutline(SpriteEffectBatch spriteBatch, Rectangle row)
    {
        var color = WindowPalette.ListFocusOutlineColor;
        spriteBatch.FillRectangle(new Rectangle(row.X, row.Y, row.Width, 1), color);
        spriteBatch.FillRectangle(new Rectangle(row.X, row.Bottom - 1, row.Width, 1), color);
        spriteBatch.FillRectangle(new Rectangle(row.X, row.Y, 1, row.Height), color);
        spriteBatch.FillRectangle(new Rectangle(row.Right - 1, row.Y, 1, row.Height), color);
    }

    /// <summary>The rows in the order shown, read through the sort order without copying it.</summary>
    private sealed class DisplayOrderRows(ListView view) : IReadOnlyList<ListViewRow>
    {
        public ListViewRow this[int index] => view._rows[view._order[index]];

        public int Count => view._order.Length;

        public IEnumerator<ListViewRow> GetEnumerator()
        {
            for (var index = 0; index < Count; index++)
            {
                yield return this[index];
            }
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    /// <summary>Drawn last, over any row scrolled up beneath it, at the top of what is shown.</summary>
    private void DrawHeader(SpriteEffectBatch spriteBatch, float width)
    {
        var top = ScrollOffset.Y;
        spriteBatch.FillRectangle(new Rectangle(0, (int)top, (int)width, (int)HeaderHeight), HeaderColor);

        var x = _showIconColumn ? IconColumnWidth : 0f;
        for (var columnIndex = 0; columnIndex < _columns.Count; columnIndex++)
        {
            var columnWidth = _columnWidths[columnIndex];
            var headerLayout = _headerLayouts[columnIndex];
            var headerPosition = LabelRenderer.GetLeftAlignedPosition(_font, new Vector2(x + CellInset, top), new Vector2(columnWidth - CellInset * 2, HeaderHeight));
            DrawTextLayout(_textMeasurer, headerLayout, headerPosition, HeaderTextColor);
            if (columnIndex == _sortColumnIndex)
            {
                LabelRenderer.Draw(spriteBatch, _font, _sortAscending ? AscendingSortMarker : DescendingSortMarker, headerPosition + new Vector2(headerLayout.DrawnWidth, 0), HeaderTextColor);
            }

            spriteBatch.FillRectangle(new Rectangle((int)(x + columnWidth) - 1, (int)top + 3, 1, (int)HeaderHeight - 6), WindowPalette.ScrollbarThumbColor);
            x += columnWidth;
        }
    }
}
