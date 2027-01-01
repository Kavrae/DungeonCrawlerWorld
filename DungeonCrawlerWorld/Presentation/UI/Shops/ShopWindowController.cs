using Microsoft.Xna.Framework;
using Presentation.Settings;
using Presentation.UI.Inventory;
using UIEngine.UI;

namespace Presentation.UI.Shops;

/// <summary>
/// Opens a ShopWindow next to the player's own InventoryManagementWindow -- shares
/// SecondaryInventoryWindowController's own toggle/cascade-placement shape via TargetedWindowLifecycle
/// (see that class's own doc comment): a shop never marks LootedComponent (it isn't lootable, it's
/// tradeable) and its own open/close instead drives MapViewState.OpenShopEntityId, the shared flag
/// that switches both grids into their price-showing layout. One target
/// at a time, same toggle-to-close convention as looting.
/// </summary>
public sealed class ShopWindowController(
    ElementPoolService elementPoolService,
    MapViewState mapViewState,
    InventoryWindowController inventoryWindowController,
    ContextMenuController contextMenuController,
    MapWindow mapWindow,
    ElementGroup itemWindows,
    PlacedWindows placedWindows)
{
    private TargetedWindowLifecycle<ShopWindow> _slot = null!;

    /// <summary>The currently-open shop window's own target entity id, if any -- lets InventoryWindowController.GetSecondaryTargetEntityId answer "is a secondary window open, and for whom" for the player's own inventory grid's Give/Take menu, the same role SecondaryInventoryWindowController.OpenTargetEntityId already plays for corpses/containers.</summary>
    public int? OpenTargetEntityId => _slot.OpenTargetEntityId;

    /// <summary>The open shop window, if any.</summary>
    public ShopWindow? Window => _slot.Window;

    /// <summary>Settable late-bound callback fired with the target entity id right after a shop genuinely finishes opening a *new* window -- not on the toggle-closed or disabled-inventory early-return paths in OpenShop below. Wired by ItemWindowCoordinator to TradeWindowController.Open so the trade window opens exactly when, and only when, a real shop window did.</summary>
    public Action<int>? OnOpened { get; set; }

    /// <summary>Settable late-bound callback fired at the end of TargetedWindowLifecycle's own HandleClosed, after every other cleanup -- wired by ItemWindowCoordinator to TradeWindowController's own close-and-unwind, so an open trade never survives its shop window closing (X, Escape, or opening a different shop).</summary>
    public Action? OnClosed { get; set; }

    /// <summary>Closes the currently-open shop window, if any -- a no-op otherwise. See SecondaryInventoryWindowController.CloseIfOpen's own doc comment for why ItemWindowCoordinator needs this (mutual exclusion with a corpse/container window).</summary>
    public void CloseIfOpen() => _slot.CloseIfOpen();

    /// <summary>Puts the open shop window, if any, where the player left it, otherwise at defaultPosition: its place beside the trade window, which TradeWindowController knows only once that window has its size.</summary>
    public void PlaceInTrade(Vector2 defaultPosition)
    {
        if (_slot.Window is { } window)
        {
            window.SetRelativePosition(placedWindows.PositionFor(UiLayoutSettings.ShopPlacement, window.CurrentSize, _ => defaultPosition));
            placedWindows.FollowPosition(window, UiLayoutSettings.ShopPlacement, _ => defaultPosition);
        }
    }

    public void Initialize(UiLayerStack layers)
    {
        _slot = new TargetedWindowLifecycle<ShopWindow>(inventoryWindowController, layers, contextMenuController, itemWindows, placedWindows, UiLayoutSettings.ShopPlacement, () =>
        {
            mapViewState.OpenShopEntityId = null;
            OnClosed?.Invoke();
        });
    }

    /// <summary>
    /// Invoked from a shop's right-click context menu "Trade" option (MapWindow.TryOpenContainer, through ItemWindowCoordinator.OpenContainer).
    /// Toggles closed if targetEntityId is already the open target; otherwise opens the player's
    /// own inventory window (idempotent) alongside a fresh ShopWindow for targetEntityId --
    /// replacing whichever shop was previously open, if any.
    /// </summary>
    public void OpenShop(int targetEntityId) => _slot.OpenOrToggle(targetEntityId, mapWindow.CurrentSize, () => CreateShopWindow(targetEntityId), () =>
    {
        mapViewState.OpenShopEntityId = targetEntityId;
        OnOpened?.Invoke(targetEntityId);
    });

    private ShopWindow CreateShopWindow(int targetEntityId)
    {
        var window = elementPoolService.CreateElement<ShopWindow>(null, ContainerInventoryWindow.CreateOptions());
        window.Configure(targetEntityId);
        return window;
    }
}
