using Engine.Text;
using Presentation.UI.Content;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace Presentation.UI.Actions;

/// <summary>One Actions window tab: its ActionGridContent, driven by the window's toolbar (GridTabContent).</summary>
public sealed class ActionsTabContent(ElementPoolService elementPoolService, ActionGridContent gridContent, GridControlToolbar toolbar, GridViewSetting viewSetting)
    : GridTabContent<ActionGridContent>(elementPoolService, gridContent, toolbar)
{
    /// <summary>The sort labels the toolbar shows, by ActionSortOrder.</summary>
    public static readonly IReadOnlyList<FormattedText> SortOptionLabels = ["A-Z", "Z-A"];

    public const string SearchGhostText = "Search Actions";

    /// <summary>The toolbar's one toggle, "Card view", on when viewSetting -- the Actions window's, kept for the character -- shows cards: actions never stack.</summary>
    public static IReadOnlyList<(FormattedText Label, bool DefaultOn)> TogglesFor(GridViewSetting viewSetting) => [(CardViewToggleLabel, viewSetting.ShowsCards)];

    protected override GridViewSetting ViewSetting => viewSetting;

    protected override void SortBy(int sortOptionIndex) => Grid.SortOrder = (ActionSortOrder)sortOptionIndex;

    protected override void FilterBy(string nameFilter) => Grid.NameFilter = nameFilter;

    protected override void ShowCount() => Toolbar.SetItemCount(Grid.VisibleItemCount);
}
