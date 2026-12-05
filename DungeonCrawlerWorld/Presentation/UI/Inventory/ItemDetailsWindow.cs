using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;

using Presentation.UI.Details;
using UIEngine.UI;

namespace Presentation.UI.Inventory;

/// <summary>
/// Single-item details popup -- shows whatever item ItemDetailsWindowController last opened,
/// updating in place rather than opening a second window (see that controller's own doc comment).
/// What it shows is ItemDetailsContent's, built section by section in DetailsSections' order;
/// the name row's buttons and the comparison colouring are the window's.
///
/// Every top-level child
/// tiles vertically via the host window's own ChildElementTileMode.Vertical (see
/// ItemDetailsWindowController.Open), the same convention InspectionWindowContent uses, rather
/// than manual Y math -- only the name row's own icon-beside-text layout needs an explicit
/// RelativePosition, within its own single non-tiled child Window.
///
/// DisplayMode.WrapContent (set by ItemDetailsWindowController.Open, not this class), not Fixed
/// -- this window's own height needs to track content, which varies a lot per item, and a
/// Fixed-mode window whose height shrinks between two Configure calls re-measures its children
/// against its own already-small content size instead of a stable outer budget on every
/// subsequent rebuild, silently clamping a later child's height to 0 once an earlier one's real
/// content pushed it far enough down the column -- confirmed by reproduction (Tags rendering on
/// top of Description). WrapContent's own Measure offers children the most its content area can be
/// within its MaximumSize instead, a stable budget, sidestepping that shrink-feedback loop entirely,
/// the same mechanism Tooltip already relies on for its own auto-height content. Since ContentSize is
/// therefore an *output* of Measure here, not a stable input, every row is built against an
/// explicit contentWidth passed into Configure (the player's own Inventory window's ContentSize.X)
/// instead of reading this window's own ContentSize.X the way InspectionWindowContent's Fixed-mode
/// host safely can.
/// </summary>
public sealed class ItemDetailsWindow(
    ElementServices services,
    EffectTextNames names,
    ActionStateView actionStateView,
    ActivationPreviews activationPreviews,
    IPlayerQuery playerQuery)
    : Window(services), IDetailsPopupWindow
{
    /// <summary>The stack id Configure is given for an item shown from its definition alone (a loot box reward whose stack is gone) -- there's no stack to compare, so Compare does nothing.</summary>
    public const uint NoStackInstanceId = 0;

    private readonly ItemDetailsContent _content = new(services, names, actionStateView, activationPreviews, playerQuery);

    private ItemDefinition? _definition;
    private float _contentWidth;
    private bool _childrenReady;
    private int _currentEntityId;
    private uint _currentStackInstanceId;
    private DetailsMode _displayedMode;

    /// <summary>Settable late-bound: the "Compare" button's action, with the item shown -- no button when unset (the Workshop).</summary>
    public Action<int, uint>? OnCompareRequested { get; set; }

    /// <summary>Settable late-bound: the mode the player chose (ItemDetailsWindowController's setting); unset, the window is advanced, as the Workshop's details are.</summary>
    public Func<DetailsMode>? ChosenMode { get; set; }

    /// <summary>Settable late-bound: the mode button's action -- no button when unset.</summary>
    public Action? OnModeToggleRequested { get; set; }

    /// <summary>The mode the window shows: the chosen one.</summary>
    public DetailsMode ShownMode => ChosenMode?.Invoke() ?? DetailsMode.Advanced;

    /// <summary>The mode button's label: the mode it switches to.</summary>
    public static string ModeButtonLabel(DetailsMode shownMode) => shownMode == DetailsMode.Simple ? "Advanced" : "Simple";

    /// <summary>Settable late-bound: called at the end of every Update -- ItemDetailsWindowController's placement and close-on-leave check.</summary>
    public Action? OnUpdated { get; set; }

    /// <summary>Where the shown item's shop pricing comes from -- the grid it was hovered in -- or null; its rows show while a shop is open.</summary>
    public IItemShopPricingSource? ShopPricing => _content.ShopPricing;

    /// <summary>
    /// Safe to call both before the first Initialize (a brand-new window -- the real build is
    /// deferred to OnChildrenInitialized) and afterward, on an already-open window now showing a
    /// different item (rebuilds immediately in that case). contentWidth is the target width every
    /// row is built against -- see this class's own doc comment for why it can't just be read
    /// from this window's own ContentSize the way a Fixed-mode host safely could. entityId/stackInstanceId are this exact stack's own identity --
    /// so the Compare button (if this instance has one) invokes OnCompareRequested with the
    /// item currently shown, and the blocker and shop pricing are read for it. shopPricing is the
    /// grid it was hovered in, or null.
    /// </summary>
    public void Configure(int entityId, uint stackInstanceId, ItemDefinition definition, float contentWidth, IItemShopPricingSource? shopPricing = null)
    {
        _currentEntityId = entityId;
        _currentStackInstanceId = stackInstanceId;
        _definition = definition;
        _contentWidth = contentWidth;
        _content.Configure(entityId, stackInstanceId, definition, shopPricing);

        if (_childrenReady)
        {
            Rebuild();
        }
    }

    /// <summary>Rebuilds when the reason the player can't use the shown item appears, changes or clears -- arms destroyed, mana spent -- when its shop pricing changes, when the mode is switched, or when the player's modifiers or ability scores change what its values are when used, while the window stays open.</summary>
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime);

        if (_childrenReady && _definition is not null &&
            (_content.HasChanged() || ShownMode != _displayedMode))
        {
            Rebuild();
        }

        OnUpdated?.Invoke();
    }

    protected override void OnChildrenInitialized()
    {
        base.OnChildrenInitialized();
        _childrenReady = true;

        Rebuild();
    }

    private void Rebuild()
    {
        ElementPoolService.CloseAllChildren(this);

        if (_definition is null)
        {
            return;
        }

        _displayedMode = ShownMode;
        _content.Refresh();

        // _contentWidth is the target OUTER width this window should end up matching (see this
        // class's own doc comment) -- since this window is WrapContent (grows to fit its rows plus
        // ContentPadding on both edges, not the reverse), rows themselves must be sized to
        // _contentWidth minus that padding, or the window would end up ContentPadding*2 wider than
        // the caller actually asked for.
        var width = _contentWidth - ContentPadding.X * 2;

        var column = new DetailsColumn(_displayedMode, ComparisonLineStyles.Plain, ComputeButtons());
        foreach (var section in DetailsSections.InOrder)
        {
            _content.Build(section, this, width, column);
        }
    }

    /// <summary>The buttons the name row carries, left to right: Compare (for a stack that can be compared) and the mode button.</summary>
    private List<(string Label, Action OnClicked)> ComputeButtons()
    {
        var buttons = new List<(string Label, Action OnClicked)>(2);
        if (OnCompareRequested is { } compare && _currentStackInstanceId != NoStackInstanceId && _definition!.Activator is not null)
        {
            var entityId = _currentEntityId;
            var stackInstanceId = _currentStackInstanceId;
            buttons.Add(("Compare", () => compare(entityId, stackInstanceId)));
        }

        if (OnModeToggleRequested is { } toggleMode)
        {
            buttons.Add((ModeButtonLabel(_displayedMode), toggleMode));
        }

        return buttons;
    }
}
