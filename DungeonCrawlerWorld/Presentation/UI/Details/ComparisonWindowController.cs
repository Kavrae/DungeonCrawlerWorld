using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using Presentation.UI.Inventory;
using UIEngine.UI;
using UIEngine.UI.Chrome;
using UIEngine.UI.ColorPalettes;

namespace Presentation.UI.Details;

/// <summary>The Comparison window's lifecycle and the screen around it: opened on a baseline with the grid windows shrunk above it, the right side previewing what is hovered and keeping what is chosen, closed by Stop Comparison, its close button, or Close.</summary>
/// <remarks>
/// <para>
/// One window at a time: opening another closes the first. Hover previews (Preview), a click chooses (Choose), and leaving
/// what was previewed puts the chosen one back (EndPreview) -- so the player can move to the right side's tooltips without
/// the comparison changing on the way. Both sides show the mode modeSetting holds, which the mode button switches for every
/// details view at once.
/// </para>
/// <para>
/// Opening lays the screen out once (ComparisonLayout): the grid windows it is given are placed in a row along the top,
/// in their order on screen, shrunk and locked against moving and resizing (Element.PlaceTemporarily), each scrolling what
/// no longer fits, and the window centred below them. Nothing moves on a hover or a click: the window grows downward with
/// what it shows and scrolls past the space kept for the hotbar. Closing puts every grid window back where and as big as
/// it was; one that closed meanwhile is simply let go.
/// </para>
/// </remarks>
public sealed class ComparisonWindowController(
    ElementPoolService elementPoolService,
    Func<Vector2> screenSize,
    ItemDetailsModeSetting modeSetting)
{
    private readonly List<TemporaryPlacement> _gridPlacements = [];
    private UiLayerStack _layers = null!;
    private ComparisonWindow? _window;

    public bool IsOpen => _window is not null;

    /// <summary>The open window, if any.</summary>
    public ComparisonWindow? Window => _window;

    /// <summary>The right side's chosen content, or null while nothing is chosen.</summary>
    public IDetailsContent? Chosen { get; private set; }

    /// <summary>The right side's previewed content, or null while nothing is hovered.</summary>
    public IDetailsContent? Previewed { get; private set; }

    /// <summary>Settable late-bound notification fired when the window closes, after the grid windows are back in place.</summary>
    public Action? OnClosed { get; set; }

    public void Initialize(UiLayerStack layers) => _layers = layers;

    /// <summary>
    /// Opens the window on baseline, nothing compared -- the right side saying emptyComparedText --, each column
    /// columnWidth wide, closing one already open (its OnClosed is called first). gridWindows, in the order they sit on
    /// screen, are shrunk into a row above it, anchorWindow (the one holding what is compared) always among them; one the
    /// row has no room for is left where it is.
    /// </summary>
    public ComparisonWindow Open(IDetailsContent baseline, float columnWidth, string emptyComparedText, IReadOnlyList<Window> gridWindows, Window? anchorWindow = null)
    {
        Close();

        var screen = screenSize();
        var window = elementPoolService.CreateElement<ComparisonWindow>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true, ChildrenTileMode = ChildElementTileMode.Vertical },
            Layout = new ElementLayoutOptions { DisplayMode = ElementDisplayMode.WrapContent },
            Chrome = new ElementChromeOptions
            {
                ShowTitle = false,
                ShowBorder = true,
                CanUserClose = true,
                CanUserMinimize = false,
                CanUserMove = false,
                CanUserResize = false,
                CanUserScrollVertical = true,
                CanUserFocus = true,
            },
            Content = new ElementContentOptions { ContentColor = WindowPalette.PanelBackgroundColor },
        });

        var outerWidth = ComparisonWindow.ContentWidthFor(columnWidth) + window.ContentInset.X;
        var plan = PlaceGridWindows(screen, outerWidth, gridWindows, anchorWindow is null ? -1 : IndexOf(gridWindows, anchorWindow));

        window.SetMaximumSize(new Vector2(screen.X, plan.ComparisonMaximumHeight));
        window.ChosenMode = () => modeSetting.Chosen;
        window.OnModeToggleRequested = modeSetting.Toggle;
        window.OnStopComparisonRequested = Close;
        window.EmptyComparedText = emptyComparedText;
        window.Configure(baseline, compared: null, columnWidth);
        window.Closed += HandleClosed;
        window.Initialize();
        _layers.Add(UiLayer.DynamicHud, window);
        _window = window;

        window.SetRelativePosition(plan.ComparisonPosition);
        return window;
    }

    /// <summary>Shrinks gridWindows into the planned row, each scrolling what no longer fits; one that gains a scrollbar is widened by its thickness, so its content keeps its width, and the row is planned again.</summary>
    private ComparisonLayoutPlan PlaceGridWindows(Vector2 screen, float comparisonWidth, IReadOnlyList<Window> gridWindows, int anchorIndex)
    {
        var usableArea = ComparisonChrome.UsableArea(screen);
        var sizes = new Vector2[gridWindows.Count];
        for (var index = 0; index < gridWindows.Count; index++)
        {
            sizes[index] = gridWindows[index].CurrentSize;
        }

        var plan = ComparisonLayout.Plan(screen, usableArea, comparisonWidth, sizes, anchorIndex);
        var placements = new TemporaryPlacement?[gridWindows.Count];
        var widened = false;
        for (var index = 0; index < gridWindows.Count; index++)
        {
            if (plan.GridWindows[index] is not { } bounds)
            {
                continue;
            }

            var hadScrollbar = gridWindows[index].ShowVerticalScrollbar;
            placements[index] = gridWindows[index].PlaceTemporarily(new Vector2(bounds.X, bounds.Y), new Vector2(bounds.Width, bounds.Height), locksUserPlacement: true, scrollsVertically: true);
            if (gridWindows[index].ShowVerticalScrollbar && !hadScrollbar)
            {
                sizes[index].X += WindowChrome.ScrollbarThickness;
                widened = true;
            }
        }

        if (widened)
        {
            plan = ComparisonLayout.Plan(screen, usableArea, comparisonWidth, sizes, anchorIndex);
            for (var index = 0; index < gridWindows.Count; index++)
            {
                if (placements[index] is not { } placement)
                {
                    continue;
                }

                if (plan.GridWindows[index] is { } bounds)
                {
                    placement.MoveTo(new Vector2(bounds.X, bounds.Y), new Vector2(bounds.Width, bounds.Height));
                }
                else
                {
                    placement.Dispose();
                    placements[index] = null;
                }
            }
        }

        foreach (var placement in placements)
        {
            if (placement is not null)
            {
                _gridPlacements.Add(placement);
            }
        }

        return plan;
    }

    private static int IndexOf(IReadOnlyList<Window> windows, Window window)
    {
        for (var index = 0; index < windows.Count; index++)
        {
            if (ReferenceEquals(windows[index], window))
            {
                return index;
            }
        }

        return -1;
    }

    /// <summary>Shows compared on the right while it is hovered, the chosen one kept to come back to.</summary>
    public void Preview(IDetailsContent compared)
    {
        if (_window is not { } window || ReferenceEquals(Previewed, compared))
        {
            return;
        }

        Previewed = compared;
        window.ShowCompared(compared);
    }

    /// <summary>The hover that previewed something has left it: the chosen one (or nothing) is shown again.</summary>
    public void EndPreview()
    {
        if (_window is not { } window || Previewed is null)
        {
            return;
        }

        Previewed = null;
        window.ShowCompared(Chosen);
    }

    /// <summary>compared is chosen: it stays on the right until something else is chosen or the window closes; null chooses nothing, and the right side says how to choose.</summary>
    public void Choose(IDetailsContent? compared)
    {
        if (_window is not { } window)
        {
            return;
        }

        Chosen = compared;
        Previewed = null;
        window.ShowCompared(compared);
    }

    public void Close() => _window?.Close();

    private void HandleClosed(Element closedWindow)
    {
        _layers.Remove(UiLayer.DynamicHud, closedWindow);
        _layers.CloseMenuWindow(closedWindow);
        _window = null;
        Chosen = null;
        Previewed = null;
        foreach (var placement in _gridPlacements)
        {
            placement.Dispose();
        }

        _gridPlacements.Clear();
        OnClosed?.Invoke();
    }
}
