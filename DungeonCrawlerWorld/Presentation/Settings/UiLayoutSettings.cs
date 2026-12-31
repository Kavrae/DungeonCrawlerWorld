using Engine.Settings;
using Presentation.UI.Content;

namespace Presentation.Settings;

/// <summary>How the player leaves the windows, kept in their character's ui.json and changed by using the windows, never in the Settings window.</summary>
public static class UiLayoutSettings
{
    private const string GridViewGroup = "GridView";

    public static readonly UserSetting<GridView> InventoryGridView = UserSetting.OfEnum(GridViewGroup, "Inventory", GridView.Icon);

    public static readonly UserSetting<GridView> ActionsGridView = UserSetting.OfEnum(GridViewGroup, "Actions", GridView.Icon);

    public static readonly UserSetting<GridView> ShopGridView = UserSetting.OfEnum(GridViewGroup, "Shop", GridView.Card);

    public static readonly IReadOnlyList<UserSetting> All = [InventoryGridView, ActionsGridView, ShopGridView];
}
