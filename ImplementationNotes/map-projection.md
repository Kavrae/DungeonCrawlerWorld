# Map projection (2026-12-15)

Part 1 of the isometric overhaul: the 3/4 view behind a seam, so Cadence can draw a tile
map in 3/4 or isometric and the game picks one. Nothing the player sees changed.

- **The seam is `ITileProjection`** (UIEngine `TileMaps`): tile to screen as an affine `TileScreenTransform`, a
  footprint's place on screen (`TileFootprintScreen`: corner, size, ground anchor, ground row), the tiles a view
  shows (`FillVisibleRegion` into a `TileRegion`, rows of tiles, with a `TileOverscan` past each edge), the draw band
  a tile is drawn in (`DrawBandOf`, in 3/4 its row), which tile anchors a footprint, the grid step for a
  `ScreenDirection`, scroll limits, and the reach box (`SpriteReachBox`, SpriteFormat). `ThreeQuarterProjection` is
  today's view; `TileProjectionConformanceTests` hold any projection to the shared rules (a stretched 3/4 stands in
  for a second one until part 4).
- **The game chooses once.** `GameMapView` holds the projection, the tile scale (36 px) and the reach box; it is the
  only code that names a concrete projection (`MapProjectionArchitectureTests`, reading the engine's and the game's
  source for every concrete `ITileProjection` UIEngine holds). The Workshop's map, sprite previews and manifest
  checks take theirs from it.
- **`TileMapCamera`** replaced `MapCamera` and its zoom levels: a sliding tile scale, a projection that can be
  switched while running (each keeping the centre tile; the game never switches -- it would need about twice the
  sprites, matching in style), footprints on screen, the regions in view and `GridTransform` for the shader.
- **The renderer reads regions and bands, not rectangles.** The terrain image, wall plan, glow texels, overlay
  texels and occupant walk each fill a region; `MapDrawOrder` plans band by band; the reach box is a value carried
  by the manifest (`SpriteManifest.ReachBox`), never a constant. The occupied cells are still read as rows, a 3/4
  band: isometric needs another walk (part 4).
- **The shader takes an affine transform** (`SpriteEffectTileTransform`, two rows): the glow and the tile overlay
  map a draw position to tile coordinates whatever the grid's axes, and the overlay gets each tile's screen size for
  a fill's rise and a ring's depth. `MapTileLayerCache` sizes its image from the region's screen bounds.
- **Keys name screen directions**: WASD and Dodge's keys are `ScreenDirection`s the projection turns into steps
  (`ScreenDirectionSteps.StepOf`).
- **Tests.** Phase 0 recorded every draw of five scenes at three camera settings and held each phase to them,
  equal draw for draw. They are now rules (`MapRendererDrawRuleTests`): floors cover the view and come first, faces
  and tops sit on their walls, occupants stand on their footprints with their marks after them, what stands in front
  covers and fades, shadows lie on the tiles a flyer covers, ground marks lie under what stands -- read through the
  camera at every setting, so new art doesn't break them (a rule was checked by drawing the marks last: it failed).
  Only the camera geometry (`MapCameraGeometryRecordedTests`: transforms, the texel each point reads, hits) is still
  recorded exactly.
- **Measured** (Release, seed 1, frames 600-3600; ms/frame), against the saved build of the code before the plan
  (`baseline-build-release-pre-projection`), back to back in one sitting:

  | | Baseline | After |
  |---|---|---|
  | Headless A/B (3 interleaved runs each), `EcsContext.Update` | 1.461 | 1.442 (same world fingerprint) |
  | Windowed (2 interleaved runs each), `Draw.Base.MapWindow` | 0.259, 0.270 | 0.257, 0.259 |
  | Windowed, `Draw.GameLoop.Shell.Draw` | 0.329, 0.342 | 0.325, 0.326 |
  | Windowed, `Update.Base.MapWindow` | 0.014, 0.014 | 0.016, 0.015 |

  No row past noise. The benchmark's camera never moves, so `--benchmark-camera-pan` (GameShell) was added: the
  camera steps a tile diagonally every 6 frames, back and forth, and the images rebuild as they do while the player
  runs -- `Update.Base.MapWindow` 0.100-0.117 ms/frame and the map's draw unchanged. The baseline can't take it, so
  it has no before; it is the figure for part 4 to hold to. The per-pixel shader cost shows only in the whole frame,
  which moved with the machine (every row, the simulation included, swung up to 10% between runs of one build).
