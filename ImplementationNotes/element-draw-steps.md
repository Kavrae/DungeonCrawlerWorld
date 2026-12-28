# Element draw steps: one order for every element (2026-12-25)

Replaced TODO.md "Separate the drawing of backgrounds, borders, content and titles across UI
elements".

- **`Element.Draw` isn't virtual.** Every element draws in one order: border, glow, header fill, header, background, highlights under the
  content, content, children, overlay fill, overlay glow, highlights over the content, labels, scrollbars, tooltip indicator, focus border.
  An element says what a step shows through that step's own member, and `DrawContent` draws only its content.
  - Before this, the focusable controls drew their focus border in overrides of `Draw`, so a focused control that was hidden still showed it.
- **Highlights are asked for, never held** (`ElementHighlight`: a fill, an outline or a glow; `AddHighlightsUnderContent`,
  `AddHighlightsOverContent`). They are worked out from the element's state at each draw, into one list the render service reuses, so none
  can outlive its state or come back from the pool. `SetGlow` and `SetOverlayGlow` stay for a glow switched on once or pulsing, which needs
  its clock.
  - Fills, outlines and inward glows lie inside the border, which stays crisp; outward glows start at the outer edge.
  - Highlights are data, so tests check them with no graphics device. The order inside `Draw` isn't tested, only looked at.
- **Text over an icon is above every glow.** A hotbar slot's key, costs, count and countdown are `DrawLabels` (with `HasLabels`); a grid
  cell's highlights are all under its content, so its text already is.
- **The grids share one set of highlights** (`GridCellHighlights`), whatever the cell shows.
- **A click on a border is a click on the element.** `HandleClick`, `HandlePress` and `HandleDoubleClick` move a point on the border to the
  nearest one inside, so nothing is told of a position outside its own content. A window's resize edge is found first.
- **Content starts on a whole pixel** (`ContentDrawOrigin`, 2026-12-28), the one its background starts on. A dragged scrollbar scrolls by parts of a
  pixel, and content drawn there landed a pixel below the focus border around it (a tree row's checkbox).
- **Still content:** `ToggleActiveMarker` (it marks the icon, not the cell), the rows of `ListView`, `Dropdown` and `Tooltip`, whose
  backgrounds their owner draws, `Toggle`'s checkbox, `ColorField`'s swatch and `SplitPane`'s splitter.
  `GlowsAreDrawnByElementStepsArchitectureTests` names the only callers of `GlowRenderer.Draw`.
- **A count and a key look the same on a slot and a cell.** `ItemIconRenderer.QuantityFontFor` with `DrawQuantityBadge`, and
  `HotkeyKeyLabel`, are the only sizes and places. The count's left edge is the key's (`HotkeyKeyLabel.Padding`), and it stands clear of the
  bottom edge's inward glow. An item's cost is at the bottom right, since its count is at the left; an action's is at the left.
- **The wider inventory** (968 px) takes most of a 1600 px screen:
  - `TradeWindowRow` lays the inventory, the trade window and the shop out as one row, narrowing the inventory
    until they fit (one column of icons on a 1600 px screen); a trade closes the inventory, so nothing puts it back.
  - A comparison narrows the widest grid window when that lets all of them into its row (`ComparisonLayout`).
  - A shop or loot window is placed once it has fitted itself, by its own size (`TargetedWindowLifecycle`).

**Measured** (windowed Release, seed 1, frames 600-2400, 4 runs a side, alternating, against the commit before). Temporary copies of both
builds kept simulating with the Inventory window open in Icon view, holding 60 more full stacks than the player starts with. Median
milliseconds a frame of processor time, with the runs' range; the graphics card wasn't measured:

| | Before | After |
|---|---|---|
| Whole UI draw (`Shell.Draw`) | 0.381 (0.378-0.436) | 0.397 (0.377-0.419) |
| Inventory window | 0.105 (0.099-0.111) | 0.099 (0.090-0.108) |
| Hotbar, sidebar and what else draws above the menu dim | 0.031 (0.031-0.035) | 0.036 (0.033-0.037) |

- **No cost past the spread between runs.** The hotbar may cost 0.005 ms more; its ranges overlap. So the extra virtual calls stay as they
  are, with no flag to skip them.
- The after build has the wider inventory window too. Every run held 60 fps.
