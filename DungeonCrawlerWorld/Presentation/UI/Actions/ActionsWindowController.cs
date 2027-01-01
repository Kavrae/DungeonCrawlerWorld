using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Settings;
using Presentation.UI.Chrome;
using Presentation.UI.Inventory;
using UIEngine.Geometry;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Actions;

/// <summary>Owns the player's ActionsWindow: opened and closed by the Actions menu command (BuiltInMenuCommands), from whichever hotkey slot holds it.</summary>
/// <remarks>
/// Until the player moves it, the window is the Inventory window's size and opens where it opens by default; opened while the Inventory window is open, it
/// opens to the left of it instead, so the two never cover each other. Nothing disables it. It and Action Details are actionWindows: a press outside them closes Action Details. Closing it clears what it had selected.
/// </remarks>
public sealed class ActionsWindowController(
    ElementPoolService elementPoolService,
    World world,
    MapWindow mapWindow,
    InventoryWindowController inventory,
    ContextMenuController contextMenuController,
    ElementGroup actionWindows,
    MapViewState mapViewState,
    PlacedWindows placedWindows)
{
    private WindowLifecycle<ActionsWindow> _windowLifecycle = null!;
    private UiLayerStack _layers = null!;

    /// <summary>The open Actions window, if any.</summary>
    public ActionsWindow? Window => _windowLifecycle.Window;

    /// <summary>Opens the Actions window, or closes it if it is open -- the Actions menu command.</summary>
    public void ToggleActionsWindow() => _windowLifecycle.Toggle();

    public void Initialize(UiLayerStack layers)
    {
        _layers = layers;
        _windowLifecycle = new WindowLifecycle<ActionsWindow>(CreateActionsWindow, static () => false, layers, ClearSelection, actionWindows);
    }

    /// <summary>The window closed: nothing in it stays selected, as the Inventory window's close clears its selection.</summary>
    private void ClearSelection()
    {
        mapViewState.SelectedActionId = null;
        mapViewState.SelectedMenuCommandId = null;
    }

    /// <summary>Left of the inventory window, or right of it when only that side has more room; moved on screen, over part of the inventory, when neither side has enough.</summary>
    internal static Vector2 PositionBeside(Rectangle inventoryBounds, Vector2 size, Vector2 screenSize)
    {
        var roomNeeded = size.X + WindowCascadePlacement.Gap;
        var isLeft = inventoryBounds.Left >= roomNeeded || inventoryBounds.Left >= screenSize.X - inventoryBounds.Right;
        var x = isLeft ? inventoryBounds.Left - roomNeeded : inventoryBounds.Right + WindowCascadePlacement.Gap;
        return RectangleClamp.ClampInside(new Vector2(x, inventoryBounds.Top), size, screenSize);
    }

    private Vector2 DefaultPositionOf(Vector2 size) => inventory.PlayerInventoryWindow is { } inventoryWindow
        ? PositionBeside(inventoryWindow.Rectangle, size, mapWindow.CurrentSize)
        : InventoryChrome.WindowPosition;

    private ActionsWindow CreateActionsWindow()
    {
        var defaultSize = new Vector2(InventoryChrome.WindowWidth, InventoryChrome.WindowHeight);
        var (position, size) = placedWindows.BoundsFor(UiLayoutSettings.ActionsPlacement, defaultSize, DefaultPositionOf, minimumSize: defaultSize);

        var window = elementPoolService.CreateElement<ActionsWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions
            {
                RelativePosition = position,
                Size = size,
                MinimumSize = defaultSize,
                MaximumSize = mapWindow.CurrentSize,
                DisplayMode = ElementDisplayMode.Fixed,
            },
            Chrome = new ElementChromeOptions
            {
                ShowTitle = true,
                TitleText = "Actions",
                ShowBorder = true,
                CanUserClose = true,
                CanUserMinimize = false,
                CanUserMove = true,
                CanUserResize = true,
                CanUserFocus = true,
            },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });
        window.Configure(world.PlayerEntityId);
        placedWindows.Follow(window, UiLayoutSettings.ActionsPlacement, defaultSize, DefaultPositionOf);
        DynamicHudContextMenus.WireWindowMenu(window, contextMenuController, _layers, placedWindows);
        return window;
    }
}
