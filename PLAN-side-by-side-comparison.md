# Plan: side-by-side comparison in one window

Goal: comparing two items or two actions opens one Comparison window -- a column each, the sections lined up across
from each other -- in place of today's pinned details window plus a second popup kept below it. It replaces the TODO
item "Side-by-side comparison in one window" (TODO.md, Medium Priority).

Status: **complete 2026-12-05.** Decisions settled 2026-12-05; Phase 1 (measure) reviewed; Phases 2-6 built, each
checked by the user (Phases 4 and 5 changed after review); wrap-up done (IMPLEMENTATION-NOTES "Comparison window",
CLAUDE.md, the TODO item removed).

## What the code does today

- **Two windows per comparison.** `ItemComparisonController` / `ActionComparisonController` pin the anchor's details
  window beside the window holding it (`DetailsPopupController.PinBeside`) and open a *second*
  `ItemDetailsWindowController` / `ActionDetailsWindowController` instance as the comparison popup, kept below the
  anchor through `FixedPosition` and `closesWhenPointerLeaves: false`. Each window colours its lines against the other
  (`UpdateComparedAgainst`), so both sides are coloured.
- **The details windows carry comparison flags**: `AlwaysSimple`, `IsComparing`, `OnStopComparisonRequested`,
  `_comparedAgainst`, and a `ShownMode` that forces Simple while comparing. Comparison is always simple
  (`ItemDetailsModeSetting` remarks; IMPLEMENTATION-NOTES "Item Details: simple and advanced modes").
- **`ComparisonLineStyles` ranks against any number of others** (best of the others, `ItemComparisonHighlighting`)
  because the original design allowed 2+ items. Better lines get "(+53)"; Worse lines get no number.
- **One `LineStyle.Suffix` slot** holds either advanced mode's change ("(+7)", from the player's modifiers) or the
  comparison difference -- which is why comparison had to be simple.
- **Every section builder already takes a host `Window`** (`ActivatableDetailsSections.Build*Section(Window host, ...)`)
  and a `Func<ItemComparisonStat, LineStyle>`. Only `ItemDetailsWindow.Rebuild` / `ActionDetailsWindow.Rebuild` decide
  the order and the item-only sections (status lines, Opens into, gold, shop, restrictions).
- **The Workshop's Compare Previews** (`ContentEditingTab.ShowComparePreviews`) already has the shape this plan wants:
  Master is the uncoloured baseline, Draft and Unsaved are each coloured against master only -- three columns side by
  side, but its sections don't line up.
- **Sizes** (IMPLEMENTATION-NOTES "One screen"; `InventoryChrome`): game window 1600x900; the Inventory and Actions
  windows are 613x455; a details window is the source window's width (613); the tallest built-in item is 456 px; a
  stacked pair of Wands of Fireball is about 886 px (so one is about 443 in simple).

## Decisions (settled 2026-12-05)

### 1. A separate Comparison window, built from the details windows' content -- not a comparison mode on them

The details windows don't get a comparison mode. Instead, what they show is lifted out of the windows into content
that any host can build, section by section, in one of three column roles. Item Details, Action Details and the new
Comparison window are each a thin host over it.

Why not a mode on the details windows:
- **Different lifecycle.** A details window is a hover popup: it follows the cursor, closes when the pointer leaves,
  and is one thing at a time. The comparison is pinned, lasts until stopped, and holds two things. Today's flags
  (`AlwaysSimple`, `IsComparing`, `FixedPosition`, `closesWhenPointerLeaves`, `PinBeside`) are exactly the cost of
  forcing the second lifecycle into the first; a mode would keep all of them.
- **Different shape.** Two columns, a header per column, rows padded to line up, one mode button and one Stop
  Comparison for both sides. None of that belongs in a one-column popup.
- **The future uses want a window that takes two subjects, not an inventory hover.** Equipment compares the equipped
  item with a candidate and offers Equip on one side; crafting compares the current item or spell with the modified
  one, which isn't in any inventory. Both are "baseline + compared, side by side, with per-side buttons", which is the
  Comparison window with a different supplier -- not Item Details in a mode.

Why not two separate, duplicated windows: the user's requirement is that each side is "almost identical to the
current details windows", so the sections must be the same code, not a copy. Sharing the content (rather than the
window) gives that.

The shape:
- `DetailsSection` (enum, in order): Header (icon, name), Status ("Active", blocker, "Cooling down"), Effects, Cost,
  Activation, Resources, OpensInto, Description, Gold, Shop, Tags (an item's restrictions, then the tags: they share
  one divider, so they are one section).
- `ItemDetailsContent` and `ActionDetailsContent` (Presentation/UI/Details): what `Rebuild` does today, split by
  section -- `Build(DetailsSection, Window host, float width, DetailsColumn column)`, building nothing for a section
  it lacks -- plus the change checks the windows' `Update` runs today (blocker, cooldown, toggle, preview stamp, shop
  rows), as one `HasChanged()`.
- `DetailsColumn`: the mode, the role, and the baseline's stats when the role is Compared.
  - `Single` -- a details window: lines as today, advanced mode's change suffix included.
  - `Baseline` -- the left column: no colour judgement and no suffix at all (keyword colours stay: they are text, not
    judgement).
  - `Compared` -- the right column: coloured and numbered against the baseline (Decision 3).
- `ItemDetailsWindow` / `ActionDetailsWindow` keep their names and popup lifecycle and build every section in order
  as `Single`. Their comparison members (`AlwaysSimple`, `IsComparing`, `OnStopComparisonRequested`,
  `comparedAgainst`, `UpdateComparedAgainst`) are deleted, and so are `DetailsPopupController.PinBeside`,
  `FixedPosition` and `closesWhenPointerLeaves` once nothing uses them.

### 2. Sections line up; lines within a section don't (confirmed)

The Comparison window is a column of section rows. Each row holds a left cell and a right cell, both built for that
section; the row is as tall as the taller cell, so the next section starts at the same height on both sides. A section
neither side has makes no row; a section only one side has leaves the other cell blank at that height.

Line-by-line alignment (the old TODO's "matching lines on one row by `ItemComparisonStat.Key`") is not done: a
section's lines are grouped (cost's turn-on/upkeep groups, an aura's sub-section, advanced Activation's lines beside
the schematic), and pulling lines out of their groups to line them up would make each column stop reading as the
details window it is meant to match. Within a section the colours already say which line is better.

### 3. Colours and numbers: the right column only, always numbered, in both modes

- The left column is plain. The right column is coloured against the left.
- **Exactly one baseline.** `ComparisonLineStyles` takes the baseline's stats and resolves a right-hand line against
  them; the list of others, "best of the others" and `ItemComparisonHighlighting`'s many-way ranking go.
- **Both directions get a number** on the right: Better green "(+53)", Worse red "(-3s)". Today a Worse line shows
  none because the other window showed the Better side's number; with the left side plain, the right is the only place
  a difference can be read. Ties and unranked lines stay plain. A line only the right has is green with no number
  (unless `ValueWhenAbsent` makes it comparable -- a cooldown against none is Worse, "(+2s)").
- **The "(+x)" in a comparison is always the difference, never the bonus.** In both columns, in both modes, the
  advanced change suffix is not drawn. The line's tooltip is unchanged -- "Base" and each step, the same breakdown
  details shows -- so the bonus is still one hover away.
- **Simple and Advanced both compare.** The Comparison window has its own mode button, reading and toggling the same
  session setting as Item Details and Action Details (`ShellServices.DetailsMode`), and both columns follow it. The
  rule "Comparison is always simple" is retired (IMPLEMENTATION-NOTES and the `ItemDetailsModeSetting` remarks).
- Advanced Activation's target schematic is drawn in each column at the column's width; its labels are lines like any
  other and are coloured on the right.

### 4. Lifecycle

- **Compare** (Item Details' or Action Details' button, or an item's or action's "Compare" option) closes every open
  details window -- Item Details and Action Details, hover or pinned -- and opens the Comparison window with the
  anchor on the left and the right column empty, saying "Hover an item to compare" / "Hover an action to compare".
- **Hover previews, click chooses** (confirmed). While comparing, hovering a comparable cell shows it on the right;
  clicking it keeps it there. When the pointer leaves the grid without a click, the right column goes back to what was
  last clicked (or the empty message). So once a side is chosen, the player can move to the Comparison window and hover
  its tooltips without the comparison closing or a cell crossed on the way replacing the right side. Nothing about the
  pointer being over the Comparison window, or away from every window, closes it. It also matches the details popups'
  own "hover shows, click selects" (memory: Hover Item Details).
- Cells compare mode can't compare stay greyed with the refusal cursor (`IsComparable`, `IsRefusedAt`,
  `ComparisonInputHandler`), and no details popups open while comparing -- as now.
- **It ends** on Stop Comparison (the window's name row), the window's close button, a right press, Escape, or the
  window it was opened from closing. Starting an item comparison ends an action comparison and the reverse
  (`OnComparisonStarting`) -- there is one Comparison window.
- **A line only the left side has** stays plain on the left with nothing on the right (confirmed): the right's loss
  reads as absence, and neither column gains lines its details window wouldn't show.
- **A side whose stack goes** (a potion drunk, an item dropped) keeps showing its definition; only its Status section,
  which needs the stack, goes empty. A right-side item that is gone is no longer "clicked" and the right goes back
  to the empty message on the next hover-out.
- Items compare with items, actions with actions, by the same activator type, as today.
- Each item side keeps its own shop pricing (the grid it came from), so the Shop section is per side.

### 5. Placement: the grid windows shrink and sit above, the comparison below -- both centred

Decided 2026-12-05. At full size the stacked layout doesn't fit 1600x900 (Inventory 455 + gap + a pair up to ~456 is
~920 before the hotbar), and two 613-wide columns beside the source window are ~1860 wide. So while comparing, the grid
windows take a **comparison height** instead of their own:

- **Columns keep the details width** (613, `InventoryChrome.WindowWidth`): each side reads exactly as the details
  window it matches. The Comparison window is two columns plus a gap, ~1240 wide, centred horizontally.
- **The grid windows shrink to fit above it.** As compare mode starts, each open grid window of the compared kind --
  for items the Inventory and whichever loot, shop or trade window is open beside it; for actions the Actions window --
  is remembered (position and size), set to `ComparisonChrome.GridWindowHeight`, and the shrunk windows are laid in one
  row along the top, centred horizontally (Inventory and a shop side by side are ~1240, the Comparison window's width).
  The Comparison window goes below them, centred, its top a gap under the row.
- **Shrunk, a grid window is still a whole window**: its tabs, search and filter rows stay, and the grid scrolls (it
  already does) to show fewer rows -- at least `ComparisonChrome.MinimumGridRows` (Phase 1 picks it; three icon rows is
  the target). The anchor's cell is brought into view (`Element.BringIntoView`). Moving and resizing those windows is
  locked while comparing, so the layout can't be broken mid-comparison and restoring is never a guess.
- **When comparison ends** (any of Decision 4's ways) every shrunk window goes back to the position and size it had --
  the player's own, untouched. A window that closes while comparing ends the comparison if it holds the anchor, and is
  simply forgotten otherwise.
- **The comparison height is what's left**: screen height minus the hotbar and HUD rows the windows must not cover,
  minus the comparison's height budget, minus gaps -- in whole rows, never under the minimum. It is laid out once, as
  compare mode starts, and never re-laid on hover or click; the Comparison window keeps its top and grows downward
  with the right side (Phase 1 results).
- **Recording a placement and putting it back is UIEngine's, for any element** (Decision 7), not something the grid
  windows do for themselves. The comparison applies a temporary placement to each grid window and disposes it when it
  ends; the windows know nothing about comparison except bringing the anchor's cell into view. The layout is one pure
  planner (`ComparisonLayout.Plan(screen, reserved areas, comparison size, grid windows)` -> rectangles), tested
  without windows.
- If even at the minimum grid height a built-in pair doesn't fit, the Comparison window scrolls vertically as a last
  resort and the pair is listed in the notes.

### 6. One window for items and actions, and room for equipment and crafting

- `ComparisonWindow` (Presentation/UI/Details) takes two `IDetailsContent` (an item's or an action's) and knows
  nothing about grids, shops or hover. `ComparisonWindowController` owns its lifecycle and placement.
- `ItemComparisonController` and `ActionComparisonController` stay (eligibility and hover routing differ) and both
  drive the one `ComparisonWindowController`.
- **Seams for later, not built now:** each column's header can carry buttons (Equip), and the window takes a title
  per column ("Equipped" / "Candidate", "Current" / "Modified"). Equipment and crafting supply the subjects their own
  way; nothing about them is built in this plan.
- The Workshop's Compare Previews moves onto the same section-aligned layout (Phase 5): Master as Baseline, Draft and
  Unsaved as Compared, which is exactly what it does today, now lined up. This is the only place with more than one
  Compared column, so the layout takes "one baseline, one or more compared"; the game always passes one.

### 7. Any element's placement can be recorded and restored (UIEngine)

Requested 2026-12-05: the record-and-return used for the grid windows must work for any UI element, for later
features. It goes in UIEngine (`Cadence/UIEngine/UI`), names no game concept, and is tested in `Tests/UIEngine`.

- **`ElementPlacement`** (readonly record struct): everything that decides where an element sits and how big it is,
  and whether the user may change that -- `RelativePosition`, `DisplayMode` (with the mode a minimized element
  restores to, `PreviousDisplay`), the Fixed size, `MinimumSize`, the authored `MaximumSize` (or none), `CanUserMove`,
  `CanUserResize`. Nothing about content: scroll offsets, focus and tree order (`RaiseToFront`) are not placement.
- **`Element.CapturePlacement()`** returns it; **`Element.RestorePlacement(in ElementPlacement)`** puts all of it back
  in one layout pass -- through `SetBounds` / `SetDisplayMode`, so `MeasureAndArrange` and the parent's
  `OnChildLayoutChanged` run as for any other change (CLAUDE.md "Sizing": never around them), and `Moved`/`Resized`
  fire once. A plain value, so a feature may also keep one for as long as it likes (a "remember this layout" later).
- **`TemporaryPlacement`** (`Element.PlaceTemporarily(position, size, locksUserPlacement)`, returning a handle,
  `IDisposable`): captures the placement, makes the element Fixed at the given bounds -- lowering `MinimumSize` only as
  far as the new size needs, and turning off `CanUserMove`/`CanUserResize` when asked -- and restores the captured
  placement on `Dispose`. The handle can move the element again while it lasts (`MoveTo(position, size)`: the
  comparison's re-lay) without re-capturing, so what is restored is always what the player had.
  - **One at a time per element**: a second `PlaceTemporarily` on an element that already holds one throws (a feature
    stacking on another's is a design error, not something to resolve silently).
  - **An element that closes while placed** (pooled, so its state is reset for reuse) ends the handle without
    restoring: the handle listens to `Closed` and `Dispose` afterwards does nothing. A restore never writes to a
    pooled element someone else now holds.
  - **The screen may change between capture and restore** (a resolution change): the restored position is clamped on
    screen for a root (`RectangleClamp.ClampInside`), as a window placement is anywhere else.
- **Position means something only where the parent doesn't place children itself**: a root or a `Floating` parent's
  child. A tiled child's position is captured and restored too, but tiling decides it; the doc comment says so and a
  test holds it.
- Tests (`ElementPlacementTests`): capture and restore round-trips every field, including a Minimized window and one
  with no authored maximum; a temporary placement shrinks below the original minimum and restores it; move and resize
  are refused while locked and allowed after; `MoveTo` then `Dispose` restores the original, not the intermediate;
  the parent is told once per change (a scrolling parent's range follows); a second `PlaceTemporarily` throws; closing
  the element ends the handle and `Dispose` writes nothing; a root restored after the screen shrank stays on screen.

## Phases

Each phase ends with a build, the tests, and an in-game check (CLAUDE.md "UI changes"), then a stop for review.

### Phase 1: measure

- A test-side measurement (Tests/Presentation, beside `DetailsWindowsTests`): build every built-in item and every
  built-in action in both modes at the 613 column width and record each section's height. From that, for every
  same-activator-type pair, the Comparison window's height: the sum over sections of the taller side, plus the name
  row, column headers and chrome.
- The grid windows' fixed parts (title, tabs, search, filter chips, currency row) and one icon row's height, so the
  height of a grid window showing N rows is known; and the hotbar, sidebar and any HUD the row and the comparison must
  not cover.
- Output: a short table in this plan -- per mode, the worst pair and its height, and the grid height left above it --
  then `ComparisonChrome.GridWindowHeight`'s rule, `MinimumGridRows`, and the answer to Decision 5's re-lay question
  (re-lay on every hover, or size for the anchor and clicked side only). **Stop for the user's review before Phase 2.**

Checks: the table covers both modes, items and actions; the worst pair is named; at the chosen minimum the grids show
at least that many rows for every built-in pair, or the exceptions are listed.

#### Phase 1 results (2026-12-05)

Measured by `ComparisonSizeMeasurementTests` (Tests/Presentation; it reports, it doesn't assert yet -- Phase 5 turns
it into the fit check) with every built-in item and action at the 613 column width, no player (definitions' own
values), and a temporary run over `ItemWindowCoordinatorTests`' harness for the grid windows. `TextDivider.Text`
(UIEngine) was added so a test can tell sections apart by their divider's label.

Comparison window height, sections lined up, before the window's own top row (column titles, Stop Comparison, mode
button: about 40 more):

| Kind, mode | Pairs | Tallest single | Worst pair (aligned) |
| --- | --- | --- | --- |
| Items, Simple | 93 | Wand of Fireball 364 | 356: Volatile Concoction / Hotkey Expansion Potion |
| Actions, Simple | 51 | Fireball 356 | 358: Toxic Aura / Dodge |
| Items, Advanced | 93 | Wand of Fireball 424 | 416: Volatile Concoction / Hotkey Expansion Potion |
| Actions, Advanced | 51 | Toxic Aura 406 | 446: Toxic Aura / Power Attack |

So the worst built-in comparison is about **490** tall with its top row. Not measured: lines only a live player adds
("Active", the blocker, "Cooling down": 18 each) and the Shop section of a shop item, which can push a pair past 490.

Screen (1600x900):
- Top margin 30 (`HudChrome.Margin`). The hotbar's top is at 808 with no expansion rows, 760 fully expanded
  (`HotbarContent.MaximumSize` 95.5 tall, 45 above the bottom).
- The menu sidebar (x 30, y 450) and the Notification folder (x 30..230 expanded) are left of a centred 1240-wide row
  (x 180..1420). The right-hand HUD -- health and mana bars and the inspection window (x 1150..1570) -- is under it:
  the shrunk windows and the comparison cover it while comparing. Accepted as temporary unless you say otherwise.

Grid windows:
- Inventory / Actions (613 x 455): 116 of fixed parts (title 27, toolbar 28, filter row 24, currency row 29, padding)
  and an icon row of 37, so N rows is about 118 + 37N: 3 rows 229, 4 rows 266.
- Shop and loot windows size to their contents (in the test 307 x 317 and 194 x 218); fixed parts 132 and 144.

Fit: 30 + 229 (3 rows) + 8 + 490 = 757, under the expanded hotbar's 760. Four rows (266) fits only with no
expansion rows and only for pairs under about 456.

Decisions from this:
- **`MinimumGridRows` = 3.** The grid height is the space left above the comparison's budget, in whole rows, never
  under 3 -- at 1600x900 that is 3 rows whatever the hotbar; a larger screen gets more.
- **`ComparisonChrome.HeightBudget` = 500**: the height the planner keeps for the comparison when it sizes the grids
  -- the worst built-in pair with its top row, plus a little.
- **Lay out once, when compare mode starts; never re-lay on hover or click.** Re-laying the grids as the right side
  changes height would move their bottom edge under the pointer while it hovers a cell there -- a bottom-row cell can
  vanish under the cursor, the hover end, and the layout flip back. The grids keep their place for the whole
  comparison; the Comparison window's top stays put and it grows or shrinks downward with the right side, scrolling
  only if a pair (a shop item with a live player's lines, a mod's) would pass the hotbar's top.
- Decision 5's "re-laid when the right side changes height" and its open question are replaced by the above.

### Phase 2: details content out of the windows

- `DetailsSection`, `DetailsColumn` (role `Single` only for now), `IDetailsContent`, `ItemDetailsContent`,
  `ActionDetailsContent`. Move `ItemDetailsWindow.Rebuild`'s and `ActionDetailsWindow.Rebuild`'s bodies and their
  change checks into them, unchanged in behaviour.
- The two windows build every section through their content.
- No visible change. The Workshop's previews (which host these windows) keep working.

Built 2026-12-05: `DetailsSection`/`DetailsSections.InOrder`, `DetailsColumn` (mode, line style, header buttons -- the
role arrives in Phase 3), `IDetailsContent` (`Refresh`, `HasChanged`, `Build`), `ItemDetailsContent` and
`ActionDetailsContent` in Presentation/UI/Details; the Status section is `ActivatableDetailsSections.BuildStatusSection`,
shared by both. The windows keep their public API and their comparison members (removed in Phase 4); a menu command is
still Action Details' own. Every test passes unchanged (Tests 5472, Workshop.Tests 425).

Checks: `DetailsWindowsTests`, `ItemDetailsModeTests`, `TargetingStatsTests` and the Workshop tests pass unchanged;
in game Item Details, Action Details and their hover popups look exactly as before in both modes, including a shop
item, a toggle, a wand, a scroll and an aura-placing spell.

### Phase 3: the Comparison window

- `DetailsColumn` roles `Baseline` and `Compared`; `ComparisonLineStyles` rewritten for one baseline, both
  directions numbered, and the change suffix dropped in comparison columns (Decision 3). Its tests rewritten
  (`ComparisonLineStylesTests`).
- `ComparisonWindow`: name row with Stop Comparison and the mode button, a header per column, then one row per
  section, each as tall as its taller cell. The empty right column's message.
- `ComparisonWindowController`: opens, closes; the empty/hovered/clicked right side. Centred on screen for now; the
  shrunk layout is Phase 5.
- Not wired to Compare yet: opened from a test and from a temporary admin hook if needed for the in-game check.

Checks (tests drive a real `UiInputController`, memory: live testing): sections start at the same y on both sides
for a potion against a wand, a spell against a toggle, and a scroll against a scroll; a section only one side has
leaves the other blank; left lines are white with no suffix in both modes; right lines are green "(+x)" / red "(-x)" /
plain on a tie; an advanced right line with a modifier bonus shows the difference, not the bonus, and its tooltip still
shows the breakdown; the mode button flips both columns and Item Details' next opening.

Built 2026-12-05: `ComparisonLineStyles` holds one baseline (`SetBaseline` from a definition -- extracted in the mode shown,
body-part lines included -- or from lines), numbers both directions, drops the change suffix, and gives the left side
`Plain`; `ItemComparisonHighlighting` and its test are gone. No role enum: a column's role is the line style it is
built with (`Plain` or `Resolve`). Each side's name row is its column header. `IDetailsContent.Preview` gives the
baseline's values as used. `ComparisonWindow` (top row: `ActivatableDetailsSections.BuildButtonRow`, shared with the
name row's buttons through `AddRightAlignedButtons`) builds each section row with the two columns placed by position,
so an empty left never shifts the right; a section neither side has takes no row. `ComparisonWindowController`:
`Open` (centred, top given), `Preview`, `EndPreview`, `Choose`, `Close`. Until Phase 4 the old popups set their
baseline from the first compared definition, so they now number both directions too (`ItemDetailsModeTests` updated).
Tests: `ComparisonLineStylesTests`, `ComparisonWindowTests` (Fireball against Quick Attack for alignment; Stop
Comparison and the mode button clicked through a real `UiInputController`). Tests 5476, Workshop.Tests 425.

### Phase 4: compare mode drives it; the old popups go

- `ItemComparisonController` / `ActionComparisonController`: Compare closes every details window and opens the
  Comparison window; hover previews and click chooses the right side (Decision 4); the ending rules.
- Delete the comparison popup controllers in `ItemWindowCoordinator` / `ActionDetailsCoordinator`, the details
  windows' comparison members, and `DetailsPopupController.PinBeside` / `FixedPosition` / `closesWhenPointerLeaves`
  if unused.
- `ShellBootstrapper` and `ElementFactoryRegistry`: the window's factory.

Checks: Compare from Item Details' button and from the item's menu, in the inventory, a loot window and a shop; from
Action Details and the action's menu; pointer from grid to Comparison window crossing other cells -- the right side
returns to the clicked one; Stop Comparison, close button, right press and Escape each end it and Escape closes nothing
else; closing the Inventory ends it; starting an action comparison ends an item one; drink the left potion -- the left
keeps its definition, its status empties; greyed cells and refusal cursor as before; no details popup opens while
comparing.

Built 2026-12-05: `ItemComparisonController`/`ActionComparisonController` own compare mode and route hovers through
`IDetailsPopup.TryPreview`/`EndPreview`/`Choose` (`HoverDetails` previews at once, with no delay, ends the preview only
when the grid that started it hovers nothing, and hands a grid's click to `Choose`); `DetailsContentFactory` makes
each side's content. The comparison popups, the details windows' comparison members (`IsComparing`, `AlwaysSimple`,
Stop Comparison) and `DetailsPopupController`'s pinning are gone; `ItemDetailsWindow.Configure`'s `comparedAgainst`
stays for the Workshop until Phase 6. Until Phase 5 the Comparison window opens centred just below the window holding
the anchor, leaving it at least 300 px. A chosen item whose stack is gone is let go at the next hover-out.

Changed after review (2026-12-05): better and worse are no longer text colours, which clashed with damage-type and
status-effect colours. Every line keeps its own colours and the difference is body text; a narrow middle column
(`ComparisonWindow.MarkColumnWidth`) holds a green plus or a red minus level with each line that is better or worse
(`LineStyle.Mark`, `ComparisonMark`, carried on the line as its `Tag`), nothing for an equal or uncomparable line. An
action lock or windup is worth 0 when absent (`ValueWhenAbsent`), so a lock against none is worse.

### Phase 5: the grid windows shrink above the comparison

- `ComparisonLayout.Plan` (pure) and its tests: one or two grid windows in a row, centred; the comparison below,
  centred; the grid height clamped to the minimum rows; nothing over the hotbar or sidebar.
- UIEngine first: `ElementPlacement`, `CapturePlacement`/`RestorePlacement` and `TemporaryPlacement` (Decision 7),
  with `ElementPlacementTests`, before anything in Presentation uses them.
- `ComparisonWindowController` gives each grid window a `TemporaryPlacement` (locked) as compare mode starts and
  disposes every handle as it ends; the grid windows only bring the anchor's cell into view. Nothing is re-laid while
  the comparison lasts (Phase 1 results).
- `ComparisonSizeMeasurementTests` becomes the fit check: every built-in comparable pair, in both modes, fits under
  `ComparisonChrome.HeightBudget`.

Checks: compare in the Inventory alone, with a shop open, and with a loot window open -- the windows sit in a row
along the top, centred, the comparison centred below, nothing over the hotbar; the anchor's cell is visible; the grids
scroll; move and resize are refused while comparing; end the comparison every way -- each window is back exactly where
and as big as it was, including one the player had moved and resized before comparing; close the shop while comparing
an inventory item -- the comparison stays and the Inventory keeps its place; the Actions window the same for an action
comparison; a tall advanced pair -- the grids stop at the minimum rows and the comparison scrolls only if Phase 1's
table said it would.

Built 2026-12-05: `ElementPlacement` (every geometry field plus `CanUserMove`/`CanUserResize`),
`Element.CapturePlacement`/`RestorePlacement` (one layout pass; a root put back inside a screen that shrank) and
`Element.PlaceTemporarily` -> `TemporaryPlacement` (`MoveTo`, `Dispose` restores; one at a time; a close ends it and a
later `Dispose` writes nothing, so a pooled element reused meanwhile is never touched). `ComparisonChrome` holds the
numbers (`Gap` 8, `HeightBudget` 500, `MinimumGridRows` 3, `UsableArea`: right of the sidebar, above the hotbar fully
expanded) and `ComparisonLayout.Plan` the placement. `ComparisonWindowController.Open` takes the grid windows (the
Inventory, then loot or shop, then trade; the anchor's window moved second if it was later) and places each the row
has room for; a third (trade with a shop at 1600 wide) is left where it is. The window's maximum height is the space
down to the hotbar. The item and action controllers bring the anchor's cell into view. The fit check opens the real
Comparison window on every built-in comparable pair in both modes. Not covered headlessly: the restore's clamp into a
smaller screen (headless tests have no screen size).

Changed after review: the row keeps the windows' order on screen -- the Inventory, the loot window, the trade window,
then the shop -- and the anchor's window is taken first only in choosing which fit (`ComparisonLayout.Plan`'s
`requiredIndex`). A placed window scrolls (`PlaceTemporarily(..., scrollsVertically: true)`; `ElementPlacement` now
records `CanUserScrollVertical` and `ScrollbarVisibility`), and one whose content no longer fits shows a scrollbar and
is widened by its thickness so the grid keeps its width, the row planned again around it. A shop or loot window that
gains or loses a row while placed resizes only its grid, and fits itself once the comparison ends
(`Element.IsTemporarilyPlaced`).

### Phase 6: the Workshop's Compare Previews on the same layout

- `ContentEditingTab.ShowComparePreviews` builds its three columns through the section-aligned layout (Master
  Baseline, Draft and Unsaved Compared), keeping its column titles and messages ("No saved draft.", "Same as
  Master.").

Checks: the PLAN-workshop-draft-to-master-compare Phase 4 checks still pass, and the three columns' sections line up.

Built 2026-12-05: `ComparisonWindow` takes one baseline and any number of compared columns (`ComparisonColumn`: content,
or a message in its place, under an optional title -- a title row when any column has one), each compared column with
its own `ComparisonLineStyles` and its own mark column before it (`Marks` carry their column's centre); a baseline with
no content numbers and marks nothing. `ShowsTopRow` leaves out the Stop Comparison/mode row for a window with a title of
its own. Compare Previews is a `ComparisonWindow` (Master, then Draft and Unsaved, at `PreviewWidth`; always Advanced,
as the Workshop's details are), its columns' content from the tab (`ContentEditingTab.DetailsContentOf`: Items and
Actions build an `ItemDetailsContent`/`ActionDetailsContent` with no player). The details windows lost their
`comparedAgainst` colouring, and the contents' `PreviewOf` is private. A column's message is now body text, not
dimmed. No Workshop test opens a real editing tab, so the three columns are tested on the window
(`ComparisonWindowTests`).

## Wrap-up

- IMPLEMENTATION-NOTES: a "Comparison window" section (the decisions above, Phase 1's measurements, the placement
  rule and the shrunk grid windows); the "Comparison" and "One screen" paragraphs of "Item Details: simple and advanced modes" updated (comparison
  has both modes; the side-by-side fix is now how it works).
- CLAUDE.md: the Presentation Item Details bullet's "Comparison is always simple" replaced with a short clause on the
  Comparison window (one window, baseline left plain, compared right numbered, sections aligned, both modes); the shell
  composition bullet names `ComparisonWindowController`; the UIEngine bullet's sizing clause names `ElementPlacement`
  and `TemporaryPlacement` (record and restore any element's placement, one temporary placement at a time, a closed
  element never restored).
- TODO.md: remove the "Side-by-side comparison in one window" item.

## Answered 2026-12-05

1. Placement: the grid windows shrink while comparing and sit above the comparison, both centred (Decision 5); the
   numbers come from Phase 1.
2. Hover previews, click chooses (Decision 4).
3. A line only the left side has: plain on the left, nothing on the right (Decision 4).
4. Sections line up; lines within a section don't (Decision 2).
5. Recording and restoring a placement works for any UI element, in UIEngine (Decision 7).
