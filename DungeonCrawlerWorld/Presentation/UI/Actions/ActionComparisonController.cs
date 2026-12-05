using Game.Modules.Actions;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI.Chrome;
using Presentation.UI.Details;
using UIEngine.UI;

namespace Presentation.UI.Actions;

/// <summary>Owns action compare mode and routes action hovers: to Action Details normally, to the Comparison window's right side while comparing -- ItemComparisonController's rules, for the Actions window.</summary>
/// <remarks>
/// Compare (Action Details' button, or an action's "Compare" option) closes every details window and opens the
/// Comparison window with the action -- the anchor -- on the left. While it lasts, hovering a comparable action
/// (IsComparable: the same activator type, the rule the grid greys the rest out by) previews it on the right at once, a
/// click chooses it, and leaving the grid puts the chosen one back; anything else only shows its name, under the refusal
/// cursor (ComparisonInputHandler). It ends on Stop Comparison, the window's close button, a right press, Escape or the
/// Actions window closing. Starting it ends an item comparison (OnComparisonStarting).
/// </remarks>
public sealed class ActionComparisonController(
    MapViewState mapViewState,
    ActionDetailsWindowController actionDetails,
    ComparisonWindowController comparisonWindow,
    DetailsContentFactory contents,
    ActionStateView actionStateView,
    IPlayerQuery playerQuery,
    Func<Window?> actionsWindow) : IActionDetailsPopup, IComparisonMode
{
    /// <summary>What the Comparison window's right side says while nothing is compared.</summary>
    public const string EmptyComparedText = "Hover an action to compare";

    private Window? _anchorWindow;
    private ActionDetailsContent? _anchor;
    private (ActionCellSubject Subject, ActionDetailsContent Content)? _previewed;
    private (ActionCellSubject Subject, ActionDetailsContent Content)? _chosen;

    /// <summary>True from Compare until ClearComparison.</summary>
    public bool IsComparing { get; private set; }

    /// <summary>The anchor's content, shown on the left, while comparing.</summary>
    public ActionDetailsContent? Anchor => _anchor;

    /// <summary>Settable late-bound: called as compare mode starts, before anything is shown -- ends the other compare mode and closes Item Details.</summary>
    public Action? OnComparisonStarting { get; set; }

    public bool OpensFor(in ActionHoverTarget target) => !IsComparing;

    /// <summary>Whether compare mode can compare subject with the anchor: an action (not a menu command) whose activator is the anchor's kind (MapViewState.CompareRequiredActionActivatorType).</summary>
    public bool IsComparable(ActionCellSubject subject) => TryGetComparable(subject, out _);

    public bool IsRefusedAt(Element? hoveredElement) => IsComparing && hoveredElement is ActionCell { CompareState: Content.CellCompareState.Ineligible };

    public bool IsShowing(in ActionHoverTarget target) => !IsComparing && actionDetails.IsShowing(target);

    public void OpenAtCursor(in ActionHoverTarget target, Window widthSourceWindow)
    {
        if (!IsComparing)
        {
            actionDetails.OpenAtCursor(target.Subject, widthSourceWindow);
        }
    }

    public bool TryPreview(in ActionHoverTarget target, Window widthSourceWindow)
    {
        if (!IsComparing)
        {
            return false;
        }

        if (!TryGetComparable(target.Subject, out var action))
        {
            EndPreview();
            return false;
        }

        if (_previewed is { } previewed && previewed.Subject == target.Subject)
        {
            return true;
        }

        var content = _chosen is { } chosen && chosen.Subject == target.Subject ? chosen.Content : contents.Action(action);
        _previewed = (target.Subject, content);
        comparisonWindow.Preview(content);
        return true;
    }

    /// <summary>The hover left the grid without a click: the chosen action goes back on the right.</summary>
    public void EndPreview()
    {
        if (!IsComparing || _previewed is null)
        {
            return;
        }

        _previewed = null;
        comparisonWindow.EndPreview();
    }

    public void Choose(in ActionHoverTarget target, Window widthSourceWindow)
    {
        if (!IsComparing || !TryGetComparable(target.Subject, out var action))
        {
            return;
        }

        var content = _previewed is { } previewed && previewed.Subject == target.Subject ? previewed.Content : contents.Action(action);
        _chosen = (target.Subject, content);
        _previewed = null;
        comparisonWindow.Choose(content);
    }

    /// <summary>Starts compare mode on the player's action actionId: closes every details window and opens the Comparison window on it, the Actions window shrunk above it. A comparison already running ends first; a no-op with no Actions window open or an action the player doesn't have.</summary>
    public void Compare(Guid actionId)
    {
        if (actionsWindow() is not { } window || !actionStateView.TryGetEffectiveAction(playerQuery.PlayerEntityId, actionId, out var action))
        {
            return;
        }

        ClearComparison();
        OnComparisonStarting?.Invoke();
        actionDetails.Close();

        IsComparing = true;
        mapViewState.CompareRequiredActionActivatorType = action.Activator.GetType();
        _anchor = contents.Action(action);
        _anchorWindow = window;
        window.Closed += HandleAnchorWindowClosed;

        comparisonWindow.Open(_anchor, InventoryChrome.WindowWidth, EmptyComparedText, [window], window);
        BringAnchorCellIntoView(window, actionId);
        comparisonWindow.OnClosed = ClearComparison;
    }

    /// <summary>Ends compare mode and closes the Comparison window -- a no-op outside compare mode.</summary>
    public void ClearComparison()
    {
        if (!IsComparing)
        {
            return;
        }

        IsComparing = false;
        mapViewState.CompareRequiredActionActivatorType = null;
        if (_anchorWindow is not null)
        {
            _anchorWindow.Closed -= HandleAnchorWindowClosed;
            _anchorWindow = null;
        }

        _anchor = null;
        _previewed = null;
        _chosen = null;
        comparisonWindow.Close();
    }

    private bool TryGetComparable(ActionCellSubject subject, out ActionDefinition action)
    {
        action = null!;
        return subject.ActionId is { } actionId &&
            mapViewState.CompareRequiredActionActivatorType is { } requiredType &&
            actionStateView.TryGetEffectiveAction(playerQuery.PlayerEntityId, actionId, out action) &&
            action.Activator.GetType() == requiredType;
    }

    /// <summary>Scrolls the shrunk Actions window so the anchor's cell shows.</summary>
    private static void BringAnchorCellIntoView(Window window, Guid actionId)
    {
        if (FindCell(window, actionId) is { } cell)
        {
            cell.BringIntoView();
        }
    }

    private static ActionCell? FindCell(Element element, Guid actionId)
    {
        foreach (var child in element.ChildElements)
        {
            if (child is ActionCell cell && cell.IsVisible && cell.Subject.ActionId == actionId)
            {
                return cell;
            }

            if (child.IsVisible && FindCell(child, actionId) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    private void HandleAnchorWindowClosed(Element _) => ClearComparison();
}
