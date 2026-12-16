# Map projection: the 3/4 view behind a seam in Cadence

Plans part 1 of the isometric overhaul:
- **One projection seam in Cadence.** Everything that turns a map tile into screen pixels, or screen pixels into a
  tile, asks a projection (`ITileProjection`, UIEngine). Cadence will offer two: 3/4 (today's view) and isometric
  (part 4).
- **The game picks one.** DungeonCrawlerWorld names its projection in one place. GameShell and the Workshop both read
  it from there.
- **No visible change.** Part 1 ships only the 3/4 projection, drawing exactly what is drawn today. Isometric is not
  built here. Part 1 only makes sure nothing in its way is left hard-coded.

The later parts, for context: 2 field of view and darkness, 3 pathfinding and click-to-move, 4 the isometric
projection with the Stone Crypt test tiles.

Written 2026-12-15 from a read of the code.

**Status:** confirmed 2026-12-15 (Decisions 1-10, the answered questions at the end). All phases built 2026-12-15 (Phase 7 awaiting your check); part 1 complete once it is checked.

## What the code says today

### 1. Already in place

- **Game knows nothing about the screen.** Movement, targeting, line of sight, auras and footprints are all on the
  square grid, and Presentation reads them through `GameViews`. Nothing in Game or Engine changes in part 1.
- **Map drawing is in one folder,** `Presentation/MapRendering` (about 2.6k lines):
  - `MapCamera`: the visible grid, zoom, scroll, drag, and the screen/tile math.
  - `MapRenderer`: the fill, the cached ground and tops images, the ground marks, and the row walk.
  - `MapDrawOrder`: what the row walk draws, in what order.
  - `MapWallPlan` and `MapTerrainCells`: which wall pieces are cached and which are drawn live.
  - `MapGameOverlay` and `MapOverlayTexels`: targeting, telegraphs and the Dodge hints.
  - `MapGlowTexels` and `MapGlowTexture`: the glow; `MapGroundRing`: ground marks; `OverhangFade`; `FlyingShadows`.
- **The renderer reads no world.** `MapRenderer` reads only `IMapViewQuery`, `AuraView`, a camera and the manifest
  (`MapWindowArchitectureTests`). That is what lets the Workshop's Map tab draw an authored area through it.
- **Both projections are affine.** 3/4 maps tile (x, y) to (x·w, y·h). Isometric maps it to ((x−y)·w/2, (x+y)·h/2).
  So one 2x3 matrix and its inverse can describe either one. Hover picking falls out of the inverse, diamond picking
  included.
- **The shader already reads tiles from draw positions.** The glow (`SpriteEffectGlow`) and the tile overlay
  (`SpriteEffectTileOverlay`) each map a draw position to tile coordinates, then read one texture with texels per tile.
- **Sprite placement rules are engine-side.** They live in `SpriteFormat` (`SpritePlacementTiles`, `SpriteReach`), with
  pixels from `SpritePlacementMath` in UIEngine. The Workshop's placement and link previews draw through them.
- **Map drawing is covered by tests:** `Tests/Presentation/MapRendering` (camera, draw order, wall plan, terrain
  cells, glow texels, overlay texels, ground ring, overhang fade, renderer) and `MapWindowTests`.

### 2. What is missing

| Found | Consequence |
|---|---|
| `MapCamera` multiplies by the tile size everywhere: `TileOrigin`, `TryGetTileRectangle`, `TileToScreen`, `TryGetHoveredMapPosition`, `ApplyDrag`, scroll limits | The math moves into the projection, and the camera holds only state (Decision 3) |
| `MapCamera` is Presentation's and reads `IMapViewQuery` | A Cadence camera reads only map bounds and "is this tile on the map" (Decision 3) |
| Every draw passes `(footprintTopLeft, footprintSize)`, an upright rectangle. This covers sprite placement, the ground row the glow is read along, the ground ring, health bars, badges, the corpse X, the Tiny sub-grid, overhang fade and Dodge hints | One value, a footprint as drawn, from the projection (Decision 4) |
| The walks cover "rows top to bottom, plus overscan": `MapDrawOrder`, `MapWallPlan`, `MapTerrainCells`, `MapGlowTexels`, `MapOverlayTexels`, `TouchesDrawnArea`, the pulse-source query, floating-text culling | The visible region and the walk order come from the projection (Decision 5) |
| The reach box is two `SpriteReach` constants, read directly in eight places, and `ResolvedBlueprint.MaximumFootprintTiles` is held equal to it by a test | The reach box is a value the projection carries (Decision 6) |
| The glow and overlay transforms are a `float4`: scale and offset per axis | An affine 2x3 transform (Decision 7) |
| The cached images are `TileColumns·w` by `TileRows·h` and blitted at `-RenderPixelOffset` | The image covers the projection's region (Decision 7) |
| W/A/S/D are grid directions in `PlayerMovementController` and `DodgeFootprint` | Keys name screen directions, and the projection turns them into grid steps (Decision 8) |
| `new MapCamera(...)` in `ShellBootstrapper` and `AreaMapView`, with tile sizes inside `MapCamera` | The game's choice is made in one place (Decision 9) |
| Zoom is three named levels (`ZoomLevel`: Team 36, Neighborhood 18, Borough 9), cycled by +/- in the game and by the wheel and two buttons in the Workshop's Map tab; `FloatingTextRenderer` picks a font per level and draws nothing at Borough | Levels are removed; the camera holds a scale that can slide, and nothing in the game changes it (Decision 3) |

## Decisions

### Decision 1: the projection and the camera live in UIEngine; Engine gets nothing

- The projection works in pixels and screen rectangles, which are FNA types. UIEngine already holds the screen, the
  sprite effect and `SpritePlacementMath`. A new folder, `Cadence/UIEngine/TileMaps`, holds:
  - `TileScreenTransform` (affine, with its inverse);
  - `ITileProjection`, `ThreeQuarterProjection`;
  - `TileFootprintScreen`;
  - `TileMapCamera`;
  - the visible-region and walk types.
- The reach-box rules stay in `SpriteFormat`, per projection (Decision 6).
- **Engine is not touched.** Nothing in part 1 is a simulation or grid rule. The only grid-side question, which grid
  step a screen direction means, belongs to the projection, so it is UIEngine's too. Engine work comes with parts 2
  and 3 (field of view, path search).
- UIEngine names no game concept (`UIEngineArchitectureTests`): no zoom level names, map layers, occupants or walls.
  The game-specific planners (`MapDrawOrder`, `MapWallPlan`, `MapTerrainCells`, the overlay) stay in Presentation and
  ask the projection.

### Decision 2: `ITileProjection` is the whole of what differs between views

One interface answers every view-dependent question. Nothing else branches on which view it is.

| Member | 3/4 | Isometric (part 4, for shape only) |
|---|---|---|
| `TileScreenTransform TransformFor(tileScale)`: tile to view pixels, and back | (x·w, y·h) | ((x−y)·w/2, (x+y)·h/2) |
| `TileFootprintScreen FootprintOnScreen(transform, x, y, size)` | the upright rectangle | the diamond's bounding box, front corner, ground centre |
| `TileRegion VisibleRegion(transform, viewSize, overscan)`: the tiles a view shows | a rectangle | a diamond, as rows of x ranges |
| `DrawBand` and `AnchorTileOf(position, size)`: back-to-front order, and the tile a standing footprint draws from | band = y; anchor = bottom-left | band = x + y; anchor = front corner |
| `Point GridStepFor(ScreenDirection)` | Up = (0, −1), ... | Up = (−1, −1), ... |
| `SpriteReachBox ReachBox` (Decision 6) | 2 rows above, 2 columns beside, none below | from the Stone Crypt art |
| Scroll limits for a map's bounds at a view size | per axis, as today | the projected bounds' box |

It is a class per view, not one class with a switch. A test suite every projection must pass (round trips, bands
covering every tile once, the anchor in the footprint's last band, a whole region walked) is written against the
interface. Part 4 runs it on isometric with no new suite.

### Decision 3: `TileMapCamera` holds state, the projection does the math

- **It holds** a scroll tile (integer, as today), a sub-tile pixel offset (a drag), a tile scale, and the view size.
- **It reads** the map through `ITileMapArea` (UIEngine): `MapBounds Bounds` and `IsOnMap(x, y)`. `IMapViewQuery`
  already has both, so Presentation passes it as it is.
- **Its answers** all go through the projection:
  - `TryGetHoveredTile`: the inverse transform, then floor;
  - `FootprintOnScreen`, `TileToScreen`, `Region`, `IsNearView(tile, margin)` (floating text's cull);
  - `CenterOn`, `ScrollBy`, `BeginDrag`, `ApplyDrag`, `EndDrag`, each still returning the delta it applied.
- **Zoom is a sliding scale, and there are no levels.** The camera holds a tile scale (pixels per tile, a positive
  number) set by `SetTileScale(scale)`, which keeps the tile at the view's centre where it was. It starts at the
  game's scale (36, today's Team size) and nothing in the game changes it. A use for zoom (the mini-map, aiming
  zoom for long-ranged actions) picks its own scale when it comes.
  - **Removed:** `ZoomLevel`, `MapWindow.UpdateZoomLevel`/`CycleZoom` and the +/- hotkeys,
    `GameFontChrome.FloatingTextNeighborhoodFontSize`.
  - **Floating text** draws at its one font size, scaled by the camera's scale against the game's. It no longer stops
    drawing at a far zoom, since no far zoom is reachable.
  - **The Workshop's Map tab** keeps its wheel and Zoom in/out buttons, now stepping the sliding scale (×1.25 or
    ÷1.25, between 4 and 36 pixels a tile). An area opens at the largest scale up to 36 that shows it whole. A
    neighborhood opens at 9, today's Borough.
- **A drag** turns its pixel delta into tiles through the inverse. The whole-tile part is committed and the rest kept
  as a pixel offset, so 3/4 gives today's numbers exactly.
- **What leaves:** `MapCamera` and its tile-size table are removed. `CurrentTileSize`, `TileColumns` and `TileRows`
  are no longer public, because every caller used them to do the math itself. `MapImageKey` keys on the scroll, the
  region, the scale and the projection instead.
- **The projection can be switched while running** (`TileMapCamera.SetProjection`), keeping the tile at the view's
  centre where it was. Everything that draws or picks reads the camera's current projection each frame, and nothing
  keeps a projection of its own, so a switch needs nothing else told. The cached images rebuild because their key
  holds the projection. DungeonCrawlerWorld never switches: it would need every sprite drawn twice, matching in
  style. The reach box the manifest is checked against stays the one the game chose at start (Decision 6).

### Decision 4: a footprint as drawn is one value, `TileFootprintScreen`

- **Fields:**
  - `Bounds`: the screen rectangle around the footprint's ground. In 3/4 this is today's
    `(footprintTopLeft, footprintSize)`.
  - `GroundAnchor`: where a sprite's pivot lands. In 3/4, the bottom-centre, as `SpritePlacementTiles` says.
  - `GroundRowY`: what the glow is read along. In 3/4, today's `GroundRowY`.
  - `TileScreenSize`: one tile's size on screen, for what is sized per tile (badges, the Tiny sub-grid, the corpse
    X's thickness).
- **Who reads it:** `MapRenderer`'s per-item draws, `SpritePlacementMath.DrawnRectangle`, `MapGroundRing`,
  `OverhangFade`, Dodge's hints and `AreaMapView`'s outlines. None of them computes a footprint rectangle from a
  scroll and a tile size again.
- **What stays the same:** where each cue sits within `Bounds` (health bar on top, loot badge top-right, layer badges
  on the right) is still decided by its draw. Whether those positions suit isometric is a part-4 question, answered
  with the art in hand.

### Decision 5: walks come from the projection's region and draw bands

- `TileRegion` is the tiles a view shows, grown by an overscan in tiles, as rows. Each row is a y with an x range. In
  3/4 every row has the same range, which is today's grid. The fixed overscans (glow `MarginTiles`, terrain margins,
  `TouchesDrawnArea`'s widening) become the reach box plus their own one-tile extras, as today.
- **`MapDrawOrder` plans band by band.** In 3/4 a band is a row, read through `GetOccupiedCellsIn` exactly as today,
  so its order and cost are unchanged. Isometric bands need another way to walk occupied cells. That is part 4's, and
  Decision 5 only keeps the planner from assuming rows.
- **Readers given a region:** `MapWallPlan`, `MapTerrainCells.Read`, `MapGlowTexels.Build`, `MapOverlayTexels.Begin`,
  `AuraView.CopyPulseSourcesReaching` and the floating-text cull take a region in place of
  `(scroll, columns, rows)`. A region is a rectangle in 3/4, so each reads the same cells.
- **Walls keep their 3/4 rules** (a face on the wall's tile, a top above it, overhangs in the wall's row). An
  isometric wall shows two faces, and its art and link masks are designed in part 4. Part 1 only removes the
  hard-coded walk.

### Decision 6: the reach box is a value, `SpriteReachBox`, carried by the projection

- `SpriteReachBox` (SpriteFormat): rows above, columns beside, rows below, in tiles of its projection.
  - The 3/4 box is `ThreeQuarterProjection.ViewReachBox`, today's 2, 2, 0.
  - `SpriteReach.Of`, `SpritePlacementTiles.ReachBox`/`DrawnTiles` and `SpriteManifestValidation` take the box in
    place of reading the constants. The constants are removed.
- **The manifest is checked against the game's projection.** `UiEngineBootstrapper` and the Workshop pass the box from
  the game's choice (Decision 9). A sprite drawn for one view can't pass the other's check.
- **The footprint limit stays the game's.** `ResolvedBlueprint.MaximumFootprintTiles` stays in Game. The test that
  holds it equal to the box reads the game's chosen box.

### Decision 7: the shader and the caches take an affine transform

- **The transforms become affine.** `SpriteEffectGlow` and `SpriteEffectTileOverlay` carry a draw-position-to-tile
  affine transform (two `float3` rows) in place of the `float4`. `OverTileGrid` takes the camera's
  `TileScreenTransform`. In 3/4 the matrix has no rotation, so every pixel reads the same texel as today.
- **The overlay's per-tile pixel sizes** (the fill rising from the tile's bottom, the ring's inward fade) come from
  the transform's scale, passed beside it. What a fill or ring looks like on a diamond is decided in part 4.
- **`GroundRowY` stays as it is**: one y in the vertex, the glow read at the pixel's x on that row. Whether isometric
  needs a ground point in the vertex instead is decided in part 4, with the art in hand.
- **Recompiling:** `SpriteUber.fx` recompiles through `fxc` as usual (the `.fxb` and its hash change together).
- **The caches follow the region.** `MapTileLayerCache` sizes its image from the region's screen bounds. The renderer
  blits it at the region's origin less the pixel offset. In 3/4 both are today's.

### Decision 8: keys name screen directions

- `PlayerMovementController.MovementKeys` and `DodgeFootprint.DirectionalKeys` map keys to a `ScreenDirection`.
  The projection's `GridStepFor` turns that into the step queued, through `PlayerCommands` as today.
- In 3/4 the steps are today's. In isometric W moves up the screen.
- Click-to-move and click-to-dodge replace the keys in the isometric view (part 3), so this mostly keeps the 3/4 keys
  honest and leaves no grid direction hard-coded in input.
- **Where it lives:** `ScreenDirection` is UIEngine's. Which key means which direction stays the game's.

### Decision 9: the game's choice is made once

- `GameMapView` (Presentation) holds the game's projection and its scale: `ThreeQuarterProjection` at 36 pixels a
  tile, today's Team size. It also exposes the reach box. GameShell's `ShellBootstrapper`, `ElementFactoryRegistry`,
  `UiEngineBootstrapper`'s manifest check, and the Workshop (`AreaMapView`, the Sprites tab's placement and link
  previews, its manifest check) all take it from there.
- **Every class takes the projection as a constructor argument** and names no concrete projection. A new
  architecture test, `MapProjectionArchitectureTests`, holds that `ThreeQuarterProjection` (and later
  `IsometricProjection`) is named only by `GameMapView` and by tests.

### Decision 10: runtime performance is measured before and after

- **Before:** in Phase 0, a build of today's code is saved as the baseline, and its runs are saved through the
  `phase-performance-testing` skill:
  - **windowed**, on a fixed seed and frame range at the game's scale: the whole frame, the host's draw, and the
    map's own rows (`MapRenderer`'s, `MapGameOverlay`, floating text);
  - **headless**, the same seed and range: the simulation alone, which part 1 should not move at all.
- **During:** the windowed run is repeated after Phase 4 (the walks) and Phase 5 (the shader), the two phases most
  likely to cost something, so a regression is found in the phase that made it.
- **After:** Phase 7 runs both again and compares them with the baseline by the skill's run-against-saved rules.
  Any row worse than the runs' own noise is found and fixed before the plan closes. The results go in
  IMPLEMENTATION-NOTES "Map projection".
- **The shader's per-pixel cost** is not in any CPU row. The windowed whole-frame time is what shows it, so that run
  is taken with the same window size each time.

## Phases

Each phase ends with the full test run, a short in-game and Workshop check (the map, the Map tab and the Sprites tab
look and behave as before), and a stop for your check. "No visible change" is proven three ways: the recorded-draw
tests from Phase 0, the in-game check, and the A/B benchmark at the end.

### Phase 0: pin today's output

- **Recorded-draw tests.** A recording `ISpriteDrawTarget` captures every quad (position, size, source, style)
  `MapRenderer` and `MapGameOverlay` draw for fixed scenes:
  - a wall-heavy room;
  - a 3x3 creature beside walls;
  - Tiny occupants;
  - a flying shadow;
  - a ground mark;
  - a windup telegraph;
  - Dodge hints;
  - each at the game's scale and at 18 pixels a tile (today's Neighborhood, so the scale math is pinned), and
    mid-drag.

  Each later phase must keep them equal, except where its own entry here says a list changes.
- **Effect parameters.** The glow and overlay parameters are captured the same way, as their transform's values for a
  set of draw points.
- **The baseline build and runs (Decision 10)**, saved for the comparisons after Phases 4, 5 and 7.
- **Built 2026-12-15, with two differences from the above:**
  - **The renderer draws into any target.** `MapRenderer` drew only into `SpriteEffectBatch`, which needs a
    GraphicsDevice no test has. Its draw methods now take any `ISpriteDrawTarget`, as the drawing helpers already
    did, and `MapRenderer.DrawInto` draws a frame without its glow. The cached images are used only when the target
    is the batch they were rendered for. `MapGroundRing` takes its texture from the caller (`TextureFor`).
  - **The overlay is pinned through the camera, not recorded.** `MapGameOverlay` needs a game session's
    targeting state. What it takes from the camera (its quad, its transform, the tile rectangles Dodge's hints
    sit in) is recorded instead (`MapCameraGeometryRecordedTests`, with the glow transform, floating text's tile
    points and hover picking). What it writes per tile is already pinned by `MapOverlayTexelsTests`.
  - **Tests:** `MapRendererRecordedDrawTests` (five scenes, each at 36 px, 18 px and mid-drag) and
    `MapCameraGeometryRecordedTests`, against `Tests/Presentation/MapRendering/Recordings`. A recording that
    differs is written to the temporary folder for inspection. The scenes use an in-memory sprite manifest, so
    editing the game's sprites never changes them.
  - **Baseline:** `Log/phase-benchmarks/baseline-build-release-pre-projection` (Release, commit 078feed9).
    Windowed, seed 1, frames 600-3600: the map window's draw 0.28 and 0.25 ms/frame in two runs of the
    baseline, 0.28 with the change above, so the change is within run-to-run noise. Headless:
    `EcsContext.Update` 1.75 ms/frame (fingerprint 24343DA1BB65C1F1). The benchmark's camera never moves, so
    these runs draw the cached images, not the walks; Phases 4 and 5 add a run with the camera moving.

### Phase 1: the projection, with no callers

- **New types:** `TileScreenTransform`, `ITileProjection`, `ThreeQuarterProjection`, `TileFootprintScreen`,
  `TileRegion`, `ScreenDirection` (`Cadence/UIEngine/TileMaps`) and `SpriteReachBox` (SpriteFormat).
- **The conformance suite (Decision 2)** runs against `ThreeQuarterProjection`, plus tests holding its answers equal
  to `MapCamera`'s for the same inputs.
- **Built 2026-12-15.** Beside the types named above, `TileOverscan` (tiles past each screen edge a region reaches).
  - **Region and scroll limits take the view in pixels.** `FillVisibleRegion(transform, viewSize, overscan, region)`
    fills a caller's `TileRegion` in place, and `ScrollLimitsFor(bounds, viewSize, tileScale)` answers as the camera
    does today (every whole tile across the view plus two).
  - **A transform's origin is where tile corner (0, 0) lands.** `TransformFor(scale)` puts it at the screen's
    origin; a camera places it with `Translated`, as the tests do: `-transform.ToScreen(scroll) - pixelOffset`.
  - **Screen directions are the four keys'.** A diagonal is two held keys, as today.
  - **Tests:** `TileProjectionConformanceTests` (abstract, run by `ThreeQuarterProjectionConformanceTests`: round
    trips, a tile's centre picks it, the region holds every pixel's tile, overscan by side, bands, anchors,
    directions, footprint boxes, scroll limits) and `ThreeQuarterProjectionMatchesTodayTests` (the camera's tile
    points, hover picking, grid and scroll limits at 36, 18 and 9 pixels and mid-drag; the renderer's footprint
    math; the draw order's bottom-left anchor; the movement and Dodge keys; the `SpriteReach` constants).

### Phase 2: the camera

- **`TileMapCamera` and `ITileMapArea` replace `MapCamera`.** `GameMapView` is created here (Decision 9).
- **Callers move:** `MapWindow`, `ActionTargetingController`, `FloatingTextRenderer`, `AreaMapView`, `MapImageKey`
  and the test cameras (`TestMapCameras`).
- **Zoom levels go (Decision 3):** the enum, the game's +/- hotkeys and the Neighborhood font. The Workshop's Map tab
  fits an area by scale and steps the scale on the wheel and its buttons.
- **The projection switch** (`SetProjection`), tested with a test-only projection (3/4 with its axes scaled
  differently): switching while running draws what starting with it draws.
- `MapCameraTests` become `TileMapCameraTests`, with the same cases. The zoom-level tests in `MapWindowTests` and
  `MapRendererTests` become scale tests (`SetTileScale` re-clamps the scroll; the image key changes with the scale).
  The +/- hotkey test is removed with the hotkeys.
- The recorded draws stay equal. The one visible change in part 1 is here: the Map tab opens an area larger than
  it did when the area fell between two levels.
- **Built 2026-12-15.**
  - **`TileMapCamera`** (UIEngine `TileMaps`) keeps today's arithmetic, worked through its projection, so the
    recorded draws are unchanged. `CenterOn`, `ScrollBy`, `TryGetHoveredTile` and `IsNearView` replace their old
    names. Until Phase 4 it still exposes `CurrentTileSize`, `TileColumns`, `TileRows` and `TileOrigin` for the walks.
  - **The scale is whole pixels a tile**, so tiles meet without seams; the Map tab's 1.25 steps round, and always move
    by at least a pixel.
  - **`ITileMapArea` is met by an adapter**, `MapViewTileArea` (Presentation), since Game can't reference UIEngine.
    `GameMapView.CameraOver(mapView)` makes the game's camera.
  - **The view's centre tile is the region's middle**, as `CenterCameraOn` reckoned it (half the grid, partial
    tiles included), so centring on the player lands where it did.
  - **`MapImageKey` holds the projection.**
  - **Floating text** draws at its font size times the camera's scale over the game's.
  - **Found on the way:** the Workshop's right-drag never committed its whole-tile scroll, so it could only nudge the
    view by less than a tile. It now commits it, as the game's map does.
  - **Tests:** `TileMapCameraTests` (the old cases, plus scale and projection keeping the centre tile and re-clamping);
    `SwitchingTheProjection_DrawsWhatStartingWithItDraws` per recorded scene, over a test-only
    `StretchedThreeQuarterProjection`, which also runs the conformance suite. The two zoom tests in `MapWindowTests`
    went with the window's zoom.

### Phase 3: footprints

- **`TileFootprintScreen` replaces every footprint rectangle (Decision 4).** That covers `MapRenderer`'s draws,
  `SpritePlacementMath`, `MapGroundRing`, `OverhangFade`, Dodge's hints and `AreaMapView`'s outlines.
- The recorded draws stay equal.
- **Built 2026-12-15.**
  - **The camera answers footprints:** `FootprintOnScreen(position, size)` as drawn now, an overload with a pixel offset
    of its own (zero for the cached images), and `TryGetFootprintOnScreen` for a tile that must be on the grid.
    `TileFootprintScreen` gained `Bounds` (whole pixels) and `Translated`.
  - **A placed sprite hangs from `GroundAnchor`**, sized by `TileScreenSize`
    (`SpritePlacementMath.DrawnRectangle(footprint, tiles, source, placement)`).
  - **Glow along the ground row** is read from the footprint in `DrawVisual`; nothing passes a `groundRowY` any more.
  - **Tiny occupants** get a footprint of their own sub-cell, lit along their tile's ground row.
  - **The Details terrain sample** builds its tiles' footprints through `GameMapView.Projection`.
  - **Still 3/4-shaped, for part 4:** the Map tab's grid, hatching, markers and hover outline draw each tile's
    `Bounds` (through `TryGetTileRectangle`), and the Tiny sub-grid splits a tile's box in three. An isometric tile
    needs a diamond for these, drawn with its art.
    The Map tab also picks its zoom by comparing the camera's columns and rows with the area's width and height
    (`AreaMapView.Show`), which holds only where a grid column is a screen column; and the Sprites tab's placement and
    link previews (`SpritePlacementPreview`, `SpriteLinkPreview`) lay out a square tile grid of their own, tiles times
    pixels, rather than drawing through a projection. Both are part 4's, with the isometric art.
  - **Built later the same day:** standing occupants are drawn from `ITileProjection.AnchorTileOf` (`MapDrawOrder`),
    and a tile's ground is filled by `ITileProjection.FillGround` (the off-map black and the plain shadow), held by the
    conformance suite to fills that stay in their tile's box and never overlap a neighbour's.
  - **Tests:** `TestFootprints.At` builds a 3/4 footprint for the placement, fade and ring tests.

### Phase 4: regions and walks

- **`TileRegion` and draw bands (Decision 5)** drive `MapDrawOrder`, `MapWallPlan`, `MapTerrainCells`,
  `MapGlowTexels`, `MapOverlayTexels`, `TouchesDrawnArea`, the pulse-source query and the floating-text cull.
- **The reach box (Decision 6)** replaces the `SpriteReach` constants everywhere. The manifest check and the Workshop's
  previews take the game's box.
- **Built 2026-12-15.**
  - **Regions.** `TileMapCamera.FillGridRegion(overscan, region)` fills the grid's tiles through the projection,
    widened by a `TileOverscan` (`Reaching(reachBox)`, `Plus`); `TileRegion.SetRectangle` for tests and rectangles.
    Each overscan is named where it is used: `TileOverscan.Reaching` (the row walk and the wall plan),
    `MapTerrainCells.OverscanFor`, `MapGlowTexels.OverscanFor`/`MarginTilesFor`, `MapRenderer.TerrainImageOverscan`.
  - **Readers given a region:** `MapTerrainCells.Read(area, layer)`, `MapWallPlan.Plan(cells, walk, reach)`,
    `MapGlowTexels.Build(area, layer, pulses)` (texels over the region's bounding rectangle, transparent outside it;
    `TexelAt` and `OriginTile` in map tiles), `MapOverlayTexels.Begin(grid)`, `MapRenderer.TouchesDrawnArea(area,
    drawn)` row by row, and the ground walk. `AuraView.CopyPulseSourcesReaching` is Game's, so it takes the
    region's bounding rectangle. The floating-text cull already read the camera's region (Phase 2).
  - **`MapDrawOrder.Plan(map, grid, walk, projection, ...)`** plans band by band (`ITileProjection.DrawBandOf`), each
    item matched to its band and kept only inside the walk. The occupied cells are still read as rows, which is
    a 3/4 band; part 4 needs another walk for isometric bands.
  - **The reach box is a value everywhere.** `SpriteReach`'s constants are gone: `SpriteReach.Of`/`OfStretched`,
    `SpritePlacementTiles.ReachBox`/`DrawnTiles`, `SpritePlacementMath.DrawnTiles`/`DrawnRectangle`,
    `SpriteManifestValidation` take a `SpriteReachBox` (`OverhangFade.WatchedRectangle` the projection), and a reach carries
    the box it was checked against (`SpriteReach.Box`, named in the refusal). A wall part's height reads
    `SpriteReach.RowsAboveOf`, which no box changes.
  - **The manifest keeps its box.** `SpriteManifest.Load`/`Read`/`FromEntries` take one
    (`ReachBox`), as does `SpriteManifestResolver`. GameShell passes `GameMapView.ReachBox`; the Workshop App
    passes it through `WorkshopHostOptions.SpriteReachBox`; the Sprites tab's checks, previews and held manifest
    read the loaded one (`SpriteCellDrawer.ReachBox`). The renderer reads its camera's projection's.
  - **The footprint test** holds `ResolvedBlueprint.MaximumFootprintTiles` to `GameMapView.ReachBox`.
  - **Benchmark, windowed, Release, seed 1, frames 600-3600**, baseline build then this build back to back:
    `Draw.Base.MapWindow` 0.276 then 0.252 ms/frame, `Shell.Draw` 0.362 then 0.318, `EcsContext.Update` 1.75 then
    1.78: no row past the skill's threshold, and the map's draw inside the baseline's own 0.25-0.28. The camera
    never moves in the benchmark, so this measures the occupant walk (every frame), not the terrain rebuilds; no
    game argument moves the camera, and the baseline build can't take a new one.

### Phase 5: shader and caches

- **The affine transforms (Decision 7)** go in, `SpriteUber.fx` is recompiled, and `MapTileLayerCache` sizes its
  image from the region.
- The captured effect parameters change form, and the texel each draw point reads stays equal.
- **Built 2026-12-15.**
  - **`SpriteEffectTileTransform`** (UIEngine `Rendering`): two `Vector3` rows, `Inverting(tileToDraw, firstTile)`
    (the inverse of a `TileScreenTransform`, the texture's first tile at 0), `PositionOf` and `AfterOffset`.
    `SpriteEffectGlow.OverTileGrid(texture, tileToDraw, firstTexelTile)` and
    `SpriteEffectTileOverlay.OverTileGrid(texture, tileToDraw, firstTile)` take it; the overlay carries `TilePixels`
    (each axis's screen length). The shader reads `GlowTransformX`/`Y`, `TileOverlayTransformX`/`Y` and
    `TileOverlayTilePixels`; `SpriteUber.fx` recompiled through `fxc`.
  - **The camera** gives `GridTransform` (tile to screen, the grid's top-left tile at 0, dragged) and
    `ScreenBoundsOf(region)` (the box around a region, not dragged). The renderer places the glow by its region's
    first tile, the overlay its quad by its texels' footprint, and `MapTileLayerCache.EnsureRendered` takes the
    image's area: sized from it, drawn into with the area's corner moved to 0, blitted at it less the drag. The
    fill when no image is ready covers the same area.
  - **Recordings:** only the camera geometry's transform lines changed (printed as rows); every texel line is equal.
  - **`--benchmark-camera-pan`** (GameShell, `BenchmarkCameraPan`): the camera moves one tile diagonally every 6
    simulation frames, turning back every 40, so a benchmark measures the images rebuilding. The baseline build
    can't take it.
  - **Benchmark, windowed, Release, seed 1, frames 600-3600**, back to back: baseline build `Draw.Base.MapWindow`
    0.276, `Shell.Draw` 0.358, `EcsContext.Update` 1.90; this build 0.264, 0.332, 1.82 (no row past the threshold);
    this build panning 0.257, 0.325, 1.81, with `Update.Base.MapWindow` (where the images rebuild) 0.100 against
    0.016 still -- the pan's own figure for Phase 7 to hold to.

### Phase 6: keys

- **Screen directions for movement and Dodge (Decision 8).**
- `MapWindowTests`' movement cases and `DodgeDuringActionLockTests` pass unchanged.
- **Built 2026-12-15.** `PlayerMovementController.MovementKeys` and `DodgeFootprint.DirectionalKeys` pair each key with a
  `ScreenDirection`; `ScreenDirectionSteps.StepOf(projection, direction)` (Presentation) makes it the map step through
  `GridStepFor`. The movement controller takes its projection as a constructor argument (GameShell passes the
  camera's); Dodge's key confirm (`ActionTargetingController`) and its key letters (`MapGameOverlay`) read their
  camera's. The behaviour tests pass with only their construction changed (the projection passed in);
  `ThreeQuarterProjectionMatchesTodayTests` holds each key's 3/4 step to today's. No other input names a grid
  direction for a key.

### Phase 7: close

- **`MapProjectionArchitectureTests`.**
- **The after runs (Decision 10)** against Phase 0's baseline. The 3/4 walk reads the same cells in the same order,
  so any difference should be call overhead only. Anything measurable gets fixed (as the earlier rendering rewrites
  did).
- **The recorded-draw tests are relaxed to rules:** the scenes stay as permanent tests, checking what overlaps what,
  what is drawn before what, and which tile each piece sits on, rather than exact quads, so a deliberate art change
  doesn't break them.
- **Docs:** a new IMPLEMENTATION-NOTES section, "Map projection" (with the benchmark results), and the CLAUDE.md
  bullets for UIEngine, Presentation's map drawing, and SpriteFormat's reach box. The notes that name zoom levels
  (the Map tab, Borough's floating text, the Phase 4 rebuild timings) are brought up to date.
- **Built 2026-12-15.**
  - **`MapProjectionArchitectureTests`** reads the engine's and the game's source for every concrete
    `ITileProjection` UIEngine holds (found by reflection, so `IsometricProjection` is covered when it comes); only
    `GameMapView` and each projection's own file may name one. A method named `SetProjection` is not a projection.
  - **After runs**, back to back against the Phase 0 build: headless A/B `EcsContext.Update` 1.461 then 1.442
    (same fingerprint, nothing past A's range); windowed, two interleaved runs a side, `Draw.Base.MapWindow`
    0.259/0.270 then 0.257/0.259, `Shell.Draw` 0.329/0.342 then 0.325/0.326. Nothing to fix. Panning (no
    before): `Update.Base.MapWindow` 0.117, its rise from Phase 5's 0.100 shared by every row (machine drift).
  - **Rules for the scenes** (`MapRendererDrawRuleTests`, replacing `MapRendererRecordedDrawTests` and its 15
    recordings): floors cover the view first; faces and tops sit on their walls; in the wall room the tall face
    and top in front of the hidden hero, and the top over the player, cover and fade them while a face before no
    one doesn't; creatures stand on their footprints (bottom edge, centred) with bar, dodge glow, charge and loot
    marks after them; tiny occupants stay in their tile's grid, phasing ones see-through; shadows lie on exactly
    the flyer's tiles, after what stands there, with no bat drawn; ground marks after floors and faces, before
    tops and creatures. Each holds at all three camera settings. Moving `DrawGroundMarks` after the occupants failed
    the ground-mark rule (then put back). The projection-switch test still compares two whole recordings, and
    `MapCameraGeometryRecordedTests` keeps its three: no art moves them. `MapDrawRecording` keeps each draw as data
    (`RecordedDraw`) beside its line.
  - **Docs:** IMPLEMENTATION-NOTES "Map projection" (with the measurements); CLAUDE.md's UIEngine bullet names the
    tile map and the map-drawing bullet the projection seam, its architecture test and the rule tests; the zoom
    passages in IMPLEMENTATION-NOTES (floating text, the camera, glyph overflow, the 7.3 rebuild timings) and
    TODO.md (screen shake, tile size, dead zone, minimap, glyph overflow) are brought up to date.

## Answered questions

Settled 2026-12-15:
1. **UIEngine rather than Engine:** fine. Part 1 puts nothing in Engine.
2. **Switchable while running:** yes, in Cadence (`TileMapCamera.SetProjection`, Decision 3). DungeonCrawlerWorld
   never switches, because that would take roughly twice the sprites, matching in style.
3. **Glow along a row or at a point:** left for part 4.
4. **Recorded-draw tests:** kept as permanent tests, checking rules rather than exact quads (Phase 7), since the art
   will change over time.
5. **Zoom:** levels are removed; zoom is a sliding scale with no use in the game yet (Decision 3).
6. **Performance:** measured before and after (Decision 10).
