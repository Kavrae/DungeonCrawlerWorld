using Engine.Tags;
using Engine.Text;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI.Content;
using Presentation.UI.Looting;
using UIEngine;
using UIEngine.Fonts;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;
using UIEngine.UI.Chrome;

namespace Presentation.UI.Inventory;

/// <summary>Another entity's inventory beside the player's: a summary, a header with its stack count, a grid that grows and shrinks a row at a time, and its Gold/Credits.</summary>
/// <remarks>
/// Every position and size is explicit -- fixed offsets and a fixed column count -- never ambient ContentSize
/// propagation or auto-tiling, which jumble a window built by hand this way.
/// The window is exactly as wide as its grid's columns, unless it has a FixedWindowWidth. While the inventory has room for another stack (StackCapacity) the grid shows one row more than its cells fill (a full grid
/// always has an empty row to drop into), and once it is full no more than its cells fill, from MinimumGridRows to MaximumGridRows; it gains the row the moment its last
/// one fills and loses it once a row and one more cell have emptied, so the two mirror each other. Past
/// MaximumGridRows it scrolls, its empty row the last one scrolled to (InventoryGridContent.ShowsTrailingEmptyRow), and widens by the scrollbar so no column is lost; until then it shows no scrollbar, so cells laid out before the grid has its rows never take a column away. Each stack is a cell of its own, so
/// the cells always match the header's stack count, which is what an inventory's capacity limits. The player can't
/// resize it; the subclass says what the summary reads and how the grid is shaped.
/// </remarks>
public abstract class ContainerInventoryWindow(
    ElementServices services,
    InventoryServices inventoryServices,
    World world,
    ContextMenuController contextMenuController,
    MapViewState mapViewState)
    : Window(services)
{
    private static readonly Vector2 IconSize = new(48, 48);
    private const float Padding = 8f;
    private const string UnlimitedCapacityText = "∞";
    private static readonly float RowHeight = InventoryGridContent.CellSize.Y + InventoryGridContent.CellGap;

    /// <summary>What every window beside the player's inventory is created with.</summary>
    internal static ElementOptions CreateOptions() => new ElementOptions
    {
        Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
        Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, DisplayMode = ElementDisplayMode.Fixed },
        Chrome = new ElementChromeOptions
        {
            ShowTitle = true,
            ShowBorder = true,
            CanUserClose = true,
            CanUserMove = true,
            CanUserResize = false,
            CanUserFocus = true,
        },
        Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
    };

    private Window _gridWindow = null!;
    private InventoryGridContent _gridContent = null!;
    private TextWindow _gridHeader = null!;
    private int _gridRows;
    private int _gridColumns;
    private bool _gridScrolls;
    private bool _windowSizeStale;
    private float _summaryHeight;
    private readonly List<TextWindow> _summaryLines = [];
    private SummarySubject _summarySubject;
    private CurrencyRowContent _currencyRow = null!;
    private readonly KeyedCache<(int StackCount, int? Capacity), string> _stackCountText = new();
    private readonly KeyedCache<(int Count, int HiddenCount), FormattedText> _selectionCountText = new();

    /// <summary>One line of the summary or the grid header, at the default font size.</summary>
    private float TextLineHeight => TextWindow.SingleLineHeight(FontService.GetFont(FontChrome.DefaultFontSize));

    protected int EntityId { get; private set; }

    /// <summary>What every item window reads and does, for a subclass that needs more of it than this class's own grid and currency row.</summary>
    protected InventoryServices InventoryServices => inventoryServices;

    /// <summary>How many cells a grid row holds.</summary>
    protected abstract int GridColumns { get; }

    /// <summary>One cell's width: InventoryGridContent's own for the cell type this grid builds.</summary>
    protected abstract float GridCellWidth { get; }

    /// <summary>The fewest rows shown, however few items there are.</summary>
    protected abstract int MinimumGridRows { get; }

    /// <summary>The most rows shown before the grid scrolls.</summary>
    protected abstract int MaximumGridRows { get; }

    /// <summary>The most stacks the inventory can hold, shown after its count in the header; null for no limit, shown as UnlimitedCapacityText.</summary>
    protected abstract int? StackCapacity { get; }

    /// <summary>The window's width when it is set rather than fitted to its grid's columns (the shop's: two cards and a scrollbar); the grid keeps its own width at the left.</summary>
    protected virtual float? FixedWindowWidth => null;

    /// <summary>The view this window's grid shows, switched elsewhere (the shop's, from the player's Inventory window); null for a grid always in Icon view (the loot window).</summary>
    protected virtual GridViewSetting? GridViewSetting => null;

    /// <summary>The summary's lines beside the icon, top to bottom -- built when the window opens and again when Subject changes; each wraps and pushes what follows down.</summary>
    protected abstract IReadOnlyList<FormattedText> BuildSummaryLines();

    /// <summary>What the summary's lines depend on that can change while the window is open; the default for a window whose lines never change.</summary>
    protected virtual SummarySubject Subject => default;

    /// <param name="OnlyItemShown">The item an item pile is named after while it holds only that.</param>
    /// <param name="IsDead">Whether there is a death to tell of.</param>
    protected readonly record struct SummarySubject(Guid? OnlyItemShown, bool IsDead);

    private float GridColumnsWidth => GridColumns * GridCellWidth + (GridColumns - 1) * InventoryGridContent.CellGap;

    private float GridWidth => GridColumnsWidth + (_gridScrolls ? WindowChrome.ScrollbarThickness : 0f);

    private float GridTop => _summaryHeight + Padding + TextLineHeight;

    /// <summary>Must be called after CreateElement but before Initialize. Registers the currency row here, so FooterHeight is set before the first measure.</summary>
    public void Configure(int entityId)
    {
        EntityId = entityId;
        _gridRows = 0;
        _gridColumns = 0;
        _gridScrolls = false;
        _windowSizeStale = false;
        _summaryHeight = IconSize.Y;
        _summaryLines.Clear();
        OnConfigured();

        // This window is the secondary target for as long as it exists, so its currency row only ever offers "Take".
        var footerButton = BuildFooterButton();
        _currencyRow = new CurrencyRowContent(entityId, inventoryServices, world, contextMenuController, ElementPoolService, () => EntityId, mapViewState, showLabels: footerButton is null, rowButton: footerButton);
        SetFooterContent(_currencyRow, _currencyRow.RequiredHeight);
    }

    /// <summary>The button beside the currency amounts, if this window has one; the amounts drop their labels to make room.</summary>
    protected virtual CurrencyRowButton? BuildFooterButton() => null;

    /// <summary>Per-entity setup a subclass keeps, run by Configure.</summary>
    protected virtual void OnConfigured()
    {
    }

    /// <summary>Sized for the minimum before any child is built (the footer host is made off this window's ContentSize), then fitted to the cells the grid built.</summary>
    protected override void OnChildrenInitialized()
    {
        _gridRows = MinimumGridRows;
        SetWindowSize();

        base.OnChildrenInitialized();

        BuildSummary();
        BuildGridHeader();
        BuildGrid();
        FitGridToCells();
        UpdateGridHeader();
    }

    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);
        FitFooterToCurrency();
        FollowSummarySubject();
        FitGridToCells();
        UpdateGridHeader();
    }

    private void FitFooterToCurrency()
    {
        var requiredHeight = _currencyRow.RequiredHeight;
        if (requiredHeight != FooterHeight)
        {
            ResizeFooter(requiredHeight);
        }
    }

    private void UpdateGridHeader()
    {
        if (_gridContent.SeveralSelected is { } selected)
        {
            _gridHeader.UpdateText(_selectionCountText.Get(selected, static key => GridControl.SelectionCountTextOf(key.Count, key.HiddenCount)));
            return;
        }

        _gridHeader.UpdateText(_stackCountText.Get((inventoryServices.InventoryView.CountStacks(EntityId), StackCapacity), static key => key.Capacity is { } capacity ? $"{key.StackCount}/{capacity}" : $"{key.StackCount}/{UnlimitedCapacityText}"));
    }

    /// <summary>Resizes the window and its grid when the cells shown need another row or leave one spare, or the view changes its column count -- never otherwise.</summary>
    /// <remarks>While something else holds the window's size (a comparison: Element.IsTemporarilyPlaced) only the grid is resized, inside a window that scrolls; the window is fitted once that ends.</remarks>
    private void FitGridToCells()
    {
        var cellCount = _gridContent.VisibleItemCount;
        var rowsFilled = (cellCount + GridColumns - 1) / GridColumns;
        var hasRoomForAnotherStack = HasRoomForAnotherStack();
        var rowsWanted = hasRoomForAnotherStack ? cellCount / GridColumns + 1 : rowsFilled;
        var rows = System.Math.Clamp(rowsWanted, MinimumGridRows, MaximumGridRows);
        var scrolls = rowsWanted > MaximumGridRows;
        _gridContent.ShowsTrailingEmptyRow = scrolls && hasRoomForAnotherStack;
        if (rows == _gridRows && scrolls == _gridScrolls && GridColumns == _gridColumns)
        {
            if (_windowSizeStale && !IsTemporarilyPlaced)
            {
                _windowSizeStale = false;
                SetWindowSize();
            }

            return;
        }

        _gridColumns = GridColumns;
        _gridRows = rows;
        _gridScrolls = scrolls;
        _gridWindow.ScrollbarVisibility = scrolls ? ScrollbarVisibility.Auto : ScrollbarVisibility.Hidden;
        if (IsTemporarilyPlaced)
        {
            _windowSizeStale = true;
        }
        else
        {
            SetWindowSize();
        }

        PlaceGridAndHeader();
    }

    private void PlaceGridAndHeader()
    {
        _gridWindow.SetBounds(new Vector2(0, GridTop), new Vector2(GridWidth, _gridRows * RowHeight));
        _gridHeader.SetBounds(new Vector2(0, _summaryHeight + Padding), new Vector2(GridWidth, TextLineHeight));
    }

    /// <summary>Builds the summary's lines again when what they depend on has changed, moving the grid only when they need another height.</summary>
    private void FollowSummarySubject()
    {
        if (Subject == _summarySubject)
        {
            return;
        }

        var previousHeight = _summaryHeight;
        BuildSummaryText();
        if (_summaryHeight == previousHeight)
        {
            return;
        }

        if (IsTemporarilyPlaced)
        {
            _windowSizeStale = true;
        }
        else
        {
            SetWindowSize();
        }

        PlaceGridAndHeader();
    }

    /// <summary>Whether the inventory can take one more stack: always without a StackCapacity (a shop), else while it holds fewer.</summary>
    private bool HasRoomForAnotherStack() =>
        StackCapacity is not { } capacity || inventoryServices.InventoryView.CountStacks(EntityId) < capacity;

    /// <summary>The content area holds the summary, header and grid at their current size; ContentInset adds the chrome and the footer.</summary>
    private void SetWindowSize()
    {
        var size = new Vector2(GridWidth, GridTop + _gridRows * RowHeight) + ContentInset;
        if (FixedWindowWidth is { } width)
        {
            size.X = width;
        }

        SetMinimumSize(size);
        SetSize(size);
    }

    private void BuildSummary()
    {
        var icon = ElementPoolService.CreateElement<EntityIconElement>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = IconSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        icon.Configure(EntityId, IconSize);
        AddChild(icon);

        BuildSummaryText();
        SetWindowSize();
    }

    /// <summary>Replaces the summary's lines, each as tall as its text wraps to, and measures the summary's height from them.</summary>
    private void BuildSummaryText()
    {
        foreach (var line in _summaryLines)
        {
            ElementPoolService.CloseElement(line);
        }

        _summaryLines.Clear();
        _summarySubject = Subject;

        var textX = IconSize.X + Padding;
        var textWidth = GridColumnsWidth - textX;
        var textHeight = 0f;
        foreach (var text in BuildSummaryLines())
        {
            var line = CreateTextLine(new Vector2(textX, textHeight), new Vector2(textWidth, TextLineHeight), text);
            AddChild(line);
            var lineHeight = TextLineHeight + (line.TextLayout.LineCount - 1) * line.ContentFont.LineHeight;
            line.SetBounds(new Vector2(textX, textHeight), new Vector2(textWidth, lineHeight));
            _summaryLines.Add(line);
            textHeight += lineHeight;
        }

        _summaryHeight = System.Math.Max(textHeight, IconSize.Y);
    }

    /// <summary>The line above the grid: the stack count on the left (how many are selected, while several are), room on the right for what an inventory will also show (weight).</summary>
    private void BuildGridHeader()
    {
        _gridHeader = CreateTextLine(new Vector2(0, _summaryHeight + Padding),new Vector2(GridWidth, TextLineHeight), string.Empty);
        AddChild(_gridHeader);

    }

    private TextWindow CreateTextLine(Vector2 position, Vector2 size, FormattedText text) =>
        ElementPoolService.CreateElement<TextWindow>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
            Text = new TextOptions { Text = text, TextColor = Color.White },
        });

    private void BuildGrid()
    {
        _gridWindow = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(0, GridTop), Size = new Vector2(GridWidth, _gridRows * RowHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserScrollVertical = true, ScrollbarVisibility = ScrollbarVisibility.Hidden, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });

        // Flush against the grid window's bounds: the rows are sized to its cells, with no padding budgeted in.
        _gridWindow.ContentPadding = Vector2.Zero;

        // Activate is player-inventory-only (InventoryGridContent.CanActivate), so it is never reached here.
        _gridContent = new InventoryGridContent(world, inventoryServices, ElementPoolService, contextMenuController, EntityId, filterTag: GameplayTag.None, () => EntityId, mapViewState, static (_, _) => { }, static _ => { }, viewSetting: GridViewSetting);
        _gridWindow.SetContent(_gridContent);
        AddChild(_gridWindow);
    }
}
