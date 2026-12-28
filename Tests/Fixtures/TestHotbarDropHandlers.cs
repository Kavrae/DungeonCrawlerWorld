using Engine.ECS.Components;
using Engine.Events;
using Game.Modules.Inventory;
using Game.Modules.Shops;
using Game.Views;
using Game.World;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Inventory;

namespace Tests.Fixtures;

/// <summary>A HotbarBindingDropHandler over a component manager, with everything it takes items through.</summary>
internal static class TestHotbarDropHandlers
{
    public static HotbarBindingDropHandler For(HotbarContent hotbar, ComponentManager componentManager, IPlayerQuery playerQuery, ItemCatalog? itemCatalog = null, MapViewState? mapViewState = null, IAmountPrompt? amountPrompt = null)
    {
        var catalog = itemCatalog ?? new ItemCatalog();
        var shopView = new ShopView(componentManager);
        var stackMoves = new StackMoves(catalog, new InventoryView(componentManager, catalog, playerQuery), shopView, new InventoryCommands(componentManager, catalog, playerQuery), new ShopCommands(componentManager, catalog, new EventBus(), playerQuery));
        return new HotbarBindingDropHandler(hotbar, playerQuery, shopView, mapViewState ?? new MapViewState(), stackMoves, amountPrompt ?? new TestAmountPrompt());
    }
}
