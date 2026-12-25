using Microsoft.Xna.Framework;
using UIEngine.UI;

namespace Presentation.UI.Content;

/// <summary>
/// Pure decoration filling an unused slot in one of the trade window's own fixed-size grids
/// (InventoryGridContent.RebuildCells, only when tradeGridIsShopSide is set) -- signals "you can
/// still drop something here" without pretending to be a real, interactable cell. Never added to
/// InventoryGridContent's own _cells list (hover/selection/compare-state sync all iterate that
/// list, not this window's full ChildElements), and IsHitTestable is unconditionally false rather
/// than the usual _isVisible default, so it can never be hovered, clicked, dragged, or
/// right-clicked regardless of what UiInputController's hit-test does. It shows an overlay glow and
/// nothing else -- created with ShowBorder false and ContentColor Transparent, so there is no border
/// or background either.
/// </summary>
public sealed class EmptyTradeSlotCell(ElementServices services)
    : Element(services)
{
    protected override bool IsHitTestable => false;

    public override void Build(Element? parent, ElementOptions options)
    {
        base.Build(parent, options);
        SetOverlayGlow(true, Color.White, GlowMode.InteriorFade);
    }
}
