using Engine.Text;
using Microsoft.Xna.Framework;
using UIEngine.UI.Chrome;

namespace UIEngine.UI;

/// <summary>
/// Owns the single shared Tooltip instance every hover-popup consumer shows and hides through,
/// rather than each owning a private Tooltip.
/// Consumers keep deciding *for themselves*, on their own schedule, when to call Show/Hide (this
/// class does no polling or delay-gating of its own) -- the only thing this adds is an ownership
/// check on Hide, so one consumer's routine "nothing hovered" Hide() never hides what another is showing.
/// </summary>
/// <remarks>Tooltips are drawn over menus, so while a menu is open only one for something in it is visible. Any other is kept as its owner last showed it, and is visible again once the menu closes.</remarks>
public sealed class TooltipController
{
    private Tooltip _tooltip = null!;
    private UiLayerStack _layers = null!;
    private PopupOwnership _ownership;
    private bool _isForOpenMenu;

    /// <summary>Stands in for the graphics device's viewport, which a headless test has none of -- the same seam as ContextMenuController.ScreenBoundsOverrideForTests.</summary>
    internal Rectangle? ScreenBoundsOverrideForTests { get; set; }

    public void Initialize(ElementPoolService elementPoolService, UiLayerStack layers)
    {
        _layers = layers;
        _tooltip = elementPoolService.CreateElement<Tooltip>(null, new ElementOptions
        {
            Layout = new ElementLayoutOptions { RelativePosition = Vector2.Zero, MaximumSize = PopupChrome.HoverPopupMaximumSize, DisplayMode = ElementDisplayMode.WrapContent, IsVisible = false },
            Chrome = new ElementChromeOptions { ShowBorder = true, ShowTitle = true, CanUserFocus = false, CanUserClose = false },
        });
        _tooltip.Initialize();
        layers.Add(UiLayer.Tooltip, _tooltip);
    }

    /// <summary>
    /// Shows (or updates) the shared tooltip on owner's behalf, taking ownership of it -- always
    /// accepted regardless of who (if anyone) currently owns it, since a genuine new Show always
    /// means the previous owner's own content is no longer the right thing to display. maximumSize
    /// is required, not defaulted, because this Tooltip is shared across consumers that each want a
    /// different cap (a fixed-width summary, PopupChrome.HoverPopupMaximumSize for hovered cells) -- an implicit
    /// "whatever it was already set to" default would silently leak one consumer's sizing into
    /// another's call.
    /// </summary>
    /// <param name="isForOpenMenu">Whether it describes something in the open menu, the only kind visible while one is open.</param>
    public void Show(object owner, Rectangle target, PopupAnchor anchor, Vector2 gap, Vector2 maximumSize, FormattedText bodyText, FormattedText? titleText = null, IReadOnlyList<TooltipRow>? rows = null, bool useFixedWidth = false, bool isForOpenMenu = false)
    {
        _ownership.Take(owner);
        _isForOpenMenu = isForOpenMenu;
        _tooltip.SetMaximumSize(maximumSize);
        _tooltip.UseFixedWidth = useFixedWidth;
        _tooltip.PlaceNear(target, anchor, gap, bodyText, titleText, rows, ScreenBoundsOverrideForTests);
        UpdateVisibility();
    }

    /// <summary>Hides what is being shown while a menu it isn't for is open, and shows it again once none is.</summary>
    /// <remarks>UiInputController calls it every update, since an owner may call Show only when its content changes.</remarks>
    internal void UpdateVisibility()
    {
        if (_ownership.IsHeld)
        {
            _tooltip.IsVisible = _isForOpenMenu || !_layers.HasOpenMenu;
        }
    }

    /// <summary>
    /// No-op unless owner is the one currently showing -- this single check is what makes the
    /// stomping race structurally impossible. An unrelated consumer's own routine "nothing hovered"
    /// Hide() call can never clear a different consumer's still-active tooltip.
    /// </summary>
    public void Hide(object owner)
    {
        if (_ownership.TryRelease(owner))
        {
            _tooltip.Hide();
        }
    }
}
