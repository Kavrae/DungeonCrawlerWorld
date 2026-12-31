using Engine.Text;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace Presentation.UI.Content;

/// <summary>One Inventory tab: its InventoryGridContent, driven by the window's toolbar (GridTabContent).</summary>
public sealed class InventoryTabContent(ElementPoolService elementPoolService, InventoryGridContent gridContent, GridControlToolbar toolbar, Func<GridViewSetting> viewSetting)
    : GridTabContent<InventoryGridContent>(elementPoolService, gridContent, toolbar)
{
    /// <summary>The sort labels the toolbar shows, by InventorySortOrder.</summary>
    public static readonly IReadOnlyList<FormattedText> SortOptionLabels = ["A-Z", "Z-A", "Qty Hi", "Qty Lo", "New"];

    /// <summary>The toggle the toolbar shows: "Card view", on when viewSetting -- the window kind's, kept for the character -- shows cards. The window keeps it showing the view in effect, the shop's while a shop is open (InventoryManagementWindow.ViewSettingInEffect), which is also what it switches.</summary>
    public static IReadOnlyList<(FormattedText Label, bool DefaultOn)> TogglesFor(GridViewSetting viewSetting) => [(CardViewToggleLabel, viewSetting.ShowsCards)];

    public const string SearchGhostText = "Search Items";

    protected override GridViewSetting ViewSetting => viewSetting();

    protected override void SortBy(int sortOptionIndex) => Grid.SortOrder = (InventorySortOrder)sortOptionIndex;

    protected override void FilterBy(string nameFilter) => Grid.NameFilter = nameFilter;

    protected override void ShowCount()
    {
        if (Grid.SeveralSelected is { } selected)
        {
            Toolbar.SetSelectionCount(selected.Count, selected.HiddenCount);
        }
        else
        {
            Toolbar.SetItemCount(Grid.VisibleItemCount);
        }
    }
}
