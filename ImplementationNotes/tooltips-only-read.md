# Tooltips are only to be read (2026-12-01)

- **`UiLayer.Tooltip` is the topmost layer**, above `User` and `ContextMenu`, so a context menu row's tooltip isn't hidden
  behind the menu. Menus must stay above drag feedback and cursor text, so those are now under a tooltip too. Most
  tooltips hide during a drag; the armed hotkey's summary doesn't, so a dragged item passes under it.
- **While a menu is open, only a tooltip for something in it is visible**, so none covers a menu it isn't for (the armed
  slot's summary was over that slot's own menu). `TooltipController` keeps any other as last shown, and shows it again
  once the menu closes; `UiInputController` has it check every update. It lays out a hidden tooltip without showing it
  first, because each change of `IsVisible` hit-tests the cursor again. A popup of its own (`ResourceBarHoverPopup`)
  reads `UiLayerStack.HasOpenMenu`. The hotbar also gives its summary up while a menu is open, so it comes back even
  after a menu row's tooltip has replaced it.
- **A tooltip added in menu mode is never a menu window**, or Escape would stop at it and leave the real one open.
- **Nothing in it is ever hit** (`UiLayerStack.HitTestLayersDescending` leaves it out). A menu row's tooltip can cover the
  rows below it, and they can still be hovered and clicked.
- **A tooltip has no controls, context menu or tooltip of its own** (`TooltipContentRule`). `UiLayerStack.Add` accepts
  only a `Tooltip`, or a plain `Window` or `TextWindow`, and throws if it has children, title buttons, `TooltipText` or
  `OnRightClicked`, or can be focused, moved, resized, closed or minimized. Until it leaves the layer, adding any of the
  first four to it throws. A tooltip that shows more than text hosts an `IElementContent` that draws itself, as
  `ResourceBarHoverPopup` does.
- **The rule follows the layer, not the name.** Item Details and Action Details open on hover too, but they are windows
  in `DynamicHud` with controls and tooltips of their own, so it doesn't apply to them.
- Tests: `TooltipLayerTests`, `HotbarControllerTests` and `PlayerHealthBarContentTests`.
