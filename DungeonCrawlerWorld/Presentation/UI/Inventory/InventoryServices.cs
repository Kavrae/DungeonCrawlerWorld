using UIEngine.Input;
using Engine.Tags;
using Game.Modules.Currency;
using Game.Modules.Death;
using Game.Modules.Inventory;
using Game.Modules.Shops;
using Game.Views;

using Presentation.UI.Content;
using UIEngine.UI.Content;

namespace Presentation.UI.Inventory;

/// <summary>What every item window and its contents reads and does -- grids, currency rows, and the windows that host them.</summary>
/// <remarks>One set, because the inventory, loot, shop and trade windows all host the same grid and currency row, which between them read inventories, shops and currency and move all three.</remarks>
public sealed record InventoryServices(
    ItemCatalog ItemCatalog,
    InventoryView InventoryView,
    ShopView ShopView,
    CurrencyView CurrencyView,
    ActionStateView ActionStateView,
    HotkeyBindingView HotkeyBindingView,
    InputActionMap InputActions,
    InventoryCommands InventoryCommands,
    ShopCommands ShopCommands,
    CurrencyCommands CurrencyCommands,
    GameplayTagRegistry GameplayTags,
    ItemHoverDetails ItemHoverDetails,
    IPlayerItemDrops PlayerItemDrops,
    LootCommands LootCommands,
    GridViewSettings GridViews,
    IAmountPrompt AmountPrompt,
    CursorTextContent CursorText);
