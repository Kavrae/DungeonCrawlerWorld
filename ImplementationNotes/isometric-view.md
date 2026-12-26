# Isometric view and the Stone Crypt tiles (2026-12-22)

Part 4 of the isometric overhaul: the game draws in isometric, with painted 128-pixel
art. This is the map of it; each piece has its own entry where one is named.

- **The view.** `IsometricProjection`, 2:1: tile (x, y) is drawn at ((x - y) w/2, (x + y) w/4) for a diamond `w` pixels
  wide. `GameMapView` picks it and the scale: 64, or 128 for a run with `--map-tile-scale=128` (a field in the Debug
  tab's launch options).
- **Neither view knows of the other.** 3/4 does everything isometric does: sprite picking, outlines, silhouettes, slides,
  the camera follow, cut walls, unexplored walls kept hidden, hung torches. What differs is asked of the projection as a
  fact (`DepthOf`, `IsInFrontOf`, `UprightSpritesFillTheirGround`, `WallStyle`, `WholePixelScaleStep`), never "is it
  isometric". The one thing 3/4 lacks is art: an `Edges` wall draws its glyph there. Tests that check a feature run in
  both views (`MapEntityPickerTests`, `MapEntityMotionTests`, `TileMapCameraFollowTests`, `MapWindowProjectionTests`;
  `IsometricWallDrawTests` beside `ThreeQuarterWallDrawTests`).
- **Order.** A band is x + y. `MapDrawOrder` reads the occupied cells once, buckets them by band, and within a band draws
  what lies on the floor first and the rest by the depth of its ground, fractions included. 3/4 uses the same walk.
- **Placement.** `SpritePlacementFrame.Isometric`: tile widths across and tile heights down. A sprite's pivot stands on
  the centre of its footprint, not the south corner the art was made for, so feet are in the middle of the diamond; a
  larger footprint scales it by (columns + rows) / 2. `PixelsPerTile` counts source pixels per tile **width**: 128 for the
  painted art, 32 for Pixel Crawler creatures. The reach box is 8 tile heights above, 2 tile widths beside, 0 below.
- **Floors** are 128 x 64 pictures with no pivot, laid flat over the diamond in the cached terrain image.
- **Light.** An upright sprite reads the light at one point, the ground it stands on, and never an aura's glow ("Aura look")
  (`SpriteDrawStyle.GroundPoint`), since a tall picture crosses several tiles' ground and would be striped. What lies flat
  reads them per pixel.
- **A sheet is decoded once.** `SpriteSheetService` decodes the PNG on the processor, takes the painted pixels
  (`SpritePaintMask`, a bit each, which the picker's boxes are worked out from) and uploads the texture. Nothing is read
  back from the graphics card, which stalled a frame. (Its file is read again only to make an icon's small copy: "Icons in
  text".)
- **Smooth sheets.** A sheet's `Smooth` (`"sm"`) loads it with mipmaps (`SmoothTextures`, premultiplied), and the batch
  samples a mipmapped texture linearly. Pixel art stays point-sampled.
- **The rest:** "Isometric walls", "Sprite packs and what a build copies", "Steps slide and the camera follows",
  "Picking by the drawn sprite, outlines, silhouettes and item labels" and "The Workshop in isometric".
- **Measured** (Release, seed 1, frames 600-3600; ms/frame) against the build saved before part 4
  (`baseline-build-release-pre-isometric`):

  | | Before | After |
  |---|---|---|
  | Headless A/B, 3 runs each, `EcsContext.Update` | 1.306 | 1.252 |
  | Walking, `Draw.Base.MapWindow` | 0.208-0.234 | 0.410-0.441 |
  | Walking, `Shell.Draw` | 0.289-0.322 | 0.496-0.530 |
  | Walking, `Update.Base.MapWindow` | 0.014-0.016 | 0.050-0.051 |
  | Panning, `Draw.Base.MapWindow` | 0.167-0.177 | 0.281-0.285 |
  | Panning, `Shell.Draw` | 0.230-0.244 | 0.347-0.353 |
  | Panning, `Update.Base.MapWindow` | 0.098-0.105 | 0.142-0.143 |
  | Worst simulation frame, windowed | 13.3-18.5 | 8.5-8.7 |

  The worlds differ (the player was a temporary 3x3 before), so the headless rows show only that nothing got slower.
  The map costs about 0.25 ms/frame more while walking and 0.15 while panning, about 1.5% of a frame at 60. It is past
  noise and accepted. Timers around each part of the draw named: planning the order (0.06, looking up each occupant, not
  scanning tiles), the wall slabs, the creatures, floating text and the overlay. More tiles are in view, walls are
  drawn live, and the camera's easing rebuilds the images more often. At 128 pixels a tile the walk's map draw is 0.29.
- **Saved while measuring:** floating text is skipped by where it is on the screen (`FloatingTextRenderer.IsNearView`:
  the box of tiles around an isometric view is mostly off it); walls whose pictures all lie off the view are dropped
  whole from the plan (`MapWallPlan.KeepWallsReaching`); whether a slab's tiles are explored no longer works out their
  light (`IMapSight.IsExplored`); the pointer's pick plans only entities (`MapDrawOrder.PlanEntities`). Reading the
  occupied cells row by row over the diamond, not its box, was tried and saved nothing.
- **The "slow state" is the machine's.** Some windowed runs read 20-100% high on every row, the simulation's included.
  The build from before part 4 does it too, so compare only runs interleaved in one sitting.
- **Left out, each a TODO:** animation ("Walking and action animations", "Animation primitives"), floor transitions
  ("Autotiling with terrain sets"), "Chests that show whether they are open or empty", "Decorative fixtures", "Doors that
  open and close", and "Isometric characters".
