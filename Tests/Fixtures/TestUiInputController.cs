using Engine.ECS.Components;
using Engine.Events;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.Shops;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;
using Presentation.Input;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.AbilityScores;
using Presentation.UI.Content;
using Presentation.UI.Diagnostics;
using Presentation.UI.Inventory;
using UIEngine.Input;
using UIEngine.UI;

namespace Tests.Fixtures;

/// <summary>Builds a UiInputController from the pieces a test already holds, making its command services over them.</summary>
/// <remarks>Registers the game's input and drop handlers in the game's order (ShellBootstrapper), each only when the test supplies what it needs -- the hotbar drop handler when the layers already hold a hotbar.</remarks>
internal static class TestUiInputController
{
    public static UiInputController Create(
        UiLayerStack layers,
        Vector2 screenSize,
        ComponentManager componentManager,
        IPlayerQuery playerQuery,
        EventBus eventBus,
        ItemCatalog itemCatalog,
        HotbarController? hotbarController = null,
        ContextMenuController? contextMenuController = null,
        ItemComparisonController? itemComparisonController = null,
        MapViewState? mapViewState = null,
        HealthWindowController? healthWindowController = null,
        InventoryWindowController? inventoryWindowController = null,
        AbilityScoreWindowController? abilityScoreWindowController = null,
        DiagnosticsWindowController? diagnosticsWindowController = null,
        PointerState? pointerState = null,
        TargetingModeSwitch? targetingModeSwitch = null,
        IAmountPrompt? amountPrompt = null)
    {
        List<IUiInputHandler> inputHandlers = [new AdminModeInputHandler()];
        AddKeyPress(inputHandlers, Keys.U, healthWindowController is null ? null : healthWindowController.ToggleHealthWindow);
        AddKeyPress(inputHandlers, Keys.I, inventoryWindowController is null ? null : inventoryWindowController.ToggleInventoryWindow);
        AddKeyPress(inputHandlers, Keys.O, abilityScoreWindowController is null ? null : abilityScoreWindowController.ToggleAbilityScoreWindow);
        if (diagnosticsWindowController is not null)
        {
            inputHandlers.Add(new InputActionHandler(GameInputActions.ToggleDiagnostics, diagnosticsWindowController.ToggleDiagnosticsWindow));
        }

        if (targetingModeSwitch is not null)
        {
            inputHandlers.Add(new InputActionHandler(GameInputActions.SwitchTargetingMode, targetingModeSwitch.Switch));
        }

        pointerState ??= new PointerState();
        if (mapViewState is not null)
        {
            inputHandlers.Add(new SelectAllItemsInputHandler(pointerState, layers, mapViewState.ItemSelection));
        }

        if (itemComparisonController is not null)
        {
            inputHandlers.Add(new ComparisonInputHandler(itemComparisonController));
        }

        if (hotbarController is not null)
        {
            inputHandlers.Add(new HotbarInputHandler(hotbarController));
        }

        inputHandlers.Add(new ActivationRefusalInputHandler());

        List<IContentDropHandler> contentDropHandlers =
        [
            new ItemPickupRule(mapViewState ?? new MapViewState(), itemCatalog, new InventoryView(componentManager, itemCatalog, playerQuery), new ShopView(componentManager), playerQuery),
            new InventoryTransferDropHandler(mapViewState ?? new MapViewState(), new ShopView(componentManager), new CurrencyView(componentManager), new InventoryView(componentManager, itemCatalog, playerQuery), new StackMoves(itemCatalog, new InventoryView(componentManager, itemCatalog, playerQuery), new ShopView(componentManager), new InventoryCommands(componentManager, itemCatalog, playerQuery), new ShopCommands(componentManager, itemCatalog, eventBus, playerQuery)), new CurrencyMoves(new CurrencyView(componentManager), new CurrencyCommands(componentManager), new ShopCommands(componentManager, itemCatalog, eventBus, playerQuery)), playerQuery, amountPrompt ?? new TestAmountPrompt()),
        ];

        if (layers[UiLayer.StaticHud].OfType<Window>().Select(window => window.Content).OfType<HotbarContent>().FirstOrDefault() is { } hotbarContent)
        {
            contentDropHandlers.Insert(0, TestHotbarDropHandlers.For(hotbarContent, componentManager, playerQuery, itemCatalog, mapViewState, amountPrompt));
        }

        return new(layers, screenSize, pointerState, inputHandlers, contentDropHandlers, contextMenuController?.Dropdowns, inputActions: TestFrameKeys.DefaultGameActions);
    }

    private static void AddKeyPress(List<IUiInputHandler> inputHandlers, Keys key, Action? onPressed)
    {
        if (onPressed is not null)
        {
            inputHandlers.Add(new KeyPressInputHandler(key, onPressed));
        }
    }
}
