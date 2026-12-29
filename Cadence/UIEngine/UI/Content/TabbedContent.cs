using Engine.Text;
using Engine.Utilities;
using FontStashSharp;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI.Content;

/// <summary>
/// Horizontally-scrollable tab strip below the host window's title bar, with one shared
/// scrolling body window beneath it whose IElementContent is swapped on tab switch (see
/// SwitchTab) rather than keeping one child window per tab alive forever -- Element.Update
/// recurses into every child regardless of IsVisible, so a one-window-per-tab design would tick
/// every tab ever viewed on every frame. Each tab header is a real child Button tile (not a
/// hand-drawn Rectangle) inside a CanUserScrollHorizontal header Window -- real children get
/// scrolling, click routing, and absolute-position tracking for free from the normal Element
/// pipeline, rather than each needing its own bespoke version (see the git history for the
/// former flat-Rectangle approach, which supported neither scrolling nor a runtime-changeable
/// tab list). Tab-index bookkeeping reads positions only out of _headerTiles, which this class
/// alone controls the order of, never out of ChildElements. The selected tile's BorderStyle
/// is Outset (every other tile's Inset) and it keeps TabTileColor/TabLabelColor (dark
/// background, white text); every unselected tile is tinted WindowPalette.PanelContentColor/
/// BodyTextColor (light gray background, black text) instead, so the active tab reads clearly
/// against the rest of the strip. The tab list itself is rebuildable at runtime via
/// SetTabs, for a host whose tabs follow data that changes (one tab per tag present, say).
///
/// A right-aligned search box shares the tab row unless showsTabSearch is false (see _searchBox), debounce-filtering which tab
/// headers are visible by a case-insensitive Label.Contains match -- the default tab (defaultTabIndex: the one a fresh list opens on, "All" in the inventory) always
/// stays visible regardless of the filter. Filtering only ever changes which header tiles exist;
/// _tabs/_bodyWindow/_activeTabIndex are untouched, so the active tab's content keeps showing
/// even if a search happens to hide its own header tile. Since a filtered tab list is no longer
/// a contiguous, same-order subset of _tabs, _headerTiles now carries each visible tile's real
/// _tabs index alongside it, rather than relying on its own list position to mean that index.
/// </summary>
/// <param name="defaultTabIndex">The tab shown when the content opens, and when SetTabs no longer holds the tab that was shown.</param>
/// <param name="toolbar">A row between the tab strip and the body that every tab shares and a tab switch never rebuilds -- a grid's search and sort, which keep their state and focus from tab to tab; none for no row.</param>
/// <param name="toolbarHeight">The toolbar row's height.</param>
/// <param name="showsTabSearch">Whether the tab row has its search box; without it the tabs get the whole row.</param>
public sealed class TabbedContent(IReadOnlyList<TabbedContent.TabDefinition> tabs, ElementPoolService elementPoolService, FontService fontService, Color? bodyBackgroundColor = null, int defaultTabIndex = 0, IElementContent? toolbar = null, float toolbarHeight = 0f, bool showsTabSearch = true) : IElementContent
{
    /// <summary>One tab: its label and what it shows.</summary>
    /// <param name="StartsGroup">Whether the header leaves TabGroupGap before this tab, marking it the first of a different kind of tab.</param>
    public sealed record TabDefinition(FormattedText Label, IElementContent Content, bool StartsGroup = false);

    /// <summary>The space the header leaves before a tab that starts a group.</summary>
    public const float TabGroupGap = 14f;

    private const float TabHeaderHeight = 28f;
    private const float TabHorizontalPadding = 9f;

    private const float SearchBoxWidth = 112f;
    private const float SearchBoxGap = 4f;
    private const string SearchGhostText = "Search Tabs";

    /// <summary>How long the search box's text must sit unchanged before it's applied as a filter -- 300ms.</summary>
    private static readonly int SearchDebounceFrames = GameTiming.FramesForSeconds(0.3f);

    private static Color TabTileColor => WindowPalette.ControlBackground;
    private static Color TabLabelColor => WindowPalette.TabLabelColor;

    private static Color SearchBoxColor => new(WindowPalette.PanelBackgroundColor.R / 2, WindowPalette.PanelBackgroundColor.G / 2, WindowPalette.PanelBackgroundColor.B / 2);

    private IReadOnlyList<TabDefinition> _tabs = tabs;

    /// <summary>
    /// Currently-visible header tiles, each paired with the real _tabs index it represents --
    /// never read from _tabHeaderWindow.ChildElements, and not necessarily a contiguous run of
    /// _tabs either, since the search filter (see ApplySearchFilter) can skip entries. This list
    /// is rebuilt fresh alongside the tiles and never reordered afterward, so TabIndex is always
    /// the one true source for "which tab does this tile activate."
    /// </summary>
    private readonly List<(int TabIndex, Button Tile)> _headerTiles = [];

    private Window _hostWindow = null!;
    private Window _tabHeaderWindow = null!;
    private Window _bodyWindow = null!;
    private Window? _toolbarWindow;

    /// <summary>Where the body starts: below the tab strip and the toolbar row, if there is one.</summary>
    private float BodyTop => TabHeaderHeight + (toolbar is null ? 0f : toolbarHeight);
    private TextBox? _searchBox;
    private SpriteFontBase _font = null!;
    private int _activeTabIndex = -1;

    private readonly DebouncedTextFilter _searchFilter = new(SearchDebounceFrames);

    /// <summary>
    /// hostWindow's own children are already guaranteed empty by the time this runs --
    /// Window.SetContent (which always precedes Initialize, see its own doc comment) clears them
    /// defensively as the single choke point for that; No defensive unsubscribe is needed for the Resized
    /// subscription below either -- ElementPoolService.CloseElement clears every event on a pooled
    /// hostWindow (Resized included) when it closes, and a pooled window is never reinitialized without
    /// closing first.
    /// </summary>
    public void Initialize(Window hostWindow)
    {
        _hostWindow = hostWindow;
        _font = fontService.GetFont((int)(TabHeaderHeight * FontChrome.TabHeaderLabelFontFraction));

        _tabHeaderWindow = elementPoolService.CreateElement<Window>(hostWindow, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = new Vector2(HeaderStripWidth(hostWindow.ContentSize.X), TabHeaderHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserScrollHorizontal = true, ScrollbarVisibility = ScrollbarVisibility.Hidden, CanUserFocus = false },
        });
        // A tab strip's own tiles must flush-tile edge to edge (like any real tab bar) and stay
        // aligned with the sibling search box beside it -- the generic ContentPadding this Window
        // would otherwise get for having children (see Element.ContentPadding) shifted every tile
        // down and right without the search box moving to match, both misaligning them and
        // clipping each tile's bottom (still TabHeaderHeight tall, now rendered starting
        // ContentPadding.Y lower within a viewport that never grew to compensate).
        _tabHeaderWindow.ContentPadding = Vector2.Zero;
        hostWindow.AddChild(_tabHeaderWindow);

        if (showsTabSearch)
        {
            _searchBox = elementPoolService.CreateElement<TextBox>(hostWindow, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
                Layout = new ElementLayoutOptions { RelativePosition = SearchBoxPosition(hostWindow.ContentSize.X), Size = new Vector2(SearchBoxWidth, TabHeaderHeight), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false },
                Content = new ElementContentOptions { ContentColor = SearchBoxColor },
                Text = new TextOptions { TextColor = TabLabelColor },
            });
            _searchBox.ContentFont = _font;
            _searchBox.GhostText = SearchGhostText;
            hostWindow.AddChild(_searchBox);
        }

        _bodyWindow = elementPoolService.CreateElement<Window>(hostWindow, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions
            {
                RelativePosition = new Vector2(0, BodyTop),
                Size = hostWindow.ContentSize - new Vector2(0, BodyTop),
                DisplayMode = ElementDisplayMode.Fixed,
            },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserScrollVertical = true, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = bodyBackgroundColor ?? WindowPalette.ListBackgroundColor },
        });
        hostWindow.AddChild(_bodyWindow);

        if (toolbar is not null)
        {
            _toolbarWindow = elementPoolService.CreateElement<Window>(hostWindow, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, TabHeaderHeight), Size = new Vector2(hostWindow.ContentSize.X, toolbarHeight), DisplayMode = ElementDisplayMode.Fixed, IsTransparent = true },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            });
            _toolbarWindow.ContentPadding = Vector2.Zero;
            _toolbarWindow.SetContent(toolbar);
            hostWindow.AddChild(_toolbarWindow);
        }

        hostWindow.Resized += OnHostWindowResized;

        RebuildHeaderTiles();
        SwitchTab(defaultTabIndex);
    }

    /// <summary>Only the tab search's debounce: the active tab's content is the body window's, which updates it once a frame.</summary>
    public void Update(GameTime gameTime) => UpdateSearchFilterDebounce();

    /// <summary>Nothing to draw directly -- the tab strip is real child Button tiles (drawn through the normal child-element pass), and the active tab's own content renders the same way through _bodyWindow.</summary>
    public void DrawContent(GameTime gameTime)
    {
    }

    /// <summary>
    /// Replaces the tab list wholesale and rebuilds the header strip. Every TabDefinition here is a fresh
    /// instance (even one representing "the same tab" conceptually, e.g. "All") since whatever
    /// drives the list may have shifted -- so this always deactivates whatever was
    /// active under the old list and initializes fresh under the new one, rather than trying to
    /// detect "did this specific tab's content actually change." Selection is preserved by
    /// matching the previously-active tab's Label against the new list; if no tab with that
    /// label exists anymore, falls back to
    /// the default tab (defaultTabIndex, "All" in the inventory). The currently-applied search filter (if any) carries over unchanged --
    /// picking up an item mid-search shouldn't clear what was typed.
    /// </summary>
    public void SetTabs(IReadOnlyList<TabDefinition> newTabs)
    {
        var previousLabel = _activeTabIndex >= 0 ? _tabs[_activeTabIndex].Label.Text : null;

        if (_activeTabIndex >= 0)
        {
            _tabs[_activeTabIndex].Content.Deactivate();
        }

        _tabs = newTabs;
        _activeTabIndex = -1;
        RebuildHeaderTiles();

        var newIndex = previousLabel is not null ? IndexOfLabel(previousLabel) : -1;
        SwitchTab(newIndex >= 0 ? newIndex : defaultTabIndex);
    }

    private int IndexOfLabel(string label)
    {
        for (var i = 0; i < _tabs.Count; i++)
        {
            if (_tabs[i].Label.Text == label)
            {
                return i;
            }
        }

        return -1;
    }

    private void SwitchTab(int index)
    {
        if (index == _activeTabIndex)
        {
            return;
        }

        if (_activeTabIndex >= 0)
        {
            _tabs[_activeTabIndex].Content.Deactivate();
        }

        _activeTabIndex = index;
        _bodyWindow.SetContent(_tabs[index].Content);
        _tabs[index].Content.Initialize(_bodyWindow);
        UpdateHeaderSelectionVisuals();
    }

    private void UpdateHeaderSelectionVisuals()
    {
        foreach (var (tabIndex, tile) in _headerTiles)
        {
            var isSelected = tabIndex == _activeTabIndex;
            tile.RestingBorderStyle = isSelected ? BorderStyle.Outset : BorderStyle.Inset;
            tile.SetContentColor(isSelected ? TabTileColor : WindowPalette.PanelContentColor);
            tile.TextColor = isSelected ? TabLabelColor : WindowPalette.BodyTextColor;
        }
    }

    /// <summary>
    /// Polls the search box's own text once per frame rather than reacting to a text-changed
    /// event -- TextBox has no such event (it mutates OriginalText directly from
    /// OnTextInputAction/OnKeyPressAction), and polling is cheap/simple enough here that adding
    /// one wasn't worth it. Debounce timing/state itself lives in DebouncedTextFilter now (see
    /// its own doc comment) -- this just reacts once it reports a newly-applied value.
    /// </summary>
    private void UpdateSearchFilterDebounce()
    {
        if (_searchBox is { } searchBox && _searchFilter.Update(searchBox.OriginalText))
        {
            ApplySearchFilter();
        }
    }

    private void ApplySearchFilter()
    {
        RebuildHeaderTiles();
        UpdateHeaderSelectionVisuals();
    }

    private void OnHostWindowResized(Element _)
    {
        _tabHeaderWindow.SetSize(new Vector2(HeaderStripWidth(_hostWindow.ContentSize.X), TabHeaderHeight));
        _searchBox?.SetRelativePosition(SearchBoxPosition(_hostWindow.ContentSize.X));
        _toolbarWindow?.SetSize(new Vector2(_hostWindow.ContentSize.X, toolbarHeight));
        _bodyWindow.SetSize(_hostWindow.ContentSize - new Vector2(0, BodyTop));
    }

    private float HeaderStripWidth(float hostContentWidth) => showsTabSearch ? hostContentWidth - SearchBoxWidth - SearchBoxGap : hostContentWidth;

    private static Vector2 SearchBoxPosition(float hostContentWidth) => new(hostContentWidth - SearchBoxWidth, 0);

    /// <summary>
    /// The default tab (defaultTabIndex) is exempt from the filter and always gets a tile -- every other tab only
    /// gets one when _searchFilter.AppliedText is empty (no active search) or its Label contains
    /// it (case-insensitive). Filtering only changes which tiles exist here; it never touches
    /// _tabs itself, _bodyWindow's content, or _activeTabIndex -- see this class's own doc comment.
    /// CloseAllChildren below also clears each old tile's own Clicked subscription as a side
    /// effect (see ElementPoolService.CloseElement's own doc comment) -- no manual unsubscribe
    /// needed here anymore.
    /// </summary>
    private void RebuildHeaderTiles()
    {
        elementPoolService.CloseAllChildren(_tabHeaderWindow);
        _headerTiles.Clear();

        var x = 0f;
        for (var tabIndex = 0; tabIndex < _tabs.Count; tabIndex++)
        {
            var tab = _tabs[tabIndex];
            if (tabIndex != defaultTabIndex && _searchFilter.AppliedText.Length > 0 && !tab.Label.Text.Contains(_searchFilter.AppliedText, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (tab.StartsGroup && x > 0)
            {
                x += TabGroupGap;
            }

            var width = fontService.GetTextMeasurer(_font).MeasureLineWidth(tab.Label) + TabHorizontalPadding * 2;

            var tileSize = new Vector2(width, TabHeaderHeight);
            var tile = elementPoolService.CreateElement<Button>(_tabHeaderWindow, new ElementOptions
            {
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, 0), Size = tileSize, MinimumSize = tileSize, MaximumSize = tileSize, DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true, BorderStyle = BorderStyle.Inset, ShowTitle = false, CanUserFocus = false },
                Content = new ElementContentOptions { ContentColor = TabTileColor },
                Text = new TextOptions { TextColor = TabLabelColor },
            });
            tile.ContentFont = _font; // Must match the font width was measured with above, or the label can be cut against the tile's own fixed width.
            tile.SetText(tab.Label);
            _tabHeaderWindow.AddChild(tile);

            var capturedIndex = tabIndex;
            tile.Clicked += _ => SwitchTab(capturedIndex);

            _headerTiles.Add((tabIndex, tile));

            x += width;
        }
    }
}
