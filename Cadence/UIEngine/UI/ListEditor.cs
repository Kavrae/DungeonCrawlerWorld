using Engine.Text;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI.Chrome;
using UIEngine.UI.Selection;

namespace UIEngine.UI;

/// <summary>
/// The rows of an editable list -- each row's content between a handle that selects it and its own move up, move down and
/// remove buttons, and an add button under them all. The owner fills each row's content and owns the list: a button or a
/// key asks (AddRequested, RemoveRequested, MoveRequested), the owner changes its data and calls SetRows again.
/// </summary>
/// <remarks>
/// <para>
/// Several rows are selected by ListSelection's gestures on their handles, and by its keys while the editor has focus. A
/// selected row's buttons act on every selected row, any other's on its own row alone; Delete removes the selected rows
/// and Ctrl+Up/Down move them (EditableRowSelection). One gesture is one request, however many rows it holds.
/// </para>
/// <para>
/// The selection follows the rows of a request the owner answers with SetRows before its handler returns; any other
/// SetRows selects nothing, since the rows may be different ones.
/// </para>
/// <para>
/// A request is raised on the update after the click, never inside it, since the owner answering it rebuilds every row
/// -- including the button whose click is still being handled. Before it is raised, a text box focused in a row is
/// submitted (TextBox.Submit), so what was typed reaches the owner rather than being lost to the rebuild. The rows scroll
/// when they outgrow the editor; the add button stays below them, always shown. Configure before Initialize, the usual
/// contract.
/// </para>
/// </remarks>
public sealed class ListEditor(ElementServices services)
    : Element(services)
{
    public const float RowButtonWidth = 20f;
    private const float RowGap = 2f;
    private const float AddButtonWidth = 60f;

    public const string MoveUpLabel = "^";
    public const string MoveDownLabel = "v";
    public const string RemoveLabel = "X";

    private float _rowHeight = 24f;
    /// <summary>What the add button says unless Configure is given something else.</summary>
    private const string DefaultAddLabel = "Add";

    private FormattedText _addLabel = DefaultAddLabel;
    private int _rowCount;
    private Action<Window, int>? _fillRow;
    private Action? _pendingRequest;
    private float _filledRowContentWidth;
    private bool _isRebuildingRows;

    private readonly List<(RowSelectionHandle Handle, Window Content, Button MoveUp, Button MoveDown, Button Remove)> _rows = [];
    private readonly EditableRowSelection _selection = new();

    /// <summary>While a request is being answered, the row count it leaves, how the selection follows it, and whether it acts on the focused row, which is then kept in view; null outside one.</summary>
    private (int RowCount, Action Follow, bool ActsOnFocusedRow)? _requestedChange;
    private Window _rowsHost = null!;

    public int RowCount => _rowCount;

    /// <summary>The content host of each row, in order.</summary>
    public IEnumerable<Window> RowContents => _rows.Select(row => row.Content);

    /// <summary>Every row's buttons, row by row: its move up, move down and remove.</summary>
    public IEnumerable<Button> RowButtons => _rows.SelectMany(row => new[] { row.MoveUp, row.MoveDown, row.Remove });

    /// <summary>The handle that selects each row, in order.</summary>
    public IEnumerable<RowSelectionHandle> RowHandles => _rows.Select(row => row.Handle);

    /// <summary>The selected rows, ascending.</summary>
    public IReadOnlyList<int> SelectedRows => _selection.SelectedRows;

    public Button AddButton { get; private set; } = null!;

    /// <summary>Whether the rows are taller than the space above the add button, so they scroll.</summary>
    public bool ShowsRowScrollbar => _rowsHost.ShowVerticalScrollbar;

    public event Action? AddRequested;

    /// <summary>Raised with the rows to remove, ascending, as one change (ListRowMoves.Remove).</summary>
    public event Action<IReadOnlyList<int>>? RemoveRequested;

    /// <summary>Raised with the rows to move, ascending, and which way -- -1 up, 1 down -- as one change (ListRowMoves.Move).</summary>
    public event Action<IReadOnlyList<int>, int>? MoveRequested;

    /// <param name="addLabel">What the add button says; "Add" for null.</param>
    public void Configure(float rowHeight, FormattedText? addLabel = null)
    {
        _rowHeight = rowHeight;
        _addLabel = addLabel ?? DefaultAddLabel;
        _rowCount = 0;
        _fillRow = null;
        _pendingRequest = null;
        _filledRowContentWidth = 0f;
        _isRebuildingRows = false;
        _requestedChange = null;
        _rows.Clear();
        _selection.Changed -= ShowSelection;
        _selection.RemoveRequested -= QueueRemove;
        _selection.MoveRequested -= QueueMove;
        _selection.SetRows(0);
        _selection.Changed += ShowSelection;
        _selection.RemoveRequested += QueueRemove;
        _selection.MoveRequested += QueueMove;
    }

    public override void Initialize()
    {
        base.Initialize();

        _rowsHost = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = Vector2.One, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false, CanUserScrollVertical = true },
        });
        _rowsHost.ContentPadding = Vector2.Zero;
        AddChild(_rowsHost);

        AddButton = CreateButton(this, _addLabel, () => _pendingRequest = () => AddRequested?.Invoke());

        ContentResized += _ => LayOutRowsHostAndAddButton();
        _rowsHost.ContentResized += _ => OnRowsHostResized();
        LayOutRowsHostAndAddButton();
        RebuildRows();
    }

    /// <summary>Rebuilds every row: count of them, each filled by fillRow with its content host and its index.</summary>
    public void SetRows(int count, Action<Window, int> fillRow)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        ArgumentNullException.ThrowIfNull(fillRow);

        _rowCount = count;
        _fillRow = fillRow;
        var scrollOffset = _rowsHost.ScrollOffset;
        var answered = _requestedChange is { } requested && requested.RowCount == count ? _requestedChange : null;
        if (answered is { } change)
        {
            _requestedChange = null;
            change.Follow();
        }
        else
        {
            _selection.SetRows(count);
        }

        RebuildRows();
        ShowSelection();
        if (answered is not { } followed)
        {
            return;
        }

        _rowsHost.ScrollTo(scrollOffset);
        if (followed.ActsOnFocusedRow)
        {
            BringFocusedRowIntoView();
        }
    }

    private void LayOutRowsHostAndAddButton()
    {
        var addButtonTop = System.Math.Max(0f, ContentSize.Y - _rowHeight);
        _rowsHost.SetBounds(Vector2.Zero, new Vector2(ContentSize.X, System.Math.Max(1f, addButtonTop - RowGap)));
        AddButton.SetBounds(new Vector2(0, addButtonTop), new Vector2(AddButtonWidth, _rowHeight));
    }

    private void RebuildRows()
    {
        _isRebuildingRows = true;
        try
        {
            RebuildRowsWithoutRefilling();
            LayOutRows();
        }
        finally
        {
            _isRebuildingRows = false;
        }

        FillRows();
    }

    private void RebuildRowsWithoutRefilling()
    {
        ElementPoolService.CloseAllChildren(_rowsHost);
        _rows.Clear();

        for (var rowIndex = 0; rowIndex < _rowCount; rowIndex++)
        {
            var capturedIndex = rowIndex;
            var handle = RowSelectionHandle.Create(ElementPoolService, _rowsHost, _rowHeight, takesFocus: false);
            handle.Clicked += clicked => _selection.Click(capturedIndex, clicked.InputModifiers);
            _rowsHost.AddChild(handle);

            var content = ElementPoolService.CreateElement<Window>(_rowsHost, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(1, _rowHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            });
            content.ContentPadding = Vector2.Zero;
            _rowsHost.AddChild(content);

            var moveUp = CreateButton(_rowsHost, MoveUpLabel, () => QueueMove(_selection.RowsActedOnFrom(capturedIndex), -1));
            var moveDown = CreateButton(_rowsHost, MoveDownLabel, () => QueueMove(_selection.RowsActedOnFrom(capturedIndex), 1));
            var remove = CreateButton(_rowsHost, RemoveLabel, () => QueueRemove(_selection.RowsActedOnFrom(capturedIndex)));
            _rows.Add((handle, content, moveUp, moveDown, remove));
        }
    }

    /// <summary>Fills every row's content at the width it has now, remembering that width so a later change refills it.</summary>
    private void FillRows()
    {
        _filledRowContentWidth = RowContentWidth;
        for (var rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
        {
            _fillRow?.Invoke(_rows[rowIndex].Content, rowIndex);
        }
    }

    /// <summary>Lays the rows out again, and refills their content when its width changed -- what the owner built was sized to the old one.</summary>
    private void OnRowsHostResized()
    {
        if (_isRebuildingRows)
        {
            return;
        }

        LayOutRows();
        if (RowContentWidth == _filledRowContentWidth)
        {
            return;
        }

        foreach (var row in _rows)
        {
            ElementPoolService.CloseAllChildren(row.Content);
        }

        FillRows();
    }

    private float RowsHeight => _rowCount * (_rowHeight + RowGap);

    /// <summary>
    /// The width of a row's content: what its handle and buttons leave of the rows' width with no scrollbar, less the scrollbar's when
    /// the rows are taller than the space they have -- decided from the rows themselves, so a row is sized for the
    /// scrollbar before it appears rather than after.
    /// </summary>
    private float RowContentWidth
    {
        get
        {
            var shownScrollbarWidth = _rowsHost.ShowVerticalScrollbar ? WindowChrome.ScrollbarThickness : 0f;
            var widthWithoutScrollbar = _rowsHost.ContentSize.X + shownScrollbarWidth;
            var scrollbarWidth = RowsHeight > _rowsHost.ContentSize.Y ? WindowChrome.ScrollbarThickness : 0f;
            return System.Math.Max(1f, widthWithoutScrollbar - scrollbarWidth - RowSelectionHandle.Width - RowButtonWidth * 3 - RowGap * 4);
        }
    }

    private Button CreateButton(Element parent, FormattedText label, Action onClicked)
    {
        var button = ElementPoolService.CreateElement<Button>(parent, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(RowButtonWidth, _rowHeight), DisplayMode = ElementDisplayMode.Fixed },
        });
        button.SetText(label);
        button.Clicked += _ => onClicked();
        parent.AddChild(button);
        return button;
    }

    private void LayOutRows()
    {
        var contentWidth = RowContentWidth;
        for (var rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
        {
            var (handle, content, moveUp, moveDown, remove) = _rows[rowIndex];
            var y = rowIndex * (_rowHeight + RowGap);
            handle.SetBounds(new Vector2(0, y), new Vector2(RowSelectionHandle.Width, _rowHeight));
            var x = RowSelectionHandle.Width + RowGap;
            content.SetBounds(new Vector2(x, y), new Vector2(contentWidth, _rowHeight));
            x += contentWidth + RowGap;
            ReadOnlySpan<Button> rowButtons = [moveUp, moveDown, remove];
            foreach (var button in rowButtons)
            {
                button.SetBounds(new Vector2(x, y), new Vector2(RowButtonWidth, _rowHeight));
                x += RowButtonWidth + RowGap;
            }
        }
    }

    private void QueueRemove(IReadOnlyList<int> rows) =>
        _pendingRequest = () => Ask(rows, _rowCount - rows.Count, () => _selection.Removed(rows), () => RemoveRequested?.Invoke(rows));

    private void QueueMove(IReadOnlyList<int> rows, int step) =>
        _pendingRequest = () => Ask(rows, _rowCount, () => _selection.Moved(rows, step), () => MoveRequested?.Invoke(rows, step));

    /// <summary>Raises a request, the selection following its rows when the owner sets them, expectedRowCount of them, before it returns.</summary>
    private void Ask(IReadOnlyList<int> rows, int expectedRowCount, Action follow, Action raise)
    {
        _requestedChange = (expectedRowCount, follow, _selection.FocusedRow is { } focused && rows.Contains(focused));
        try
        {
            raise();
        }
        finally
        {
            _requestedChange = null;
        }
    }

    /// <summary>Shows which rows are selected, and has each row's buttons allow and say what they would do now.</summary>
    private void ShowSelection()
    {
        for (var rowIndex = 0; rowIndex < _rows.Count; rowIndex++)
        {
            var (handle, _, moveUp, moveDown, remove) = _rows[rowIndex];
            handle.Show(_selection.IsSelected(rowIndex), _selection.ShowsFocusOn(rowIndex));
            EditableRowButtons.Show(_selection.RowsActedOnFrom(rowIndex), _rowCount, moveUp, moveDown, remove);
        }
    }

    private void BringFocusedRowIntoView()
    {
        if (_selection.FocusedRow is { } focused && focused < _rows.Count)
        {
            _rows[focused].Handle.BringIntoView();
        }
    }

    public override bool IsTabStop => Enabled;

    protected internal override Rectangle? FocusBorderRectangle => Rectangle;

    /// <summary>The selection's keys, only while the editor itself has focus -- never one a control in a row left alone.</summary>
    protected override bool OnKeyPressAction(Keys key)
    {
        if (!IsFocused || !_selection.HandleKey(key, InputModifiers, (int)(_rowsHost.ContentSize.Y / (_rowHeight + RowGap))))
        {
            return base.OnKeyPressAction(key);
        }

        BringFocusedRowIntoView();
        return true;
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_pendingRequest is { } request)
        {
            _pendingRequest = null;
            FindFocusedTextBox(_rowsHost)?.Submit();
            request();
        }
    }

    private static TextBox? FindFocusedTextBox(Element element)
    {
        foreach (var child in element.ChildElements)
        {
            if (child is TextBox { IsFocused: true } focusedTextBox)
            {
                return focusedTextBox;
            }

            if (FindFocusedTextBox(child) is { } focusedDescendant)
            {
                return focusedDescendant;
            }
        }

        return null;
    }
}
