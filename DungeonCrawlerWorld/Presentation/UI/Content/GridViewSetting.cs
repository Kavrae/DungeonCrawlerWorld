using Engine.Settings;
using Presentation.Settings;

namespace Presentation.UI.Content;

/// <summary>How a grid draws its cells: Icon -- a square, the icon filling it, its numbers in the corners -- or Card -- a wide row, the icon at its left, then the name and its numbers.</summary>
public enum GridView : byte
{
    Icon,
    Card,
}

/// <summary>The view one kind of window's grids show, chosen with its "Card view" switch and kept for the character (UiLayoutSettings).</summary>
/// <remarks>One instance per window kind (GridViewSettings), so every tab of a window, and a window opened again, shows the view last chosen. A grid reads it each update and rebuilds its cells when it changes.</remarks>
public sealed class GridViewSetting(UserSettingsStore uiLayout, UserSetting<GridView> setting)
{
    public GridView Chosen { get; private set; } = uiLayout.Get(setting);

    public bool ShowsCards => Chosen == GridView.Card;

    /// <summary>Shows view from now on, and saves it.</summary>
    public void Choose(GridView view)
    {
        Chosen = view;
        uiLayout.Set(setting, view);
    }
}

/// <summary>The grid views, one per window kind: the Inventory window's, the Actions window's and the shop's -- whose choice the player's inventory follows while a shop is open, since a trade compares one side with the other.</summary>
public sealed record GridViewSettings(GridViewSetting Inventory, GridViewSetting Actions, GridViewSetting Shop)
{
    /// <param name="uiLayout">Opened with UiLayoutSettings.All.</param>
    public GridViewSettings(UserSettingsStore uiLayout)
        : this(new GridViewSetting(uiLayout, UiLayoutSettings.InventoryGridView), new GridViewSetting(uiLayout, UiLayoutSettings.ActionsGridView), new GridViewSetting(uiLayout, UiLayoutSettings.ShopGridView))
    {
    }
}
