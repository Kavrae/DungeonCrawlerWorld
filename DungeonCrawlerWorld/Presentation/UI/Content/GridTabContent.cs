using Microsoft.Xna.Framework;
using UIEngine.UI;
using UIEngine.UI.Content;

namespace Presentation.UI.Content;

/// <summary>One tab of a grid window: its grid in a scrolling window, driven by the GridControlToolbar every tab of the window shares.</summary>
/// <remarks>
/// The toolbar is the TabbedContent's and survives tab switches, so a tab takes the toolbar's current sort and search as it
/// opens and follows them while it is shown -- switching tabs keeps what was typed, and the search box keeps focus.
/// TabbedContent keeps one instance per tab and initializes and deactivates it as the player switches tabs, so Deactivate
/// tears down all Initialize built and stops listening to the toolbar.
/// </remarks>
public abstract class GridTabContent<TGrid>(ElementPoolService elementPoolService, TGrid gridContent, GridControlToolbar toolbar) : IElementContent
    where TGrid : class, IElementContent
{
    /// <summary>The switch between Icon and Card views (GridView), on every grid window's toolbar.</summary>
    public const string CardViewToggleLabel = "Card view";

    /// <summary>"Card view"'s index among the toolbar's toggles.</summary>
    public const int CardViewToggleIndex = 0;

    private Window _hostWindow = null!;
    private Window _gridWindow = null!;

    /// <summary>The grid this tab shows.</summary>
    public TGrid Grid => gridContent;

    protected GridControlToolbar Toolbar => toolbar;

    public void Initialize(Window hostWindow)
    {
        _hostWindow = hostWindow;
        hostWindow.Resized -= OnHostWindowResized;

        _gridWindow = elementPoolService.CreateElement<Window>(hostWindow, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, Size = hostWindow.ContentSize, DisplayMode = ElementDisplayMode.Fixed },
            Chrome = new ElementChromeOptions { ShowBorder = false, ShowTitle = false, CanUserScrollVertical = true, CanUserFocus = false },
            Content = new ElementContentOptions { ContentColor = Color.Transparent },
        });
        hostWindow.AddChild(_gridWindow);

        gridContent.Initialize(_gridWindow);
        SortBy(toolbar.SortOptionIndex);
        FilterBy(toolbar.AppliedSearchText);
        ShowCount();

        toolbar.SortOptionCycled += SortBy;
        toolbar.SearchFilterChanged += FilterBy;
        toolbar.ToggleChanged += OnToggleChanged;
        hostWindow.Resized += OnHostWindowResized;
    }

    /// <summary>The grid is a plain IElementContent, not an Element in the tree, so nothing else calls its Update.</summary>
    public void Update(GameTime gameTime)
    {
        gridContent.Update(gameTime);
        ShowCount();
    }

    public void DrawContent(GameTime gameTime)
    {
    }

    public void Deactivate()
    {
        toolbar.SortOptionCycled -= SortBy;
        toolbar.SearchFilterChanged -= FilterBy;
        toolbar.ToggleChanged -= OnToggleChanged;
        gridContent.Deactivate();
        elementPoolService.CloseAllChildren(_hostWindow);
        _hostWindow.Resized -= OnHostWindowResized;
    }

    /// <summary>Lists the grid in the toolbar's sort option sortOptionIndex.</summary>
    protected abstract void SortBy(int sortOptionIndex);

    /// <summary>Lists only what nameFilter matches.</summary>
    protected abstract void FilterBy(string nameFilter);

    /// <summary>Tells the toolbar how many the grid shows.</summary>
    protected abstract void ShowCount();

    /// <summary>The setting the "Card view" toggle switches.</summary>
    protected abstract GridViewSetting ViewSetting { get; }

    private void OnToggleChanged(int index, bool isOn)
    {
        if (index == CardViewToggleIndex)
        {
            ViewSetting.Choose(isOn ? GridView.Card : GridView.Icon);
        }
    }

    private void OnHostWindowResized(Element _) => _gridWindow.SetSize(_hostWindow.ContentSize);
}
