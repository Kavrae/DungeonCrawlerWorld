# Map debug shapes, neighborhood borders and the Local squares (2026-12-28)

Admin Mode draws where each processing tier starts and ends, so what a creature should be doing can be seen on the map.

- **The path:** `MapDebugOverlay` (Presentation `MapRendering`) refills a `MapDebugShapes` each frame and draws it over
  everything on the map, unlit, under floating text and item labels: a debug line hidden by a wall is no use.
  `ProcessingTierDebugShapes` adds the tier shapes, reading `ProcessingTierView` (Game `Views`). Outside Admin Mode the
  overlay does nothing past that check. F12 exists only in Debug builds, so there is no build switch of its own.
- **Only what this needed of a debug drawing service was built.** Durations, category toggles and an Engine-level interface
  for requests from Game are left in TODO "Debug drawing and an AI debugger", and would fill the same `MapDebugShapes`.
- **Two Local squares:** an entity becomes Local at 80 tiles and stops past 96, so between them its tier depends on where it
  came from. Both are measured to an entity's top-left tile, so a 3x3 creature can overlap a line and still be outside it.
  They sit around the resolver's reference position, not the drawn player: they jump a tile at a time, and stay at the last
  tile while the player is off the map.
- **Borders are labelled with the tier, because the line alone misleads.** The simulated neighborhood follows the window's
  centre, which moves only once the player is 64 tiles past its edge; until then the one they stand in is Borough, frozen
  outside the Local square. "changing" means its entities are still queued (`ProcessingTierTransitionQueue.IsWaiting`).
  A tint was rejected: it would compete with the area and targeting colours to say the same thing.
- **Labels:** beside the middle of the visible part of their line, and hidden while less of it shows than the text is wide.
  A border is one line per neighborhood it runs along, so both arms of a corner are labelled. Text is rebuilt only when a
  neighborhood's state changes.
- **Colours** (`MapDebugPalette`): yellow and pale violet, which mean nothing else on the map.
- **Lines are cut to the view** (`TileGroundLines.TryCutToView`), which keeps very long quads out of the batch.
- **Seeing the squares:** at 64 pixels a tile they are well off the screen. Pan there with Admin Mode's right-drag, or start
  with `--map-tile-scale=8`, where both fit.
