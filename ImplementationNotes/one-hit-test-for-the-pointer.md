# One hit test for the pointer (2026-12-27)

From a review of the input code against `bevy_picking` (2026-10-27, built by 2026-10-28), and the gaps found in it since.

- **No rewrite and no port.** What kept producing hit-test, popup and tap-versus-drag bugs was code that went around the one
  hit test, not the lack of a general picker. So everything goes through it instead: one hit test, one gesture
  (`PointerGesture`), clicks and drops that bubble up from the hit, and the map as a drop target.
  - Not built, because nothing reads more than the topmost element: a sorted stack of hits, `Pickable`-style flags
    (`IsHitTestable` covers it), map entities as elements.
- **Hit only what is drawn.** `Element.HitTestInsideChrome` passes a position to the children only inside the content area
  `Draw` clips a scrolled element to. Before, a row scrolled out of view was hovered and clicked through the title bar of a
  window that can't be moved (the Workshop's Inspector, Preview, Details).
- **Hover follows layout.** `RecalculateRectangles` changes `Element.TreeVersion` when a visible element's rectangle, header
  or content area really changed, so the hover is tested again under a still mouse. Every move, resize, re-tile and scroll
  goes through it, so no caller has to remember.
  - Cost: at most one hit test a frame, about 12.5 microseconds. With the mouse still (Release, seed 12345) layout caused
    none in 600 frames of walking, 600 with the inventory open, or 200 in each of three other menus.
  - An element that moved every frame would defeat the cache: fix that element, not the rule.
- **A held press is told whether it is a drag** (`HandlePressHeld`, from `PointerGesture.IsDrag`): latched at 4 px. Nothing
  measures a distance of its own.
- On the map, labels and sprites are one pick: IMPLEMENTATION-NOTES "Picking by the drawn sprite, outlines, silhouettes and
  item labels".
- Tests: `ScrolledViewportHitTests`, `HoverFollowsLayoutTests`, `PressHookDispatchTests`, `MapItemLabelsTests`.
