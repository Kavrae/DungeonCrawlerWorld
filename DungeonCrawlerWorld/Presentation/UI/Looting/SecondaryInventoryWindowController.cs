using Microsoft.Xna.Framework;
using Game.Modules.Death;
using Presentation.Settings;
using Presentation.UI.Inventory;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Looting;

/// <summary>
/// Opens a second inventory-grid window next to the player's own InventoryManagementWindow,
/// targeting some other entity -- corpses and containers (treasure chests, lootable while alive
/// or destroyed) today, a shop later reusing this same controller rather than growing its own
/// (see TODO.md's Corpse looting entry) -- deliberately kept separate from
/// InventoryWindowController itself, which owns only the player's own Inventory button/window.
/// One target at a time: opening
/// a different target replaces whichever window is currently open; opening the same one again
/// closes it (a toggle, matching this codebase's re-press-to-confirm/cancel convention elsewhere
/// -- e.g. the hotbar). Deliberately owns no knowledge of what's being looted beyond an entity id
/// -- SecondaryInventoryWindow itself owns any target-specific display (name/killer/died-tick).
/// The toggle/replace/cascade-position/context-menu shape itself lives in TargetedWindowLifecycle,
/// shared with ShopWindowController -- this controller supplies only the LootedComponent marking
/// and SecondaryInventoryWindow's own ElementOptions/Configure.
/// </summary>
/// <remarks>
/// The player closing this window closes the Inventory window with it, and the other way around. The Inventory window stays
/// open when something else takes this window away: another container or a shop replacing it, or the container itself going.
/// </remarks>
public sealed class SecondaryInventoryWindowController(
    ElementPoolService elementPoolService,
    LootCommands lootCommands,
    InventoryWindowController inventoryWindowController,
    ContextMenuController contextMenuController,
    MapWindow mapWindow,
    ElementGroup itemWindows,
    PlacedWindows placedWindows)
{
    private TargetedWindowLifecycle<SecondaryInventoryWindow> _slot = null!;
    private bool _keepsInventoryOpen;

    /// <summary>The currently-open secondary/corpse window's own target entity id, if any -- lets InventoryWindowController's own GetSecondaryTargetEntityId (wired by ItemWindowCoordinator) answer "is a secondary window open, and for whom" for the player's own inventory grid's Give/Take menu, without that grid needing a direct reference to this controller.</summary>
    public int? OpenTargetEntityId => _slot.OpenTargetEntityId;

    /// <summary>The open corpse or container window, if any.</summary>
    public SecondaryInventoryWindow? Window => _slot.Window;

    /// <summary>Closes whichever corpse/container window is currently open, if any, leaving the Inventory window open -- a no-op otherwise. Lets ItemWindowCoordinator enforce "a corpse/container window and a shop window are never open at once" (both cascade off the same player-inventory-window position, so two open together would overlap) without this controller needing any awareness of ShopWindowController.</summary>
    public void CloseIfOpen() => KeepingInventoryOpen(_slot.CloseIfOpen);

    public void Initialize(UiLayerStack layers)
    {
        _slot = new TargetedWindowLifecycle<SecondaryInventoryWindow>(inventoryWindowController, layers, contextMenuController, itemWindows, placedWindows, UiLayoutSettings.LootPlacement, () =>
        {
            if (!_keepsInventoryOpen)
            {
                inventoryWindowController.CloseIfOpen();
            }
        });
        inventoryWindowController.WindowClosed += CloseIfOpen;
    }

    private void KeepingInventoryOpen(Action closeWindow)
    {
        _keepsInventoryOpen = true;
        try
        {
            closeWindow();
        }
        finally
        {
            _keepsInventoryOpen = false;
        }
    }

    /// <summary>
    /// Invoked from a corpse's right-click context menu "Loot" option (see MapWindow.
    /// TryOpenCorpseContextMenuAt). Toggles closed if targetEntityId is already the open target;
    /// (the Inventory window with it); otherwise opens the player's own inventory window (idempotent) alongside a fresh
    /// SecondaryInventoryWindow for targetEntityId -- replacing whichever target was previously open,
    /// if any -- and marks it looted.
    /// </summary>
    public void OpenLoot(int targetEntityId)
    {
        if (_slot.OpenTargetEntityId != targetEntityId)
        {
            CloseIfOpen();
        }

        OpenOrToggle(targetEntityId);
    }

    private void OpenOrToggle(int targetEntityId) => _slot.OpenOrToggle(targetEntityId, mapWindow.CurrentSize, () =>
    {
        // Only marked once the player's own Inventory window is confirmed open (TargetedWindowLifecycle's
        // own guard) -- no window, no loot actually shown, so nothing should be marked looted either.
        lootCommands.MarkLooted(targetEntityId);
        return CreateSecondaryInventoryWindow(targetEntityId);
    });

    private SecondaryInventoryWindow CreateSecondaryInventoryWindow(int targetEntityId)
    {
        var window = elementPoolService.CreateElement<SecondaryInventoryWindow>(null, ContainerInventoryWindow.CreateOptions());
        window.Configure(targetEntityId);
        return window;
    }
}
