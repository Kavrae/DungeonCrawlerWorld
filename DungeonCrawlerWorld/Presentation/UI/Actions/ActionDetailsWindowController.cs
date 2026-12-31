using Game.Modules.Actions;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.Input;
using Presentation.UI.Details;
using Presentation.UI.Inventory;
using Presentation.UI.Menus;
using UIEngine.Input;
using UIEngine.UI;

namespace Presentation.UI.Actions;

/// <summary>Owns one Action Details popup, on the details popups' shared lifecycle (DetailsPopupController): one action or menu command at a time, shown as the player would use it.</summary>
/// <remarks>
/// It stays open while the pointer is over the shown cell. Its width is the Actions window's; its mode is Item Details'
/// setting, so the player's choice holds across both. While actions are compared it doesn't open (ActionComparisonController
/// routes hovers to the Comparison window).
/// </remarks>
public sealed class ActionDetailsWindowController(
    ElementPoolService elementPoolService,
    Vector2 screenSize,
    PointerState pointerState,
    ElementGroup actionWindows,
    ItemDetailsModeSetting modeSetting,
    ActionStateView actionStateView,
    HotkeyBindingView hotkeyBindingView,
    InputActionMap inputActions,
    MenuCommandCatalog menuCommands,
    IPlayerQuery playerQuery)
    : DetailsPopupController<ActionDetailsWindow>(elementPoolService, pointerState, actionWindows, () => screenSize)
{
    /// <summary>The Actions window the open popup takes its width from.</summary>
    private Window? _widthSourceWindow;

    /// <summary>What the open popup shows, if anything.</summary>
    public ActionCellSubject? Shown { get; private set; }

    /// <summary>The action shown, if any.</summary>
    public ActionDefinition? CurrentAction => Window?.Definition;

    /// <summary>Settable late-bound callback for the window's own "Compare" button -- none on a popup that leaves it unset.</summary>
    public Action<Guid>? OnCompareRequested { get; set; }

    public bool IsShowing(in ActionHoverTarget target) => Window is not null && Shown == target.Subject;

    /// <summary>Shows subject at the cursor, its width widthSourceWindow's -- a no-op when the player no longer has the action or no command claims its Guid.</summary>
    public void OpenAtCursor(ActionCellSubject subject, Window widthSourceWindow)
    {
        if (!CanShow(subject))
        {
            return;
        }

        _widthSourceWindow = widthSourceWindow;
        Shown = subject;
        Show(widthSourceWindow, (window, contentWidth) => Configure(window, subject, contentWidth), Wire);
    }

    protected override bool IsPointerOverShown(Element element) => element is ActionCell cell && cell.Subject == Shown;

    protected override void OnWindowClosed()
    {
        _widthSourceWindow = null;
        Shown = null;
    }

    private bool CanShow(ActionCellSubject subject) =>
        subject.MenuCommandId is { } menuCommandId ? menuCommands.TryGet(menuCommandId, out _)
        : subject.ActionId is { } actionId && actionStateView.TryGetEffectiveAction(playerQuery.PlayerEntityId, actionId, out _);

    private void Configure(ActionDetailsWindow window, ActionCellSubject subject, float width)
    {
        if (subject.MenuCommandId is { } menuCommandId && menuCommands.TryGet(menuCommandId, out var command))
        {
            window.ConfigureCommand(command, BoundKeysText(command), width);
            return;
        }

        if (subject.ActionId is { } actionId && actionStateView.TryGetEffectiveAction(playerQuery.PlayerEntityId, actionId, out var action))
        {
            window.Configure(action, width);
        }
    }

    private void Wire(ActionDetailsWindow window)
    {
        window.OnCompareRequested = OnCompareRequested is null ? null : actionId => OnCompareRequested?.Invoke(actionId);
        window.ChosenMode = () => modeSetting.Chosen;
        window.OnModeToggleRequested = modeSetting.Toggle;
    }

    /// <summary>"Bound to Y, P (also T)" -- the keys of every slot holding command, then its own key -- or that no slot holding it has a key, or none holds it.</summary>
    private string BoundKeysText(MenuCommand command)
    {
        var ownKey = command.OwnKey is { } ownAction ? inputActions.LongNameOf(ownAction) : string.Empty;
        var isBound = false;
        var keys = new List<string>();
        foreach (var entry in HotkeySlotLayout.Entries)
        {
            if (hotkeyBindingView.TryGetBoundMenuCommand(playerQuery.PlayerEntityId, entry.Slot, out var boundCommandId) && boundCommandId == command.Id)
            {
                isBound = true;
                if (GameInputActions.ForSlot(entry.Slot) is { } action && inputActions.LongNameOf(action) is { Length: > 0 } keyName)
                {
                    keys.Add(keyName);
                }
            }
        }

        if (keys.Count > 0)
        {
            return $"Bound to {string.Join(", ", keys)}{(ownKey.Length == 0 ? string.Empty : $" (also {ownKey})")}";
        }

        var slots = isBound ? "Bound to a slot without a key" : "Not bound to a slot";
        return ownKey.Length == 0 ? slots : $"{slots} (use {ownKey})";
    }
}
