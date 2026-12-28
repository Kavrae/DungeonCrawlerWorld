using System.Diagnostics.CodeAnalysis;
using Game.Modules.Actions;
using Game.Views;
using Game.World;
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

    private readonly ComparisonSession<ActionCellSubject, ActionDetailsContent> _session = new(
        comparisonWindow,
        static (first, second) => first == second,
        subject => subject.ActionId is { } actionId && !actionStateView.TryGetEffectiveAction(playerQuery.PlayerEntityId, actionId, out _),
        () => mapViewState.CompareRequiredActionActivatorType = null);

    /// <summary>True from Compare until ClearComparison.</summary>
    public bool IsComparing => _session.IsComparing;

    /// <summary>The anchor's content, shown on the left, while comparing.</summary>
    public ActionDetailsContent? Anchor => _session.Anchor;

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

        if (!_session.IsPreviewing(target.Subject))
        {
            Preview(target.Subject, action);
        }

        return true;
    }

    private void Preview(ActionCellSubject subject, ActionDefinition action) => _session.Preview(subject, () => contents.Action(action));

    public void EndPreview() => _session.EndPreview();

    public void Choose(in ActionHoverTarget target, Window widthSourceWindow)
    {
        if (IsComparing && TryGetComparable(target.Subject, out var action))
        {
            _session.Choose(target.Subject, () => contents.Action(action));
        }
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

        mapViewState.CompareRequiredActionActivatorType = action.Activator.GetType();
        _session.Start(contents.Action(action), window, EmptyComparedText, [window]);
        _session.BringAnchorCellIntoView<ActionCell>(cell => cell.Subject.ActionId == actionId);
    }

    /// <summary>Ends compare mode and closes the Comparison window -- a no-op outside compare mode.</summary>
    public void ClearComparison() => _session.End();

    private bool TryGetComparable(ActionCellSubject subject, [MaybeNullWhen(false)] out ActionDefinition action)
    {
        action = null;
        return subject.ActionId is { } actionId &&
            mapViewState.CompareRequiredActionActivatorType is { } requiredType &&
            actionStateView.TryGetEffectiveAction(playerQuery.PlayerEntityId, actionId, out action) &&
            action.Activator.GetType() == requiredType;
    }
}
