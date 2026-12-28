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
using Presentation.Input;
using Presentation.Input.DragDrop;
using Presentation.UI.Inventory;
using Presentation.UI.Shops;
using UIEngine;
using UIEngine.Input;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Content;

/// <summary>
/// Grid of item-stack icons for one entity's inventory, optionally filtered to stacks whose item
/// is in category filterTag (InventoryTagQueries.IsInCategory; GameplayTag.None shows every stack -- the "All" tab) -- one InventoryItemStackCell per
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
/// Its gestures change the one item selection (MapViewState.ItemSelection), and a menu opened on one of several
/// selected cells acts on them all.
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
    private readonly StackMoves _stackMoves = new(inventoryServices.ItemCatalog, inventoryServices.InventoryView, inventoryServices.InventoryCommands, inventoryServices.ShopCommands);

    /// <summary>A 36 pixel icon, a size icons are made at, inside a 1 pixel border. internal, not private -- SecondaryInventoryWindow/ShopWindow both derive their own fixed grid width from this and CellGap rather than hand-duplicating the numbers (see their own doc comments on why that duplication was a landmine).</summary>
    public static readonly Vector2 CellSize = new(38, 38);

    /// <summary>A card's width (see ShopItemStackCell), at an icon cell's height: room for sprite, name and price instead of just an icon. internal, not private -- ShopWindow and ActionGridContent size their own cards from it.</summary>
    internal const float CardWidth = 220f;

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
    private readonly List<CellEntry> _reusableCellEntries = [];

    /// <summary>The stacks shown, in reading order.</summary>
    private readonly List<uint> _listedStacks = [];

    private readonly ItemSelection _itemSelection = mapViewState.ItemSelection;
    private readonly List<InventoryItemStackCell> _cells = [];

    /// <summary>The effective item each of the player's cells shows, by the cell's index in _cells: what UpdateBlocked asks about each frame without finding a stack again. Filled as cells are built, and only for the player's own grid.</summary>
    private readonly List<ItemDefinition> _cellItems = [];

    private readonly VersionWatcher _versionWatcher = new();

    /// <summary>What the cells' shop deals were last worked out from; null when the cells are new.</summary>
    private ShopDealInputs? _shopDealInputs;

    private Window _hostWindow = null!;

    private readonly BoundHotkeyLabels _keyLabels = new(inventoryServices.HotkeyBindingView);
    private readonly HoverTimer<InventoryItemStackCell?> _hoverTimer = new();

    /// <summary>The shop pricing rows each cell's Item Details last asked for, rebuilt only when what they're built from changes -- one cache per cell, since Item Details and the Comparison window can ask for different cells of this grid.</summary>
    private readonly Dictionary<(int EntityId, uint? StackInstanceId, Guid DefinitionId), KeyedCache<ShopPricingRowsKey, IReadOnlyList<TooltipRow>>> _shopPricingRowsByCell = [];
    private bool _closeHookupSubscribed;
    private bool _isRebuildingCells;
    private bool _isRebuildCellsRequestedDuringRebuild;

    private InventorySortOrder _sortOrder = InventorySortOrder.NameAscending;
    private string _nameFilter = string.Empty;
    private bool _showsTrailingEmptyRow;

    /// <summary>One stack the grid shows, with its effective item and what the sort orders compare.</summary>
    private readonly record struct CellEntry(ItemDefinition Definition, uint StackInstanceId, ushort Quantity, uint AcquiredSequence, bool IsJunk);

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

    /// <summary>How many of this inventory's stacks are selected and how many of those this grid doesn't show, while there are several; otherwise null.</summary>
    public (int Count, int HiddenCount)? SeveralSelected =>
        _itemSelection.IsSeveralOf(entityId) ? (_itemSelection.Count, _itemSelection.HiddenCount(entityId, _listedStacks)) : null;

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
        hostWindow.Clicked += OnEmptySpaceClicked;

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
        // the one that's actually .Close()'d directly, so the hover and the selection still end the moment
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

            root.Closed += _ =>
            {
                inventoryServices.ItemHoverDetails.EndHover(this);
                _itemSelection.EndFor(entityId);
            };
        }

        _isShopMode = mapViewState.OpenShopEntityId is not null;
        _showsCards = ComputeShowsCards();
        RebuildCells();
        _versionWatcher.HasChanged(_inventoryView.GetVersion(entityId));
    }

    /// <summary>Whichever cell type/size is currently active -- ShopItemStackCell, CardWidth wide, while a shop is open (see MapViewState.OpenShopEntityId), plain InventoryItemStackCell at CellSize otherwise. Read by both this grid's own layout (RebuildCells/ComputeColumnCount) and, transiently, by whatever triggered the mode change.</summary>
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
    private Vector2 ActiveCellSize => _showsCards ? new Vector2(CardWidth, CellSize.Y) : CellSize;

    /// <summary>True when this grid represents the shop's own side of a buy/sell (BuyMultiplier pricing), false for the paying side (SellMultiplier pricing) -- ordinarily entityId == shopEntityId, but tradeGridIsShopSide overrides this for the trade window's own two columns, neither of which is ever the real shop entity. See tradeGridIsShopSide's own doc comment (constructor parameter list).</summary>
    private bool IsThisGridTheShop(int shopEntityId) => tradeGridIsShopSide ?? entityId == shopEntityId;

    /// <summary>
    /// shopEntityId's own current stock of itemDefinitionId, plus whatever's currently staged in
    /// the trade window's shop-side column for that same item (if a trade window even exists) --
    /// what a trade grid's own cells (this file, via EffectiveStockForThisGrid below) and
    /// TradeWindow's own Header: Player Value/Shop Value computation both price against, instead of
    /// a bare ShopStockPricing.GetTotalStock(shopEntityId, ...) call. A stack staged in the
    /// trade-shop column has already physically moved off the real shop entity (a plain
    /// InventoryActions.MoveTradeOfferUnits, see UiInputController.ResolveTradeAwareItemDrag's "Shop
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
    /// a direct Buy/Sell (or a plain drag, bypassing the trade window entirely) actually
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
        UpdateShopDeals();
    }

    /// <summary>Greys each of the player's own cells whose stack it can't use right now (ActionStateView.GetItemBlocker), every frame: a blocker -- the Disabled status, a cost -- comes and goes with no inventory change to rebuild on.</summary>
    /// <remarks>An item without an activator is never used, so it is never blocked. Another inventory's cells are never the player's to use, so they aren't greyed.</remarks>
    private void UpdateBlocked()
    {
        for (var cellIndex = 0; cellIndex < _cellItems.Count; cellIndex++)
        {
            var item = _cellItems[cellIndex];
            _cells[cellIndex].IsBlocked = item.Activator is not null && _actionStateView.GetItemBlocker(world.PlayerEntityId, item) != ActivationBlocker.None;
        }
    }

    /// <summary>Direct per-cell field set every frame, no rebuild, since selection (which every grid of this inventory shares) and hotbar bindings can change without this grid ever rebuilding. Only the player's own grid shows bound keys.</summary>
    private void UpdateSelection()
    {
        var showsBoundKeys = entityId == world.PlayerEntityId;
        if (showsBoundKeys)
        {
            _keyLabels.Refresh(entityId);
        }

        foreach (var cell in _cells)
        {
            cell.IsSelected = _itemSelection.IsSelected(cell.EntityId, cell.StackInstanceId);
            cell.IsContextMenuTarget = IsContextMenuAbout(cell);
            cell.KeyLabel = showsBoundKeys ? _keyLabels.ForItemStack(cell.StackInstanceId) : null;
        }
    }

    /// <summary>Whether the open context menu was opened for cell, or for anything showing its stack: another grid's cell of it, a hotbar slot bound to it.</summary>
    private bool IsContextMenuAbout(InventoryItemStackCell cell) =>
        contextMenuController.IsOpenFor(cell) || ContextMenuItemStacks.IsAbout(contextMenuController, cell.EntityId, cell.StackInstanceId);

    /// <summary>
    /// Direct per-cell field set every frame, no rebuild -- mirrors UpdateSelection exactly.
    /// CompareState is None (comparison not armed) for every cell when MapViewState.
    /// CompareRequiredActivatorType is null; Ineligible for a cell whose effective item's Activator
    /// concrete type doesn't match, Eligible when it does. Independent of what the open shop takes (UpdateShopDeals).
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

            if (!_inventoryView.TryGetStack(cell.EntityId, cell.StackInstanceId, out var stack) ||
                !InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var definition))
            {
                cell.CompareState = CellCompareState.Ineligible;
                continue;
            }

            cell.CompareState = definition.Activator?.GetType() == requiredType ? CellCompareState.Eligible : CellCompareState.Ineligible;
        }
    }

    /// <summary>Sets what every cell shows of the open shop -- how much of its stack the deal rule takes, the prices, the stock colour, whether it can be staged -- when anything they depend on has changed (ShopDealInputs), or the cells are new.</summary>
    private void UpdateShopDeals()
    {
        var inputs = ShopDealInputs.Read(mapViewState, _shopView, _inventoryView, _currencyView, world.PlayerEntityId);
        if (_shopDealInputs == inputs)
        {
            return;
        }

        _shopDealInputs = inputs;
        foreach (var cell in _cells)
        {
            cell.DealableQuantity = null;
            cell.CanStageInTrade = false;
            if (inputs.OpenShopEntityId is { } shopEntityId)
            {
                UpdateShopDeal(cell, shopEntityId, inputs);
            }
        }
    }

    private void UpdateShopDeal(InventoryItemStackCell cell, int shopEntityId, in ShopDealInputs inputs)
    {
        if (!_inventoryView.TryGetStack(cell.EntityId, cell.StackInstanceId, out var stack) ||
            !InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var definition))
        {
            cell.DealableQuantity = 0;
            return;
        }

        cell.CanStageInTrade = inputs.IsTrading && ShopActions.CanTrade(inputs.Shop, definition);
        cell.DealableQuantity = cell.CanStageInTrade ? FindDealableQuantity(cell.StackInstanceId, stack.Quantity, shopEntityId) : 0;

        if (cell is ShopItemStackCell shopCell)
        {
            shopCell.SetPrice(ComputeShopTotalPrice(definition, stack.Quantity), stack.Quantity);
            shopCell.SetStockStatus(ComputeShopStockStatus(definition), IsThisGridTheShop(shopEntityId));
            shopCell.DealablePrice = cell.DealableQuantity is > 0 and { } quantity ? PriceOf(cell.StackInstanceId, quantity, shopEntityId) : 0;
        }
    }

    /// <summary>The most units of a stack the shop deal rule takes now, or null when it takes them all: bought from the shop's grid, sold from the player's.</summary>
    /// <remarks>In a trade column goods may pay, so Gold never limits a stack there: it is all or, when the item itself would stop the trade, none.</remarks>
    private int? FindDealableQuantity(uint stackInstanceId, int heldQuantity, int shopEntityId)
    {
        if (tradeGridIsShopSide is { } isTradeShopSide)
        {
            return isTradeShopSide || !StopsTheTrade(stackInstanceId, shopEntityId) ? null : 0;
        }

        var shopCommands = inventoryServices.ShopCommands;
        var isPurchase = IsThisGridTheShop(shopEntityId);
        uint[] stacks = [stackInstanceId];
        var refusal = isPurchase
            ? shopCommands.GetPurchaseRefusal(world.PlayerEntityId, shopEntityId, entityId, stacks, TransferAmount.Whole)
            : shopCommands.GetSaleRefusal(world.PlayerEntityId, shopEntityId, entityId, stacks, TransferAmount.Whole);
        if (refusal == ShopDealRefusal.None)
        {
            return null;
        }

        if (heldQuantity <= 1)
        {
            return 0;
        }

        var limit = isPurchase
            ? shopCommands.GetPurchaseLimit(world.PlayerEntityId, shopEntityId, entityId, stacks)
            : shopCommands.GetSaleLimit(world.PlayerEntityId, shopEntityId, entityId, stacks);
        return limit.Quantity;
    }

    /// <summary>Whether a stack in the player's trade column would refuse the trade whatever the shop gave for it: the shop is at its cap for the item, say.</summary>
    private bool StopsTheTrade(uint stackInstanceId, int shopEntityId)
    {
        var offeredForNothing = new ShopDeal(
            world.PlayerEntityId,
            shopEntityId,
            new ShopDealSide(entityId, [new ShopDealStack(stackInstanceId, TransferAmount.Whole)], 0),
            new ShopDealSide(mapViewState.ReservedEntityIds?.TradeOfferShopEntityId ?? shopEntityId, [], 0));
        return inventoryServices.ShopCommands.EvaluateDeal(offeredForNothing).Refusal is not (ShopDealRefusal.None or ShopDealRefusal.OfferTooLow);
    }

    /// <summary>What quantity units of a stack are bought or sold for now.</summary>
    private int PriceOf(uint stackInstanceId, int quantity, int shopEntityId) => IsThisGridTheShop(shopEntityId)
        ? inventoryServices.ShopCommands.GetPurchasePrice(world.PlayerEntityId, shopEntityId, entityId, [stackInstanceId], TransferAmount.Exactly(quantity))
        : inventoryServices.ShopCommands.GetSalePrice(world.PlayerEntityId, shopEntityId, entityId, [stackInstanceId], TransferAmount.Exactly(quantity));

    /// <summary>Reports the cell under the pointer to ItemHoverDetails with how many updates it has been hovered, or that none is -- the count restarts when the cell changes.</summary>
    private void UpdateHover()
    {
        var candidate = FindHoverCandidate();

        var hoveredFrames = _hoverTimer.Update(candidate);

        if (candidate is null || !TryResolveHoverTarget(candidate, out var target))
        {
            inventoryServices.ItemHoverDetails.EndHover(this);
            return;
        }

        inventoryServices.ItemHoverDetails.Hover(this, target, hoveredFrames, this);
    }

    /// <summary>The cell's effective item -- false when the stack is already gone.</summary>
    private bool TryResolveHoverTarget(InventoryItemStackCell cell, out ItemHoverTarget target)
    {
        if (_inventoryView.TryGetStack(cell.EntityId, cell.StackInstanceId, out var stack) &&
            InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var definition))
        {
            target = new ItemHoverTarget(cell.EntityId, cell.StackInstanceId, definition);
            return true;
        }

        target = default;
        return false;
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
    /// concrete quantity to price at all (an item shown with no stack behind it).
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
        _listedStacks.Clear();
        _hoverTimer.Reset();
        _shopPricingRowsByCell.Clear();
        inventoryServices.ItemHoverDetails.EndHover(this);
    }

    private void OnHostWindowContentResized(Element _) => RebuildCells();

    /// <summary>Clicking a cell selects its stack, and picks it for a comparison; with Ctrl or Shift held it changes what is selected with it (ItemSelection.Click).</summary>
    private void OnCellClicked(Element element)
    {
        if (element is not InventoryItemStackCell cell)
        {
            return;
        }

        var modifiers = cell.InputModifiers & SelectionModifiers;
        if (modifiers != KeyModifiers.None)
        {
            if (ReasonNotToJoinOthers(cell.StackInstanceId) is { } reason)
            {
                inventoryServices.CursorText.Show(reason);
                return;
            }

            _itemSelection.Keep(entityId, CanJoinOthers);
            _itemSelection.Click(entityId, cell.StackInstanceId, modifiers, ListedStacksThatCanJoinOthers());
            return;
        }

        _itemSelection.Click(entityId, cell.StackInstanceId, modifiers, _listedStacks);
        if (TryResolveHoverTarget(cell, out var target))
        {
            inventoryServices.ItemHoverDetails.Choose(target, this);
        }
    }

    private const KeyModifiers SelectionModifiers = KeyModifiers.Control | KeyModifiers.Shift;

    internal const string CannotLeaveInventoryText = "Can't leave your inventory";

    internal const string ShopDoesNotTradeText = "The shop doesn't trade in this";

    /// <summary>A click on the grid beside its cells: selects nothing, unless it was aimed at adding to the selection.</summary>
    private void OnEmptySpaceClicked(Element hostWindow)
    {
        if ((hostWindow.InputModifiers & SelectionModifiers) == KeyModifiers.None)
        {
            _itemSelection.Clear();
        }
    }

    /// <summary>Selects every stack shown that can be selected with others, keeping the hidden ones selected.</summary>
    public void SelectEveryListedStack()
    {
        var listedStacks = ListedStacksThatCanJoinOthers();
        if (listedStacks.Count > 0)
        {
            _itemSelection.Keep(entityId, CanJoinOthers);
            _itemSelection.SelectAll(entityId, listedStacks);
        }
    }

    private List<uint> ListedStacksThatCanJoinOthers() => _listedStacks.FindAll(CanJoinOthers);

    private bool CanJoinOthers(uint stackInstanceId) => ReasonNotToJoinOthers(stackInstanceId) is null;

    /// <summary>Why a stack can't be selected with others, or null when it can: only what could be dragged away can, so an action on several is never refused for one that could never move.</summary>
    private string? ReasonNotToJoinOthers(uint stackInstanceId)
    {
        if (!_inventoryView.TryGetStack(entityId, stackInstanceId, out var stack) ||
            !InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var definition) ||
            !definition.CanTrade)
        {
            return CannotLeaveInventoryText;
        }

        if (mapViewState.OpenShopEntityId is not { } shopEntityId)
        {
            return null;
        }

        return _shopView.TryGetTradingShop(shopEntityId, out var shop) && ShopActions.CanTrade(_shopView.ResolveEffectiveShop(shop, world.PlayerEntityId), definition)
            ? null
            : ShopDoesNotTradeText;
    }

    /// <summary>Lets go of selected stacks that left this inventory, and of several selected together any that can't be now -- a shop opened that doesn't trade in them.</summary>
    private void ReleaseStacksThatCannotStaySelected()
    {
        if (_itemSelection.IsSeveralOf(entityId))
        {
            _itemSelection.Keep(entityId, CanJoinOthers);
        }
        else
        {
            _itemSelection.Keep(entityId, stackInstanceId => _inventoryView.TryGetStack(entityId, stackInstanceId, out _));
        }
    }

    /// <summary>What an action chosen on cell acts on: every selected stack when cell is one of several, else its own.</summary>
    private IReadOnlyList<uint> StacksToActOn(InventoryItemStackCell cell) =>
        IsOneOfSeveralSelected(cell) ? _itemSelection.InActionOrder(_listedStacks) : [cell.StackInstanceId];

    private bool IsOneOfSeveralSelected(InventoryItemStackCell cell) =>
        _itemSelection.IsSeveralOf(entityId) && _itemSelection.IsSelected(entityId, cell.StackInstanceId);

    /// <summary>The selected stacks a drag from cell carries, and how many units the largest holds; null when it carries only the cell's own.</summary>
    private (DraggedStacks Stacks, int LargestQuantity)? SeveralStacksDraggedFrom(InventoryItemStackCell cell)
    {
        if (!IsOneOfSeveralSelected(cell))
        {
            return null;
        }

        var stackInstanceIds = new ItemStackInstanceIds(StacksToActOn(cell));
        var largestQuantity = stackInstanceIds.Max(stackInstanceId => _inventoryView.TryGetStack(entityId, stackInstanceId, out var stack) ? stack.Quantity : 0);
        return (new DraggedStacks(stackInstanceIds, cell.StackInstanceId), largestQuantity);
    }

    /// <summary>move's menu row, saying how many of the stacks it acts on are hidden.</summary>
    private DropdownOption OptionFor(StackMove move) =>
        (move with { HiddenStackCount = SeveralSelected?.HiddenCount ?? 0 }).ToOption(inventoryServices.AmountPrompt);

    /// <summary>
    /// A double-click on a stack: while a loot or shop window is open, it moves the whole stack between the player and
    /// it, exactly as the "Give"/"Take" or "Sell"/"Buy" option (TryGetSecondaryMove) -- in place of
    /// activating, and a no-op where that option isn't offered or allowed; otherwise, on the player's own stack, the
    /// "Activate" option's arm (or opening loot boxes). The first click already selected the stack. Wired for
    /// cells of the player's grid and the open loot or shop window's (RebuildCells).
    /// </summary>
    private void OnCellDoubleClicked(Element element)
    {
        if (element is not InventoryItemStackCell cell)
        {
            return;
        }

        if (IsTradingWithSecondary())
        {
            if (TryGetSecondaryMove(cell, [cell.StackInstanceId], out var move) && move.CanMoveWhole)
            {
                move.Move(TransferAmount.Whole);
            }

            return;
        }

        if (IsPlayerLootbox(cell))
        {
            onOpenLootboxesRequested(world.PlayerEntityId);
            return;
        }

        TryActivate(cell.EntityId, cell.StackInstanceId);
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
    /// Player-owned, and the effective ItemDefinition carries an IActionActivator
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
    /// Arm), "Split" and "Combine" (AddRearrangeOptions), "Mark as junk" or "Unmark as junk" (BuildJunkOption, the player's own grid only), "Add to trade" (this grid's own entity -> the matching trade-offer entity, only while a
    /// shop -- and so a trade window -- is open, see below), plus "Give"/"Sell" (this grid's own
    /// entity -> the currently-open secondary target) or "Take"/"Buy" (the currently-open
    /// secondary target -> this grid's own entity) -- never both of the latter two, and neither if
    /// no secondary window is currently open (getSecondaryTargetEntityId returns null). For SecondaryInventoryWindow's own grid, getSecondaryTargetEntityId
    /// always returns that corpse's own entityId (it *is* the secondary target for as long as it
    /// exists), so its cells only ever offer "Take"; for the player's own grid, it queries whatever's
    /// actually open right now (see InventoryWindowController.GetSecondaryTargetEntityId), so "Give"
    /// only appears while a secondary window is open. Trade-grid cells never reach this method at all
    /// (see this grid's own OnRightClicked wiring in RebuildCells): their menu holds only "Remove from
    /// trade".
    /// </summary>
    private List<DropdownOption> BuildItemContextMenu(InventoryItemStackCell cell)
    {
        List<DropdownOption> options = [];
        var stacks = StacksToActOn(cell);
        var isOneStack = stacks.Count == 1;

        if (IsPlayerLootbox(cell))
        {
            options.Add(new DropdownOption("Open All", null, Enabled: true, () => onOpenLootboxesRequested(world.PlayerEntityId)));
            return options;
        }

        var stackInstanceId = cell.StackInstanceId;
        if (CanActivate(cell.EntityId, stackInstanceId))
        {
            options.Add(new DropdownOption(ActivateLabel(stackInstanceId), null, Enabled: isOneStack && !IsBlocked(stackInstanceId), () => TryActivate(cell.EntityId, stackInstanceId)));
        }

        options.Add(new DropdownOption("Compare", null, Enabled: isOneStack, () => inventoryServices.ItemHoverDetails.Compare(cell.EntityId, stackInstanceId, this)));
        AddRearrangeOptions(cell, isOneStack, options);

        if (!cell.CanTrade)
        {
            return options;
        }

        if (cell.EntityId == world.PlayerEntityId)
        {
            options.Add(BuildJunkOption(stacks));
        }

        // "Add to trade" -- gated on CanStageInTrade (tag match only, see its own doc comment), not
        // the deal rule Sell/Buy below are enabled by (ShopDeals: tags, cap, room, Gold) --
        // an unaffordable item can still be staged in the trade window even though it can't be
        // directly bought/sold there or on the shop's own grid. Only on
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
                options.Add(OptionFor(_stackMoves.AddToTrade(cell.EntityId, tradeTarget, stacks)));
            }
        }

        if (TryGetSecondaryMove(cell, stacks, out var secondaryMove))
        {
            options.Add(OptionFor(secondaryMove));
        }

        if (IsPlayersOwnDropCell(cell))
        {
            options.Add(OptionFor(_stackMoves.Drop(inventoryServices.PlayerItemDrops, cell.EntityId, stacks)));
        }

        return options;
    }

    /// <summary>"Split" on a stack of more than one of the player's own, and "Combine" on one they hold another equal stack of: it gathers them all into the one clicked. Disabled while refused, and with several stacks selected.</summary>
    private void AddRearrangeOptions(InventoryItemStackCell cell, bool isOneStack, List<DropdownOption> options)
    {
        if (cell.EntityId != world.PlayerEntityId)
        {
            return;
        }

        var playerEntityId = cell.EntityId;
        var stackInstanceId = cell.StackInstanceId;
        if (_stackMoves.QuantityOf(playerEntityId, stackInstanceId) > 1)
        {
            var split = _stackMoves.Split(playerEntityId, stackInstanceId).ToOption(inventoryServices.AmountPrompt);
            options.Add(isOneStack ? split : split with { Enabled = false });
        }

        if (_inventoryView.HoldsEqualStack(playerEntityId, stackInstanceId, out var canCombine))
        {
            options.Add(new DropdownOption(DropCursorText.CombineText, null, isOneStack && canCombine, () => inventoryServices.InventoryCommands.CombineEveryEqualStack(playerEntityId, stackInstanceId)));
        }
    }

    internal const string MarkAsJunkText = "Mark as junk";

    internal const string UnmarkAsJunkText = "Unmark as junk";

    /// <summary>Marks the player's stacks as junk, or unmarks them when every one is marked already.</summary>
    private DropdownOption BuildJunkOption(IReadOnlyList<uint> stacks)
    {
        var marks = stacks.Any(stackInstanceId => _inventoryView.TryGetStack(world.PlayerEntityId, stackInstanceId, out var stack) && !stack.IsJunk);
        var verb = marks ? MarkAsJunkText : UnmarkAsJunkText;
        return new DropdownOption(StackMove.LabelFor(verb, stacks.Count, SeveralSelected?.HiddenCount ?? 0), null, Enabled: true,
            () => inventoryServices.InventoryCommands.SetJunk(world.PlayerEntityId, stacks, marks));
    }

    /// <summary>Moving stacks of cell's inventory between the player and the open secondary window -- the one path cell's menu options and a double-click both take.</summary>
    /// <remarks>
    /// From the player's grid it goes to the secondary target ("Give", or "Sell" to a shop); from the secondary target's
    /// grid to the player ("Take", or "Buy" from a shop). A shop's is one shop deal (ShopCommands), allowed as far
    /// as the deal rule allows it now; a plain move is the one a drag makes (PlainInventoryDragDropResolver), joining equal
    /// stacks where it lands, and allowed while any of the stack fits. None for an item that can't change hands, or
    /// with no secondary window open.
    /// </remarks>
    private bool TryGetSecondaryMove(InventoryItemStackCell cell, IReadOnlyList<uint> stacks, out StackMove move)
    {
        move = null!;
        if (!cell.CanTrade || getSecondaryTargetEntityId() is not { } secondaryTargetEntityId || secondaryTargetEntityId == world.PlayerEntityId)
        {
            return false;
        }

        var isShopSecondary = _shopView.IsTradingShop(secondaryTargetEntityId);
        if (cell.EntityId == world.PlayerEntityId)
        {
            move = isShopSecondary ? _stackMoves.Sale(world.PlayerEntityId, secondaryTargetEntityId, holderEntityId: world.PlayerEntityId, stacks) : _stackMoves.Transfer("Give", cell.EntityId, secondaryTargetEntityId, stacks);
            return true;
        }

        if (cell.EntityId == secondaryTargetEntityId)
        {
            move = isShopSecondary ? _stackMoves.Purchase(world.PlayerEntityId, secondaryTargetEntityId, holderEntityId: secondaryTargetEntityId, stacks) : _stackMoves.Transfer("Take", cell.EntityId, world.PlayerEntityId, stacks);
            return true;
        }

        return false;
    }

    /// <summary>Whether a shop's or a corpse's or container's window is open beside the player's -- the secondary target isn't the player. While one is, a double-click moves a stack between them.</summary>
    private bool IsTradingWithSecondary() =>
        getSecondaryTargetEntityId() is { } secondaryTargetEntityId &&
        secondaryTargetEntityId != world.PlayerEntityId;

    /// <summary>A cell of the player's own inventory holding something that may leave it, while no shop is open: where Drop is offered.</summary>
    /// <remarks>Never a corpse's, a container's, a shop's or a trade offer's cell. A loot box never leaves its owner (CanTrade), so it isn't offered.</remarks>
    private bool IsPlayersOwnDropCell(InventoryItemStackCell cell) =>
        cell.EntityId == world.PlayerEntityId && cell.CanTrade && mapViewState.OpenShopEntityId is null;

    /// <summary>
    /// A trade column's stacks out of the trade -- its menu's "Remove from trade" and its double-click (RebuildCells) --
    /// moving it back to whichever real entity it came from (the real player for
    /// the player-side column, the real shop for the shop-side column), the same transfer "Add to
    /// trade" performs in reverse. False if isTradeShopSide's own real owner (OpenShopEntityId) is somehow unset.
    /// </summary>
    private bool TryGetRemoveFromTrade(InventoryItemStackCell cell, IReadOnlyList<uint> stacks, bool isTradeShopSide, out StackMove move)
    {
        if ((isTradeShopSide ? mapViewState.OpenShopEntityId : world.PlayerEntityId) is { } realOwnerEntityId)
        {
            move = _stackMoves.RemoveFromTrade(cell.EntityId, realOwnerEntityId, stacks);
            return true;
        }

        move = null!;
        return false;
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

        ReleaseStacksThatCannotStaySelected();
    }

    /// <summary>The stack shown by the cell the open context menu was opened for, or null when it was opened for none of this grid's cells.</summary>
    private uint? FindContextMenuTargetStack()
    {
        foreach (var cell in _cells)
        {
            if (contextMenuController.IsOpenFor(cell))
            {
                return cell.StackInstanceId;
            }
        }

        return null;
    }

    /// <remarks>A context menu open for one of the old cells moves to the new cell showing the same stack, so its highlight stays; with none, it highlights nothing.</remarks>
    private void RebuildCellsForCurrentContentSize()
    {
        var contextMenuTargetStack = FindContextMenuTargetStack();
        elementPoolService.CloseAllChildren(_hostWindow);
        _cells.Clear();
        _cellItems.Clear();

        _inventoryView.CopyStacks(entityId, _reusableStacks);

        _reusableCellEntries.Clear();
        foreach (var stack in _reusableStacks)
        {
            if (!InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var definition))
            {
                continue;
            }

            if (!filterTag.IsNone && !InventoryTagQueries.IsInCategory(in stack, definition, filterTag))
            {
                continue;
            }

            if (_nameFilter.Length > 0 && !definition.Name.Contains(_nameFilter, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            _reusableCellEntries.Add(new CellEntry(definition, stack.StackInstanceId, stack.Quantity, stack.AcquiredSequence, stack.IsJunk));
        }

        SortCellEntries();
        VisibleItemCount = _reusableCellEntries.Count;
        _listedStacks.Clear();
        _listedStacks.AddRange(_reusableCellEntries.Select(static entry => entry.StackInstanceId));

        var columns = ComputeColumnCount();
        var cellSize = ActiveCellSize;

        for (var i = 0; i < _reusableCellEntries.Count; i++)
        {
            var entry = _reusableCellEntries[i];

            var column = i % columns;
            var row = i / columns;
            var position = new Vector2(column * (cellSize.X + CellGap), row * (cellSize.Y + CellGap));

            var options = new ElementOptions
            {
                Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
                Layout = new ElementLayoutOptions { RelativePosition = position, Size = cellSize, DisplayMode = ElementDisplayMode.Fixed },
                Chrome = new ElementChromeOptions { ShowBorder = true, CanUserFocus = false },
            };

            InventoryItemStackCell cell = tradeGridIsShopSide is not null
                ? elementPoolService.CreateElement<TradeItemStackCell>(_hostWindow, options)
                : _showsCards
                    ? elementPoolService.CreateElement<ShopItemStackCell>(_hostWindow, options)
                    : elementPoolService.CreateElement<InventoryItemStackCell>(_hostWindow, options);

            cell.Configure(entityId, entry.Definition.Id, entry.StackInstanceId, entry.Definition.SpriteId, entry.Definition.Glyph, entry.Definition.GlyphColor, entry.Quantity, entry.Definition.CanTrade, ItemHotkeyBindingQueries.CanBind(entry.Definition), cellSize, entry.Definition.Rarity);
            cell.IsToggledOn = ToggleText.IsLit(entry.Definition);
            cell.IsJunk = entry.IsJunk;
            cell.SeveralStacksToDrag = () => SeveralStacksDraggedFrom(cell);

            if (contextMenuTargetStack == entry.StackInstanceId)
            {
                contextMenuController.Retarget(cell);
                contextMenuTargetStack = null;
            }

            if (cell is ShopItemStackCell shopCell)
            {
                shopCell.SetItemName(entry.Definition.Name);
                shopCell.SetQuantityWithoutPrice(entry.Quantity);
            }

            cell.Clicked += OnCellClicked;

            // The player's own cells double-click to activate, or, beside a loot or shop window, to
            // give or sell; that window's cells to take or buy (OnCellDoubleClicked). On any other cell a quick second click
            // stays a click.
            if (tradeGridIsShopSide is null && (entityId == world.PlayerEntityId || entityId == getSecondaryTargetEntityId()))
            {
                cell.DoubleClicked += OnCellDoubleClicked;
            }

            // A trade column's stack: its menu's one option and a double-click both take it out of the trade
            // (RemoveFromTrade), the same as every other cell's right-click opening a menu.
            if (tradeGridIsShopSide is { } isTradeShopSide)
            {
                cell.DoubleClicked += _ =>
                {
                    if (TryGetRemoveFromTrade(cell, [cell.StackInstanceId], isTradeShopSide, out var move) && move.CanMoveWhole)
                    {
                        move.Move(TransferAmount.Whole);
                    }
                };

                cell.OnRightClicked = position =>
                {
                    _itemSelection.ContextClick(entityId, cell.StackInstanceId);
                    if (TryGetRemoveFromTrade(cell, StacksToActOn(cell), isTradeShopSide, out var move))
                    {
                        contextMenuController.Open(new Vector2(position.X, position.Y), [OptionFor(move)], cell);
                    }
                };
            }
            else
            {
                cell.OnRightClicked = position =>
                {
                    _itemSelection.ContextClick(entityId, cell.StackInstanceId);
                    var options = BuildItemContextMenu(cell);
                    if (options.Count > 0)
                    {
                        contextMenuController.Open(new Vector2(position.X, position.Y), options, cell);
                    }
                };
            }

            _hostWindow.AddChild(cell);
            _cells.Add(cell);
            if (entityId == world.PlayerEntityId)
            {
                _cellItems.Add(entry.Definition);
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
        _shopDealInputs = null;
        UpdateShopDeals();
    }

    private int ComputeColumnCount()
    {
        var cellSize = ActiveCellSize;
        return System.Math.Max(1, (int)((_hostWindow.ContentSize.X + CellGap) / (cellSize.X + CellGap)));
    }

    /// <summary>
    /// 0 outside shop mode or when the open shop's own ShopComponent can't be resolved.
    /// isThisGridTheShop is the direction rule: this grid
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

    /// <summary>Ties break by item, then by stack, so stacks of one item sit together in a fixed order.</summary>
    private void SortCellEntries()
    {
        switch (_sortOrder)
        {
            case InventorySortOrder.NameDescending:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(string.CompareOrdinal(b.Definition.Name, a.Definition.Name), a, b));
                break;
            case InventorySortOrder.QuantityDescending:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(b.Quantity.CompareTo(a.Quantity), a, b));
                break;
            case InventorySortOrder.QuantityAscending:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(a.Quantity.CompareTo(b.Quantity), a, b));
                break;
            case InventorySortOrder.RecentlyAcquiredDescending:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(b.AcquiredSequence.CompareTo(a.AcquiredSequence), a, b));
                break;
            default:
                _reusableCellEntries.Sort(static (a, b) => CompareWithTieBreak(string.CompareOrdinal(a.Definition.Name, b.Definition.Name), a, b));
                break;
        }
    }

    private static int CompareWithTieBreak(int primaryComparison, in CellEntry a, in CellEntry b)
    {
        if (primaryComparison != 0)
        {
            return primaryComparison;
        }

        var itemComparison = a.Definition.Id.CompareTo(b.Definition.Id);
        return itemComparison != 0 ? itemComparison : a.StackInstanceId.CompareTo(b.StackInstanceId);
    }
}
