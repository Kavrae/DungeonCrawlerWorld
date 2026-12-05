using Engine.ECS.Systems;
using Engine.Tags;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.ItemPiles;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Game.Tags;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.Input.DragDrop;
using Presentation.UI.Chrome;
using Presentation.UI.Inventory;
using UIEngine;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Content;

/// <summary>
/// Grid of item-stack icons for one entity's inventory, optionally filtered to stacks whose item
/// has filterTag (GameplayTag.None shows every stack -- the "All" tab) -- one InventoryItemStackCell per
/// stack, no empty filler cells, wraps to hostWindow's width and scrolls vertically without limit
/// (the host tab body window already has CanUserScrollVertical -- see TabbedContent). Sorted
/// alphabetically by item name by default (SortOrder), further narrowed by NameFilter (a
/// case-insensitive Name.Contains match) -- both settable properties
/// driven by GridControl via InventoryTabContent, this class has no idea either of those exist.
/// Rebuilds (destroy-all, recreate-all -- cheap, since this only fires on an actual inventory
/// mutation or a property change, not every frame) whenever the pool's per-entity version
/// changes, or SortOrder/NameFilter actually changes. Its hover is
/// the cell UiInputController finds under the pointer (Element.IsPointerOver), so a cell under
/// another window or scrolled out of view is never hovered; it is reported to ItemHoverDetails every
/// update, with this instance as the owner (one independent poller per tab, or per Trade column).
/// While a shop is open it prices the items it shows for Item Details (IItemShopPricingSource).
/// </summary>
public sealed class InventoryGridContent(
    World world,
    InventoryServices inventoryServices,
    ElementPoolService elementPoolService,
    ContextMenuController contextMenuController,
    int entityId,
    GameplayTag filterTag,
    Func<int?> getSecondaryTargetEntityId,
    MapViewState mapViewState,
    Action<int, uint> onItemSelected,
    Action<int, uint> onActivateRequested,
    Action<int> onOpenLootboxesRequested,
    // Null (every non-trade caller) -- this grid's own pricing direction/cell type derive from
    // mapViewState.OpenShopEntityId/entityId as they always have. Non-null only for the trade
    // window's own two columns, which need TradeItemStackCell instead of
    // Shop/InventoryItemStackCell and a pricing direction that entityId == shopEntityId can never
    // express (neither trade-offer entity is ever the real shop) -- true for the shop-side column
    // (buy pricing, same direction the real shop grid uses), false for the player-side column
    // (sell pricing, same direction the real player grid uses). See IsThisGridTheShop's own use
    // below for every place this substitutes for the ordinary entity-id check.
    bool? tradeGridIsShopSide = null,
    GridViewSetting? viewSetting = null) : IElementContent, IContentDropTarget, IItemShopPricingSource
{
    private readonly ItemCatalog _itemCatalog = inventoryServices.ItemCatalog;
    private readonly InventoryView _inventoryView = inventoryServices.InventoryView;
    private readonly ShopView _shopView = inventoryServices.ShopView;
    private readonly CurrencyView _currencyView = inventoryServices.CurrencyView;
    private readonly ActionStateView _actionStateView = inventoryServices.ActionStateView;
    private readonly InventoryCommands _inventoryCommands = inventoryServices.InventoryCommands;
    private readonly CurrencyCommands _currencyCommands = inventoryServices.CurrencyCommands;
    private readonly ShopCommands _shopCommands = inventoryServices.ShopCommands;

    /// <summary>50% larger than the original (24,24) for readability. internal, not private -- SecondaryInventoryWindow/ShopWindow both derive their own fixed grid width from this and CellGap rather than hand-duplicating the numbers (see their own doc comments on why that duplication was a landmine).</summary>
    public static readonly Vector2 CellSize = new(36, 36);

    /// <summary>Width multiplier for a shop-mode cell (see ShopItemStackCell) -- 4x wider than CellSize at the same height, room for sprite + name + price instead of just an icon. internal, not private -- ShopWindow derives its own fixed grid width from this and CellSize/CellGap rather than hand-duplicating the number.</summary>
    internal const float ShopCellWidthMultiplier = 4f;

    internal const float CellGap = 1f;

    /// <summary>The entity whose inventory this grid displays.</summary>
    public int EntityId => entityId;

    private readonly InventoryDropTarget _dropTarget = new(entityId);

    /// <summary>A drop anywhere on this grid, a cell or the space between them, lands in its entity's inventory.</summary>
    public object? DropTargetFor(object payload, Point position) => _dropTarget;

    /// <summary>Same LightGreen/LightCoral pair ShopItemStackCell's own price-line color and ItemDetailsWindow's BetterColor/WorseColor already use (LightCoral, not IndianRed -- see ItemDetailsWindow.WorseColor's own doc comment for why) -- see ComputeShopRows' own doc comment for the favorable/unfavorable-per-grid-direction rule these color.</summary>
    private static readonly Color FavorableStatusColor = Color.LightGreen;

    private static readonly Color UnfavorableStatusColor = Color.LightCoral;

    private readonly List<InventoryItemStackComponent> _reusableStacks = [];
    private readonly List<(InventoryItemStackComponent Stack, ItemDefinition Definition)> _reusableVisibleEntries = [];
    private readonly Dictionary<Guid, List<int>> _reusableGroupIndices = [];
    private readonly List<CellEntry> _reusableCellEntries = [];
    private readonly List<InventoryItemStackCell> _cells = [];

    /// <summary>The effective item of every stack each of the player's cells shows, cell after cell: what UpdateBlocked asks about each frame without finding a stack again. Filled as cells are built, and only for the player's own grid.</summary>
    private readonly List<ItemDefinition> _cellItems = [];

    /// <summary>Where each cell's items are in _cellItems, by the cell's index in _cells: one for a stack's cell, every member's for a Merged Stack.</summary>
    private readonly List<(int Start, int Count)> _cellItemRanges = [];

    private readonly VersionWatcher _versionWatcher = new();

    private Window _hostWindow = null!;

    private readonly BoundHotkeyLabels _keyLabels = new(inventoryServices.HotkeyBindingView);
    private InventoryItemStackCell? _hoveredCell;
    private int _hoveredFrames;

    /// <summary>The shop pricing rows each cell's Item Details last asked for, rebuilt only when what they're built from changes -- one cache per cell, since Item Details and the Comparison window can ask for different cells of this grid.</summary>
    private readonly Dictionary<(int EntityId, uint? StackInstanceId, Guid DefinitionId), KeyedCache<ShopPricingRowsKey, IReadOnlyList<TooltipRow>>> _shopPricingRowsByCell = [];
    private bool _closeHookupSubscribed;
    private bool _isRebuildingCells;
    private bool _isRebuildCellsRequestedDuringRebuild;

    private InventorySortOrder _sortOrder = InventorySortOrder.NameAscending;
    private string _nameFilter = string.Empty;
    private bool _groupDivergedStacks = true;
    private bool _showsTrailingEmptyRow;

    /// <summary>Which single ItemDefinitionId (if any) is currently shown expanded -- ungrouped into its individual member cells -- instead of merged into one badged cell. Cleared by any filter/sort/grouping-toggle change and by Deactivate (tab switch); set/cleared by OnCellClicked.</summary>
    private Guid? _expandedItemDefinitionId;

    /// <summary>
    /// One rendered cell's resolved display data, computed once per RebuildCells after grouping --
    /// decoupled from "how many underlying stacks" since a merged cell has no single one. Quantity
    /// is what's actually shown (a group's summed total, or one stack's own); SortQuantity is what
    /// sort order compares against, and is deliberately the *group's* total for every member of a
    /// currently-expanded group (not each member's own Quantity) so they sort to the same key and
    /// land contiguously in the final layout regardless of active SortOrder -- see RebuildCells'
    /// own border-drawing pass, which assumes exactly that adjacency. No charge-count field --
    /// a wand's remaining/max charges used to replace this cell's own quantity badge outright, but
    /// that's shown in the hover tooltip now (see UpdateHover's own "Charges: {n}/{max}" line), so
    /// the badge just shows the plain Quantity, the same as any other item, charges or not.
    /// SortAcquiredSequence mirrors SortQuantity's own group-key behavior: one stack's own
    /// InventoryItemStackComponent.AcquiredSequence normally, but the *newest* value across
    /// every member for a currently-expanded group's own member cells (same contiguity reasoning
    /// as SortQuantity) and for a merged badge cell (the "newest FirstAcquired of the item stacks
    /// in the merged stack" rule InventorySortOrder.RecentlyAcquiredDescending sorts by).
    /// </summary>
    private readonly record struct CellEntry(ItemDefinition Definition, uint? StackInstanceId, ushort Quantity, ushort SortQuantity, uint SortAcquiredSequence, bool IsDivergent, bool MergedStackBadgeVisible);

    /// <summary>Defaults to NameAscending, reproducing this class's original always-alphabetical behavior exactly. Setting to the same value is a no-op -- doesn't force a rebuild.</summary>
    public InventorySortOrder SortOrder
    {
        get => _sortOrder;
        set
        {
            if (_sortOrder == value)
            {
                return;
            }

            _sortOrder = value;
            _expandedItemDefinitionId = null;
            RebuildIfInitialized();
        }
    }

    /// <summary>Case-insensitive contains-match against each visible item's Name. Empty (the default) matches everything.</summary>
    public string NameFilter
    {
        get => _nameFilter;
        set
        {
            value ??= string.Empty;
            if (_nameFilter == value)
            {
                return;
            }

            _nameFilter = value;
            _expandedItemDefinitionId = null;
            RebuildIfInitialized();
        }
    }

    /// <summary>
    /// True (the default) merges every stack sharing an ItemDefinitionId into one cell with a
    /// summed quantity -- a "+" badge marks a merge containing at least one divergent stack (see
    /// InventoryItemStackCell's own doc comment); clicking a badged cell expands just that one item
    /// id into its individual stacks (see OnCellClicked). False disables merging entirely, for
    /// every item -- one cell per stack, the grid's original always-per-stack behavior.
    /// </summary>
    public bool GroupDivergedStacks
    {
        get => _groupDivergedStacks;
        set
        {
            if (_groupDivergedStacks == value)
            {
                return;
            }

            _groupDivergedStacks = value;
            _expandedItemDefinitionId = null;
            RebuildIfInitialized();
        }
    }

    /// <summary>Whether a full last row is followed by an empty one in the scrolled content, so a scrolling grid with room for another stack always has a row to drop into (ContainerInventoryWindow).</summary>
    public bool ShowsTrailingEmptyRow
    {
        get => _showsTrailingEmptyRow;
        set
        {
            if (_showsTrailingEmptyRow == value)
            {
                return;
            }

            _showsTrailingEmptyRow = value;
            RebuildIfInitialized();
        }
    }

    /// <summary>How many cells the last rebuild actually produced, after tag/name/disabled filtering -- GridControl's item-count display reads this (see InventoryTabContent).</summary>
    public int VisibleItemCount { get; private set; }

    /// <summary>Property setters above can fire before Initialize (e.g. InventoryTabContent wiring GridControl's events right after CreateElement) -- RebuildCells needs _hostWindow, so skip until Initialize's own unconditional rebuild has run at least once.</summary>
    private void RebuildIfInitialized()
    {
        if (_hostWindow is not null)
        {
            RebuildCells();
        }
    }

    /// <summary>
    /// Rebuilds unconditionally, not gated behind the version watcher -- TabbedContent reuses the
    /// same InventoryGridContent instance across repeated Deactivate/Initialize cycles as the
    /// player switches tabs back and forth (see SwitchTab), and Deactivate always fully tears
    /// down _cells/_hostWindow's children. Gating this on _versionWatcher.HasChanged would skip
    /// the rebuild on every re-Initialize after the first, since the underlying stack version
    /// hasn't actually changed just from switching tabs -- confirmed bug: a tab's grid was empty
    /// on every selection after its first. Primes the watcher afterward so Update's own check
    /// doesn't immediately redo the same rebuild this frame.
    /// </summary>
    public void Initialize(Window hostWindow)
    {
        _hostWindow = hostWindow;
        hostWindow.ContentResized += OnHostWindowContentResized;

        // Never assigned via hostWindow.SetContent (see this class's other consumer,
        // InventoryTabContent, whose own doc comment explains why: this instance's own Update is
        // driven manually, not through hostWindow.Content) -- DropTarget is what lets a drop on
        // this window land on entityId's inventory regardless of which hosting pattern built it.
        hostWindow.DropTarget = this;

        // hostWindow itself may only be an inner child (e.g. one of TradeWindow's two column grid
        // windows, or a tab body inside InventoryManagementWindow's TabbedContent) -- Window.Close()
        // only invokes Closed on the exact window it's called on, and a child torn down as part of
        // its parent's own recursive close (ElementPoolService.CloseAllChildren) never fires its
        // own Closed at all. Walking up to whichever ancestor genuinely has no Window parent finds
        // the one that's actually .Close()'d directly, so the hover still ends the moment
        // the real top-level window closes, regardless of how deep this grid is nested inside it.
        // Guarded to run once per instance -- TabbedContent re-Initializes the same instance every
        // time the player switches back to its tab (see this method's own doc comment), which would
        // otherwise pile up one duplicate subscription per switch.
        if (!_closeHookupSubscribed)
        {
            _closeHookupSubscribed = true;
            var root = hostWindow;
            while (root.ParentElement is Window parentWindow)
            {
                root = parentWindow;
            }

            root.Closed += _ => inventoryServices.ItemHoverDetails.EndHover(this);
        }

        _isShopMode = mapViewState.OpenShopEntityId is not null;
        _showsCards = ComputeShowsCards();
        RebuildCells();
        _versionWatcher.HasChanged(_inventoryView.GetVersion(entityId));
    }

    /// <summary>Whichever cell type/size is currently active -- ShopItemStackCell at 4x width while a shop is open (see MapViewState.OpenShopEntityId), plain InventoryItemStackCell at CellSize otherwise. Read by both this grid's own layout (RebuildCells/ComputeColumnCount) and, transiently, by whatever triggered the mode change.</summary>
    private bool _isShopMode;

    /// <summary>Whether this grid draws Card cells (ShopItemStackCell) rather than Icon ones -- ComputeShowsCards, read each update.</summary>
    private bool _showsCards;

    /// <summary>
    /// The view this grid shows: while a shop is open, the shop's (GridViewSettings.Shop) for the shop's grid and the
    /// player's beside it alike, since a trade compares one side with the other; otherwise its own window kind's
    /// (viewSetting; Icon with none -- the loot window). A trade column is never a card.
    /// </summary>
    private bool ComputeShowsCards() =>
        tradeGridIsShopSide is null && (_isShopMode ? inventoryServices.GridViews.Shop.ShowsCards : viewSetting?.ShowsCards == true);

    /// <summary>TradeItemStackCell stays a plain CellSize square -- unlike ShopItemStackCell, it has no name to make room for (see TradeItemStackCell's own doc comment), so it doesn't need the extra width.</summary>
    private Vector2 ActiveCellSize => _showsCards ? new Vector2(CellSize.X * ShopCellWidthMultiplier, CellSize.Y) : CellSize;

    /// <summary>True when this grid represents the shop's own side of a buy/sell (BuyMultiplier pricing), false for the paying side (SellMultiplier pricing) -- ordinarily entityId == shopEntityId, but tradeGridIsShopSide overrides this for the trade window's own two columns, neither of which is ever the real shop entity. See tradeGridIsShopSide's own doc comment (constructor parameter list).</summary>
    private bool IsThisGridTheShop(int shopEntityId) => tradeGridIsShopSide ?? entityId == shopEntityId;

    /// <summary>
    /// shopEntityId's own current stock of itemDefinitionId, plus whatever's currently staged in
    /// the trade window's shop-side column for that same item (if a trade window even exists) --
    /// what a trade grid's own cells (this file, via EffectiveStockForThisGrid below) and
    /// TradeWindow's own Header: Player Value/Shop Value computation both price against, instead of
    /// a bare ShopStockPricing.GetTotalStock(shopEntityId, ...) call. A stack staged in the
    /// trade-shop column has already physically moved off the real shop entity (a plain
    /// InventoryActions.TryTransferStack, see UiInputController.ResolveTradeAwareItemDrag's "Shop
    /// grid &lt;-&gt; Trade: shop column" branch), but hasn't actually left the shop's *true*
    /// ownership yet -- no Gold has changed hands, the trade could still be cancelled. Without this,
    /// a stack that has entirely left the shop's own pool reads as 0 stock, which
    /// ShopStockPricing.ComputeBulkPrice/ComputeBulkBreakdown clamp down to a single stock level --
    /// pricing only 1 unit of a bulk stack regardless of its real Quantity (confirmed live as the
    /// trade window's own "buying 5 scrolls back out of the trade column only charges for 1" bug).
    /// A no-op (equal to the plain GetTotalStock call) whenever no trade window exists at all, or
    /// shopEntityId somehow already *is* the trade-shop entity (never true in practice, just
    /// defensive). Static and internal, not an instance method here -- TradeWindow's own Header
    /// computation needs the identical correction without owning an InventoryGridContent instance
    /// of its own. Deliberately NOT used for the real shop's own grid or the player's own grid while
    /// shop mode is active outside a trade column (see EffectiveStockForThisGrid) -- ShopActions.
    /// TryBuyFromShop/TrySellToShop, the methods that actually charge/cap a direct buy or sell, only
    /// ever read the shop's plain physical stock, so pricing/gating those two grids against the
    /// trade-inclusive total here would let the displayed price and eligibility disagree with what
    /// a direct Buy All/Sell All (or a plain drag, bypassing the trade window entirely) actually
    /// charges.
    /// </summary>
    internal static int GetEffectiveShopStock(ShopView shopView, MapViewState mapViewState, int shopEntityId, Guid itemDefinitionId)
    {
        var stock = shopView.GetTotalStock(shopEntityId, itemDefinitionId);
        if (mapViewState.ReservedEntityIds?.TradeOfferShopEntityId is { } tradeShopEntityId && tradeShopEntityId != shopEntityId)
        {
            stock += shopView.GetTotalStock(tradeShopEntityId, itemDefinitionId);
        }

        return stock;
    }

    /// <summary>
    /// The stock level THIS grid's own pricing/eligibility/status reads should walk -- GetEffectiveShopStock's
    /// trade-inclusive total only while this grid genuinely is one of the trade window's own two
    /// columns (tradeGridIsShopSide is not null), the shop's plain physical stock otherwise (the
    /// real shop's own grid, or the player's own grid while shop mode is active but no trade column
    /// is involved). See GetEffectiveShopStock's own doc comment for why the two grids must not
    /// share the trade-inclusive number.
    /// </summary>
    private int EffectiveStockForThisGrid(int shopEntityId, Guid itemDefinitionId) =>
        tradeGridIsShopSide is not null
            ? GetEffectiveShopStock(_shopView, mapViewState, shopEntityId, itemDefinitionId)
            : _shopView.GetTotalStock(shopEntityId, itemDefinitionId);

    public void Update(GameTime gameTime)
    {
        var shopModeNow = mapViewState.OpenShopEntityId is not null;
        if (shopModeNow != _isShopMode)
        {
            _isShopMode = shopModeNow;
            _showsCards = ComputeShowsCards();
            RebuildCells();
        }
        else if (ComputeShowsCards() != _showsCards)
        {
            _showsCards = !_showsCards;
            RebuildCells();
        }
        else if (_versionWatcher.HasChanged(_inventoryView.GetVersion(entityId)))
        {
            RebuildCells();
        }

        UpdateHover();
        UpdateSelection();
        UpdateBlocked();
        UpdateCompareState();
    }

    /// <summary>Greys each of the player's own cells whose stack it can't use right now (ActionStateView.GetItemBlocker), every frame: a blocker -- the Disabled status, a cost -- comes and goes with no inventory change to rebuild on.</summary>
    /// <remarks>A Merged Stack is greyed when every stack in it is blocked. Another inventory's cells are never the player's to use, so they aren't greyed.</remarks>
    private void UpdateBlocked()
    {
        for (var cellIndex = 0; cellIndex < _cellItemRanges.Count; cellIndex++)
        {
            _cells[cellIndex].IsBlocked = IsEveryItemBlocked(_cellItemRanges[cellIndex]);
        }
    }

    /// <summary>Whether a cell has items the player could use at all, and can use none of them now.</summary>
    private bool IsEveryItemBlocked((int Start, int Count) itemRange)
    {
        if (itemRange.Count == 0)
        {
            return false;
        }

        for (var itemIndex = itemRange.Start; itemIndex < itemRange.Start + itemRange.Count; itemIndex++)
        {
            if (_actionStateView.GetItemBlocker(world.PlayerEntityId, _cellItems[itemIndex]) == ActivationBlocker.None)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Direct per-cell field set every frame, no rebuild, since selection (driven by the Item Details window, opened/changed/closed independently of this grid) and hotbar bindings can change without this grid ever rebuilding. Only the player's own grid shows bound keys.</summary>
    private void UpdateSelection()
    {
        var showsBoundKeys = entityId == world.PlayerEntityId;
        if (showsBoundKeys)
        {
            _keyLabels.Refresh(entityId);
        }

        foreach (var cell in _cells)
        {
            cell.IsSelected = cell.StackInstanceId is not null && cell.StackInstanceId == mapViewState.SelectedItemStackInstanceId;
            cell.IsContextMenuTarget = IsContextMenuAbout(cell);
            cell.KeyLabel = showsBoundKeys && cell.StackInstanceId is { } stackInstanceId ? _keyLabels.ForItemStack(stackInstanceId) : null;
        }
    }

    /// <summary>Whether the open context menu was opened for cell, or for anything showing a stack cell shows: another grid's cell of it, a hotbar slot bound to it.</summary>
    private bool IsContextMenuAbout(InventoryItemStackCell cell)
    {
        if (contextMenuController.IsOpenFor(cell))
        {
            return true;
        }

        if (cell.StackInstanceId is { } stackInstanceId)
        {
            return ContextMenuItemStacks.IsAbout(contextMenuController, cell.EntityId, stackInstanceId);
        }

        foreach (var memberStackInstanceId in cell.MemberStackInstanceIds)
        {
            if (ContextMenuItemStacks.IsAbout(contextMenuController, cell.EntityId, memberStackInstanceId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Direct per-cell field set every frame, no rebuild -- mirrors UpdateSelection exactly.
    /// Comparison and shop-trade eligibility are independent per-cell signals, always both computed
    /// here regardless of mode (see InventoryItemStackCell.CompareState/ShopTradeEligible's own doc
    /// comments) -- CompareState is None (comparison not armed) for every cell when MapViewState.
    /// CompareRequiredActivatorType is null; Ineligible for a Merged Stack cell (no single stack to
    /// add) or one whose effective item's Activator concrete type doesn't match, Eligible when it
    /// does. ShopTradeEligible/CanStageInTrade stay at their meaningless-outside-shop-mode defaults
    /// (true/false respectively) unless MapViewState.OpenShopEntityId is set, in which case
    /// UpdateShopEligibilityState computes them for real.
    /// </summary>
    private void UpdateCompareState()
    {
        foreach (var cell in _cells)
        {
            if (mapViewState.CompareRequiredActivatorType is not { } requiredType)
            {
                cell.CompareState = CellCompareState.None;
                continue;
            }

            if (cell.StackInstanceId is not { } stackInstanceId ||
                !_inventoryView.TryGetStack(cell.EntityId, stackInstanceId, out var stack) ||
                !InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var definition))
            {
                cell.CompareState = CellCompareState.Ineligible;
                continue;
            }

            cell.CompareState = definition.Activator?.GetType() == requiredType ? CellCompareState.Eligible : CellCompareState.Ineligible;
        }

        if (mapViewState.OpenShopEntityId is { } shopEntityId)
        {
            UpdateShopEligibilityState(shopEntityId);
            return;
        }

        foreach (var cell in _cells)
        {
            cell.ShopTradeEligible = true; // Meaningless outside shop mode -- see its own doc comment.
            cell.CanStageInTrade = false; // Never meaningful outside shop mode -- see its own doc comment.
        }
    }

    /// <summary>
    /// ShopTradeEligible true when this cell's item can be traded with shopEntityId's own
    /// ShopComponent (tag match) AND whichever side would be paying Gold can afford it -- the
    /// shop's own grid checks the player's Gold (a purchase), the player's own grid checks the
    /// shop's Gold (a sale). A Merged Stack cell (no single stack to price) is always false. False
    /// cells grey out (existing isGreyedOut logic) and refuse to drag/Give/Take/Sell All/Buy All
    /// (see InventoryTransferDropHandler.AllowsDragStart and BuildItemContextMenu below) -- closes the
    /// currency-drain-style exploit a naive reuse of plain Give/Take would otherwise open for
    /// wrong-tag or unaffordable trades. Computed entirely independently of CompareState (Item
    /// Details Comparison's own eligibility, above) -- the two coexist on the same cell rather than
    /// one overwriting the other. CanStageInTrade is set independently (tag match only, ignoring
    /// affordability) -- see its own doc comment for why an unaffordable item can still be greyed
    /// out here yet still draggable into the trade window.
    /// </summary>
    private void UpdateShopEligibilityState(int shopEntityId)
    {
        if (!_shopView.TryGetTradingShop(shopEntityId, out var shop))
        {
            foreach (var cell in _cells)
            {
                cell.ShopTradeEligible = false;
                cell.CanStageInTrade = false;
            }

            return;
        }

        shop = _shopView.ResolveEffectiveShop(shop, world.PlayerEntityId);

        var isThisGridTheShop = IsThisGridTheShop(shopEntityId);
        var payerEntityId = isThisGridTheShop ? world.PlayerEntityId : shopEntityId;
        _currencyView.TryGetCurrency(payerEntityId, out var payerCurrency);

        foreach (var cell in _cells)
        {
            if (cell.StackInstanceId is not { } stackInstanceId ||
                !_inventoryView.TryGetStack(cell.EntityId, stackInstanceId, out var stack) ||
                !InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var definition) ||
                !ShopActions.CanTrade(shop, definition))
            {
                cell.ShopTradeEligible = false;
                cell.CanStageInTrade = false;
                continue;
            }

            cell.CanStageInTrade = true;

            var effectiveStock = EffectiveStockForThisGrid(shopEntityId, definition.Id);
            var preferredStockLevel = _shopView.GetPreferredStockLevel(shopEntityId, definition.Id);
            var totalPrice = isThisGridTheShop
                ? ShopStockPricing.ComputeBulkBuyPrice(effectiveStock, preferredStockLevel, shop, definition, stack.Quantity)
                : ShopStockPricing.ComputeBulkSellPrice(effectiveStock, preferredStockLevel, shop, definition, stack.Quantity);
            cell.ShopTradeEligible = payerCurrency.Gold >= totalPrice;
        }
    }

    /// <summary>Reports the cell under the pointer to ItemHoverDetails with how many updates it has been hovered, or that none is -- the count restarts when the cell changes.</summary>
    private void UpdateHover()
    {
        var candidate = FindHoverCandidate();

        if (candidate == _hoveredCell)
        {
            _hoveredFrames++;
        }
        else
        {
            _hoveredCell = candidate;
            _hoveredFrames = candidate is null ? 0 : 1;
        }

        if (candidate is null || !TryResolveHoverTarget(candidate, out var target))
        {
            inventoryServices.ItemHoverDetails.EndHover(this);
            return;
        }

        inventoryServices.ItemHoverDetails.Hover(this, target, _hoveredFrames, this);
    }

    /// <summary>The cell's effective item, or for a merged cell (no single stack, see CellEntry) what InventoryView.TryGetItem shows for it -- false when the stack is already gone.</summary>
    private bool TryResolveHoverTarget(InventoryItemStackCell cell, out ItemHoverTarget target)
    {
        ItemDefinition? definition = null;
        if (cell.StackInstanceId is { } stackInstanceId)
        {
            if (_inventoryView.TryGetStack(cell.EntityId, stackInstanceId, out var stack))
            {
                InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out definition);
            }
        }
        else
        {
            _inventoryView.TryGetItem(cell.EntityId, cell.ItemDefinitionId, out definition);
        }

        target = definition is null ? default : new ItemHoverTarget(cell.EntityId, cell.StackInstanceId, definition);
        return definition is not null;
    }

    /// <summary>The stock-band table and receipt for target as this grid prices it (see ComputeShopRows) -- null outside shop mode.</summary>
    public IReadOnlyList<TooltipRow>? ShopPricingRowsFor(in ItemHoverTarget target)
    {
        if (!TryGetShopRowsInputs(target.Definition, out var inputs))
        {
            return null;
        }

        ushort? stackQuantity = target.StackInstanceId is { } stackInstanceId && _inventoryView.TryGetStack(target.EntityId, stackInstanceId, out var stack)
            ? stack.Quantity
            : null;
        var cellKey = (target.EntityId, target.StackInstanceId, target.Definition.Id);
        if (!_shopPricingRowsByCell.TryGetValue(cellKey, out var cellRows))
        {
            cellRows = new KeyedCache<ShopPricingRowsKey, IReadOnlyList<TooltipRow>>();
            _shopPricingRowsByCell[cellKey] = cellRows;
        }

        return cellRows.Get(new ShopPricingRowsKey(target.Definition, stackQuantity, inputs), static key => ComputeShopRows(key.Definition, key.StackQuantity, key.Inputs));
    }

    public (int Buy, int Sell)? ReferencePricesFor(in ItemHoverTarget target)
    {
        if (!TryGetShopRowsInputs(target.Definition, out var inputs))
        {
            return null;
        }

        var shop = new ShopComponent(inputs.AcceptedItems, inputs.BuyMultiplier, inputs.SellMultiplier);
        return (ShopActions.ComputeBuyPrice(shop, target.Definition), ShopActions.ComputeSellPrice(shop, target.Definition));
    }

    /// <summary>Everything the shop pricing rows are built from -- the cache key for them, so they're rebuilt only when one changes.</summary>
    private readonly record struct ShopPricingRowsKey(ItemDefinition Definition, ushort? StackQuantity, ShopRowsInputs Inputs);

    /// <summary>What ComputeShopRows reads from the open shop for one item: the shop as this player trades with it (its accepted items and multipliers), which side this grid is, and the stock levels pricing reads.</summary>
    private readonly record struct ShopRowsInputs(GameplayTagQuery? AcceptedItems, float BuyMultiplier, float SellMultiplier, bool IsThisGridTheShop, int EffectiveStock, byte PreferredStockLevel)
    {
        public ShopComponent Shop => new(AcceptedItems, BuyMultiplier, SellMultiplier);
    }

    /// <summary>
    /// The stock-band table (one row per StockStatus, each showing its own stock range alongside
    /// its price), Item Details' shop pricing section while shop mode is open. Shown
    /// unconditionally, not just when the current band is Overstocked/Understocked -- the whole
    /// point of a band table is showing the player
    /// where "now" sits on the curve, which is exactly as informative for a Normal-band item as any
    /// other. Rows are all one neutral color -- the shop's *current* band is marked with an
    /// inner-fade glow instead (green for Desperate/Understocked, red for Overstocked/Flooded, white
    /// for Normal -- a fixed mapping, not the favorable/unfavorable-per-grid-direction rule
    /// ShopItemStackCell's own price-line color still uses) rather than by coloring that row's text.
    ///
    /// On the player's own grid specifically (never the shop's own -- buying from the shop has no
    /// analogous cap), a wrong-tag item or one the shop is already at ItemDefinition.
    /// MaximumShopStock for (the same hard sell-cap TrySellToShop itself enforces) instead shows a
    /// single "Shop will not buy" row -- the band table would misleadingly imply a sale is still
    /// possible, just pricier.
    ///
    /// If stackQuantity has a value (any real quantity to price, including 1), a per-trade bracket
    /// receipt is always appended below the band table,
    /// past a second divider -- one row per band the trade actually crosses plus a Total row when it
    /// crosses more than one band, or just the Total alone when it stays within a single band (that
    /// band's own row in the table above already shows the identical per-unit price, so listing it
    /// again as a one-line "receipt" would be redundant). Omitted entirely only when there's no
    /// concrete quantity to price at all (a merged cell with no single stack behind it).
    /// </summary>
    private static IReadOnlyList<TooltipRow> ComputeShopRows(ItemDefinition definition, ushort? stackQuantity, ShopRowsInputs inputs)
    {
        var shop = inputs.Shop;
        var isThisGridTheShop = inputs.IsThisGridTheShop;
        var neutralColor = WindowPalette.TitleTextColor; // The shared Tooltip's own default TextColor (see Tooltip.Build) -- no caller overrides it.

        var effectiveStock = inputs.EffectiveStock;

        if (!isThisGridTheShop)
        {
            var maximumShopStock = definition.MaximumShopStock ?? ShopStockPricing.DefaultMaximumShopStock;
            if (!ShopActions.CanTrade(shop, definition) || effectiveStock >= maximumShopStock)
            {
                return [new TooltipRow("Shop will not buy", string.Empty, UnfavorableStatusColor)];
            }
        }

        var preferredStockLevel = inputs.PreferredStockLevel;
        var maxStock = definition.MaximumShopStock ?? ShopStockPricing.DefaultMaximumShopStock;
        var (e1, e2, e3, e4) = ShopStockPricing.GetBandEdges(preferredStockLevel, maxStock);
        var currentBand = ShopStockPricing.GetStockStatus(effectiveStock, e1, e2, e3, e4);

        var rows = new List<TooltipRow>();
        foreach (var band in ShopStockPricing.GetAllBands())
        {
            var (low, high) = ShopStockPricing.GetBandRange(band, e1, e2, e3, e4);
            var rangeText = band == StockStatus.Flooded ? $"{low}+" : $"{low}-{high}";
            var perUnitPrice = ShopStockPricing.GetBandPricePerUnit(definition, shop, band, isBuyPrice: isThisGridTheShop);
            var glowColor = band == currentBand ? GlowColorFor(band) : (Color?)null;
            rows.Add(new TooltipRow(band.ToString(), $"{perUnitPrice}G", neutralColor, GlowColor: glowColor, MiddleText: rangeText));
        }

        if (stackQuantity is { } quantity)
        {
            var breakdown = isThisGridTheShop
                ? ShopStockPricing.ComputeBulkBuyBreakdown(effectiveStock, preferredStockLevel, shop, definition, quantity)
                : ShopStockPricing.ComputeBulkSellBreakdown(effectiveStock, preferredStockLevel, shop, definition, quantity);

            rows.Add(TooltipRow.Divider(neutralColor));

            var showPerBandRows = breakdown.Count > 1;
            var total = 0;
            foreach (var band in breakdown)
            {
                total += band.Subtotal;
                if (showPerBandRows)
                {
                    rows.Add(new TooltipRow($"{band.Units}x{band.PerUnitPrice}G", $"{band.Subtotal}G", neutralColor));
                }
            }

            rows.Add(new TooltipRow("Total", $"{total}G", neutralColor));
        }

        return rows;
    }

    /// <summary>Reads what ComputeShopRows needs from the open shop -- false outside shop mode, where there are no shop rows.</summary>
    private bool TryGetShopRowsInputs(ItemDefinition definition, out ShopRowsInputs inputs)
    {
        if (!_isShopMode || mapViewState.OpenShopEntityId is not { } shopEntityId || !_shopView.TryGetTradingShop(shopEntityId, out var shop))
        {
            inputs = default;
            return false;
        }

        shop = _shopView.ResolveEffectiveShop(shop, world.PlayerEntityId);
        inputs = new ShopRowsInputs(
            shop.AcceptedItems,
            shop.BuyMultiplier,
            shop.SellMultiplier,
            IsThisGridTheShop(shopEntityId),
            EffectiveStockForThisGrid(shopEntityId, definition.Id),
            _shopView.GetPreferredStockLevel(shopEntityId, definition.Id));
        return true;
    }

    /// <summary>Fixed color for whichever band is the shop's own *current* one on the band table -- green for Desperate/Understocked, red for Overstocked/Flooded, white for Normal. Unlike ShopItemStackCell.PriceIsFavorable/PriceIsUnfavorable, this does not flip with which grid is being drawn -- the band table always describes the shop's own stock, not a buy/sell direction.</summary>
    private static Color GlowColorFor(StockStatus band) => band switch
    {
        StockStatus.Desperate or StockStatus.Understocked => FavorableStatusColor,
        StockStatus.Overstocked or StockStatus.Flooded => UnfavorableStatusColor,
        _ => Color.White,
    };

    private InventoryItemStackCell? FindHoverCandidate()
    {
        foreach (var cell in _cells)
        {
            if (cell.IsPointerOver)
            {
                return cell;
            }
        }

        return null;
    }

    public void DrawContent(GameTime gameTime)
    {
        // Nothing to draw directly -- every stack is its own child InventoryItemStackCell,
        // which Window already draws as part of its own child-element loop.
    }

    /// <summary>Removes every cell and ends its hover -- called by TabbedContent when this tab is switched away from.</summary>
    public void Deactivate()
    {
        elementPoolService.CloseAllChildren(_hostWindow);
        _cells.Clear();
        _cellItems.Clear();
        _cellItemRanges.Clear();
        _hoveredCell = null;
        _hoveredFrames = 0;
        _expandedItemDefinitionId = null;
        _shopPricingRowsByCell.Clear();
        inventoryServices.ItemHoverDetails.EndHover(this);
    }

    private void OnHostWindowContentResized(Element _) => RebuildCells();

    /// <summary>
    /// Clicking a badged (merged) cell expands its item id. A real single-stack cell click
    /// (standalone, or one of an already-expanded group's own member cells) goes to onItemSelected
    /// -- selecting the stack, or picking it for a comparison -- instead of collapsing anything,
    /// so the group stays expanded while the player works through its members. Collapsing an
    /// expanded group back down therefore no longer happens via re-clicking one of its own
    /// members (there is no persistent badge cell to re-click while expanded -- see
    /// InventoryItemStackCell's own doc comment on Expansion Stacks replacing the badge entirely)
    /// -- instead, any click that lands on a cell *outside* the expanded group (a different
    /// item's own badge, an ungrouped item, or empty grid space handled by returning early above
    /// this method) still collapses it, the closest equivalent to the old "click anything else"
    /// rule now that a member click has its own dedicated meaning.
    /// </summary>
    private void OnCellClicked(Element element)
    {
        if (element is not InventoryItemStackCell cell)
        {
            return;
        }

        if (cell.MergedStackBadgeVisible)
        {
            _expandedItemDefinitionId = cell.ItemDefinitionId;
            RebuildCells();
            return;
        }

        if (cell.StackInstanceId is { } stackInstanceId)
        {
            onItemSelected(cell.EntityId, stackInstanceId);
            if (TryResolveHoverTarget(cell, out var target))
            {
                inventoryServices.ItemHoverDetails.Choose(target, this);
            }
        }

        var isExpandedMember = _expandedItemDefinitionId is not null && cell.ItemDefinitionId == _expandedItemDefinitionId;
        if (!isExpandedMember && _expandedItemDefinitionId is not null)
        {
            _expandedItemDefinitionId = null;
            RebuildCells();
        }
    }

    /// <summary>
    /// A double-click on a stack: while a loot or shop window is open, it moves the whole stack between the player and
    /// it, exactly as the "Give"/"Take" or "Sell All"/"Buy All" option (TryGetSecondaryTransfer) -- in place of
    /// activating, and a no-op where that option isn't offered or allowed; otherwise, on the player's own stack, the
    /// "Activate" option's arm (or opening loot boxes). The first click already selected the stack. Wired for
    /// non-Merged-Stack cells of the player's grid and the open loot or shop window's (RebuildCells).
    /// </summary>
    private void OnCellDoubleClicked(Element element)
    {
        if (IsTradingWithSecondary())
        {
            if (element is InventoryItemStackCell { StackInstanceId: { } stackInstanceIdToMove } cellToMove &&
                TryGetSecondaryTransfer(cellToMove, stackInstanceIdToMove, out _, out var isAllowed, out var transfer) &&
                isAllowed)
            {
                transfer();
            }

            return;
        }

        if (element is InventoryItemStackCell lootboxCell && IsPlayerLootbox(lootboxCell))
        {
            onOpenLootboxesRequested(world.PlayerEntityId);
            return;
        }

        if (element is InventoryItemStackCell { StackInstanceId: { } stackInstanceId } cell)
        {
            TryActivate(cell.EntityId, stackInstanceId);
        }
    }

    /// <summary>The Arm or Turn on/off attempt, shared by its menu option (BuildItemContextMenu) and a double-click (OnCellDoubleClicked) -- a no-op if the item can't be used or the player can't use it now (CanActivate, IsBlocked).</summary>
    /// <remarks>It arms through the action lock, as a hotbar press does: only the confirm waits on the lock.</remarks>
    private void TryActivate(int cellEntityId, uint stackInstanceId)
    {
        if (CanActivate(cellEntityId, stackInstanceId) && !IsBlocked(stackInstanceId))
        {
            onActivateRequested(cellEntityId, stackInstanceId);
        }
    }

    private bool TryGetPlayerItem(uint stackInstanceId, out ItemDefinition item)
    {
        if (_inventoryView.TryGetStack(world.PlayerEntityId, stackInstanceId, out var stack) &&
            InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out item))
        {
            return true;
        }

        item = null!;
        return false;
    }

    /// <summary>What using this stack is called (ActivationMenuLabels): "Turn off" for a lit toggle item, "Turn on" for an unlit one in Target mode, else "Arm" -- the same words the hotbar uses. The inventory never confirms, so nothing here is armed already.</summary>
    private string ActivateLabel(uint stackInstanceId)
    {
        if (!TryGetPlayerItem(stackInstanceId, out var item))
        {
            return ActivationMenuLabels.Arm;
        }

        var toggleActivator = item.Activator as ToggleItemActivator;
        return ActivationMenuLabels.For(toggleActivator is not null, toggleActivator?.IsToggledOn ?? false, isArmedHere: false, mapViewState.TargetingMode, item.Tags);
    }

    /// <summary>
    /// Player-owned, non-Merged-Stack, and the effective ItemDefinition carries an IActionActivator
    /// -- the same base eligibility ActionTargetingController.HandleItemSlotPress/ArmItemFromStack
    /// check, duplicated here since this class already reads the inventory itself independently.
    /// </summary>
    private bool CanActivate(int cellEntityId, uint stackInstanceId) =>
        cellEntityId == world.PlayerEntityId &&
        _inventoryView.TryGetStack(world.PlayerEntityId, stackInstanceId, out var stack) &&
        InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var item) &&
        item.Activator is not null;

    /// <summary>A loot box in the player's own inventory: activating it opens every loot box the player holds, with no target to arm and no action lock to wait for.</summary>
    private bool IsPlayerLootbox(InventoryItemStackCell cell) =>
        cell.EntityId == world.PlayerEntityId &&
        _itemCatalog.TryGet(cell.ItemDefinitionId, out var definition) &&
        definition.Tags.Has(GameTags.ItemLootbox);

    /// <summary>The player can't use this stack right now (ActionStateView.GetItemBlocker) -- its option stays visible but disabled.</summary>
    private bool IsBlocked(uint stackInstanceId) => _actionStateView.GetItemBlocker(world.PlayerEntityId, stackInstanceId) != ActivationBlocker.None;

    /// "Arm" (arms the item exactly as an ordinary hotbar press would, through the action lock -- see
    /// ActionTargetingController.ArmItemFromStack -- and closes this window; shown whenever
    /// CanActivate is true, but disabled rather than omitted while the item is blocked, so the
    /// player can see it exists; placed first, before Compare; reads "Turn on"/"Turn off" for a
    /// toggle item, which is queued at once and closes nothing -- ActivationMenuLabels),
    /// reads "Turn on"/"Turn off" for a toggle item, which is queued at once and closes nothing),
    /// "Compare" (arms Item Details Comparison against this stack -- see ItemComparisonController.
    /// Arm), "Add to trade" (this grid's own entity -> the matching trade-offer entity, only while a
    /// shop -- and so a trade window -- is open, see below), plus "Give"/"Sell All" (this grid's own
    /// entity -> the currently-open secondary target) or "Take"/"Buy All" (the currently-open
    /// secondary target -> this grid's own entity) -- never both of the latter two, and neither if
    /// no secondary window is currently open (getSecondaryTargetEntityId returns null). Every option
    /// here is guarded on the clicked cell not being a Merged Stack (no single StackInstanceId to
    /// compare/transfer, the same restriction InventoryItemStackCell.CanBindToHotbar already
    /// enforces for drag-binding). For SecondaryInventoryWindow's own grid, getSecondaryTargetEntityId
    /// always returns that corpse's own entityId (it *is* the secondary target for as long as it
    /// exists), so its cells only ever offer "Take"; for the player's own grid, it queries whatever's
    /// actually open right now (see InventoryWindowController.GetSecondaryTargetEntityId), so "Give"
    /// only appears while a secondary window is open. Trade-grid cells never reach this method at all
    /// (see this grid's own OnRightClicked wiring in RebuildCells): their menu holds only "Remove from
    /// trade". A loot window's cells (see IsLootCell) also end with "Take All" ("Loot All" on a
    /// corpse), on every cell, a Merged Stack or untradeable one included.
    /// </summary>
    private List<DropdownOption> BuildItemContextMenu(InventoryItemStackCell cell)
    {
        var options = BuildStackContextMenu(cell);

        if (IsLootCell(cell))
        {
            var lootCommands = inventoryServices.LootCommands;
            options.Add(new DropdownOption(Looting.TakeAllLabel.For(lootCommands, cell.EntityId), null, Enabled: lootCommands.CanTakeAll(cell.EntityId, world.PlayerEntityId), () => TakeAll(cell.EntityId)));
        }

        return options;
    }

    /// <summary>A cell of the open corpse or container window's own grid: the secondary target, which is neither the player nor a shop.</summary>
    private bool IsLootCell(InventoryItemStackCell cell) =>
        getSecondaryTargetEntityId() is { } secondaryTargetEntityId &&
        cell.EntityId == secondaryTargetEntityId &&
        secondaryTargetEntityId != world.PlayerEntityId &&
        !_shopView.IsTradingShop(secondaryTargetEntityId);

    /// <summary>Moves every item and all currency lootedEntityId holds to the player.</summary>
    private void TakeAll(int lootedEntityId) => inventoryServices.LootCommands.TakeAll(lootedEntityId, world.PlayerEntityId);

    private List<DropdownOption> BuildStackContextMenu(InventoryItemStackCell cell)
    {
        List<DropdownOption> options = [];

        if (IsPlayerLootbox(cell))
        {
            options.Add(new DropdownOption("Open All", null, Enabled: true, () => onOpenLootboxesRequested(world.PlayerEntityId)));
            return options;
        }

        if (cell.StackInstanceId is not { } stackInstanceId)
        {
            if (IsPlayersOwnDropCell(cell))
            {
                AddDropOption(options, "Drop All", ItemDrop.EveryStackOf(cell.ItemDefinitionId));
            }

            return options;
        }

        if (CanActivate(cell.EntityId, stackInstanceId))
        {
            options.Add(new DropdownOption(ActivateLabel(stackInstanceId), null, Enabled: !IsBlocked(stackInstanceId), () => TryActivate(cell.EntityId, stackInstanceId)));
        }

        options.Add(new DropdownOption("Compare", null, Enabled: true, () => inventoryServices.ItemHoverDetails.Compare(cell.EntityId, stackInstanceId, this)));

        if (!cell.CanTrade)
        {
            return options;
        }

        // "Add to trade" -- gated on CanStageInTrade (tag match only, see its own doc comment), not
        // the deal rule Sell All/Buy All below are enabled by (ShopDeals: tags, cap, room, Gold) --
        // an unaffordable item can still be staged in the trade window even though it can't be
        // directly bought/sold there or on the shop's own grid; it just stays greyed out. Only on
        // the player's own grid (-> ReservedEntityIds.TradeOfferPlayerEntityId) or the real shop's
        // own grid (-> ReservedEntityIds.TradeOfferShopEntityId), never a corpse/container grid; a shop being open implies the
        // trade window is too (TradeWindowController opens in lockstep with ShopWindowController,
        // see its own doc comment), so OpenShopEntityId alone is enough to gate this without
        // separately checking the trade window exists.
        if (cell.CanStageInTrade && mapViewState.OpenShopEntityId is { } shopEntityId)
        {
            var tradeTargetEntityId = cell.EntityId == world.PlayerEntityId
                ? mapViewState.ReservedEntityIds?.TradeOfferPlayerEntityId
                : cell.EntityId == shopEntityId
                    ? mapViewState.ReservedEntityIds?.TradeOfferShopEntityId
                    : null;

            if (tradeTargetEntityId is { } tradeTarget)
            {
                options.Add(new DropdownOption("Add to trade", null, Enabled: true, () =>
                    _inventoryCommands.TryTransferStack(cell.EntityId, tradeTarget, stackInstanceId)));
            }
        }

        if (TryGetSecondaryTransfer(cell, stackInstanceId, out var transferLabel, out var isTransferAllowed, out var transfer))
        {
            options.Add(new DropdownOption(transferLabel, null, Enabled: isTransferAllowed, transfer));
        }

        if (IsPlayersOwnDropCell(cell))
        {
            AddDropOption(options, "Drop", ItemDrop.OneUnitOf(stackInstanceId));
            AddDropOption(options, "Drop All", ItemDrop.WholeStackOf(stackInstanceId));
        }

        return options;
    }

    /// <summary>The whole-stack move between the player and the open secondary window for cell -- the one path its menu option and a double-click both take.</summary>
    /// <remarks>
    /// From the player's grid it goes to the secondary target ("Give", or "Sell All" to a shop); from the secondary target's
    /// grid to the player ("Take", or "Buy All" from a shop). A shop's is a one-stack shop deal (ShopCommands), allowed only
    /// when the deal rule allows it now; a plain move is the one a drag makes (PlainInventoryDragDropResolver): a Take merges
    /// into the player's interchangeable stacks, a Give moves the stack whole. None for an item that can't change hands, or
    /// with no secondary window open.
    /// </remarks>
    /// <param name="isAllowed">Whether it would go ahead now -- the menu option's Enabled.</param>
    private bool TryGetSecondaryTransfer(InventoryItemStackCell cell, uint stackInstanceId, out string label, out bool isAllowed, out Action transfer)
    {
        label = "";
        isAllowed = false;
        transfer = static () => { };
        if (!cell.CanTrade || getSecondaryTargetEntityId() is not { } secondaryTargetEntityId || secondaryTargetEntityId == world.PlayerEntityId)
        {
            return false;
        }

        var isShopSecondary = _shopView.IsTradingShop(secondaryTargetEntityId);
        if (cell.EntityId == world.PlayerEntityId)
        {
            label = isShopSecondary ? "Sell All" : "Give";
            isAllowed = !isShopSecondary || _shopCommands.GetSaleRefusal(world.PlayerEntityId, secondaryTargetEntityId, stackInstanceId) == ShopDealRefusal.None;
            transfer = isShopSecondary
                ? () => _shopCommands.TrySellToShop(world.PlayerEntityId, secondaryTargetEntityId, stackInstanceId)
                : () => _inventoryCommands.TryTransferStack(world.PlayerEntityId, secondaryTargetEntityId, stackInstanceId);
            return true;
        }

        if (cell.EntityId == secondaryTargetEntityId)
        {
            label = isShopSecondary ? "Buy All" : "Take";
            isAllowed = !isShopSecondary || _shopCommands.GetPurchaseRefusal(world.PlayerEntityId, secondaryTargetEntityId, stackInstanceId) == ShopDealRefusal.None;
            transfer = isShopSecondary
                ? () => _shopCommands.TryBuyFromShop(world.PlayerEntityId, secondaryTargetEntityId, stackInstanceId)
                : () => _inventoryCommands.TryLootStack(secondaryTargetEntityId, world.PlayerEntityId, stackInstanceId);
            return true;
        }

        return false;
    }

    /// <summary>Whether a shop's or a corpse's or container's window is open beside the player's -- the secondary target isn't the player. While one is, a double-click moves a stack between them.</summary>
    private bool IsTradingWithSecondary() =>
        getSecondaryTargetEntityId() is { } secondaryTargetEntityId &&
        secondaryTargetEntityId != world.PlayerEntityId;

    /// <summary>A cell of the player's own inventory holding something that may leave it, while no shop is open: where Drop and Drop All are offered.</summary>
    /// <remarks>Never a corpse's, a container's, a shop's or a trade offer's cell. A loot box never leaves its owner (CanTrade), so it isn't offered.</remarks>
    private bool IsPlayersOwnDropCell(InventoryItemStackCell cell) =>
        cell.EntityId == world.PlayerEntityId && cell.CanTrade && mapViewState.OpenShopEntityId is null;

    /// <summary>Adds an option arming drop (IPlayerItemDrops), disabled while it can't be armed.</summary>
    private void AddDropOption(List<DropdownOption> options, string label, ItemDrop drop) =>
        options.Add(new DropdownOption(label, null, Enabled: inventoryServices.PlayerItemDrops.CanArmDrop(drop), () => inventoryServices.PlayerItemDrops.ArmDrop(drop)));

    /// <summary>
    /// A trade column's stack out of the trade -- its menu's "Remove from trade" and its double-click (RebuildCells) --
    /// moving it back to whichever real entity it came from (the real player for
    /// the player-side column, the real shop for the shop-side column), the same transfer "Add to
    /// trade" performs in reverse. A no-op for a Merged Stack cell (no single StackInstanceId) or if
    /// isTradeShopSide's own real owner (OpenShopEntityId) is somehow unset.
    /// </summary>
    private void RemoveFromTrade(InventoryItemStackCell cell, bool isTradeShopSide)
    {
        if (cell.StackInstanceId is not { } stackInstanceId)
        {
            return;
        }

        var realOwnerEntityId = isTradeShopSide ? mapViewState.OpenShopEntityId : world.PlayerEntityId;
        if (realOwnerEntityId is { } destination)
        {
            _inventoryCommands.TryTransferStack(cell.EntityId, destination, stackInstanceId);
        }
    }

    /// <summary>Rebuilds every cell, again if the host's content width changed while doing so.</summary>
    /// <remarks>
    /// Filling the grid can make it overflow, which shows the host's scrollbar, which narrows its
    /// content and changes the column count -- raising ContentResized back into this method. That
    /// nested request is recorded and served by another pass once the current one finishes, rather
    /// than rebuilding the cells out from under the pass still adding them. The layout batch makes
    /// the host settle its scrollbar once per pass instead of on every cell closed or added.
    /// </remarks>
    private void RebuildCells()
    {
        if (_isRebuildingCells)
        {
            _isRebuildCellsRequestedDuringRebuild = true;
            return;
        }

        _isRebuildingCells = true;
        try
        {
            do
            {
                _isRebuildCellsRequestedDuringRebuild = false;
                using (_hostWindow.BeginLayoutBatch())
                {
                    RebuildCellsForCurrentContentSize();
                }
            }
            while (_isRebuildCellsRequestedDuringRebuild);
        }
        finally
        {
            _isRebuildingCells = false;
        }
    }

    /// <summary>What the cell the open context menu was opened for shows, or null when it was opened for none of this grid's cells.</summary>
    private (int EntityId, Guid ItemDefinitionId, uint? StackInstanceId, bool MergedStack)? FindContextMenuTarget()
    {
        foreach (var cell in _cells)
        {
            if (contextMenuController.IsOpenFor(cell))
            {
                return ContextMenuTargetOf(cell);
            }
        }

        return null;
    }

    /// <summary>What a cell shows, as far as which menu it was opened for: a rebuilt cell showing the same is the same target.</summary>
    private static (int EntityId, Guid ItemDefinitionId, uint? StackInstanceId, bool MergedStack) ContextMenuTargetOf(InventoryItemStackCell cell) =>
        (cell.EntityId, cell.ItemDefinitionId, cell.StackInstanceId, cell.MergedStackBadgeVisible);

    /// <remarks>A context menu open for one of the old cells moves to the new cell showing the same stack, so its highlight stays; with none, it highlights nothing.</remarks>
    private void RebuildCellsForCurrentContentSize()
    {
        var contextMenuTarget = FindContextMenuTarget();
        elementPoolService.CloseAllChildren(_hostWindow);
        _cells.Clear();
        _cellItems.Clear();
        _cellItemRanges.Clear();

        _inventoryView.CopyStacks(entityId, _reusableStacks);

        _reusableVisibleEntries.Clear();
        foreach (var stack in _reusableStacks)
        {
            if (!InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var definition))
            {
                continue;
            }

            if (!filterTag.IsNone && !definition.Tags.Has(filterTag))
            {
                continue;
            }

            if (_nameFilter.Length > 0 && !definition.Name.Contains(_nameFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _reusableVisibleEntries.Add((stack, definition));
        }

        BuildCellEntries();
        SortCellEntries();
        VisibleItemCount = _reusableCellEntries.Count;

        var columns = ComputeColumnCount();
        var cellSize = ActiveCellSize;

        for (var i = 0; i < _reusableCellEntries.Count; i++)
        {
            var entry = _reusableCellEntries[i];

            var column = i % columns;
            var row = i / columns;
            var position = new Vector2(column * (cellSize.X + CellGap), row * (cellSize.Y + CellGap));
            var isExpandedMember = _expandedItemDefinitionId is not null && entry.Definition.Id == _expandedItemDefinitionId && !entry.MergedStackBadgeVisible;

            var options = new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
                // An expanded group's member cells skip their own normal border entirely -- the
                // group border (below) replaces it, drawn only on the group's outer perimeter, so
                // two adjacent members share a clean, unbroken join with no line between them.
                Layout = new ElementLayoutOptions { RelativePosition = position, Size = cellSize, DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = !isExpandedMember, CanUserFocus = false },
                Content = new ElementContentOptions { ContentColor = Color.Transparent },
            };

            InventoryItemStackCell cell = tradeGridIsShopSide is not null
                ? elementPoolService.CreateElement<TradeItemStackCell>(_hostWindow, options)
                : _showsCards
                    ? elementPoolService.CreateElement<ShopItemStackCell>(_hostWindow, options)
                    : elementPoolService.CreateElement<InventoryItemStackCell>(_hostWindow, options);

            cell.Configure(entityId, entry.Definition.Id, entry.StackInstanceId, entry.Definition.SpriteName, entry.Definition.Glyph, entry.Definition.GlyphColor, entry.Quantity, entry.IsDivergent, entry.MergedStackBadgeVisible, entry.Definition.CanTrade, ItemHotkeyBindingQueries.CanBind(entry.Definition), cellSize);
            cell.IsToggledOn = entry.StackInstanceId is not null && ToggleText.IsLit(entry.Definition);
            if (entry.StackInstanceId is null)
            {
                AddMergedStackMembers(cell, entry.Definition.Id);
            }

            if (contextMenuTarget == ContextMenuTargetOf(cell))
            {
                contextMenuController.Retarget(cell);
                contextMenuTarget = null;
            }

            if (cell is ShopItemStackCell shopCell)
            {
                shopCell.SetItemName(entry.Definition.Name);
                if (_isShopMode || tradeGridIsShopSide is not null)
                {
                    shopCell.SetPrice(ComputeShopTotalPrice(entry.Definition, entry.Quantity), entry.Quantity);
                    shopCell.SetStockStatus(ComputeShopStockStatus(entry.Definition), tradeGridIsShopSide ?? mapViewState.OpenShopEntityId == entityId);
                }
                else
                {
                    shopCell.SetQuantityWithoutPrice(entry.Quantity);
                }
            }

            cell.Clicked += OnCellClicked;

            // The player's own real (non-Merged-Stack) cells double-click to activate, or, beside a loot or shop window, to
            // give or sell; that window's cells to take or buy (OnCellDoubleClicked). On any other cell a quick second click
            // stays a click (a Merged Stack badge's expands its group).
            if (!entry.MergedStackBadgeVisible && tradeGridIsShopSide is null && (entityId == world.PlayerEntityId || entityId == getSecondaryTargetEntityId()))
            {
                cell.DoubleClicked += OnCellDoubleClicked;
            }

            // A trade column's stack: its menu's one option and a double-click both take it out of the trade
            // (RemoveFromTrade), the same as every other cell's right-click opening a menu.
            if (tradeGridIsShopSide is { } isTradeShopSide)
            {
                if (!entry.MergedStackBadgeVisible)
                {
                    cell.DoubleClicked += _ => RemoveFromTrade(cell, isTradeShopSide);
                }

                cell.OnRightClicked = position => contextMenuController.Open(new Vector2(position.X, position.Y),
                [
                    new DropdownOption("Remove from trade", null, Enabled: cell.StackInstanceId is not null, () => RemoveFromTrade(cell, isTradeShopSide)),
                ], cell);
            }
            else
            {
                cell.OnRightClicked = position =>
                {
                    var options = BuildItemContextMenu(cell);
                    if (options.Count > 0)
                    {
                        contextMenuController.Open(new Vector2(position.X, position.Y), options, cell);
                    }
                };
            }

            _hostWindow.AddChild(cell);
            _cells.Add(cell);
            RecordCellItems(in entry);

            if (isExpandedMember)
            {
                // column == 0/columns - 1 guard the row-wrap case explicitly -- i-1/i+1 are still
                // valid indices across a row boundary (the previous row's last cell, or the next
                // row's first), but never a real visual left/right neighbor of this cell. i-columns/
                // i+columns need no equivalent guard: IsExpandedMemberAt's own bounds check already
                // returns false once that index runs off the top/bottom of the whole list.
                var top = !IsExpandedMemberAt(i - columns);
                var bottom = !IsExpandedMemberAt(i + columns);
                var left = column == 0 || !IsExpandedMemberAt(i - 1);
                var right = column == columns - 1 || !IsExpandedMemberAt(i + 1);
                cell.SetGroupBorderEdges(top, bottom, left, right);
            }
        }

        // Trade grids are fixed-size (InventoryCapacity.MaxNonPlayerStackCount, never scrolling) and
        // otherwise the only
        // grids in the game with visibly empty space below/beside their real items -- every other
        // grid either scrolls (no unused space to speak of) or is the shop's own grid (whose stock
        // is what it is). Filling the remainder with a pure decoration (never a real, interactable
        // cell -- see EmptyTradeSlotCell's own doc comment) makes it visually obvious the player can
        // still drop more in, not just that the grid happens to be smaller than 20 slots today.
        // Continues the same column/row math the real-cell loop above just used, so a placeholder
        // always lands in the next free slot after the last real item, never gets tracked in
        // _cells (never hoverable/selectable/compare-stated), and is destroyed and freshly
        // recreated every rebuild exactly like every real cell already is (see
        // elementPoolService.CloseAllChildren at the top of this method).
        if (tradeGridIsShopSide is not null)
        {
            for (var i = _reusableCellEntries.Count; i < InventoryCapacity.MaxNonPlayerStackCount; i++)
            {
                var column = i % columns;
                var row = i / columns;
                var position = new Vector2(column * (cellSize.X + CellGap), row * (cellSize.Y + CellGap));

                var emptyCell = elementPoolService.CreateElement<EmptyTradeSlotCell>(_hostWindow, new ElementOptions
                {
                    Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
                    Layout = new ElementLayoutOptions { RelativePosition = position, Size = cellSize, DisplayMode = ElementDisplayMode.Fixed },
                    Chrome = new ElementChromeOptions { ShowBorder = false, CanUserFocus = false },
                    Content = new ElementContentOptions { ContentColor = Color.Transparent },
                });
                _hostWindow.AddChild(emptyCell);
            }
        }

        if (_showsTrailingEmptyRow && _reusableCellEntries.Count % columns == 0)
        {
            var emptyRow = elementPoolService.CreateElement<Window>(_hostWindow, new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
                Layout = new ElementLayoutOptions
                {
                    RelativePosition = new Vector2(0, _reusableCellEntries.Count / columns * (cellSize.Y + CellGap)),
                    Size = new Vector2(columns * (cellSize.X + CellGap) - CellGap, cellSize.Y),
                    DisplayMode = ElementDisplayMode.Fixed,
                    IsTransparent = true,
                },
                Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
                Content = new ElementContentOptions { ContentColor = Color.Transparent },
            });
            _hostWindow.AddChild(emptyRow);
        }

        // A freshly created/pooled-and-reused cell's own CompareState defaults to (or still
        // carries, from its prior use in the pool) a stale value -- Configure never touches it,
        // only this per-frame sync does. Every RebuildCells call site used to rely on Update's own
        // later UpdateCompareState call to fix that up the same frame, but Initialize calls
        // RebuildCells directly with no such follow-up, so a grid's very first render (e.g. right
        // when a shop window opens, or right after a purchase lands a new stack in the player's
        // own inventory and triggers a rebuild) could draw one frame -- or, worse, persist until
        // the next unrelated Update -- with every cell showing whatever eligibility state its
        // pooled instance happened to carry over. Calling it here, unconditionally, at the end of
        // every rebuild closes that gap regardless of which caller triggered it (confirmed live:
        // a just-purchased item read as disabled in the player's own grid until manually
        // triggering an unrelated rebuild).
        UpdateCompareState();
    }

    private bool IsExpandedMemberAt(int index) =>
        index >= 0 && index < _reusableCellEntries.Count &&
        _reusableCellEntries[index].Definition.Id == _expandedItemDefinitionId &&
        !_reusableCellEntries[index].MergedStackBadgeVisible;

    private int ComputeColumnCount()
    {
        var cellSize = ActiveCellSize;
        return System.Math.Max(1, (int)((_hostWindow.ContentSize.X + CellGap) / (cellSize.X + CellGap)));
    }

    /// <summary>
    /// 0 outside shop mode or when the open shop's own ShopComponent can't be resolved -- callers
    /// only ever read this while building a ShopItemStackCell, which only happens while _isShopMode
    /// is true. isThisGridTheShop mirrors UpdateShopEligibilityState's own direction rule: this grid
    /// showing the shop's own stock prices a purchase, the player's own grid prices a sale. The real
    /// bulk-priced total for the whole stack -- what actually gets charged -- not a per-unit price;
    /// the cell itself no longer shows a per-unit breakdown (see ShopItemStackCell.SetPrice), the
    /// hover tooltip's own band table/receipt covers that in full.
    /// </summary>
    private int ComputeShopTotalPrice(ItemDefinition definition, int quantity)
    {
        if (mapViewState.OpenShopEntityId is not { } shopEntityId || !_shopView.TryGetTradingShop(shopEntityId, out var shop))
        {
            return 0;
        }

        shop = _shopView.ResolveEffectiveShop(shop, world.PlayerEntityId);

        var isThisGridTheShop = IsThisGridTheShop(shopEntityId);
        var effectiveStock = EffectiveStockForThisGrid(shopEntityId, definition.Id);
        var preferredStockLevel = _shopView.GetPreferredStockLevel(shopEntityId, definition.Id);
        return isThisGridTheShop
            ? ShopStockPricing.ComputeBulkBuyPrice(effectiveStock, preferredStockLevel, shop, definition, (ushort)quantity)
            : ShopStockPricing.ComputeBulkSellPrice(effectiveStock, preferredStockLevel, shop, definition, (ushort)quantity);
    }

    /// <summary>
    /// The shop's own stock status for definition -- always keyed off the shop entity regardless of
    /// which grid is being built (the shop's own grid or the player's own grid while shop mode is
    /// active both describe the same shop's stock, see ComputeShopTotalPrice's own doc comment for
    /// the matching isThisGridTheShop direction rule). Normal (no color) outside shop mode or when
    /// the open shop's own ShopComponent can't be resolved -- same fallback ComputeShopTotalPrice
    /// uses.
    /// </summary>
    private StockStatus ComputeShopStockStatus(ItemDefinition definition)
    {
        if (mapViewState.OpenShopEntityId is not { } shopEntityId)
        {
            return StockStatus.Normal;
        }

        // The explicit-stock GetStockStatus overload, not the plain GetTotalStock-driven lookup --
        // this grid's own EffectiveStockForThisGrid may be the trade-inclusive total (see its own
        // doc comment), which a bare shopEntityId-only lookup would undercount.
        var maximumShopStock = definition.MaximumShopStock ?? ShopStockPricing.DefaultMaximumShopStock;
        var effectiveStock = EffectiveStockForThisGrid(shopEntityId, definition.Id);
        var preferredStockLevel = _shopView.GetPreferredStockLevel(shopEntityId, definition.Id);
        return ShopStockPricing.GetStockStatus(effectiveStock, preferredStockLevel, maximumShopStock);
    }

    /// <summary>Records the items the cell just added to _cells shows, for UpdateBlocked: the entry's own for a stack's cell, every member's for a Merged Stack. Nothing for another inventory's grid, and no item without an activator: one that is never used is not blocked now.</summary>
    /// <remarks>A Merged Stack's members are the visible stacks of its item that don't keep a cell of their own (BuildCellEntries).</remarks>
    private void RecordCellItems(in CellEntry entry)
    {
        if (entityId != world.PlayerEntityId)
        {
            return;
        }

        var start = _cellItems.Count;
        if (entry.StackInstanceId is not null)
        {
            if (entry.Definition.Activator is not null)
            {
                _cellItems.Add(entry.Definition);
            }

            _cellItemRanges.Add((start, _cellItems.Count - start));
            return;
        }

        foreach (var visibleEntry in _reusableVisibleEntries)
        {
            if (visibleEntry.Definition.Id == entry.Definition.Id && visibleEntry.Definition.Activator is not null && !KeepsItsOwnCell(visibleEntry))
            {
                _cellItems.Add(visibleEntry.Definition);
            }
        }

        _cellItemRanges.Add((start, _cellItems.Count - start));
    }

    /// <summary>Gives a Merged Stack cell of itemDefinitionId the stacks it stands for: every visible one of that item that doesn't keep a cell of its own.</summary>
    private void AddMergedStackMembers(InventoryItemStackCell cell, Guid itemDefinitionId)
    {
        foreach (var (stack, definition) in _reusableVisibleEntries)
        {
            if (definition.Id == itemDefinitionId && !KeepsItsOwnCell((stack, definition)))
            {
                cell.AddMemberStack(stack.StackInstanceId);
            }
        }
    }

    /// <summary>Whether a stack keeps a cell of its own rather than joining a Merged Stack: a lit toggle item, or units cooling down until their own cooldown ends (ItemCooldownSystem merges them back then).</summary>
    private static bool KeepsItsOwnCell((InventoryItemStackComponent Stack, ItemDefinition Definition) entry) =>
        ToggleText.IsLit(entry.Definition) || entry.Stack.CooldownReadyAtFrame != Engine.ECS.Systems.FrameDeadline.Never;

    /// <summary>
    /// Groups _reusableVisibleEntries by ItemDefinitionId when GroupDivergedStacks is on --
    /// a group of exactly one stack (the overwhelmingly common case: every non-divergent item
    /// still only ever has one stack per id, per InventoryActions.AddItem's own merge behavior)
    /// renders unchanged; a larger group either merges into one badged cell (summed Quantity,
    /// first member's display data) or, if it's the currently-expanded id, renders as its
    /// individual member cells instead -- see CellEntry's own doc comment for SortQuantity's role
    /// in keeping an expanded group's members contiguous afterward.
    /// </summary>
    private void BuildCellEntries()
    {
        _reusableCellEntries.Clear();

        // Shop mode always shows one cell per physical stack, regardless of GroupDivergedStacks --
        // a Merged Stack cell has no single StackInstanceId (see InventoryItemStackCell's own doc
        // comment), so it can never actually be priced/given/taken/dragged to or from a shop
        // (BuildItemContextMenu and UiInputController's drag path both require one). The player's
        // own starting kit and a shop's own random stock draw from the same item catalog, so
        // buying something the player already carries some of (the common case, not an edge one)
        // would otherwise collapse into an untradeable Merged Stack the instant it landed --
        // confirmed live: a freshly bought item read as permanently disabled for selling back.
        if (!_groupDivergedStacks || _isShopMode)
        {
            foreach (var (stack, definition) in _reusableVisibleEntries)
            {
                _reusableCellEntries.Add(new CellEntry(definition, stack.StackInstanceId, stack.Quantity, stack.Quantity, stack.AcquiredSequence, stack.IsDivergent, MergedStackBadgeVisible: false));
            }

            return;
        }

        _reusableGroupIndices.Clear();
        for (var i = 0; i < _reusableVisibleEntries.Count; i++)
        {
            var itemId = _reusableVisibleEntries[i].Definition.Id;
            if (!_reusableGroupIndices.TryGetValue(itemId, out var indices))
            {
                indices = [];
                _reusableGroupIndices[itemId] = indices;
            }

            indices.Add(i);
        }

        foreach (var (itemId, allIndices) in _reusableGroupIndices)
        {
            var indices = allIndices;

            // A lit toggle item or a cooling unit never joins a Merged Stack cell: it keeps a cell of
            // its own, so it is visible and can be clicked, and the ready units beside it stay usable
            // from their own cell. An expanded group shows every member anyway.
            if (itemId != _expandedItemDefinitionId && allIndices.Count > 1 && allIndices.Exists(index => KeepsItsOwnCell(_reusableVisibleEntries[index])))
            {
                indices = [];
                foreach (var index in allIndices)
                {
                    var (stack, definition) = _reusableVisibleEntries[index];
                    if (KeepsItsOwnCell(_reusableVisibleEntries[index]))
                    {
                        _reusableCellEntries.Add(new CellEntry(definition, stack.StackInstanceId, stack.Quantity, stack.Quantity, stack.AcquiredSequence, stack.IsDivergent, MergedStackBadgeVisible: false));
                    }
                    else
                    {
                        indices.Add(index);
                    }
                }

                if (indices.Count == 0)
                {
                    continue;
                }
            }

            if (indices.Count == 1)
            {
                var (stack, definition) = _reusableVisibleEntries[indices[0]];
                _reusableCellEntries.Add(new CellEntry(definition, stack.StackInstanceId, stack.Quantity, stack.Quantity, stack.AcquiredSequence, stack.IsDivergent, MergedStackBadgeVisible: false));
                continue;
            }

            var totalQuantity = 0;
            var anyDivergent = false;
            var newestAcquiredSequence = uint.MinValue;
            foreach (var index in indices)
            {
                var memberStack = _reusableVisibleEntries[index].Stack;
                totalQuantity += memberStack.Quantity;
                anyDivergent |= memberStack.IsDivergent;
                newestAcquiredSequence = System.Math.Max(newestAcquiredSequence, memberStack.AcquiredSequence);
            }

            var groupTotal = (ushort)totalQuantity;

            if (itemId == _expandedItemDefinitionId)
            {
                foreach (var index in indices)
                {
                    var (stack, definition) = _reusableVisibleEntries[index];
                    _reusableCellEntries.Add(new CellEntry(definition, stack.StackInstanceId, stack.Quantity, groupTotal, newestAcquiredSequence, stack.IsDivergent, MergedStackBadgeVisible: false));
                }

                continue;
            }

            // A Merged Stack cell always shows its summed Quantity -- its members could each carry
            // a different charge count (now shown per-stack in the hover tooltip, not this badge),
            // but the quantity itself is exactly the sum regardless.
            var first = _reusableVisibleEntries[indices[0]];
            _reusableCellEntries.Add(new CellEntry(first.Definition, StackInstanceId: null, groupTotal, groupTotal, newestAcquiredSequence, IsDivergent: false, MergedStackBadgeVisible: anyDivergent));
        }
    }

    /// <summary>Sorts by SortQuantity, not each entry's own Quantity, so an expanded group's members (all sharing the same SortQuantity -- the group's total) land contiguously regardless of active SortOrder; ties (including two entries with genuinely equal Quantity/Name) always break by ItemDefinitionId, both for determinism and so a coincidental tie with an unrelated item can never split an expanded group apart.</summary>
    private void SortCellEntries()
    {
        switch (_sortOrder)
        {
            case InventorySortOrder.NameDescending:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(string.CompareOrdinal(b.Definition.Name, a.Definition.Name), a, b));
                break;
            case InventorySortOrder.QuantityDescending:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(b.SortQuantity.CompareTo(a.SortQuantity), a, b));
                break;
            case InventorySortOrder.QuantityAscending:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(a.SortQuantity.CompareTo(b.SortQuantity), a, b));
                break;
            case InventorySortOrder.RecentlyAcquiredDescending:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(b.SortAcquiredSequence.CompareTo(a.SortAcquiredSequence), a, b));
                break;
            default:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(string.CompareOrdinal(a.Definition.Name, b.Definition.Name), a, b));
                break;
        }
    }

    private static int CompareWithTieBreak(int primaryComparison, CellEntry a, CellEntry b) =>
        primaryComparison != 0 ? primaryComparison : a.Definition.Id.CompareTo(b.Definition.Id);
}
