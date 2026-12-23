using Engine.Text;
using Engine.Utilities;
using Microsoft.Xna.Framework;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI.Folders;

/// <summary>Makes item's row, a child of parent width wide, whose content starts indent in from its left edge; the list adds it.</summary>
public delegate Element CreateFolderedRow<in TItem>(Element parent, TItem item, float width, float indent);

/// <summary>
/// Fills a scrolling window with a list grouped into folders: each folder's heading by name, an open one's items under it,
/// then, under a line, the items in no folder.
/// </summary>
/// <remarks>
/// <para>
/// The window tiles its children vertically and holds nothing else but what AddLeadingRows adds. The host makes the rows
/// and owns what they do: selection, search and menus. It calls Update once a frame, outside the window's own update, which is when rows are
/// rebuilt, so a row or heading may ask for a change from inside its own click.
/// </para>
/// <para>
/// Which folders are open lasts as long as this object, or as the host carries it on (OpenFolderIds). While the list is
/// narrowed, every folder with a match is shown open and the rest are left out; one closed then stays closed only until the
/// next search, and what was open before is open again once nothing narrows the list.
/// </para>
/// </remarks>
public sealed class FolderedList<TItem, TKey>(ElementPoolService elementPool, Window list, ListFolders<TKey> folders, Func<TItem, TKey> keyOf, CreateFolderedRow<TItem> createRow) : IFolderedListView
    where TItem : notnull
    where TKey : notnull
{
    /// <summary>How far the rows of a folder's items sit in from the rows outside folders.</summary>
    public const float FolderIndent = 14f;

    private const float OutsideLineHeight = 9f;
    private const float TakeOutRowHeight = 24f;
    private const float TakeOutRowTextInset = 6f;

    /// <summary>One folder as listed: how many items it holds, and those the list would show were it open.</summary>
    private sealed record ListedFolder(ListFolder Folder, int ItemCount, IReadOnlyList<TItem> MatchingItems);

    private readonly HashSet<Guid> _openFolderIds = [];
    private readonly HashSet<Guid> _closedWhileNarrowed = [];
    private readonly Dictionary<TKey, Element> _rowsByKey = [];
    private readonly Dictionary<Guid, ListFolderHeader> _headersByFolderId = [];
    private readonly List<(Element Row, Guid? FolderId)> _rowPlaces = [];

    private IReadOnlyList<TItem> _items = [];
    private Func<TItem, bool>? _matches;
    private IReadOnlyList<ListedFolder> _listedFolders = [];
    private IReadOnlyList<TItem> _outsideItems = [];
    private IReadOnlyList<TItem> _shownItems = [];
    private int _listedFoldersVersion;
    private bool _isListingStale = true;
    private bool _areRowsStale = true;
    private Guid? _folderToReveal;
    private Guid? _clickedFolderId;
    private FolderedListDragging<TItem, TKey>? _dragging;
    private FormattedText? _takeOutText;
    private Element? _takeOutRow;
    private FolderPlace? _highlightedPlace;

    /// <summary>Whether a search or filter narrows the list (SetItems was given one).</summary>
    public bool IsNarrowed => _matches is not null;

    /// <summary>The items with a row, top to bottom: those of open folders, then those in none.</summary>
    public IReadOnlyList<TItem> ShownItems
    {
        get
        {
            EnsureListed();
            return _shownItems;
        }
    }

    /// <summary>The row of the item with key, as of the last Update; null when none is shown.</summary>
    public Element? RowOf(TKey key) => _rowsByKey.GetValueOrDefault(key);

    /// <summary>The folder's heading, as of the last Update; null when it isn't shown.</summary>
    public ListFolderHeader? HeaderOf(Guid folderId) => _headersByFolderId.GetValueOrDefault(folderId);

    /// <summary>The folders open while nothing narrows the list.</summary>
    public IReadOnlyCollection<Guid> OpenFolderIds => _openFolderIds;

    /// <summary>Whether the rows no longer show the items, the folders or what is open, so the next Update makes them again.</summary>
    public bool IsOutOfDate => _areRowsStale || _listedFoldersVersion != folders.Version;

    /// <summary>Adds the host's own rows, of the width given, to the window above the folders, each time the rows are made; null for none.</summary>
    public Action<float>? AddLeadingRows { get; set; }

    /// <summary>Lists items, in the order given within each folder; matches narrows the list to those it accepts, null to all of them.</summary>
    /// <param name="isNewSearch">Whether what narrows the list changed, which opens again every folder closed while it was narrowed.</param>
    public void SetItems(IReadOnlyList<TItem> items, Func<TItem, bool>? matches = null, bool isNewSearch = true)
    {
        _items = items;
        _matches = matches;
        if (isNewSearch)
        {
            _closedWhileNarrowed.Clear();
        }

        MarkStale();
    }

    /// <summary>Makes every row again on the next Update: what the host's rows show has changed.</summary>
    public void RefreshRows() => _areRowsStale = true;

    public bool IsOpen(Guid folderId) => IsNarrowed ? !_closedWhileNarrowed.Contains(folderId) : _openFolderIds.Contains(folderId);

    public void SetOpen(Guid folderId, bool isOpen)
    {
        if (IsNarrowed ? isOpen ? _closedWhileNarrowed.Remove(folderId) : _closedWhileNarrowed.Add(folderId)
            : isOpen ? _openFolderIds.Add(folderId) : _openFolderIds.Remove(folderId))
        {
            MarkStale();
        }
    }

    public bool HasClosedFolder => HasFolder(isOpen: false);

    public bool HasOpenFolder => HasFolder(isOpen: true);

    private bool HasFolder(bool isOpen)
    {
        EnsureListed();
        return _listedFolders.Any(listed => IsOpen(listed.Folder.Id) == isOpen);
    }

    public void OpenAll() => SetAllOpen(true);

    public void CloseAll() => SetAllOpen(false);

    private void SetAllOpen(bool isOpen)
    {
        foreach (var folder in folders.InNameOrder)
        {
            SetOpen(folder.Id, isOpen);
        }
    }

    public void RevealFolder(Guid folderId) => _folderToReveal = folderId;

    /// <summary>Rebuilds the rows when the items, the folders or what is open changed, keeping the scroll position, and fits them to the window's width.</summary>
    public void Update()
    {
        EnsureListed();
        if (_areRowsStale)
        {
            _areRowsStale = false;
            RebuildRows();
        }

        ShowOrHideTakeOutRow();
        FitRowsToList();
        if (_folderToReveal is { } folderId)
        {
            _folderToReveal = null;
            HeaderOf(folderId)?.BringIntoView();
        }
    }

    private void MarkStale()
    {
        _isListingStale = true;
        _areRowsStale = true;
    }

    private void EnsureListed()
    {
        if (_listedFoldersVersion != folders.Version)
        {
            MarkStale();
        }

        if (!_isListingStale)
        {
            return;
        }

        _isListingStale = false;
        _listedFoldersVersion = folders.Version;

        var itemCounts = new Dictionary<Guid, int>();
        var matchingItems = new Dictionary<Guid, List<TItem>>();
        var outsideItems = new List<TItem>();
        foreach (var item in _items)
        {
            var isMatching = _matches?.Invoke(item) ?? true;
            if (folders.FolderOf(keyOf(item)) is not { } folder)
            {
                if (isMatching)
                {
                    outsideItems.Add(item);
                }

                continue;
            }

            itemCounts[folder.Id] = itemCounts.GetValueOrDefault(folder.Id) + 1;
            if (isMatching)
            {
                if (!matchingItems.TryGetValue(folder.Id, out var folderItems))
                {
                    matchingItems[folder.Id] = folderItems = [];
                }

                folderItems.Add(item);
            }
        }

        var listedFolders = new List<ListedFolder>();
        var shownItems = new List<TItem>();
        foreach (var folder in folders.InNameOrder)
        {
            IReadOnlyList<TItem> folderItems = matchingItems.TryGetValue(folder.Id, out var matching) ? matching : [];
            if (IsNarrowed && folderItems.Count == 0)
            {
                continue;
            }

            listedFolders.Add(new ListedFolder(folder, itemCounts.GetValueOrDefault(folder.Id), folderItems));
            if (IsOpen(folder.Id))
            {
                shownItems.AddRange(folderItems);
            }
        }

        shownItems.AddRange(outsideItems);
        _listedFolders = listedFolders;
        _outsideItems = outsideItems;
        _shownItems = shownItems;
    }

    private void RebuildRows()
    {
        var scrollOffset = list.ScrollOffset;
        var clickedFolderId = _clickedFolderId;
        var clickedTop = clickedFolderId is { } clickedId ? HeaderOf(clickedId)?.Rectangle.Top : null;
        _clickedFolderId = null;
        using (list.BeginLayoutBatch())
        {
            elementPool.CloseAllChildren(list);
            _rowsByKey.Clear();
            _headersByFolderId.Clear();
            _rowPlaces.Clear();
            _takeOutRow = null;

            var width = list.ContentSize.X;
            AddLeadingRows?.Invoke(width);
            foreach (var listed in _listedFolders)
            {
                var folderId = listed.Folder.Id;
                var isOpen = IsOpen(folderId);
                var header = ListFolderHeader.Create(elementPool, list, width, listed.Folder, isOpen, listed.ItemCount, IsNarrowed ? listed.MatchingItems.Count : null);
                header.Clicked += _ =>
                {
                    _clickedFolderId = folderId;
                    SetOpen(folderId, !IsOpen(folderId));
                };
                header.OnRightClicked = position => HeaderRightClicked?.Invoke(folderId, position);
                list.AddChild(header);
                _headersByFolderId[folderId] = header;
                _rowPlaces.Add((header, folderId));
                if (isOpen)
                {
                    AddRows(listed.MatchingItems, folderId, width, FolderIndent);
                }
            }

            if (_listedFolders.Count > 0 && _outsideItems.Count > 0)
            {
                AddOutsideLine(width);
            }

            AddRows(_outsideItems, folderId: null, width, indent: 0f);
        }

        list.ScrollTo(scrollOffset);
        if (clickedTop is { } topBefore && HeaderOf(clickedFolderId!.Value) is { } clickedHeader)
        {
            list.ScrollBy(new Vector2(0f, clickedHeader.Rectangle.Top - topBefore));
        }

        ShowHighlight();
    }

    /// <summary>Raised when a folder's heading is right-clicked, with where.</summary>
    public event Action<Guid, Point>? HeaderRightClicked;

    private void AddRows(IReadOnlyList<TItem> items, Guid? folderId, float width, float indent)
    {
        foreach (var item in items)
        {
            var row = createRow(list, item, width, indent);
            list.AddChild(row);
            _rowsByKey[keyOf(item)] = row;
            _rowPlaces.Add((row, folderId));
            row.DragSource = _dragging?.SourceFor(item);
        }
    }

    private void AddOutsideLine(float width)
    {
        var size = new Vector2(width, OutsideLineHeight);
        var line = elementPool.CreateElement<TextDivider>(list, new ElementOptions
        {
            Layout = new ElementLayoutOptions { Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        line.ConfigureAsLine(WindowPalette.ScrollbarThumbHoverColor, widthFraction: 1f);
        list.AddChild(line);
    }

    /// <summary>Gives every row the window's content width once it differs from theirs: narrower once the scrollbar shows.</summary>
    private void FitRowsToList()
    {
        var width = list.ContentSize.X;
        if (width <= 0f || list.ChildElements.Count == 0 || System.Math.Abs(list.ChildElements[0].CurrentSize.X - width) < 0.5f)
        {
            return;
        }

        using (list.BeginLayoutBatch())
        {
            foreach (var row in list.ChildElements.ToArray())
            {
                var size = new Vector2(width, row.CurrentSize.Y);
                row.SetMinimumSize(size);
                row.SetMaximumSize(size);
                row.SetFixedSize(size);
            }
        }
    }

    /// <summary>Makes every row a drag source of dragging, and the window what its drags land on.</summary>
    internal void Attach(FolderedListDragging<TItem, TKey> dragging)
    {
        _dragging = dragging;
        list.DropTarget = dragging;
        RefreshRows();
    }

    /// <summary>Which folder's rows position's height is among: a heading's, an open folder's items', or, from the line down, those outside folders; null among the host's leading rows.</summary>
    internal FolderPlace? PlaceAt(Point position)
    {
        if (_rowPlaces.Count > 0 && position.Y < _rowPlaces[0].Row.Rectangle.Top)
        {
            return null;
        }

        foreach (var (row, folderId) in _rowPlaces)
        {
            if (folderId is not null && position.Y < row.Rectangle.Bottom)
            {
                return new FolderPlace(folderId);
            }
        }

        return new FolderPlace(null);
    }

    /// <summary>Colours the rows a drop would land among, a folder's heading strongest; null for none.</summary>
    internal void Highlight(FolderPlace? place)
    {
        if (_highlightedPlace != place)
        {
            _highlightedPlace = place;
            ShowHighlight();
        }
    }

    private void ShowHighlight()
    {
        foreach (var (row, folderId) in _rowPlaces)
        {
            row.OverlayFillColor = _highlightedPlace is not { } place || place.FolderId != folderId ? null
                : row is ListFolderHeader ? WindowPalette.DropTargetOverlayColor
                : WindowPalette.DropTargetItemOverlayColor;
        }

        if (_takeOutRow is { } takeOutRow)
        {
            takeOutRow.OverlayFillColor = _highlightedPlace is { FolderId: null } ? WindowPalette.DropTargetOverlayColor : null;
        }
    }

    /// <summary>While text isn't null and no item is shown outside folders, ends the list with a row saying it: somewhere to drop what is dragged out of its folder.</summary>
    internal void OfferTakeOutRow(FormattedText? text) => _takeOutText = text;

    private void ShowOrHideTakeOutRow()
    {
        var text = _outsideItems.Count == 0 ? _takeOutText : null;
        if (text is null == _takeOutRow is null)
        {
            return;
        }

        if (text is not { } shownText)
        {
            list.RemoveChild(_takeOutRow!);
            _takeOutRow!.Close();
            _takeOutRow = null;
            return;
        }

        var size = new Vector2(list.ContentSize.X, TakeOutRowHeight);
        var row = elementPool.CreateElement<Window>(list, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Horizontal, ChildCrossAlignment = ChildCrossAlignment.Center, ContentIndent = TakeOutRowTextInset },
            Layout = new ElementLayoutOptions { Size = size, MinimumSize = size, MaximumSize = size, DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
        });
        row.ContentPadding = Vector2.Zero;
        row.AddChild(elementPool.CreateElement<Label>(row, new ElementOptions
        {
            Layout = new ElementLayoutOptions { FillsRemaining = true },
            Text = new TextOptions { Text = shownText, TextColor = WindowPalette.ControlLabelTextColor },
        }));
        list.AddChild(row);
        _takeOutRow = row;
        ShowHighlight();
    }

    /// <summary>Scrolls by one frame's worth while position is near the window's top or bottom edge, inside or just past it, faster the nearer the edge.</summary>
    internal void ScrollNearEdge(Point position)
    {
        var bounds = list.Rectangle;
        if (position.X >= bounds.Left && position.X < bounds.Right && EdgeScroll.PixelsPerSecond(position.Y, bounds.Top, bounds.Bottom) is not 0f and var speed)
        {
            list.ScrollBy(new Vector2(0f, speed / GameTiming.FramesPerSecond));
        }
    }
}
