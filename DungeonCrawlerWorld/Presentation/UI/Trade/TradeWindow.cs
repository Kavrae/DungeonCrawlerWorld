using Engine.Tags;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using UIEngine;
using UIEngine.Fonts;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Trade;

/// <summary>
/// The middle window of the three-window shop layout -- two columns
/// (player-offered items on the left, shop-offered items on the right), each a fixed 20-slot,
/// non-scrolling item grid over its own reserved trade-offer entity plus a currency footer, under
/// a header showing that column's own running Value. A shared 3-button footer (Balance Offer,
/// Cancel, Complete) sits beneath both columns.
///
/// Drag-eligibility (Add to trade/Remove from trade/direct sell/direct buy, both items and
/// currency) and live header Values (the trade as a shop deal, BuildDeal) are landed. Still to land, per TODO.md's "Trade
/// window" entry: Balance Offer/Complete's own logic (both buttons stay inert placeholders below)
/// and the whole-window drop-zone widening (drops still require landing exactly on a grid cell or
/// the currency row, not just anywhere in the column). Every position/size below is explicit, not
/// ambient-propagated -- same convention ShopWindow/SecondaryInventoryWindow already established
/// for this window family.
/// </summary>
public sealed class TradeWindow(
    ElementServices services,
    InventoryServices inventoryServices,
    World world,
    ContextMenuController contextMenuController,
    MapViewState mapViewState)
    : Window(services), IContentDropTarget
{
    private readonly ItemCatalog _itemCatalog = inventoryServices.ItemCatalog;
    private readonly InventoryView _inventoryView = inventoryServices.InventoryView;
    private readonly ShopView _shopView = inventoryServices.ShopView;
    private readonly CurrencyView _currencyView = inventoryServices.CurrencyView;
    private readonly InventoryCommands _inventoryCommands = inventoryServices.InventoryCommands;
    private readonly ShopCommands _shopCommands = inventoryServices.ShopCommands;
    private readonly CurrencyCommands _currencyCommands = inventoryServices.CurrencyCommands;

    /// <summary>2x10 -- the confirmed 20-stacks-per-side cap, arranged so every slot is visible with no scrolling required (see InventoryCapacity.MaxNonPlayerStackCount, which already enforces this same 20 for free).</summary>
    private const int GridColumns = 2;

    private const int GridRows = 10;

    private static readonly Vector2 GridSize = new(
        GridColumns * (InventoryGridContent.CellSize.X + InventoryGridContent.CellGap) - InventoryGridContent.CellGap,
        GridRows * (InventoryGridContent.CellSize.Y + InventoryGridContent.CellGap) - InventoryGridContent.CellGap);

    private const float HeaderHeight = 32f;
    private const float HeaderLabelLineHeight = 16f;
    // +2px (confirmed live) for clearer separation between the player/shop columns, especially now
    // that the trade grid's own background is transparent -- there's no longer a panel-color edge
    // of its own to mark where one column's content ends and the gap begins. Shared by the header
    // labels/grid/currency footer alike (all three position off this same constant), not a
    // grid-only value, so everything in a column still lines up with everything else in it.
    private const float ColumnGap = 10f;
    private const float SectionGap = 4f;
    private const float ButtonHeight = 24f;

    private static readonly Vector2 ColumnSize = new(GridSize.X, GridSize.Y);

    /// <summary>Content width: two columns side by side plus the gap between them.</summary>
    private static readonly float ContentWidth = ColumnSize.X * 2 + ColumnGap;

    /// <summary>Content height: header + grid + currency footer for a column, then the Balance Offer row, then the Cancel/Complete row.</summary>
    private static readonly float ContentHeight = HeaderHeight + GridSize.Y + CurrencyRowContent.StackedHeight + SectionGap * 2 + ButtonHeight * 2;

    private int _playerSideEntityId;
    private int _shopSideEntityId;
    private InventoryDropTarget? _playerSideDropTarget;
    private InventoryDropTarget? _shopSideDropTarget;
    private Action<int, uint> _onItemSelected = static (_, _) => { };

    /// <summary>
    /// The *real* shop entity, captured once at Configure time -- not re-read from
    /// MapViewState.OpenShopEntityId later, since ShopWindowController.HandleClosed already clears
    /// that back to null *before* invoking TradeWindowController.CloseForShopClosed (see its own
    /// doc comment: "fired at the end of HandleClosed, after every other cleanup"), which is what
    /// eventually calls this window's own ReturnEverythingToOwners. Re-reading OpenShopEntityId at
    /// that point would already find it cleared, silently no-opping the unwind and permanently
    /// stranding whatever was staged in either trade-offer entity. A trade window's whole lifetime
    /// is scoped to exactly one shop session, so this captured id is stable for as long as this
    /// instance exists.
    /// </summary>
    private int _shopEntityId;

    private readonly List<InventoryItemStackComponent> _columnStacksScratch = [];
    private readonly List<ShopDealStack> _playerOfferStacks = [];
    private readonly List<ShopDealStack> _shopOfferStacks = [];


    /// <summary>Recomputed every Update from the deal's valuation (BuildDeal) -- "0G" only until the first Update ever runs, or while no shop is open. Public for testability, same reasoning as ShopItemStackCell.TotalPrice/StockStatus.</summary>
    public string PlayerValueText => _playerValueText;

    public string ShopValueText => _shopValueText;

    private string _playerValueText = "0G";

    private string _shopValueText = "0G";

    /// <summary>The two value lines, rebuilt only when a value changes rather than every frame the window is open.</summary>
    private readonly KeyedCache<int, string> _playerValueTextCache = new();
    private readonly KeyedCache<int, string> _shopValueTextCache = new();
    private Button _balanceOfferButton = null!;
    private Button _cancelButton = null!;
    private Button _completeButton = null!;

    /// <summary>
    /// Settable late-bound callback fired when the player clicks Cancel -- distinct from Closed
    /// (which fires for this too, since Cancel still ends by calling Close(), but also fires for
    /// the X button/Escape) so TradeWindowController can tell "the player explicitly abandoned
    /// this trade" apart from every other way this window closes, and run ReturnEverythingToOwners
    /// accordingly (every reason runs it except Complete, which already ran its own swap instead --
    /// see CloseReason's own doc comment). All three windows of the session close together
    /// regardless of which of the four ways this window closed.
    /// </summary>
    public Action? OnCancelClicked { get; set; }

    /// <summary>Settable late-bound callback fired after CompleteTrade has already swapped everything -- TradeWindowController uses this (not a direct Close() call here) so it can mark the resulting close as CloseReason.Complete, the one close path that must NOT also run ReturnEverythingToOwners (the swap already happened).</summary>
    public Action? OnCompleteClicked { get; set; }

    /// <summary>
    /// Must be called after CreateElement but before Initialize -- same contract ShopWindow.Configure
    /// follows. onItemSelected mirrors ShopWindow.Configure's own callback (see
    /// ShopWindowController.OnItemSelected's own doc comment) -- routed by TradeWindowController into
    /// the item-click dispatch every other inventory grid uses (ItemWindowCoordinator's), so a real
    /// item cell in either trade column selects like any other grid's cell.
    /// </summary>
    public void Configure(int playerSideEntityId, int shopSideEntityId, int shopEntityId, Action<int, uint> onItemSelected)
    {
        _playerSideEntityId = playerSideEntityId;
        _shopSideEntityId = shopSideEntityId;
        _playerSideDropTarget = new InventoryDropTarget(playerSideEntityId);
        _shopSideDropTarget = new InventoryDropTarget(shopSideEntityId);
        _shopEntityId = shopEntityId;
        _onItemSelected = onItemSelected;
    }

    /// <summary>
    /// Unlike ShopWindow/InventoryManagementWindow (exactly one entity
    /// per whole window), this window hosts two, so a whole-window drop (one that missed both
    /// columns' own specific grid/currency child, e.g. landing on the header or a section gap)
    /// picks between them by which half of this window's own width dropPosition falls in: left of
    /// the midpoint is the player-side column, right of it the shop-side column -- matching the two
    /// columns' own fixed left/right layout (BuildColumn's own x=0 / x=ColumnSize.X+ColumnGap
    /// split) exactly. Item and currency resolve identically, since each column's own currency
    /// footer represents the same trade-offer entity as its own item grid.
    /// </summary>
    public object? DropTargetFor(object payload, Point position) => IsInPlayerHalf(position) ? _playerSideDropTarget : _shopSideDropTarget;

    private bool IsInPlayerHalf(Point dropPosition) => dropPosition.X < ContentAbsolutePosition.X + ContentSize.X / 2f;

    /// <summary>
    /// See ShopWindow.OnChildrenInitialized's own doc comment for why children are built here, not
    /// in Configure. Unlike ShopWindow/SecondaryInventoryWindow -- both created with their own
    /// final Layout.Size already known and passed at CreateElement time -- this window's own final
    /// size isn't known until here, so it's built with no Layout.Size at all (see
    /// TradeWindowController.Open) and sized here, before it is first drawn.
    /// </summary>
    protected override void OnChildrenInitialized()
    {
        var outerInsets = CurrentSize - ContentSize;
        var finalSize = new Vector2(ContentWidth, ContentHeight) + outerInsets;
        SetMinimumSize(finalSize);
        SetSize(finalSize);

        base.OnChildrenInitialized();

        BuildColumn(0, _playerSideEntityId, isShopSide: false);
        BuildColumn(ColumnSize.X + ColumnGap, _shopSideEntityId, isShopSide: true);

        BuildFooterButtons();
    }

    /// <summary>
    /// Recomputes both header Values (and the two footer buttons' own Enabled state) every frame --
    /// the same "poll every Update, don't wire change events" convention every other per-frame UI
    /// read in this codebase already follows (cheap, at most 20 stacks per column). Must run after
    /// base.Update (which drives each column's own InventoryGridContent/CurrencyRowContent) so a
    /// drag resolved earlier this same frame is already reflected, though in practice a one-frame
    /// lag either way would be imperceptible.
    /// </summary>
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        var valuation = _shopCommands.EvaluateDeal(BuildDeal());
        _playerValueText = _playerValueTextCache.Get(valuation.PlayerOfferValue, static value => $"{value}G");
        _shopValueText = _shopValueTextCache.Get(valuation.ShopOfferValue, static value => $"{value}G");

        var isEmpty = IsColumnEmpty(_playerSideEntityId) && IsColumnEmpty(_shopSideEntityId);
        _balanceOfferButton.Enabled = !isEmpty;
        _completeButton.Enabled = !isEmpty && valuation.Refusal == ShopDealRefusal.None;
    }

    /// <summary>No item stacks and no Gold/Credits of any kind currently sitting in tradeEntityId's own column -- both Complete and Balance Offer stay disabled while both columns read this.</summary>
    private bool IsColumnEmpty(int tradeEntityId)
    {
        if (_inventoryView.CountStacks(tradeEntityId) > 0)
        {
            return false;
        }

        return !_currencyView.TryGetCurrency(tradeEntityId, out var currency) || (currency.Gold == 0 && currency.Credits == 0);
    }

    /// <summary>The trade as a shop deal: each column's stacks and Gold, offered by its trade-offer entity -- what the header values show, Complete is enabled by, and Complete completes (ShopCommands).</summary>
    /// <remarks>Fills the window's own lists, so the deal is read at once and never kept.</remarks>
    private ShopDeal BuildDeal() => new(
        world.PlayerEntityId,
        _shopEntityId,
        OfferOf(_playerSideEntityId, _playerOfferStacks),
        OfferOf(_shopSideEntityId, _shopOfferStacks));

    private ShopDealSide OfferOf(int tradeEntityId, List<ShopDealStack> offeredStacks)
    {
        _inventoryView.CopyStacks(tradeEntityId, _columnStacksScratch);
        offeredStacks.Clear();
        foreach (var stack in _columnStacksScratch)
        {
            offeredStacks.Add(new ShopDealStack(stack.StackInstanceId, TransferAmount.Whole));
        }

        return new ShopDealSide(tradeEntityId, offeredStacks, _currencyView.TryGetCurrency(tradeEntityId, out var currency) ? currency.Gold : 0);
    }

    /// <summary>Moves every item stack sourceEntityId holds to destinationEntityId, joining equal stacks there -- ReturnEverythingToOwners' unwind.</summary>
    /// <remarks>Copies the stack list first, since each transfer removes from the chain being walked.</remarks>
    private void TransferAllStacksTo(int sourceEntityId, int destinationEntityId)
    {
        var stacks = new List<InventoryItemStackComponent>();
        _inventoryView.CopyStacks(sourceEntityId, stacks);
        foreach (var stack in stacks)
        {
            _inventoryCommands.MoveTradeOfferUnits(sourceEntityId, destinationEntityId, stack.StackInstanceId, TransferAmount.Whole);
        }
    }

    /// <summary>
    /// Cancel, closing the shop window, and closing the player inventory window all run this same
    /// unwind (see TradeWindowController.HandleWindowClosed) -- return everything to where it
    /// started, the mirror image of CompleteTrade's swap. Public so the controller (which owns the
    /// actual Close() sequencing and CloseReason bookkeeping) can call it at the right moment,
    /// before this window is actually returned to the pool.
    /// </summary>
    public void ReturnEverythingToOwners()
    {
        TransferAllStacksTo(_playerSideEntityId, world.PlayerEntityId);
        TransferAllStacksTo(_shopSideEntityId, _shopEntityId);
        ReturnCurrencyToOwners();
    }

    private void ReturnCurrencyToOwners()
    {
        _currencyCommands.TryTransferAll(_playerSideEntityId, world.PlayerEntityId);
        _currencyCommands.TryTransferAll(_shopSideEntityId, _shopEntityId);
    }

    /// <summary>Completes the trade as one shop deal (ShopCommands.TryCompleteDeal): both columns' stacks and Gold change hands, refused by the same rule a direct buy or sale is.</summary>
    /// <remarks>Real stacks move into and out of the shop, so its stock bands for the next trade read the change from live state. A deal is in Gold alone, so staged Credits go back to their owners.</remarks>
    /// <returns>Whether it completed; when refused, nothing moved and everything stays staged.</returns>
    private bool CompleteTrade()
    {
        if (_shopCommands.TryCompleteDeal(BuildDeal()) != ShopDealRefusal.None)
        {
            return false;
        }

        ReturnCurrencyToOwners();
        return true;
    }

    /// <summary>
    /// Rebuilds both columns' Gold from a clean slate every click, rather than only topping up the
    /// short side on top of whatever Gold already happens to be sitting there: first removes *all*
    /// Gold from both trade columns, returning each amount to its own real owner (a no-op if a column already has none), so both
    /// columns' Values now reflect only their item contents. Then tops up whichever side that
    /// leaves short using *that side's own real, outside-the-trade currency*. If the payer can't
    /// fully cover the deficit, it adds as much as it has and stops -- values stay unequal, Complete
    /// stays disabled.
    ///
    /// Confirmed live as the correction over an earlier version that only netted out
    /// min(playerColumnGold, shopColumnGold) before topping up: that left whichever side had more
    /// Gold to begin with still holding the leftover difference, rather than starting the
    /// rebalance from a fully Gold-free baseline on both sides.
    /// </summary>
    private void BalanceOffer()
    {
        _currencyCommands.MoveCurrency(_playerSideEntityId, world.PlayerEntityId, CurrencyType.Gold, TransferAmount.Whole);
        _currencyCommands.MoveCurrency(_shopSideEntityId, _shopEntityId, CurrencyType.Gold, TransferAmount.Whole);

        var valuation = _shopCommands.EvaluateDeal(BuildDeal());
        var playerValue = valuation.PlayerOfferValue;
        var shopValue = valuation.ShopOfferValue;

        if (shopValue > playerValue)
        {
            var deficit = shopValue - playerValue;
            _currencyView.TryGetCurrency(world.PlayerEntityId, out var realPlayerCurrency);
            var moveAmount = System.Math.Min(deficit, realPlayerCurrency.Gold);
            if (moveAmount > 0)
            {
                _currencyCommands.TryTransfer(world.PlayerEntityId, _playerSideEntityId, CurrencyType.Gold, moveAmount);
            }
        }
        else if (playerValue > shopValue)
        {
            var deficit = playerValue - shopValue;
            _currencyView.TryGetCurrency(_shopEntityId, out var realShopCurrency);
            var moveAmount = System.Math.Min(deficit, realShopCurrency.Gold);
            if (moveAmount > 0)
            {
                _currencyCommands.TryTransfer(_shopEntityId, _shopSideEntityId, CurrencyType.Gold, moveAmount);
            }
        }
    }

    /// <summary>
    /// The two header labels ("Player Value"/"Shop Value" plus each one's own value line) are
    /// drawn directly here, not as child TextWindow elements -- TextWindow.DrawContent always
    /// flushes left against LinePadding, with no centered-text mode, and these need to read
    /// centered over their own column, which LabelRenderer.DrawTextCentered does.
    /// </summary>
    public override void DrawContent(GameTime gameTime)
    {
        base.DrawContent(gameTime);

        var spriteBatch = Render.Batch;
        var labelFontMeasurer = FontService.GetTextMeasurer(FontService.GetFont(FontChrome.DefaultFontSize));

        DrawHeaderColumn(spriteBatch, labelFontMeasurer, 0, "Player Value", _playerValueText);
        DrawHeaderColumn(spriteBatch, labelFontMeasurer, ColumnSize.X + ColumnGap, "Shop Value", _shopValueText);
    }

    private void DrawHeaderColumn(SpriteEffectBatch spriteBatch, FontStashTextMeasurer fontMeasurer, float x, string label, string valueText)
    {
        var columnTopLeft = new Vector2(x, 0);
        var labelFootprint = new Vector2(ColumnSize.X, HeaderLabelLineHeight);
        var valueFootprint = new Vector2(ColumnSize.X, HeaderHeight - HeaderLabelLineHeight);

        LabelRenderer.DrawTextCentered(spriteBatch, fontMeasurer, label, columnTopLeft, labelFootprint, Color.White);
        LabelRenderer.DrawTextCentered(spriteBatch, fontMeasurer, valueText, columnTopLeft + new Vector2(0, HeaderLabelLineHeight), valueFootprint, Color.White);
    }

    private void BuildColumn(float x, int entityId, bool isShopSide)
    {
        var gridWindow = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, HeaderHeight), Size = GridSize, DisplayMode = ElementDisplayMode.Fixed },
            // No CanUserScrollVertical -- the 20-stack cap (InventoryCapacity.MaxNonPlayerStackCount)
            // and this grid's own 2x10 size are chosen to match exactly, so scrolling never applies.
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            // Transparent, not the usual PanelContentColor -- confirmed live look for the trade
            // grid specifically (CurrencyRowContent's own footer just below keeps PanelContentColor).
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });

        // See ShopWindow.BuildGrid's own doc comment -- same flush-content fix for the same
        // clipped-bottom-row bug.
        gridWindow.ContentPadding = Vector2.Zero;

        // getSecondaryTargetEntityId/onActivateRequested stay no-ops -- trade-offer entities can
        // never be a "secondary target" (see InventoryGridContent.GetSecondaryTargetEntityId's own
        // callers) and can never satisfy CanActivate's cellEntityId == world.PlayerEntityId check.
        // onItemSelected is the real, wired item-click dispatch (see Configure's own doc comment).
        // A trade cell's OnRightClicked is hardcoded below to RemoveFromTrade, never
        // BuildItemContextMenu's "Compare" option; Compare on a trade-column item goes through its
        // hovered Item Details' Compare button instead. tradeGridIsShopSide: isShopSide
        // picks TradeItemStackCell and the correct buy/sell pricing direction for this column -- see
        // InventoryGridContent's own doc comment on that parameter.
        gridWindow.SetContent(new InventoryGridContent(world, inventoryServices, ElementPoolService, contextMenuController, entityId, filterTag: GameplayTag.None, static () => null, mapViewState, _onItemSelected, static (_, _) => { }, static _ => { }, isShopSide));
        AddChild(gridWindow);

        var footerWindow = ElementPoolService.CreateElement<Window>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = new Vector2(x, HeaderHeight + GridSize.Y), Size = new Vector2(ColumnSize.X, CurrencyRowContent.StackedHeight), DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelContentColor },
        });
        footerWindow.ContentPadding = Vector2.Zero;
        // showLabels: false -- "10 [sprite]", not "Gold : 10 [sprite]"; this column is too narrow
        // to spare the label (per the ask). textColor: white -- confirmed live look, matching the
        // trade grid's own transparent background just above. Always stacked: half this column
        // can't hold a two-digit amount and its icon, and a fixed height keeps the buttons below
        // from moving under the cursor as Balance Offer changes the amounts.
        footerWindow.SetContent(new CurrencyRowContent(entityId, inventoryServices, world, contextMenuController, ElementPoolService, static () => null, mapViewState, showLabels: false, alwaysStacksAmounts: true));
        AddChild(footerWindow);
    }

    private void BuildFooterButtons()
    {
        var buttonsTop = HeaderHeight + GridSize.Y + CurrencyRowContent.StackedHeight + SectionGap;

        _balanceOfferButton = CreateButton("Balance Offer", new Vector2(0, buttonsTop), new Vector2(ContentWidth, ButtonHeight));

        var secondRowTop = buttonsTop + ButtonHeight + SectionGap;
        var halfWidth = (ContentWidth - ColumnGap) / 2f;
        _cancelButton = CreateButton("Cancel", new Vector2(0, secondRowTop), new Vector2(halfWidth, ButtonHeight));
        _completeButton = CreateButton("Complete", new Vector2(halfWidth + ColumnGap, secondRowTop), new Vector2(halfWidth, ButtonHeight));

        // Both default disabled on the empty trade this window always opens with -- Update's own
        // per-frame recompute takes over the moment anything's added to either column.
        _balanceOfferButton.Enabled = false;
        _completeButton.Enabled = false;

        _balanceOfferButton.Clicked += _ => BalanceOffer();

        // Routed through OnCancelClicked, not a direct Close() call -- TradeWindowController needs
        // to tell Cancel apart from every other way this window can close so it can decide whether
        // to run ReturnEverythingToOwners (see OnCancelClicked's own doc comment) -- all four close
        // paths cascade to the shop/inventory windows alike now, so this is no longer about that.
        _cancelButton.Clicked += _ => OnCancelClicked?.Invoke();

        // CompleteTrade runs the swap here (this class owns the trade's entity ids), then
        // OnCompleteClicked lets TradeWindowController do the same "mark the reason, then Close()"
        // sequencing Cancel already uses -- see OnCompleteClicked's own doc comment for why the
        // reason matters (ReturnEverythingToOwners must NOT also run for this close).
        _completeButton.Clicked += _ =>
        {
            if (CompleteTrade())
            {
                OnCompleteClicked?.Invoke();
            }
        };
    }

    private Button CreateButton(string text, Vector2 position, Vector2 size)
    {
        var button = ElementPoolService.CreateElement<Button>(this, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = false },
            Layout = new ElementLayoutOptions { RelativePosition = position, Size = size, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = true },
            Content = new ElementContentOptions { ContentColor = WindowPalette.ControlBackground },
            Text = new TextOptions { TextColor = WindowPalette.ControlLabelTextColor },
        });
        button.SetText(text);
        AddChild(button);
        return button;
    }
}
