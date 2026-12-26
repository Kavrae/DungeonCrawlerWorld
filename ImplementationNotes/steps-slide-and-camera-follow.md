# Steps slide and the camera follows (2026-12-22)

- **Presentation only.** Game moves a whole tile at once and every rule reads the tile. `MapEntityMotion`
  (`MapViewState.EntityMotion`, updated first thing in `MapWindow.Update`) draws a one-tile step as a slide over the
  step's whole movement cooldown, however long wounded legs make it, so steps taken back to back are one steady movement. A cooldown that changes on the way changes the rest of the slide, never the drawn
  position. Its time is simulation frames, so a pause holds every slide and it finishes on resume.
- **The feed** is `GameViews.EntityStepView` over the frame's moves. `FrameEventBuffer` keeps the finished frame's items
  (`LastFrameItemSpan`) by swapping two lists as it clears, because Presentation reads after the simulation's frame is
  over. Both lists are kept the same capacity, so once warm nothing allocates.
- **A dodge slides `DodgeSpeedup` (2.5) times as fast as a step** of its length. Only the dodge's own step does
  (`IEntityStepView.IsDodgeStep`, from `DodgingComponent.StartedAtFrame`): an ordinary step inside its half-second window
  keeps its own speed. What a dodge owes from the step it cancelled isn't counted. A step taken mid-slide, as a dodge can be, slides on from where its entity is drawn.
- **Not slid:** a move of any length but one tile, a step whose old or new tile the player doesn't see, one far outside
  the view, and a one-tile teleport by something free to act (it waits no frames). A slide counts
  only while its entity stands on the tile it slid to, so a recycled id or a later move ends it with nobody telling it.
- **What a walk came to do waits for the slide.** A walk to a chest, corpse or shop arrives in Game the frame the player
  stands beside it, but its window opens only once their last step has finished sliding
  (`PlayerMovementController.UpdateArrival`, called right after the slides update), so it holds while paused too. A new
  walk, a WASD press, Escape, any other step or opening something else drops it. A walk into range doesn't wait: it
  uses what it came to use once the player stands there and the action lock is clear, mid-slide or not.
- **What follows the drawn position:** the sprite, bars, badges, the ring (`MapGroundMark.SlideOffset`), flying shadows
  (joined only to shadows moving with them), the drop label, floating text's start, and what fades walls. Washes, the
  path and the hovered-tile outline stay on tiles.
- **Draw order:** in isometric a sliding entity stands at its drawn depth, so two creatures swap only as they pass. What
  lies on the floor under it is moved back to its band (`MapDrawOrder.DrawFloorUnderSliding`), or a corpse on the tile
  ahead would cover its feet until it arrived.
- **Picking** reads the drawn position: see "Picking by the drawn sprite, outlines, silhouettes and item labels".
- **The camera** (`TileMapCameraFollow`, UIEngine, with the game's `TileMapCameraFollowOptions`): `FollowDelaySeconds` (0.2) after the player sets off, then a critically damped
  spring (`EaseSeconds`, 0.3) on the player's drawn position. The pause comes once per walk, not per step (a walk is over
  0.75 s after its last step). A press on the map that started no walk, or a drag over it, holds the camera until its
  release (`PointerState.IsButtonHeld`). `MarginTiles` (2) wins over the pause and the hold. At rest it writes nothing,
  so `--benchmark-camera-pan` moves the camera freely. A move of more than a tile, Home and Admin Mode off snap.
- **Whole pixels.** `TileMapCamera.CenterOn(Vector2)` rounds its sub-tile shift so the map doesn't shimmer, and
  `TileOffsetOnScreen` rounds a slide together with that shift: rounded apart, a walking player flickered by a pixel.
- Tests: `MapEntityMotionTests`, `TileMapCameraFollowTests`, `MapDrawOrderTests`, `MapWindowTests`.
