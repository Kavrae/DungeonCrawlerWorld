# Draw neighborhood borders and the Local radius in Admin Mode

(TODO.md "Draw neighborhood borders and the Local radius in Admin Mode". Planned 2026-12-26 against commit `4d04637f`.
**Awaiting review: the decisions below are proposals.**)

Goal: in Admin Mode the map shows where each processing tier starts and ends, so what a creature should be doing can be
seen instead of worked out from coordinates.

Two phases. Phase 1 draws the lines and is useful alone. Phase 2 labels them with coordinates and tiers.

## What exists today, checked in the code

- **The Local rule** (`ProcessingTierResolver.ComputeTier`): an entity becomes Local at Chebyshev distance 80 or less from
  the reference position, and stops being Local past 96. It applies on every MapLayer. The distance is measured to the
  entity's top-left tile, so a 3x3 creature can overlap the line and still be outside it.
- **The reference position isn't always the player's position.** While the player is off the map it stays at their last
  tile. The resolver holds it, reachable only through `GameSession.Internals`, so Presentation can't read it today.
- **The simulated neighborhood isn't always the player's own.** The window's centre moves only once the player is 64 tiles
  past its edge (`WindowShiftGraceTiles`). Until then the neighborhood they stand in is still Borough, frozen outside the
  Local square. Border lines alone would mislead there, which is why phase 2 labels the tier.
- **A crossing takes time.** Changed neighborhoods wait in `ProcessingTierTransitionQueue`, and their creatures keep the old
  tier until drained: about 570 frames for what the simulation sees, 1,400 for the rest.
- **Admin Mode** is now `Presentation.Input.AdminMode.IsOn` (the TODO entry's `GlobalState` is gone). F12 exists only in
  Debug builds, so nothing drawn under it needs its own build switch.
- **Nothing suitable draws lines this long.** `MapGroundMark` lines join footprint centres, not tile corners, and are drawn
  under creatures and wall tops. `TileGroundLines.DrawSegment` (UIEngine) draws any screen line and can be reused.
- **The debug drawing service doesn't exist.** It is its own TODO entry ("Debug drawing and an AI debugger").

**The Local square doesn't fit on the screen.** At the default 64 pixels a tile, a 1600x900 view reaches about 27 tiles
from the player along either grid axis. To see the line at 80, pan there (Admin Mode's right-drag) or start the game with a
smaller `--map-tile-scale=`: at 20 the lines just reach the view's corners, and at 8 the whole square fits. The game itself
has no zoom.

## Decisions to confirm

1. **Build only the part of the debug drawing service this needs, in Presentation.** A list of shapes refilled each frame,
   and one overlay that draws it. Durations, category toggles and the Engine-level interface for requests from Game wait for
   the first feature that needs them (probably the AI debugger). They would feed the same list, so nothing here is thrown away.
   *Alternative:* the whole service first, which is a much larger item with no other user yet.
2. **Draw over everything on the map**, walls, darkness and creatures included, and under floating text and item labels.
   A debug line hidden by a wall is no use.
3. **Show both Local squares**: 80 at full strength and 96 at half strength, in one colour. Between them a creature's tier
   depends on whether it was already Local, so one line alone would look wrong for some creatures.
4. **Colours: Local yellow, neighborhood borders pale violet.** The map already gives meanings to orange, magenta, cyan and
   grey (areas), green (targeting), red (the walk), light blue (selection) and white (hover).
5. **Name the tier in the label instead of tinting the neighborhood.** The TODO entry suggests a tint once the lines exist.
   A tint would colour every tile all the time and compete with area and targeting colours; a label says the same thing
   exactly. *Alternative:* add the tint as a third phase.
6. **Always on in Admin Mode, with no toggle of its own.** At normal scale the lines are only in view near a border or 80
   tiles out.

## Phase 1: the lines

1. **`ProcessingTierView`** (`Game/Views`, exposed on `GameViews`), over the resolver:
   - `ReferencePosition` (null before there is one)
   - `LocalArea` and `LocalExitArea`: the two squares as tile bounds, null with no reference. Game works them out, so
     Presentation never repeats the radius rule. The far edges are exclusive: `x - 80` to `x + 81`.
2. **`MapDebugShapes`** (`Presentation/MapRendering`): the frame's shapes in tile coordinates, where a whole number is a
   tile's corner. `Clear`, `AddLine(start, end, color)`, `AddOutline(bounds, color)`. Lists are kept and refilled, so
   nothing is allocated per frame.
3. **`ProcessingTierDebugShapes`** (same folder): adds the two squares, then a line for each multiple of
   `Neighborhoods.SizeTiles` inside the camera's visible tile region, as long as the region. It doesn't filter by map layer,
   because tiers ignore it.
4. **`MapDebugOverlay`** (same folder): owns the two above. While `AdminMode.IsOn` is false it does nothing beyond that
   check. Otherwise it refills the shapes, converts each to screen positions (`TileMapCamera.TileToScreen`), cuts it to the
   view and draws it with `TileGroundLines.DrawSegment`, as thick as the existing ground lines.
   - The cutting is a small pure function in UIEngine beside `TileGroundLines`. It skips lines that miss the view and
     keeps very long quads out of the batch.
   - Outlines are drawn on the true boundary, not moved inward as footprint outlines are.
5. **Wiring:** build it in `ElementFactoryRegistry`, pass it to `MapWindow`, and draw it in `DrawContent` straight after
   `_overlay.Draw`. Colours go in a new `MapDebugPalette`.

**Tests**
- The view: each square's edge tiles agree with `ComputeTier` at 80/81 and 96/97 tiles; no reference gives no squares; the
  squares stay put while the player is off the map.
- The shapes: a view across a border gets its line, one across a corner gets two, one inside a neighborhood gets none; the
  same around negative coordinates.
- The cutting: a line inside, crossing, touching and missing the view.
- Admin Mode off adds and draws nothing.
- Add the new types to `MapWindowArchitectureTests`' component-reference checks.

**Check in the game**
- Press F12 at the start. The player spawns near tile (17, 13), so the borders at x = 0 and y = 0 are already in view. The
  corner where they meet is just past the top of the screen, a few steps north or a short right-drag away.
- Right-drag about 80 tiles out: the bright line, then the fainter one 16 tiles further.
- Walk: the squares move with the player a whole tile at a time, because tiers read the tile and not the drawn slide.
- Start with `--map-tile-scale=8`: both squares are centred on the player and cross the borders correctly.
- Change map layer: the lines stay. Press F12 again: they go.

## Phase 2: the labels

1. **Extend `ProcessingTierView`:**
   - `TierOf(cellX, cellY)`: the neighborhood's own tier against the window's centre, by the resolver's existing rule
   - `IsLoaded(cellX, cellY)`
   - `IsChangingTier(cellX, cellY)`: whether its entities are still waiting to be retiered. This needs a new query on
     `ProcessingTierTransitionQueue`, which must also remember the neighborhood it is part-way through.
2. **Add `AddLabel(position, text, color, side)` to `MapDebugShapes`.** The overlay draws it with `LabelRenderer`, outlined.
3. **Label each border on both sides**, at the middle of its visible part, so the text sits by the line and not over the
   play area. Where a corner is in view, each arm is labelled separately. Examples:
   - `(0, 0) Neighborhood`
   - `(-1, 0) Borough, frozen`
   - `(-1, 0) Neighborhood, changing`
   - `(2, 0) not loaded`
4. **Label the squares** `Local (80)` and `Local until (96)`, from the constants.
5. **Text is built only when it changes**: one string kept per visible neighborhood, rebuilt when its tier, loaded or
   changing state does.

**Tests**
- `TierOf` follows the window's centre, not the player's neighborhood, within the 64-tile grace distance.
- `IsChangingTier` is true while queued and while part-drained, then false.
- Label positions for one border and for a corner; the same string instance is reused while nothing changes.

**Check in the game**
- Walk over a border: the labels don't change at the line. They change 64 tiles past it, show `changing` for some seconds,
  then settle.
- Walk back a little: nothing changes until 64 tiles into the old neighborhood.
- Compare a creature either side of a line with its `ProcessingTierComponent` in the inspection window.

## When done

- Rules: a line in `Presentation/MapRendering/CLAUDE.md` saying debug shapes go through `MapDebugShapes`, never
  `MapGameOverlay`.
- Notes: a short `ImplementationNotes/` file and its index line, covering the decisions above.
- TODO.md: delete this entry, and trim "Debug drawing and an AI debugger" to what is left of the service.
- Delete this plan.

## Left out

- The rest of the debug drawing service, and the AI debugger.
- A line at the 64-tile window-shift distance. The labels already show when the shift happens.
- An in-game zoom, and the same overlay in the Workshop's Map tab, which has no running simulation to show.

## Overlap with other plans

`PLAN-remove-xna.md` replaces `Color` and `Vector2` across Presentation. This adds a few small files that use them, so either
can land first.
