# Scrollbars

- **Visibility**: `ScrollbarVisibility` on `ElementChromeOptions`, `Auto` by default. A bar shows on an
  axis only while that axis is scrollable and overflowing (`MaxScrollOffset` > 0.5 px). `Hidden` still
  scrolls with the wheel but never draws or reserves anything: MapWindow (its camera is its own
  scroll), Tooltip (forces `CanUserScrollVertical` as a render-path workaround) and TabbedContent's
  tab strip (too short for a bar; see TODO.md "Scroll buttons for narrow content").
- **Gutter, only while shown**: a shown bar takes `WindowChrome.ScrollbarThickness` (8 px) out of
  `ContentSize` along the right/bottom of the content background, so content reflows instead of
  being covered. Rejected: overlay (covers the rightmost grid cells/text) and an always-reserved
  gutter (wastes space on windows that fit, doubles up on the nested Inventory body/grid pair).
- **Settle loop** in `Element.Measure`: size, measure children, recompute scroll bounds, and
  re-measure if `Auto` now wants a different bar state -- at most once more per axis (Debug.Fail
  past that). It converges because content only grows as its width shrinks.
  - Changes found outside `Measure` (a child added, removed, shown, hidden, resized or moved:
    `OnChildLayoutChanged`) go through `SettleScrollbarsOutsideMeasure`. It does nothing inside the
    element's own `Measure` (`_measureDepth`), and defers to the end of an open `BeginLayoutBatch`.
  - WrapContent: a capped WrapContent element (a `TextWindow`, or any element whose children reach its
    cap) scrolls. It adds the gutter within its own `MaximumSize`.
- **`ContentResized`**: raised at the end of `Measure` whenever `ContentSize` changed. A gutter
  changes `ContentSize` without `CurrentSize`, so `Resized` misses it. Anything moving or
  resizing its children to fit `ContentSize` listens to it.
- **Content that recreates its children for `ContentSize` goes through `ContentRebuild`** (2026-12-27), never a
  `ContentResized` handler of its own: `InventoryGridContent`, `ActionGridContent` and `LootboxResultsContent` do. Adding
  the children can add the scrollbar, which raises the event in the middle of the build. The class owns the subscription,
  the guard and the layout batch: a request during a pass runs another after it, never inside it. A guard on the event
  alone would miss a build started any other way (`Initialize`, a changed version), which is how the Actions window overflowed
  the stack with more cards than fit.
- **Input**:
  - `ElementDragInteractionKind.ScrollThumb`/`ScrollTrack` carry an `ElementInteraction.ScrollbarPart`.
  - Thumb drag is measured from the offset at press (`Element.DragScrollbarThumb`).
  - Track press pages one visible length toward the cursor. Held, it repeats after 0.4 s every
    0.05 s, only in the press's own direction, so rounding can't make it page back and forth.
  - Precedence: an element's own bars before its children. A bar inside a resizable ancestor's
    10 px resize band wins over resize (`TryHitTestScrollbar`), except in the corners.
  - A bar press raises the window but never changes focus or fires a click.
  - Hover and pressed thumb colours are in `WindowPalette`. The cursor over a bar is Arrow, TextBox
    included.
- **Wheel**: vertical by default. Horizontal when the element only scrolls horizontally, when Shift
  is held, or over its horizontal bar -- each only if horizontal scrolling is allowed at all.
- **Not planned**: keyboard scrolling (PageUp/PageDown/Home/End), arrow buttons on bars.
