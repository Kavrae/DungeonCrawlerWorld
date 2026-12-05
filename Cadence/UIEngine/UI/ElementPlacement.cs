using Microsoft.Xna.Framework;

namespace UIEngine.UI;

/// <summary>Everything that decides where an element sits and how big it is, whether the user may change that, and whether it scrolls vertically: what Element.CapturePlacement records and Element.RestorePlacement puts back.</summary>
/// <remarks>
/// Nothing about content: the scroll offset, focus and tree order are not placement. A position means something only where
/// the parent doesn't place its children itself -- a root, or a Floating parent's child; a tiled child's position is
/// recorded and restored too, but tiling decides where it ends up.
/// </remarks>
/// <param name="FixedSize">The size a Fixed element takes (Element.OriginalSize); kept whatever the display mode, so a minimized element restores to it.</param>
/// <param name="PreviousDisplayMode">The mode a minimized element goes back to (Element.PreviousDisplay).</param>
/// <param name="AuthoredMaximumSize">The author's cap, or null for none (the screen).</param>
public readonly record struct ElementPlacement(
    Vector2 RelativePosition,
    ElementDisplayMode DisplayMode,
    ElementDisplayMode PreviousDisplayMode,
    Vector2 FixedSize,
    Vector2 MinimumSize,
    Vector2? AuthoredMaximumSize,
    bool CanUserMove,
    bool CanUserResize,
    bool CanUserScrollVertical,
    ScrollbarVisibility ScrollbarVisibility);
