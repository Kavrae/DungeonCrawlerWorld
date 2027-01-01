# Tall sprites, wall faces and tops, and the sprite manifest

Sprites that reach above and beside their tile, walls drawn as a face plus a top that join their neighbours,
turned/flipped/tinted cells, and the builder that authors all of it.

**The row walk** (`Presentation.MapRendering.MapDrawOrder`, a pure planner `MapRenderer` draws).
- **One walk for every projection** (2026-12-22): cells are bucketed by band (`ITileProjection.DrawBandOf`, in 3/4 the
  row); within a band what lies on the floor comes first, then what stands, back to front by `DepthOf` its ground. The
  row rules below are what that gives in 3/4.
- Rows top to bottom, each left to right. Anything that stands up is drawn in the row of the lowest tile
  of its footprint, so a later row overlaps an earlier one and never the reverse: a goblin south of the
  player draws over the player's feet, the player's head over the row above. The order is chosen for what
  overlaps what -- row-major and column-major measured the same.
- Anchors: Blocking and Phasing occupants from the bottom-left tile of their footprint (a multi-tile
  Phasing entity draws once). A corpse lies on the floor and keeps its top-left anchor, so it draws ahead of
  anything standing on its lower tiles. The Tiny sub-grid is single-tile.
- Overscan: the projection's reach box (`SpriteReachBox`, 3/4: 2 rows below the grid and 2 columns either side,
  `TileOverscan.Reaching`), so something anchored just outside still draws the part that reaches in. Tiny occupants
  are only planned inside the grid.
- A wall's live pieces (below) are drawn at the start of their wall's row, ahead of that row's occupants.
- Clicks pick the drawn sprite ("Picking by the drawn sprite, outlines, silhouettes and item labels").
- A moving entity, once walking animations exist, must draw in the bucket of its lower visual row (its
  destination moving south, its origin moving north), or it pops between rows mid-step.

**The reach box and the Huge cap.**
- Everything an entity draws stays inside 2 rows above and 2 columns either side of its anchor tile, and
  nothing below its own tile -- the overscan's size. It is a rule content follows, not a number that grows
  to fit content: manifest load refuses an entry outside it at 1x1 (`SpriteReach`), naming the entry and its
  reach; the builder refuses it at Save with the same message.
- Huge (3x3) fills the box, so no footprint is larger: `ResolvedBlueprint.RequireFootprintWithinCap`, at
  `BlueprintRegistry.Resolve` and `EntityFactory.Spawn`. Anything bigger is built from pieces (TODO
  "Composite buildings").

**Placement** (`SpritePlacementMath`).
- Art decides how big a sprite draws: a manifest entry's `PixelsPerTile` and pivot (default bottom-centre).
  The pivot lands on the footprint's bottom-centre; a larger footprint scales the 1x1 placement per axis
  (2x2 doubles it, 1x2 doubles only its height). A sprite that scaling carries out of the reach box is
  shrunk uniformly about its pivot until it fits -- never clipped. No `PixelsPerTile` stretches to the
  footprint, as before.
- Placement is on the entry, not the cell: every option of an entry shares one canvas layout. It rides on
  `SpriteView.Placement` (Presentation), resolved from the entry for every sprite, a per-instance
  `SpriteComponent` override included. Only the map reads it -- icons always fill their cells.
- The health bar and charging badge sit at the drawn sprite's top (never lower than the footprint's); the
  loot badge and dodge glow stay on the footprint.

**Walls are one entry with two parts.**
- A wall's manifest entry is its face (its own cells, a `Horizontal` set: standalone, left end, right end,
  middle) and `Top` (a `SpriteManifestPart`, a 16-slot `Cardinal` set). One name pairs them, so
  `TerrainDefinition.SpriteName` is all a wall needs.
- The face's height is its placement (a 16x32 face at 16 px per tile is two rows); the top sits on the tile
  above the face's highest row (`SpriteManifestPart.HeightRows`), whether or not that tile draws a face.
  Face + top must fit three rows -- the top is checked raised by the face's height.
- Under a top, a face shows only where the tile south of it isn't a wall, so thick walls read as tops with
  one face row. A wall with no top (glyph-only, a mod's) draws its face on every tile, as walls always did.

**Static versus live** (`MapWallPlan`, a pure planner).
- A face or top whose picture touches only walls and off-map tiles can't hide anything standing, so it goes
  into the cached terrain image -- faces first, then tops. One over a tile something can stand on is an
  overhang: drawn live, in its wall's row, so it covers whoever stands behind and is covered by whoever
  stands in front. A one-row face is always cached.
- The overhang list is rebuilt exactly when the cached image is, so it has the cache's invalidation and
  nothing new to keep in sync. Streaming invalidates for areas up to the overscan plus one tile outside the
  grid (`MapRenderer.TouchesDrawnArea`).
- Overhangs over the player's drawn sprite -- and the inspected entity's, in Detail or Admin inspection --
  draw at 0.7 alpha (`OverhangFade`), instantly. 0.4 read as too faint in game.
- So do overhangs around the player (only the player): their one rectangle is their footprint grown by a tile
  on every side, joined with their drawn sprite (`OverhangFade.PlayerRectangle`), so a one-tile entrance
  through a two-tile-tall wall shows where its floor is. A cached piece never fades, which is fine: it covers only walls.

**Joining** (the group is Game's, the mask Presentation's: `MapTerrainCells`).
- A top's piece comes from the wall's four neighbours (north 1, east 2, south 4, west 8), a face's from left
  and right (east 1, west 2). A neighbour joins when it is a structure in the same link group
  (`TerrainRegistry.GetLinkGroup`: the definition's `LinkGroup`, else its `SpriteName`, else its key,
  interned to an int), or off the loaded map -- so a wall running off the map or into an unloaded
  neighborhood never shows an end cap that would pop. Which structures belong together is content; which
  picture that makes a wall draw is a display rule.
- The mask is computed, never stored: neighbours change after a cell is written, and a stored mask would
  need fixing at every structure write. It is worked out only when the cached image is rebuilt, from the
  copied cell buffer. Read from the wall's own neighbours, not the tile its top is drawn on.
- An empty slot falls back (`SpriteLinks.CellIndexFor`): a face to its standalone piece (the one required
  piece), a top to its fully joined one.
- Variant sets (`SpriteLinks.SetIndexFor`): with no chances saved, the cell's seed modulo the larger set
  count picks the variant, and each part wraps it by its own set count. A linked part may give each set a
  chance in whole percent (`VariantWeights`, adding up to 100, checked at load and refused at the builder's
  Save); a type with any chances reduces the seed to a percentile (0..99) instead, and each part maps it
  through its own cumulative chances. Face and top read the same seed, so matching chances pick matching
  sets.

**Variants are seeds, not rolls.** A cell's look is picked from `Game.World.CellSeeds` -- a hash of its
neighborhood's `LayoutSeed`, its position and its store (terrain per `TerrainLayer`, structures per
`MapLayer`) -- computed on read; nothing is stored per cell (the variant bytes were 5 MiB per neighborhood,
~46 MB live at startup). Generation never asks how many pictures a terrain has, so adding art never shifts a
seeded world, and a tile looks the same on every visit and after an admin edit. An entity's variant comes
from its spawn record's seed through the same hash it always had (`SpriteManifestResolver.TryGetForEntity`),
so creatures kept their looks when it moved out of Game.

**Where the map is drawn** (`Presentation.MapRendering`).
- `MapRenderer` draws the world through a `TileMapCamera`: the flat fill, the cached terrain image, the row walk
  (with health bars, loot and charging badges and the dodge glow, drawn in the entity's turn so a later row
  covers them), the cached glow. It reads only `IMapViewQuery`, `AuraView`, the camera and the manifest --
  not the World, the store or the bus (`MapWindowArchitectureTests`) -- so the map tab can hand it an authored
  layout. Which entities overhangs fade over is its host's input.
- `MapGameOverlay` draws the player's intent over it (targeting, windup fills and telegraphs, Dodge's hints,
  selection); `MapWindow` hosts both, plus floating text, and owns input, pause and camera follow.
- The cached images key themselves on what they show (`MapImageKey`: scroll, grid, tile size, layer). A stale key
  re-renders in `Update`, and `Draw` refuses an image rendered for another key (it draws the uncached path that
  frame), so no camera move has to invalidate anything; the call-site invalidation it replaced had to be repeated
  at every way of moving the camera. Terrain and aura changes are told: `InvalidateTerrain`/`InvalidateTerrainIn`
  (MapWindow forwards the four terrain events, and drops both images when the map's bounds change) and
  `AuraView.Version`.
- `TileMapCamera` (UIEngine) reads its `ITileMapArea` (the game's `MapViewTileArea` over `IMapViewQuery`: bounds,
  on-map), refreshes its own scroll limits, and owns footprints on screen; following the player is MapWindow's. See
  "Map projection".
- Known, not fixed: map fonts are fixed sizes tuned for 36 px tiles, so at a small tile scale (the Workshop Map tab's,
  9 px; the game has no zoom since the map projection plan) a glyph overflows its tile -- Stone floor's `][` under a
  wall shows as a white mark in the row below (TODO.md "Map glyphs overflow their tiles when zoomed out").

**Where the manifest lives.**
- `SpriteFormat` (root project, no references) holds the format and its rules; Presentation loads the file
  into `SpriteManifestResolver` (`SpriteSheetService.Sprites`); Game only names sprites and hands out seeds,
  and never references the library. Views carry a sprite name and seed (`EntityVisualView`,
  `TerrainVisualView`, `ChargingActionView`), never a picture.
- **One model, edited and loaded, no translation file.** Researched against Unreal (editor-only data stripped
  on cook), Unity (source assets + `.meta`, imported artifacts never checked in; editor-only fields on a
  serialized type cause layout mismatches), Godot (`.import`) and Bevy (asset processor): engines translate
  foreign or heavy formats, and load their own data assets as edited. So fields only a tool reads are allowed
  on the records when they are content the next edit needs (spans, an unfinished set's empty slots); editor
  state (layout, zoom, selection) goes in user settings or a sidecar, never a content file; the runtime shape
  is built in memory at load. The same rule applies to every IDE tab's content.
- A sprite name the manifest lacks draws its glyph and is reported once at startup (`MissingSpriteCheck`,
  `Console.Error`); it is never a build failure, since a mod's trial build can't see the manifest. Built-in
  actions awaiting art: QuickAttack, PowerAttack, Dodge, Wand (`MissingSpriteCheckTests` pins the list).
- A terrain's sprite is its background: there is no colour wash under any tile and no entity background.
  Terrain without a sprite (lava, Holy Ground, stone floor) shows its glyph, if any, on the map's flat fill
  under its aura's glow.
- The terrain image reads an area: `MapTerrainCells` copies the grid plus a margin through
  `IMapViewQuery.CopyCells` once per rebuild and resolves looks per type id. Measured on a seeded 256x160
  map, one rebuild's reads went 0.62 -> 0.34 ms (48x28 grid) and 3.68 -> 2.10 ms (180x100) in Release; the
  benchmark can't see it (its player never moves the camera), so the "Map / Terrain cache rebuild" frame
  cost is for the F3 window.
- Inner corners use the plain piece (4 bits can't see diagonals); the 47-piece blob set is the upgrade path.

**Turns, flips and tints** (per manifest cell).
- `Rotation` (0/90/180/270, clockwise) and `FlipHorizontal`/`FlipVertical`, applied flip first, then turn --
  the order `SpriteBatch` applies `SpriteEffects` and rotation in, so they pass straight through
  (`TransformedDrawArguments`). Quarter turns need a square cell. Both flips are written as a 180 turn.
- `Tint` (`#RRGGBB`/`#RRGGBBAA`) is multiplied into whatever tint the sprite draws with. An option's cells
  share one; a linked set's tint is per variant set, written onto each of its cells, so the game reads one
  per cell. Icons read turns and tints too (`SpriteManifestResolver.TryGetFirst`).

**The manifest file and the builder.**
- Everything new is omitted when unset, so an untouched entry re-saves byte for byte; the builder replaces
  an edited entry where it stands. Unfinished linked sets save with `null` empty slots and load; cells that
  don't fit their part's span are marked, not refused. The builder writes each part's span as authoring
  state the game ignores.
- The builder references `SpriteFormat` and nothing else: the same records, JSON, reach check and message,
  placement and link masks the game loads with, and Save runs the game's own load check last. Link groups
  are not in the manifest (they are `TerrainDefinition.LinkGroup`); an old file's `LinkGroup` is dropped.
- `Tests/Presentation/Rendering/ShippedSpriteManifestTests` parses the checked-in `Definitions/Master/Sprites.jsonl` and
  re-serializes it byte for byte.
