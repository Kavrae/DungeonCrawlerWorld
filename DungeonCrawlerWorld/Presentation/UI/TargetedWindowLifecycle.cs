using Engine.Settings;
using Microsoft.Xna.Framework;
using Presentation.UI.Inventory;
using UIEngine.UI;

namespace Presentation.UI;

/// <summary>
/// Generic "one target-entity-keyed window a controller can open/toggle/replace, where the player left it or else cascaded beside
/// the player's own Inventory window" lifecycle -- shared shape behind ShopWindow
/// (ShopWindowController) and SecondaryInventoryWindow (SecondaryInventoryWindowController),
/// which otherwise differ only in their own ElementOptions/Configure (createAndConfigure) and
/// whatever extra state they key off the open target (mark-looted vs MapViewState.OpenShopEntityId).
/// Mirrors WindowLifecycle's own split: the target-keyed toggle/replace/cascade-position/context-menu
/// wiring lives here once, an onOpened per call and a fixed onClosed (ctor-supplied, same shape as
/// WindowLifecycle's own) cover what's still genuinely per-controller. The open window is a member of itemWindows.
/// </summary>
/// <param name="placement">The one place saved for the window, whatever its target.</param>
public sealed class TargetedWindowLifecycle<TWindow>(
    InventoryWindowController inventoryWindowController,
    UiLayerStack layers,
    ContextMenuController contextMenuController,
    ElementGroup itemWindows,
    PlacedWindows placedWindows,
    UserSetting<WindowPlacement> placement,
    Action onClosed)
    where TWindow : Window
{
    private TWindow? _window;
    private int _currentTargetEntityId = -1;

    public TWindow? Window => _window;

    /// <summary>The currently-open window's own target entity id, if any -- null once nothing is open.</summary>
    public int? OpenTargetEntityId => _window is null ? null : _currentTargetEntityId;

    public void CloseIfOpen() => _window?.Close();

    /// <summary>
    /// Toggles closed if targetEntityId is already the open target; otherwise opens the player's
    /// own inventory window (idempotent) alongside a fresh window for targetEntityId -- replacing
    /// whichever target was previously open, if any. A no-op beyond that replace if the player's
    /// own Inventory window can't open (e.g. a disabled inventory) -- createAndConfigure is never
    /// called in that case, and onOpened never fires. The window opens where the player left it, otherwise to the right of the
    /// inventory window, wherever that is; it is placed once it has fitted itself to what it shows.
    /// </summary>
    public void OpenOrToggle(int targetEntityId, Vector2 screenSize, Func<TWindow> createAndConfigure, Action? onOpened = null)
    {
        if (_window is not null && _currentTargetEntityId == targetEntityId)
        {
            _window.Close();
            return;
        }

        _window?.Close();

        inventoryWindowController.OpenInventoryWindow();
        if (inventoryWindowController.PlayerInventoryWindow is not { } playerWindow)
        {
            return;
        }

        var window = createAndConfigure();
        window.Closed += HandleClosed;
        DynamicHudContextMenus.WireWindowMenu(window, contextMenuController, layers, placedWindows);
        window.Initialize();
        Vector2 DefaultPositionOf(Vector2 size) => WindowCascadePlacement.ComputePosition(playerWindow.Rectangle, size, 0, screenSize);
        window.SetRelativePosition(placedWindows.PositionFor(placement, window.CurrentSize, DefaultPositionOf));
        placedWindows.FollowPosition(window, placement, DefaultPositionOf);
        layers.Add(UiLayer.DynamicHud, window);
        layers.OpenMenuWindow(window);
        itemWindows.Join(window);

        _window = window;
        _currentTargetEntityId = targetEntityId;
        onOpened?.Invoke();
    }

    private void HandleClosed(Element closedWindow)
    {
        layers.Remove(UiLayer.DynamicHud, closedWindow);
        layers.CloseMenuWindow(closedWindow);
        itemWindows.Leave(closedWindow);
        _window = null;
        _currentTargetEntityId = -1;
        onClosed();
    }
}
