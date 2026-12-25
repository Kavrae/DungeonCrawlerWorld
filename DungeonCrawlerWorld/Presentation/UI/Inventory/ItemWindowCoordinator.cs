using Game.Floors;
using Game.Modules.Containers;
using Game.Modules.Death;
using Game.Modules.Inventory;
using Game.Modules.Lootboxes;
using Game.Views;
using Game.World;
using Presentation.UI.Details;
using Presentation.UI.Lootboxes;
using Presentation.UI.Looting;
using Presentation.UI.Shops;
using Presentation.UI.Trade;
using UIEngine.UI;

namespace Presentation.UI.Inventory;

/// <summary>Builds the item windows -- inventory, loot, shop, trade, Item Details, comparison, loot box results -- and holds the rules between them.</summary>
/// <remarks>
/// The rules:
/// - A loot window and a shop window are never open together: both cascade off the player's inventory window, so two
///   at once would overlap. Opening either closes the other first.
/// - The trade window opens and closes with the shop.
/// - Hovering an item opens it in Item Details at the cursor (ItemHoverDetails); clicking one selects it until the
///   player's Inventory window closes. Compare closes Item Details and opens the Comparison window on the item, and until
///   it ends a hover previews the hovered item there instead and a click chooses it (ItemComparisonController).
/// - Activate arms the item's action; opening loot boxes shows their results, where a reward opens in Item Details
///   on the stack it landed in while that still exists, otherwise read-only from its definition.
/// - A destroyed entity's id is reused straight away, so every window open for it closes (see ReleaseEntity).
/// - Every item window joins one ElementGroup while open; a press on any of them leaves Item Details open.
/// - Dragging an item closes Item Details and ends compare mode as the drag starts, and no
///   hover opens Item Details until it ends (ItemDragDetailsDismissal).
/// </remarks>
public sealed class ItemWindowCoordinator
{
    private readonly MapViewState _mapViewState;
    private readonly SecondaryInventoryWindowController _secondaryInventory;
    private readonly ShopWindowController _shop;

    public ItemWindowCoordinator(
        ElementPoolService elementPoolService,
        ShellServices shellServices,
        World world,
        MapWindow mapWindow,
        ActionTargetingController actionTargetingController,
        InventoryView inventoryView,
        ItemCatalog itemCatalog,
        LootboxCatalog lootboxCatalog,
        LootCommands lootCommands,
        LootboxCommands lootboxCommands,
        ReservedEntityIds reservedEntityIds,
        ComparisonWindowController comparisonWindow,
        DetailsContentFactory contents)
    {
        ItemDetailsMode = shellServices.DetailsMode;
        var layers = shellServices.Layers;
        var contextMenuController = shellServices.ContextMenuController;
        var tooltipController = shellServices.TooltipController;
        _mapViewState = shellServices.MapViewState;
        var itemWindows = new ElementGroup();

        Inventory = new InventoryWindowController(elementPoolService, world, inventoryView, mapWindow, contextMenuController, itemWindows);
        Inventory.Initialize(layers);

        _secondaryInventory = new SecondaryInventoryWindowController(elementPoolService, lootCommands, Inventory, contextMenuController, mapWindow, itemWindows);
        _secondaryInventory.Initialize(layers);

        _shop = new ShopWindowController(elementPoolService, _mapViewState, Inventory, contextMenuController, mapWindow, itemWindows);
        _shop.Initialize(layers);

        var trade = new TradeWindowController(elementPoolService, Inventory, _shop, mapWindow, reservedEntityIds.TradeOfferPlayerEntityId, reservedEntityIds.TradeOfferShopEntityId, itemWindows);
        trade.Initialize(layers);
        _shop.OnOpened = trade.Open;
        _shop.OnClosed = trade.CloseForShopClosed;

        mapWindow.OnOpenContainerRequested = OpenContainer;
        mapWindow.OnTakeAllRequested = entityId => lootCommands.TakeAll(entityId, world.PlayerEntityId);
        mapWindow.CanTakeAllFrom = entityId => lootCommands.CanTakeAll(entityId, world.PlayerEntityId);

        // At most one of the two is ever open, so whichever isn't answers null.
        Inventory.GetSecondaryTargetEntityId = () => _secondaryInventory.OpenTargetEntityId ?? _shop.OpenTargetEntityId;

        ItemDetails = new ItemDetailsWindowController(elementPoolService, inventoryView, itemCatalog, Inventory, mapWindow, shellServices.PointerState, itemWindows, ItemDetailsMode);
        ItemDetails.Initialize(layers);

        ItemComparison = new ItemComparisonController(_mapViewState, ItemDetails, comparisonWindow, contents, inventoryView, itemCatalog, () => OpenGridWindows(trade), entityId => WindowHoldingItemsOf(entityId, trade));
        shellServices.ItemHoverDetails.Popup = ItemComparison;
        shellServices.AmountPrompt.Opened += _ => shellServices.ItemHoverDetails.IsAmountAsked = true;
        shellServices.AmountPrompt.Closed += () => shellServices.ItemHoverDetails.IsAmountAsked = false;
        ItemDetails.OnCompareRequested = (entityId, stackInstanceId) => ItemComparison.Arm(entityId, stackInstanceId);

        Inventory.OnItemSelected = OnItemClicked;
        _secondaryInventory.OnItemSelected = OnItemClicked;
        _shop.OnItemSelected = OnItemClicked;
        trade.OnItemSelected = OnItemClicked;
        Inventory.OnClosed = () => _mapViewState.SelectedItemStackInstanceId = null;

        Inventory.OnActivateRequested = (_, stackInstanceId) => actionTargetingController.ArmItemFromStack(stackInstanceId);

        var lootboxResults = new LootboxResultsWindowController(elementPoolService, lootboxCatalog, itemCatalog, tooltipController, contextMenuController, Inventory, mapWindow, world, itemWindows);
        lootboxResults.Initialize(layers);
        Inventory.OnOpenLootboxesRequested = entityId => lootboxResults.Show(lootboxCommands.OpenAll(entityId));
        lootboxResults.OnRewardClicked = reward =>
        {
            if (lootboxResults.Window is not { } resultsWindow)
            {
                return;
            }

            var playerEntityId = world.PlayerEntityId;
            ItemComparison.ClearComparison();
            if (inventoryView.TryGetStack(playerEntityId, reward.StackInstanceId, out _))
            {
                ItemDetails.Open(playerEntityId, reward.StackInstanceId, resultsWindow);
            }
            else if (itemCatalog.TryGet(reward.ItemDefinitionId, out var rewardDefinition))
            {
                ItemDetails.OpenDefinition(playerEntityId, rewardDefinition, resultsWindow);
            }
        };
    }

    public InventoryWindowController Inventory { get; }

    public ItemDetailsWindowController ItemDetails { get; }

    /// <summary>The mode the player chose for Item Details, shared by Item Details, Action Details and the Comparison window for the session (ShellServices.DetailsMode).</summary>
    public ItemDetailsModeSetting ItemDetailsMode { get; }

    public ItemComparisonController ItemComparison { get; }

    /// <summary>Opens entityId's items in the window of kind (OpenLoot or OpenShop) -- the map's one way in (MapWindow.TryOpenContainer).</summary>
    public void OpenContainer(int entityId, ContainerWindowKind kind)
    {
        switch (kind)
        {
            case ContainerWindowKind.Loot:
                OpenLoot(entityId);
                break;
            case ContainerWindowKind.Shop:
                OpenShop(entityId);
                break;
        }
    }

    /// <summary>Opens entityId's loot window, closing the shop window first.</summary>
    public void OpenLoot(int entityId)
    {
        _shop.CloseIfOpen();
        _secondaryInventory.OpenLoot(entityId);
    }

    /// <summary>Opens entityId's shop window, closing the loot window first.</summary>
    public void OpenShop(int entityId)
    {
        _secondaryInventory.CloseIfOpen();
        _shop.OpenShop(entityId);
    }

    /// <summary>An item drag has started: ends compare mode and closes Item Details.</summary>
    public void CloseItemDetailsForDrag()
    {
        ItemComparison.ClearComparison();
        ItemDetails.Close();
    }

    /// <summary>Lets go of entityId before its id is reused: closes whichever item window is open for it.</summary>
    public void ReleaseEntity(int entityId)
    {
        if (_mapViewState.OpenShopEntityId == entityId)
        {
            _mapViewState.OpenShopEntityId = null;
        }

        if (_secondaryInventory.OpenTargetEntityId == entityId)
        {
            _secondaryInventory.CloseIfOpen();
        }

        if (_shop.OpenTargetEntityId == entityId)
        {
            _shop.CloseIfOpen();
        }

        ItemComparison.ReleaseEntity(entityId);

        if (ItemDetails.CurrentEntityId == entityId)
        {
            ItemDetails.Close();
        }
    }

    private void OnItemClicked(int entityId, uint stackInstanceId) => _mapViewState.SelectedItemStackInstanceId = stackInstanceId;

    /// <summary>The open item grid windows, in the order they sit on screen: the player's Inventory, the loot window, then the trade window and the shop beside it.</summary>
    private List<Window> OpenGridWindows(TradeWindowController trade)
    {
        var windows = new List<Window>(3);
        if (Inventory.PlayerInventoryWindow is { } inventoryWindow)
        {
            windows.Add(inventoryWindow);
        }

        if (_secondaryInventory.Window is { } lootWindow)
        {
            windows.Add(lootWindow);
        }

        if (trade.Window is { } tradeWindow)
        {
            windows.Add(tradeWindow);
        }

        if (_shop.Window is { } shopWindow)
        {
            windows.Add(shopWindow);
        }

        return windows;
    }

    /// <summary>The open window showing entityId's items: the shop's, the loot window's, the trade window for a trade offer, else the player's Inventory window.</summary>
    private Window? WindowHoldingItemsOf(int entityId, TradeWindowController trade)
    {
        if (_shop.OpenTargetEntityId == entityId)
        {
            return _shop.Window;
        }

        if (_secondaryInventory.OpenTargetEntityId == entityId)
        {
            return _secondaryInventory.Window;
        }

        if (_mapViewState.ReservedEntityIds is { } reserved && (entityId == reserved.TradeOfferPlayerEntityId || entityId == reserved.TradeOfferShopEntityId))
        {
            return trade.Window;
        }

        return Inventory.PlayerInventoryWindow;
    }
}
