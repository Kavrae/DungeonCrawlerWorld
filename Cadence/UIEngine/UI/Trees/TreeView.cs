using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using UIEngine.UI.Chrome;

namespace UIEngine.UI.Trees;

/// <summary>A scrolling tree whose branches open and close, to choose one node from or several (TreeChoices).</summary>
/// <remarks>
/// Where several can be chosen a node that is a choice has a checkbox; where one can, the chosen row is marked. A press on a
/// row's marker opens or closes its branch, as a press anywhere on a node that only groups does. Tab stops once on the tree.
/// The keys are the W3C's for a tree: the list's moves (ListKeyNavigation), Right to open a branch and then enter it, Left
/// to close it or go to its parent, Space or Enter to choose, and typing to find a row by the start of its label. Every node
/// keeps its row, hidden while it isn't shown, so opening a branch or searching never takes focus from a row still in sight.
/// </remarks>
public sealed class TreeView(ElementServices services)
    : Window(services), ITypeAheadItems
{
    public const float DefaultRowHeight = 24f;

    private readonly List<TreeRow> _rows = [];
    private readonly List<int> _shownNodes = [];
    private readonly TypeAheadSearch _typeAhead = new();
    private TreeChoices _choices = new([], allowsSeveral: false, []);
    private Color _textColor;
    private float _rowHeight = DefaultRowHeight;
    private int _currentIndex = -1;
    private Func<IReadOnlyList<int>, int>? _countOf;

    /// <summary>The tree's state, to read; change it through this view so its rows follow.</summary>
    internal TreeChoices Choices => _choices;

    /// <summary>The chosen choices' indices, ascending.</summary>
    public IReadOnlyList<int> Chosen => _choices.Chosen;

    /// <summary>The nodes with a row in the tree now, top to bottom.</summary>
    public IReadOnlyList<int> ShownNodes => _shownNodes;

    /// <summary>Raised with Chosen after the player chose or dropped a node.</summary>
    public event Action<IReadOnlyList<int>>? ChoicesChanged;

    /// <summary>Raised after the player pressed a node that is a choice, whether or not that changed what is chosen; after ChoicesChanged.</summary>
    public event Action? ChoicePressed;

    /// <summary>The node Tab stops at: the last one focused or pressed, else the first chosen one, else the first; -1 when none is shown.</summary>
    internal int TabStopIndex { get; private set; } = -1;

    internal override Element FocusTarget => TabStopIndex >= 0 && TabStopIndex < _rows.Count ? _rows[TabStopIndex] : this;

    int ITypeAheadItems.TypeAheadItemCount => _shownNodes.Count;

    string ITypeAheadItems.TypeAheadTextOf(int index) => _choices.Nodes[_shownNodes[index]].Label.Text;

    bool ITypeAheadItems.CanTypeAheadMoveTo(int index) => true;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        _childrenTileMode = ChildElementTileMode.Vertical;
        ContentPadding = Vector2.Zero;
        CanUserScrollVertical = true;
        _rows.Clear();
        _shownNodes.Clear();
        _typeAhead.Reset();
        _choices = new TreeChoices([], allowsSeveral: false, []);
        _rowHeight = DefaultRowHeight;
        _currentIndex = -1;
        _countOf = null;
        TabStopIndex = -1;
    }

    /// <summary>Must be called after CreateElement but before Initialize, the usual Configure contract.</summary>
    /// <param name="nodes">Depth first, as TreeChoices takes them.</param>
    /// <param name="chosenChoices">The chosen choices' indices; kept as given, even where they break the branch rule.</param>
    /// <param name="countOf">How many items the choices given would leave (a filter's), shown at the end of each row not chosen for what choosing it would leave; a row that would leave none is dimmed and can't be chosen. Null for no counts.</param>
    /// <exception cref="ArgumentException">nodes isn't depth first.</exception>
    public void Configure(IReadOnlyList<TreeChoiceNode> nodes, bool allowsSeveral, IEnumerable<int> chosenChoices, Color textColor, float rowHeight = DefaultRowHeight, Func<IReadOnlyList<int>, int>? countOf = null)
    {
        _countOf = countOf;
        _choices = new TreeChoices(nodes, allowsSeveral, chosenChoices);
        _textColor = textColor;
        _rowHeight = rowHeight;
    }

    /// <summary>The row of the node at nodeIndex, hidden while the node isn't shown.</summary>
    public TreeRow RowOf(int nodeIndex) => _rows[nodeIndex];

    /// <summary>Shows chosenChoices as what is chosen, raising nothing.</summary>
    public void SetChosen(IEnumerable<int> chosenChoices)
    {
        _choices.SetChosen(chosenChoices);
        RefreshRows();
        RefreshCounts();
    }

    /// <summary>Counts every row again: what is counted changed. Nothing for a tree with no counts.</summary>
    public void RefreshCounts()
    {
        if (_countOf is not { } countOf)
        {
            return;
        }

        foreach (var row in _rows)
        {
            if (!_choices.Nodes[row.NodeIndex].IsChoice)
            {
                continue;
            }

            var isChosen = _choices.IsChosen(row.NodeIndex);
            row.ShowCount(isChosen ? null : countOf(_choices.ChosenAfter(row.NodeIndex)));
        }
    }

    /// <summary>Narrows the tree to the nodes searchText finds and their ancestors, with the tab stop on the first one found; empty shows every node again, its branches as they were.</summary>
    public void SetSearchText(string searchText)
    {
        if (searchText == _choices.SearchText)
        {
            return;
        }

        _choices.SetSearchText(searchText);
        _currentIndex = _choices.FirstMatch();
        RefreshRows();
        ScrollTo(Vector2.Zero);
        if (TabStopIndex >= 0)
        {
            ScrollNodeIntoView(TabStopIndex);
        }
    }

    /// <summary>Opens or closes a branch, as a press on its marker does.</summary>
    internal void ToggleOpen(int nodeIndex)
    {
        _choices.SetOpen(nodeIndex, !_choices.IsOpen(nodeIndex));
        RefreshRows();
    }

    /// <summary>Chooses or drops a node, or opens or closes one that only groups.</summary>
    internal void Activate(int nodeIndex)
    {
        if (!_choices.Nodes[nodeIndex].IsChoice)
        {
            ToggleOpen(nodeIndex);
            return;
        }

        if (_rows[nodeIndex].IsDimmed)
        {
            return;
        }

        if (_choices.Choose(nodeIndex))
        {
            RefreshRows();
            RefreshCounts();
            ChoicesChanged?.Invoke(_choices.Chosen);
        }

        ChoicePressed?.Invoke();
    }

    /// <summary>Gives target the focus one of the rows has; nothing when none has it.</summary>
    internal void PassFocusOutTo(Element target) => _rows.Find(static row => row.IsFocused)?.PassFocusTo(target);

    internal void SetCurrent(int nodeIndex)
    {
        _typeAhead.Reset();
        _currentIndex = nodeIndex;
        TabStopIndex = nodeIndex;
    }

    /// <summary>Whether key, pressed on row, is one of the tree's.</summary>
    internal bool TryKey(TreeRow row, Keys key)
    {
        var nodeIndex = row.NodeIndex;
        var position = _shownNodes.IndexOf(nodeIndex);
        if (ListKeyNavigation.TryMove(key, position, _shownNodes.Count, (int)(ContentSize.Y / _rowHeight), out var target))
        {
            MoveFocus(row, target < 0 ? nodeIndex : _shownNodes[target]);
            return true;
        }

        switch (key)
        {
            case Keys.Right:
                OpenOrEnter(row);
                return true;
            case Keys.Left:
                CloseOrLeave(row);
                return true;
            case Keys.Enter:
                SetCurrent(nodeIndex);
                Activate(nodeIndex);
                return true;
            case Keys.Space:
                if (!_typeAhead.IsSearchingAt(Environment.TickCount64))
                {
                    SetCurrent(nodeIndex);
                    Activate(nodeIndex);
                }

                return true;
            default:
                return false;
        }
    }

    /// <summary>Moves focus from row to the row the typed text finds.</summary>
    internal void TypeAhead(TreeRow row, string text)
    {
        var found = _typeAhead.Type(text, Environment.TickCount64, this, _shownNodes.IndexOf(row.NodeIndex));
        if (found >= 0)
        {
            FocusRow(row, _shownNodes[found]);
        }
    }

    /// <summary>Builds the rows once ContentSize is real, as ToggleList does.</summary>
    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();

        ContentResized += _ => FitRowsToWidth();
        var font = FontService.GetFont(FontChrome.DefaultFontSize);
        using (BeginLayoutBatch())
        {
            for (var index = 0; index < _choices.Nodes.Count; index++)
            {
                _rows.Add(CreateRow(index, font));
            }
        }

        RefreshRows();
        RefreshCounts();
        if (TabStopIndex >= 0)
        {
            ScrollNodeIntoView(TabStopIndex);
        }
    }

    private TreeRow CreateRow(int nodeIndex, FontStashSharp.SpriteFontBase font)
    {
        var node = _choices.Nodes[nodeIndex];
        var size = RowSize;
        var row = ElementPoolService.CreateElement<TreeRow>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Horizontal, ChildCrossAlignment = ChildCrossAlignment.Center, ContentIndent = TreeRow.IndentOf(_choices.DepthOf(nodeIndex)) },
            Layout = new ElementLayoutOptions { Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        row.Configure(this, nodeIndex, node, _choices.AllowsSeveral && node.IsChoice, font, _textColor, hasCount: _countOf is not null && node.IsChoice);
        AddChild(row);
        return row;
    }

    private Vector2 RowSize => new(System.Math.Max(1f, ContentSize.X), _rowHeight);

    private void FitRowsToWidth()
    {
        var size = RowSize;
        using (BeginLayoutBatch())
        {
            foreach (var row in _rows)
            {
                if (row.CurrentSize == size)
                {
                    continue;
                }

                row.SetMinimumSize(size);
                row.SetMaximumSize(size);
                row.SetSize(size);
            }
        }
    }

    /// <summary>Shows and hides each row as its node is; focus on a row now hidden goes to its nearest ancestor shown, else to the tab stop.</summary>
    private void RefreshRows()
    {
        if (_rows.Count != _choices.Nodes.Count)
        {
            return;
        }

        var focusedRow = _rows.Find(static row => row.IsFocused);
        _shownNodes.Clear();
        using (BeginLayoutBatch())
        {
            for (var index = 0; index < _rows.Count; index++)
            {
                var isShown = _choices.IsShown(index);
                if (isShown)
                {
                    _shownNodes.Add(index);
                }

                _rows[index].IsVisible = isShown;
            }
        }

        _currentIndex = NearestShown(_currentIndex);
        TabStopIndex = _currentIndex >= 0 ? _currentIndex : FirstTabStop();
        if (focusedRow is { IsVisible: false } && TabStopIndex >= 0)
        {
            focusedRow.PassFocusTo(_rows[TabStopIndex]);
        }
    }

    private int NearestShown(int nodeIndex)
    {
        while (nodeIndex >= 0 && !_choices.IsShown(nodeIndex))
        {
            nodeIndex = _choices.Nodes[nodeIndex].ParentIndex;
        }

        return nodeIndex;
    }

    private int FirstTabStop()
    {
        foreach (var nodeIndex in _shownNodes)
        {
            if (_choices.IsChosen(nodeIndex))
            {
                return nodeIndex;
            }
        }

        return _shownNodes.Count > 0 ? _shownNodes[0] : -1;
    }

    private void OpenOrEnter(TreeRow row)
    {
        var nodeIndex = row.NodeIndex;
        SetCurrent(nodeIndex);
        if (!_choices.HasChildren(nodeIndex))
        {
            return;
        }

        if (!_choices.IsOpen(nodeIndex))
        {
            ToggleOpen(nodeIndex);
            return;
        }

        MoveFocus(row, _shownNodes[_shownNodes.IndexOf(nodeIndex) + 1]);
    }

    private void CloseOrLeave(TreeRow row)
    {
        var nodeIndex = row.NodeIndex;
        SetCurrent(nodeIndex);
        if (_choices.IsOpen(nodeIndex))
        {
            ToggleOpen(nodeIndex);
        }
        else if (_choices.Nodes[nodeIndex].ParentIndex is var parentIndex and >= 0)
        {
            MoveFocus(row, parentIndex);
        }
    }

    private void MoveFocus(TreeRow from, int nodeIndex)
    {
        _typeAhead.Reset();
        FocusRow(from, nodeIndex);
    }

    private void FocusRow(TreeRow from, int nodeIndex)
    {
        _currentIndex = nodeIndex;
        TabStopIndex = nodeIndex;
        var row = _rows[nodeIndex];
        from.PassFocusTo(row);
        row.BringIntoView();
    }

    private void ScrollNodeIntoView(int nodeIndex)
    {
        var top = _shownNodes.IndexOf(nodeIndex) * _rowHeight;
        ScrollIntoView(top, top + _rowHeight);
    }
}
