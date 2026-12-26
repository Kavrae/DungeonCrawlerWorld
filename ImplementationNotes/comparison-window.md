# Comparison window (2026-12-05)

**One window, built from the details content.** Item Details and Action Details have no comparison mode. What they show
is content any host builds a section at a time (`IDetailsContent`: `ItemDetailsContent`, `ActionDetailsContent`;
`DetailsSection` in `DetailsSections.InOrder`; `Build(section, host, width, DetailsColumn)` builds nothing for a section
it lacks). The details windows build every section into themselves; `ComparisonWindow` builds each section into a row
of columns.
- **Columns.** One baseline and one or more compared (`ComparisonColumn`: content, or a message in its place, under an
  optional title; a title row only when a column has one). The game compares one column at a time; the Workshop's
  Compare Previews compare Draft and Unsaved against Master (`ContentEditingTab.DetailsContentOf`, `ShowsTopRow` off).
- **Sections line up; lines within a section don't.** Each section row is as tall as its tallest column, so every
  section starts at the same height in every column. A section no column has takes no row. Lines aren't paired by key:
  pulling them out of their groups would stop each column reading as its details window.
- **The baseline is plain; each compared column is numbered and marked against it** (`ComparisonLineStyles`, one per
  compared column, `SetBaseline` from the baseline's definition and preview in the mode shown). Every line keeps its
  own text colours (damage types and status effects are coloured, so better and worse can't be a colour); its suffix is
  its difference in both directions, never the advanced change, and a narrow column before it (`MarkColumnWidth`)
  holds a green plus or a red minus level with each better or worse line (`LineStyle.Mark`, `ComparisonMark`, carried
  on the line as its `Tag`, drawn in `DrawContent`). Nothing for an equal or uncomparable line, nor with no baseline
  content. A line the baseline lacks is better unless `ItemComparisonStat.ValueWhenAbsent` makes it comparable: a
  cooldown, a windup or an action lock against none is worse.
- **Both modes.** The window's mode button switches the session's one setting (`ShellServices.DetailsMode`); both
  sides follow it. Tooltips are each side's own, breakdowns included.

**Compare mode** (`ItemComparisonController`, `ActionComparisonController`, one `ComparisonWindowController`):
- Compare (a details popup's button or a cell's option) closes every details popup and opens the window with the
  anchor on the left and the right saying how to choose. Starting one compare mode ends the other.
- **Hover previews, click chooses.** A comparable cell (the same activator type) previews on the right at once; a click
  keeps it; when the grid that previewed hovers nothing the chosen one comes back (`IDetailsPopup.TryPreview`/
  `EndPreview`/`Choose`, through `HoverDetails`), so the player can cross to the window's tooltips. Anything else is
  greyed, under the refusal cursor, with only its name. No details popup opens while comparing.
- It ends on Stop Comparison, the window's close button, a right press, Escape, or the window holding the anchor
  closing. A side whose stack goes keeps its definition; a chosen one that is gone is let go at the next hover-out.

**Placement** (`ComparisonLayout.Plan`, pure; numbers in `ComparisonChrome`). Laid out once as compare mode starts and
never re-laid on a hover or click, so nothing moves under the pointer:
- The open grid windows -- the Inventory, the loot window, the trade window and the shop, in their order on screen; for
  actions the Actions window -- go in one row along the top of the usable area (right of the sidebar, above the
  hotbar fully expanded), centred, each its own width and shrunk to the height left above the comparison's budget
  (`HeightBudget` 500, the worst built-in pair with its top row) in whole icon rows, never fewer than
  `MinimumGridRows` (3; at 1600x900, 229 px). One the row has no room for is left where it is; the anchor's window is
  always taken.
- The Comparison window goes centred below, a `Gap` under the row, and grows downward to the hotbar, scrolling past it.
- Each grid window holds a locked, scrolling `TemporaryPlacement` (`Element.PlaceTemporarily`): no move or resize
  meanwhile, a scrollbar when its content no longer fits, widened by the bar's thickness and the row planned again so
  its grid keeps its width. The anchor's cell is brought into view. A shop or loot window that gains a row meanwhile
  resizes only its grid (`Element.IsTemporarilyPlaced`) and fits itself afterwards.
- Ending the comparison any way disposes every placement: each window is back exactly where and as big as it was. A
  window closed meanwhile is let go (its placement ended with it, never written to the pooled element after).
- `ComparisonSizeMeasurementTests` opens the real window on every built-in comparable pair in both modes and fails one
  taller than the budget. Not covered: a live player's status lines and a shop item's Shop section, which can push a
  pair past it (the window then scrolls).

**Recording and restoring a placement is UIEngine's, for any element** (`ElementPlacement`, `CapturePlacement`/
`RestorePlacement`, `TemporaryPlacement`; `ElementPlacementTests`): position, display mode (and the one a minimized
element restores to), Fixed size, minimum, authored maximum, `CanUserMove`/`CanUserResize` and vertical scrolling --
never content (the scroll offset, focus, tree order). A restore is one layout pass; a root is kept on screen. One
temporary placement per element at a time (a second throws); `MoveTo` re-places without re-capturing. A tiled child's
position is restored but tiling decides it.
