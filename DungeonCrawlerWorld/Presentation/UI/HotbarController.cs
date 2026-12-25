using Game.Modules.Actions;
using Game.Modules.Inventory;
using Microsoft.Xna.Framework;
using Presentation.UI.Content;
using Presentation.UI.Inventory;
using UIEngine.UI;
using UIEngine.UI.Chrome;

namespace Presentation.UI;

/// <summary>
/// Manages the Armed Hotkey Summary popup (shown/hidden through the shared TooltipController --
/// see UpdateSummary; no dedicated Element subclass, since deciding what to show is the only
/// thing that was ever specific to it, and this class already had everything UpdateSummary needs)
/// and handles hotbar slot interactions.
/// </summary>
/// <cleanupVersion>1</cleanupVersion>
public sealed class HotbarController
{
    /// <summary>Fixed width for the Armed Hotkey Summary popup; effectively-unbounded height cap -- passed to TooltipController.Show on every call, since the shared Tooltip has no fixed size of its own anymore (see TooltipController.Show's own doc comment on why maximumSize is required, not defaulted).</summary>
    private static readonly Vector2 SummaryMaximumSize = new(HotbarContent.SummaryWidth, 10000f);

    private readonly MapViewState _mapViewState;
    private readonly HotbarContent _hotbarContent;
    private readonly ActionTargetingController _actionTargeting;
    private readonly TooltipController _tooltipController;
    private readonly ContextMenuController _contextMenuController;
    private readonly IPlayerItemDrops _playerItemDrops;
    private readonly IAmountPrompt _amountPrompt;

    private HotkeySlot? _hoveredSlot;
    private int _hoveredSlotFrames;
    private HotkeySlot? _displayedSummarySlot;
    private bool _displayedSummaryIsBound;
    private ActivationBlocker _displayedSummaryBlocker;

    public HotbarController(MapViewState mapViewState, HotbarContent hotbarContent, ActionTargetingController actionTargeting, TooltipController tooltipController, ContextMenuController contextMenuController, IPlayerItemDrops playerItemDrops, IAmountPrompt amountPrompt)
    {
        _mapViewState = mapViewState;
        _hotbarContent = hotbarContent;
        _actionTargeting = actionTargeting;
        _tooltipController = tooltipController;
        _contextMenuController = contextMenuController;
        _playerItemDrops = playerItemDrops;
        _amountPrompt = amountPrompt;
        hotbarContent.SlotClicked += OnSlotClicked;
        hotbarContent.SlotRightClicked += OnSlotRightClicked;
    }

    /// <summary>A click on a slot -- a press and release on it that never became a drag -- is the same as pressing its key: it arms the slot, or confirms an armed one.</summary>
    public void OnSlotClicked(HotkeySlot slot) => _actionTargeting.HandleHotkeySlotPress(slot);

    /// <summary>A bound slot's menu: what a press of the slot does (ActivationMenuLabels: Arm; on the armed slot Drink, Cast or Activate; Turn on/Turn off for a toggle; a menu command's own label, MenuCommand.MenuOptionLabel), then, for an item, Drop (StackMove), then Unbind.</summary>
    /// <remarks>An option the slot can't take right now (blocked, locked) is shown disabled, not left out.</remarks>
    public void OnSlotRightClicked(HotkeySlot slot, Point position)
    {
        var isUsable = _hotbarContent.IsSlotActive(slot);
        var isToggle = _hotbarContent.TryGetSlotToggle(slot, out var isOn, out var placesOnTile);
        var pressLabel = _hotbarContent.TryGetSlotMenuCommand(slot, out var command)
            ? command.MenuOptionLabel
            : ActivationMenuLabels.For(isToggle, isOn, isArmedHere: _mapViewState.ArmedSlot == slot, _mapViewState.TargetingMode, _hotbarContent.GetSlotTags(slot), placesOnTile);
        List<DropdownOption> options =
        [
            new DropdownOption(pressLabel, null, isUsable, () => _actionTargeting.HandleHotkeySlotPress(slot)),
        ];

        if (_actionTargeting.TryGetSlotStack(slot, out var stack, out var itemName))
        {
            options.Add(StackMove.Drop(_playerItemDrops, itemName, new ItemStackInstanceIds([stack.StackInstanceId]), [stack.Quantity], slot).ToOption(_amountPrompt));
        }

        options.Add(new DropdownOption("Unbind", null, true, () => Unbind(slot)));
        _contextMenuController.Open(new Vector2(position.X, position.Y), options, _hotbarContent.FindSlotElement(slot));
    }

    /// <summary>Clears slot, and the armed slot if it was this one -- whatever was armed from it stays armed, confirmed by a map click.</summary>
    private void Unbind(HotkeySlot slot)
    {
        _hotbarContent.ClearSlot(slot);
        if (_mapViewState.ArmedSlot == slot)
        {
            _mapViewState.ArmedSlot = null;
        }
    }

    /// <summary>Called by UiInputController every frame with its own hit-test result -- null if the cursor isn't over a bound hotbar slot, or during an active drag (see UiInputController's own suppression). Also drives the summary popup (see UpdateSummary) every call, not just when candidateSlot itself changes -- MapViewState.ArmedSlot can change from elsewhere (see ActionTargetingController), and this is the only place ticked every frame that knows to check for it.</summary>
    public void UpdateHover(HotkeySlot? candidateSlot)
    {
        if (candidateSlot == _hoveredSlot)
        {
            _hoveredSlotFrames++;
        }
        else
        {
            _hoveredSlot = candidateSlot;
            _hoveredSlotFrames = candidateSlot is null ? 0 : 1;
        }

        _mapViewState.HoverSlot = _hoveredSlotFrames >= PopupChrome.HoverTooltipDelayFrames ? candidateSlot : null;

        UpdateSummary();
    }

    /// <summary>Shows/repositions/hides the Armed Hotkey Summary popup for whichever slot is currently hovered or armed (hover wins) -- moved here from the popup's own former per-frame Update override, since this method is already ticked every frame externally (see UpdateHover's own doc comment) and already has direct access to mapViewState/hotbarContent, the only two things that decision ever needed.</summary>
    /// <remarks>
    /// Rebuilt when the shown slot, whether it holds anything, or its ActivationBlocker changes, so the reason appears and
    /// clears while the popup stays open. Checking that costs a binding read and a blocker (TryGetSlotBlocker), not the
    /// summary text -- that is built only when the popup is actually shown or rebuilt. An open menu hides the summary.
    /// Giving it up here means it is shown again when the menu closes, even if a menu row's tooltip took its place.
    /// </remarks>
    private void UpdateSummary()
    {
        var slotToShow = _contextMenuController.IsOpen ? null : _mapViewState.HoverSlot ?? _mapViewState.ArmedSlot;
        var blocker = ActivationBlocker.None;
        var isBound = slotToShow is { } candidateSlot && _hotbarContent.TryGetSlotBlocker(candidateSlot, out blocker);

        if (slotToShow == _displayedSummarySlot && isBound == _displayedSummaryIsBound && blocker == _displayedSummaryBlocker)
        {
            return;
        }

        _displayedSummarySlot = slotToShow;
        _displayedSummaryIsBound = isBound;
        _displayedSummaryBlocker = blocker;

        if (slotToShow is not { } slot || !_hotbarContent.TryGetSlotSummary(slot, out var title, out var summary, out blocker))
        {
            _tooltipController.Hide(this);
            return;
        }

        _tooltipController.Show(this, _hotbarContent.GetSlotBounds(slot), PopupAnchor.North, PopupChrome.HotbarSummaryGap, SummaryMaximumSize, summary, title, ActivationBlockerText.RowsFor(blocker), useFixedWidth: true);
    }
}
