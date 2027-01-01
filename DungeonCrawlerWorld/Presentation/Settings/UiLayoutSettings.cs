using Engine.Settings;
using Presentation.UI.Content;
using UIEngine.UI;

namespace Presentation.Settings;

/// <summary>How the player leaves the windows, kept in their character's ui.json and changed by using the windows, never in the Settings window.</summary>
public static class UiLayoutSettings
{
    private const string GridViewGroup = "GridView";
    private const string WindowPlacementGroup = "WindowPlacement";

    public static readonly UserSetting<GridView> InventoryGridView = UserSetting.OfEnum(GridViewGroup, "Inventory", GridView.Icon);

    public static readonly UserSetting<GridView> ActionsGridView = UserSetting.OfEnum(GridViewGroup, "Actions", GridView.Icon);

    public static readonly UserSetting<GridView> ShopGridView = UserSetting.OfEnum(GridViewGroup, "Shop", GridView.Card);

    public static readonly UserSetting<WindowPlacement> InventoryPlacement = PlacementOf("Inventory");

    public static readonly UserSetting<WindowPlacement> ActionsPlacement = PlacementOf("Actions");

    public static readonly UserSetting<WindowPlacement> AbilityScoresPlacement = PlacementOf("AbilityScores");

    public static readonly UserSetting<WindowPlacement> HealthPlacement = PlacementOf("Health");

    public static readonly UserSetting<WindowPlacement> DiagnosticsPlacement = PlacementOf("Diagnostics");

    /// <summary>Every loot window's, whichever corpse or container it shows.</summary>
    public static readonly UserSetting<WindowPlacement> LootPlacement = PlacementOf("Loot");

    public static readonly UserSetting<WindowPlacement> LootBoxesPlacement = PlacementOf("LootBoxes");

    public static readonly UserSetting<WindowPlacement> ShopPlacement = PlacementOf("Shop");

    public static readonly UserSetting<WindowPlacement> TradePlacement = PlacementOf("Trade");

    /// <summary>The Inventory window's while a trade is open, apart from its usual place.</summary>
    public static readonly UserSetting<WindowPlacement> InventoryInTradePlacement = PlacementOf("InventoryInTrade");

    public static readonly IReadOnlyList<UserSetting> All =
    [
        InventoryGridView, ActionsGridView, ShopGridView,
        InventoryPlacement, ActionsPlacement, AbilityScoresPlacement, HealthPlacement, DiagnosticsPlacement,
        LootPlacement, LootBoxesPlacement, ShopPlacement, TradePlacement, InventoryInTradePlacement,
    ];

    private static UserSetting<WindowPlacement> PlacementOf(string windowName) => UserSetting.Of(WindowPlacementGroup, windowName, default(WindowPlacement));
}
