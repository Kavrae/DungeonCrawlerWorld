using Engine.Text;
using Engine.Utilities;
using FontStashSharp;
using Microsoft.Xna.Framework;
using UIEngine.Fonts;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace UIEngine.UI;

/// <summary>
/// A reusable row of grid-scoped controls -- an item count display, a click-to-cycle sort
/// button, zero or more Toggle checkboxes, and a debounced search box -- entirely generic: no
/// reference to items, tags, or any specific grid content anywhere in this class. A caller
/// supplies the sort option labels and toggle definitions (each with its own onToggled delegate)
/// at Configure time and reacts to SortOptionCycled/SearchFilterChanged; GridControl itself never
/// knows what a toggle *does*. Each Toggle owns its own on/off state and visual, and says what it
/// means through its own onToggled delegate, so no caller has to know what an index means. A Window
/// subclass, since it composes several children and owns its own event/update logic. The sort
/// control is click-to-cycle.
/// </summary>
public sealed class GridControl(ElementServices services)
    : Window(services)
{
    public const float RowHeight = 24f;

    private const float ControlGap = 4f;
    private const float TileTextPadding = 6f;
    private const float LeftMargin = 6f;
    private const float SearchBoxWidth = 112f;

    /// <summary>Widest count text this control ever needs room for without visibly resizing as digits come and go -- four digits.</summary>
    private const string WidestCountText = "9999 items";

    /// <summary>The widest count text of a control that also counts a selection (Configure's countsSelection).</summary>
    private static readonly FormattedText WidestSelectionCountText = SelectionCountTextOf(999, 999);

    /// <summary>How long the search box's text must sit unchanged before it's applied -- see DebouncedTextFilter.</summary>
    private static readonly int SearchDebounceFrames = GameTiming.FramesForSeconds(0.3f);

    private static Color ControlColor => WindowPalette.ControlBackground;
    public static Color ToggleOnColor => WindowPalette.ToggleOnColor;

    /// <summary>Fires with the newly-selected option's index into the labels Configure was given -- GridControl never knows what any index means.</summary>
    public event Action<int>? SortOptionCycled;

    /// <summary>Fires with the debounced, applied search text -- see DebouncedTextFilter.</summary>
    public event Action<string>? SearchFilterChanged;

    /// <summary>The index of the sort option shown, into the labels Configure was given.</summary>
    public int SortOptionIndex => _sortOptionIndex;

    /// <summary>The search text as last applied (SearchFilterChanged); empty for none.</summary>
    public string AppliedSearchText => _searchFilter.AppliedText;

    private readonly DebouncedTextFilter _searchFilter = new(SearchDebounceFrames);

    private IReadOnlyList<FormattedText> _sortOptionLabels = [];
    private IReadOnlyList<(FormattedText Label, bool DefaultOn, Action<bool> OnToggled)> _toggleDefinitions = [];

    /// <summary>The toggles built, in the order of _toggleDefinitions.</summary>
    private readonly List<Toggle> _toggles = [];
    private FormattedText _searchGhostText;
    private int _sortOptionIndex;
    private bool _countsSelection;

    /// <summary>What the count tile shows: the item count, or how many are selected and how many of those are hidden.</summary>
    private (int ItemCount, int SelectedCount, int HiddenCount) _shownCount;

    private SpriteFontBase _font = null!;
    private FontStashTextMeasurer _fontMeasurer = null!;
    private TextWindow _countLabel = null!;
    private Button _sortButton = null!;
    private TextBox _searchBox = null!;

    /// <summary>
    /// This control is a flush row of controls pinned to exactly RowHeight tall, like a real
    /// toolbar -- not a padded content panel -- so it opts out of the generic ContentPadding a
    /// container Window would otherwise get for having children (see Element.ContentPadding's own
    /// doc comment). Set here rather than in OnChildrenInitialized: this Window's own initial
    /// Measure/Arrange pass (which computes ContentSize) runs between Build and
    /// OnChildrenInitialized, and the children built in OnChildrenInitialized are measured within
    /// that ContentSize -- so the zero padding must be set here, before that pass, or a new
    /// instance's search box is measured shorter than its declared Size.Y on its first open
    /// (ContentPadding is a plain auto-property that Build never resets, and setting it re-lays out nothing).
    /// </summary>
    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);

        ContentPadding = Vector2.Zero;
    }

    /// <summary>Must be called after CreateElement but before Initialize (the usual Configure contract) -- sortOptionLabels must be non-empty, since the sort button always shows whichever one is currently selected. toggles may be empty (no toggles at all). countsSelection makes the count tile wide enough for SetSelectionCount.</summary>
    public void Configure(IReadOnlyList<FormattedText> sortOptionLabels, IReadOnlyList<(FormattedText Label, bool DefaultOn, Action<bool> OnToggled)> toggles, FormattedText searchGhostText, bool countsSelection = false)
    {
        if (sortOptionLabels.Count == 0)
        {
            throw new ArgumentException("GridControl needs at least one sort option label.", nameof(sortOptionLabels));
        }

        _sortOptionLabels = sortOptionLabels;
        _sortOptionIndex = 0;
        _toggleDefinitions = toggles;
        _toggles.Clear();
        _searchGhostText = searchGhostText;
        _countsSelection = countsSelection;
        _shownCount = default;
        _searchFilter.Reset();
    }

    /// <summary>
    /// Builds this control's own count/sort/toggle/search children here, not in an Initialize
    /// override that calls base first -- OnChildrenInitialized is the one point in Element's
    /// Initialize sequence that is both after MeasureAndArrange (ContentSize is real) and before
    /// Opened fires, so Opened still means "fully set up" for anyone who subscribes to it later.
    /// The same hook Window itself uses to mount IElementContent (see Window.OnChildrenInitialized).
    /// </summary>
    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();

        _font = FontService.GetFont((int)(RowHeight * FontChrome.GridControlLabelFontFraction));
        _fontMeasurer = FontService.GetTextMeasurer(_font);

        // ContentPadding is already zeroed by Build (see its own doc comment) -- LeftMargin below
        // restores this control's own original left inset now that it's no longer automatic.
        var x = LeftMargin;

        var countTileWidth = System.Math.Max(MeasureTileWidth(WidestCountText), _countsSelection ? MeasureTileWidth(WidestSelectionCountText) : 0f);
        _countLabel = CreateTile(WidestCountText, countTileWidth, x, showBorder: false);
        AddChild(_countLabel);
        x += _countLabel.CurrentSize.X + ControlGap;

        var sortButtonSize = new Vector2(MeasureWidest(_sortOptionLabels), RowHeight);
        _sortButton = ElementPoolService.CreateElement<Button>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            // Same MinimumSize == MaximumSize pinning CreateTile's own doc comment explains --
            // cycling through shorter/longer labels must never resize the button.
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, 0), Size = sortButtonSize, MinimumSize = sortButtonSize, MaximumSize = sortButtonSize, DisplayMode = ElementDisplayMode.Fixed },
            // BorderStyle left unset -- Button's own default (raised Outset, sinking to Inset
            // while actually pressed) is the right convention for a clickable control. The
            // count label beside this one is a static, non-interactive TextWindow tile and
            // keeps its own separate Inset (sunken) look via CreateTile -- that choice doesn't
            // carry over to an actual button, which needs a rest/pressed distinction to show.
            Chrome = new ElementChromeOptions { ShowBorder = true },
            Content = new ElementContentOptions { ContentColor = ControlColor },
            Text = new TextOptions { TextColor = WindowPalette.ControlLabelTextColor },
        });
        _sortButton.ContentFont = _font; // Must match the font width was measured with, or the label can wrap/clip against the tile's own fixed width.
        _sortButton.SetText(_sortOptionLabels[_sortOptionIndex]);
        _sortButton.Clicked += _ => CycleSortOption();
        AddChild(_sortButton);
        x += _sortButton.CurrentSize.X + ControlGap;

        foreach (var (label, defaultOn, onToggled) in _toggleDefinitions)
        {
            var toggleWidth = Toggle.CheckboxSize + Toggle.LabelGap + _fontMeasurer.MeasureLineWidth(label);
            var toggle = ElementPoolService.CreateElement<Toggle>(this, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
                Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, 0), Size = new Vector2(toggleWidth, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = false, CanUserFocus = false },
                Content = new ElementContentOptions { ContentColor = Color.Transparent },
            });
            toggle.Configure(defaultOn, ToggleOnColor, ControlColor, onToggled);
            toggle.SetLabel(label, _font, WindowPalette.ControlLabelTextColor);
            AddChild(toggle);
            _toggles.Add(toggle);
            x += toggleWidth + ControlGap;
        }

        _searchBox = ElementPoolService.CreateElement<TextBox>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = SearchBoxPosition(), Size = new Vector2(SearchBoxWidth, RowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = false },
            Content = new ElementContentOptions { ContentColor = ControlColor },
            Text = new TextOptions { TextColor = WindowPalette.ControlLabelTextColor },
        });
        _searchBox.ContentFont = _font;
        _searchBox.GhostText = _searchGhostText;
        AddChild(_searchBox); // Already initializes _searchBox -- see Element.AddChild's own doc comment.

        Resized += OnSelfResized;

        _countLabel.UpdateText(ItemCountTextOf(0));
    }

    /// <summary>Keeps the search box right-aligned to this control's own right edge as it resizes -- mirrors TabbedContent's own OnHostWindowResized repositioning its search box the same way. The left-aligned count/sort/toggle tiles need no equivalent -- their own widths/positions are fixed regardless of this control's overall width.</summary>
    private void OnSelfResized(Element _) => _searchBox.SetRelativePosition(SearchBoxPosition());

    private Vector2 SearchBoxPosition() => new(ContentSize.X - SearchBoxWidth, 0);

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_searchFilter.Update(_searchBox.OriginalText))
        {
            SearchFilterChanged?.Invoke(_searchFilter.AppliedText);
        }
    }

    /// <summary>Updates the count display in place -- fixed-width (see WidestCountText), so this never shifts the sort/toggle/search controls to its right.</summary>
    public void SetItemCount(int count) => ShowCount((count, 0, 0));

    /// <summary>Shows how many items are selected, and how many of those aren't listed, in place of the item count.</summary>
    public void SetSelectionCount(int selectedCount, int hiddenCount) => ShowCount((0, selectedCount, hiddenCount));

    /// <summary>"4 selected", or "4 selected, 1 hidden".</summary>
    public static FormattedText SelectionCountTextOf(int selectedCount, int hiddenCount) =>
        hiddenCount > 0 ? $"{selectedCount} selected, {hiddenCount} hidden" : $"{selectedCount} selected";

    /// <summary>Shows the toggle at index as isOn without notifying its onToggled -- for a setting something else can change too.</summary>
    public void SetToggleOn(int index, bool isOn)
    {
        if (index < _toggles.Count && _toggles[index].IsOn != isOn)
        {
            _toggles[index].SetIsOn(isOn);
        }
    }

    private static string ItemCountTextOf(int count) => $"{count} items";

    private void ShowCount((int ItemCount, int SelectedCount, int HiddenCount) count)
    {
        if (count != _shownCount)
        {
            _shownCount = count;
            _countLabel.UpdateText(count.SelectedCount > 0 ? SelectionCountTextOf(count.SelectedCount, count.HiddenCount) : ItemCountTextOf(count.ItemCount));
        }
    }

    private void CycleSortOption()
    {
        _sortOptionIndex = (_sortOptionIndex + 1) % _sortOptionLabels.Count;
        _sortButton.SetText(_sortOptionLabels[_sortOptionIndex]);
        SortOptionCycled?.Invoke(_sortOptionIndex);
    }

    /// <summary>Widest of a set of labels, in the same units MeasureTileWidth returns -- used to size the sort button once for its widest possible label, so cycling through shorter/longer labels never resizes it (see CreateTile's own MinimumSize == MaximumSize pinning).</summary>
    private float MeasureWidest(IReadOnlyList<FormattedText> labels)
    {
        var widest = 0f;
        foreach (var label in labels)
        {
            widest = System.Math.Max(widest, MeasureTileWidth(label));
        }

        return widest;
    }

    private float MeasureTileWidth(FormattedText text) => _fontMeasurer.MeasureLineWidth(text) + TileTextPadding * 2;

    /// <summary>
    /// A plain TextWindow tile, the same shape TabbedContent's own tab tiles use -- MinimumSize
    /// == MaximumSize == its own Size pins it immune to any ambient resize/rearrange cascade
    /// (see TabbedContent's own doc comment on why that matters). relativePositionX is baked
    /// into the creation options directly, not set by a follow-up SetRelativePosition call.
    /// </summary>
    private TextWindow CreateTile(string text, float width, float relativePositionX, bool showBorder)
    {
        var tileSize = new Vector2(width, RowHeight);
        var tile = ElementPoolService.CreateElement<TextWindow>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(relativePositionX, 0), Size = tileSize, MinimumSize = tileSize, MaximumSize = tileSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = showBorder, BorderStyle = BorderStyle.Inset, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = ControlColor },
            Text = new TextOptions { Text = text, TextColor = WindowPalette.ControlLabelTextColor },
        });
        tile.ContentFont = _font; // Must match the font width was measured with, or the label can wrap/clip against the tile's own fixed width.
        return tile;
    }
}
