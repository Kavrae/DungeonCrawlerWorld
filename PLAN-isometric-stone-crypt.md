# Isometric with the Stone Crypt test tiles

Plans part 4 of the isometric overhaul:
- **The game's map switches to the isometric projection.** Cadence gets `IsometricProjection` beside
  `ThreeQuarterProjection`, and `GameMapView` names it. Nothing else names a concrete projection, as part 1 left it.
- **Drawn with the Stone Crypt HD test tiles** (`Content/Spritesheets/StoneCrypt_FREE`) wherever they have art: floors,
  walls, a chest, braziers, sacks. **Pixel Crawler art stays wherever Stone Crypt has none**: every creature, the
  shrines, the shops, the test dummy, loot bags, and every icon outside the map. That is a stage, not the end: Sprites
  Phase 1 was Pixel Crawler, Sprites Phase 2 is Stone Crypt in place of all of it (Phase 5 below, once the user has the
  art), and Sprites Phase 3, the last, is custom generated sprites.
- **The Diablo fixes are part of the plan**, as agreed when the overhaul was set out: walls cut away in front of the
  player, the player seen through what covers them, a highlight on the hovered tile, and item labels on a key.

The earlier parts: 1 the projection seam (`PLAN-map-projection.md`, done), 2 field of view and darkness
(`PLAN-field-of-view-and-darkness.md`, done), 3 pathfinding and click-to-move (`PLAN-pathfinding-and-click-to-move.md`,
done).

Written 2026-12-18 from a read of the art, the code and the earlier plans.

**Status:** confirmed 2026-12-18 (the answered questions at the end). Phases 0 to 3 built and checked (3 on 2026-12-20). Phase 4 built and checked 2026-12-22. Phase 6 built and checked 2026-12-22. Phase 5 added, built and checked 2026-12-22, its follow-ups built the same day; the phases after it moved up one. Phase 5's follow-ups checked 2026-12-22. Phase 7 built and checked 2026-12-22. Phase 5b (isometric characters) moved to TODO.md: no pack found. Phase 8 built and checked 2026-12-22; two changes asked for in that check (arrivals wait for the slide, dodges slide) built and checked the same day. Phase 9 built and checked 2026-12-22, the fix from that check (Lighting showed no torch's light) included. Phase 10 built and checked 2026-12-22, the final regression list passed. **Part 4 is complete.**

## What the art is

Version 1.4 of the free pack. Everything is hand-painted HD, 2:1 isometric (a tile is twice as wide as it is tall),
lit from the top-left. Every size comes twice, @128 (a tile 128 x 64 pixels) and @256 (256 x 128). The pack also
ships a Godot project, Tiled maps and a Phaser demo. Only the PNGs and `stone_crypt_free.json` (sizes, footprints,
pivots, frame counts, autotile masks) matter here, and the rest stays unused in the folder.

### 1. One PNG per sprite, no sheets

**Every sprite is its own PNG**, each a different size and none on a grid. The fx and vfx are the only strips. So a
Stone Crypt "sheet" in our Sheets table is one PNG whose cell is the whole image (see Phase 3).

### 2. Footprint and pivot

- **A tile is a 2:1 diamond:** 128 x 64 at @128. Floors are exactly that size.
- **One placement rule for everything that stands:** the image's bottom-centre is the south (lowest on screen)
  corner of its footprint. This is our placement's default pivot (bottom-centre on the footprint's ground anchor), so
  no Stone Crypt sprite needs a pivot set, once the isometric ground anchor is the footprint's front corner
  (Decision 3).
- **Floors** are drawn with their top corner on the tile's top corner, which is the same thing as their bottom-centre on
  the south corner.
- **Decals** pivot at their centre. Nothing in the game would use one yet.
- **Depth:** the pack orders by x + y of the footprint's centre, which is our band rule (Decision 2).

### 3. Walls: thin slabs on the lines between cells

This is the one real mismatch with the game. **Stone Crypt walls stand on the edges between cells**, a quarter of a
tile thick. **The game's walls fill whole cells** (a structure per cell, which movement, sight, auras and paths all
read). Decision 5 is how one is drawn with the other.

- **The pieces:**

  | Piece | Footprint (tiles) | @128 image | Use |
  |---|---|---|---|
  | `wall_tall_x` / `_y` | 1 x 0.25 / 0.25 x 1 | 232 x 234 | full-height wall, running along x (down-right) or y (down-left) |
  | `wall_cut_x` / `_y` | same | 232 x 87 | the low cutaway of the same wall |
  | `corner_tall`, `corner_cut` | 0.25 x 0.25 | 136 x 210, 136 x 63 | the pillar where two wall lines meet |
  | `wall_doorway_x` / `_y`, `door_closed_*`, `door_open_*` | 1 x 0.25 | 232 x 234, 232 x 176 | an arch and its door; the game has no doors |

- **Height:** a tall wall rises about 190 pixels above its footprint at @128, about three tile heights. A cut wall is
  about 45 pixels, under one tile height. The corner pillar is a little shorter than the tall wall.
- **How they join:** they don't link like our sets. Each slab is placed on its line, and a corner pillar fills the
  0.25 square where two lines meet at a room's corner. The pack's rule: a room's north wall sits at `y0 = y − 0.25`, its
  south wall at `y0 = y + 1`, west at `x0 = x − 0.25`, east at `x0 = x + 1`.
- **Cutaway:** the pack uses the cut walls for walls facing the camera (a room's south and east walls), and for any wall
  standing between the camera and the player.

### 4. Floors

- **Four seamless floors:** `floor_flag` (flagstone), `floor_cracked` (the pack uses it as a 25% variant of
  flagstone), `floor_moss` and `floor_broken`.
- **28 transitions:** flagstone to moss, and flagstone to broken, 14 each. They are corner-Wang tiles: a terrain per
  tile *corner*, mask N 1, E 2, S 4, W 8 (the diamond's top, right, bottom and left corners). The game keeps a terrain
  per tile, not per corner, so these need a dual-grid rule to use (Decision 12).
- **Variants:** flagstone has one variant (cracked), the others none.

### 5. Props, fixtures and characters

- **18 props** (footprint 1 x 1 unless named):
  - containers and fixtures: `chest_closed`/`chest_open`, `barrel`, `crates`, `sacks`, `table`;
  - light: `wall_torch` (painted for a wall along y, mirrored for one along x, with its flame's offset in the JSON),
    `brazier` (floor-standing, flame offset too);
  - floor dressing: `bone_pile`, `rubble`, `stalagmites`;
  - states: `spike_trap_down`/`_up`, `lever_off`/`_on`, `sarcophagus_closed`/`_open` (2 x 1);
  - `stairs_down` (1 x 2, a level exit).
- **No characters at all.** No creature, player, NPC or monster. Pixel Crawler keeps all of those (Decision 9).

### 6. Icons, fx and vfx

- **Icons:** 20 loot icons (`sword` ... `key`, including `potion_health`, `potion_mana`, `scroll`, `gold`), each plain
  and framed in four rarities, plus the four empty frames: 104 files at each of @64 and @128. Outside the map
  (answered: they stay out of this plan).
- **fx (flipbook strips, frame i at x = i x frame width):**

  | Strip | Frames | fps | @128 frame | Use |
  |---|---|---|---|---|
  | `fx_flame` | 8 | 12 | 28 x 48 | loop, on a torch or brazier cup |
  | `fx_sparkle` | 8 | 10 | 32 x 32 | loop over loot |
  | `fx_dust` | 6 | 14 | 80 x 44 | one-shot: a door or chest opening, rubble |
  | `fx_loot_ring_<rarity>` x4 | 8 | 8 | 64 x 32 | loop under dropped loot |

- **vfx (strip, optional additive glow strip, and the frames as single PNGs):**

  | Effect | Frames | fps | Loop | Blend | @128 frame |
  |---|---|---|---|---|---|
  | `vfx_torch_glow` | 12 | 10 | yes | add | 96 x 96 |
  | `vfx_loot_glint` | 12 | 12 | yes | normal + add glow | 48 x 48 |
  | `vfx_hit_spark` | 8 | 20 | one-shot | normal + add glow | 64 x 64 |

- **All of these animate,** and the sprite format has no animation (memory: animation entries deferred until
  "Walking and action animations"). Decision 11 defers them.

### 7. Which size

- **The game draws at about 64 pixels a tile across** (Decision 1), so @128 is drawn at exactly half size and @256 at
  a quarter. @128 is the size: half the texture memory and upload of @256 and a quarter of its pixels, with no loss at
  half size. @256 would only matter at a zoom past 128 pixels a tile, which nothing in the game reaches.
- **Smooth art needs smooth sampling.** Every UI pass samples `PointClamp` (`SpriteEffectBatch`), which is right for
  Pixel Crawler's pixel art. Painted art shrunk by half under point sampling drops every other pixel and shimmers as the
  camera moves (the memory note on a thin glyph's shimmer is the same effect). Decision 8.

## What the code says today

### 1. Already in place

- **The seam is whole** (part 1): `ITileProjection` answers transform, footprint on screen, visible region, draw band,
  anchor tile, sprite box, subdivision, ground fill, grid step for a screen direction, scroll limits and the reach box.
  `TileMapCamera` holds only state, and `GameMapView` is the only code naming a projection
  (`MapProjectionArchitectureTests`, which finds `IsometricProjection` by reflection once it exists).
- **The conformance suite is abstract** (`TileProjectionConformanceTests`), so isometric runs it with no new suite.
- **Everything that reads tiles from pixels is affine:** the glow, the tile overlay and the light texture all map a draw
  position to tile coordinates through `SpriteEffectTileTransform`. A diamond needs no new shader math for any of them,
  so washes, light and glow come out diamond-shaped by themselves.
- **Hover picking is the inverse transform,** so diamond picking is already right.
- **Keys name screen directions** (`ScreenDirection`, `GridStepFor`), and the held step keeps each axis to one tile
  (`MovementKeys.HeldStep`).
- **The path is drawn through `TileToScreen`** (`MapGroundLines`), so its lines follow any projection.
- **Sight, light and paths are Game's** and never ask how the map looks. Part 4 changes nothing in Game, except where
  a question below says so.
- **The draw rules are rules, not recordings** (`MapRendererDrawRuleTests`), read through the camera, so a new
  projection and new art don't break them.

### 2. What is missing or assumes 3/4

| Found | Consequence |
|---|---|
| No `IsometricProjection` | Phase 1 |
| `MapDrawOrder` reads occupied cells as rows (`GetOccupiedCellsIn` walks Y then X) and matches each to its band as it goes, which only works while a band is a row | An isometric band is a diagonal: the walk gathers the region's occupied cells and buckets them by band (Decision 2) |
| `SpriteReachBox` counts rows above and columns beside in 3/4 tiles, and `ResolvedBlueprint.MaximumFootprintTiles` is held equal to it | An isometric box, and a rule for "a footprint fits the box" per projection (Decision 4) |
| Placement scales a larger footprint's sprite per axis (2x2 doubles both, 1x2 doubles only the height) | Isometric scales by the footprint's screen width (Decision 3) |
| Walls are a 3/4 face (`Horizontal`) plus a top (`Cardinal`), planned by `MapWallPlan` from 4-neighbour masks | Isometric walls are slabs on a cell's open edges with corner pillars, which need diagonal neighbours too (Decision 5) |
| The glow and the light are read along a ground row (`GroundRowY` in the vertex, read at the pixel's x) | A diagonal footprint has no ground row: an upright sprite reads one ground point (Decision 7). Part 1 left this to part 4 |
| `FillGround` and the Tiny sub-grid fill rectangles | Diamonds (Decision 6) |
| The overlay's fill rises from a tile's bottom edge and its ring fades in from the edges | In tile space both become diamond-shaped with no new math, but the rise reads from the south corner (Decision 6) |
| Flying shadows are the `Shadows` linked set, 3/4 pixel art | A diamond shadow per tile (Decision 6) |
| Every pass samples `PointClamp` | Smooth sheets sample linear with mipmaps (Decision 8) |
| Clicking an entity picks the tile under the cursor; "a tall sprite's head isn't a click target" | In isometric a creature's body is drawn over the tiles behind it: picking by what is drawn (Decision 10) |
| `OverhangFade` fades a live wall piece over the player to 0.7 | Isometric back walls are three tiles tall: swap them for their cut piece instead (Decision 5) |
| The Workshop's Map tab draws its grid, hatching, markers and hover outline from tile `Bounds` rectangles, and fits an area by comparing columns and rows (part 1, Phase 3 notes) | Diamonds, and a fit by the region's screen box (Phase 9) |
| The Sprites tab's placement and link previews lay out a square grid of their own | They draw through the game's projection (Phase 9) |
| `WallTorch` is a floor fixture in front of a wall, drawn from the Pixel Crawler sheet | Drawn as a Stone Crypt torch or brazier (Decision 9) |
| Things in one band are drawn in x order, fine for rows of whole tiles | A 3x3 beside a 1x1, or a wall slab beside a creature, can be drawn the wrong way round: sort a band by footprint depth (Decision 2) |
| A step moves a sprite and the camera a whole tile at once (`MapWindow` calls `CenterOn` the frame the player's tile changes) | In isometric that is a diagonal jump of the whole map: steps slide, the camera pauses then eases (Decision 14) |
| Item labels on a key collide with Left Alt (part 3's note) | Labels take Left Alt; the targeting switch moves to T (Decision 13) |

## Decisions

### Decision 1: the isometric projection and the game's scale

- **`IsometricProjection` (UIEngine `TileMaps`)**, 2:1, its transform at scale `w` (the diamond's width in pixels):
  tile (x, y) goes to ((x − y)·w/2, (x + y)·w/4). The tile's top corner is at its (x, y), its south corner at
  (x + 1, y + 1).
- **Its answers:**
  - **Band:** x + y. **Anchor tile:** the footprint's south (last) tile, (x + width − 1, y + height − 1).
  - **Footprint on screen:** `Bounds` is the diamond's box, `GroundAnchor` the south corner (the pack's pivot), and
    `TileScreenSize` (w, w/2).
  - **Visible region:** a rotated rectangle of tiles, as rows of x ranges, widened by the overscan.
  - **Grid steps** (screen up is north-west in the grid): Up (−1, −1), Down (1, 1), Left (−1, 1), Right (1, −1).
    W+D is up-right: (−1, −1) + (1, −1), kept to one tile an axis, is (0, −1), which is screen up-right.
  - **Scroll limits:** the box of the projected map bounds.
- **The game draws at `w` = 64** (answered). A diamond is then 64 x 32, and @128 art is drawn at exactly half size,
  the first mip level. 64 shows about 20% more tiles than today's 36 x 36, which the benchmark judges.
- **128 is one switch away, for testing.** `GameMapView.TileScale` stays the one place the scale is chosen, and GameShell
  takes `--map-tile-scale=N` (64 or 128; whole pixels, even) to override it for a run, so both can be played and
  benchmarked from the same build. The Debug tab's launch options get the field, so Play can start either. At 128 the
  @128 art draws at 1:1, a quarter as many tiles are in view, and the same sprites, reach box and placement apply,
  since everything is in tiles. If testing settles on 128, the default changes in `GameMapView` and nothing else.
- **`GameMapView.TileScale` becomes the projection's scale:** in isometric, the diamond's width.

### Decision 2: the occupant walk buckets by band

- **`MapDrawOrder` reads the occupied cells over the region's bounding rectangle once, then buckets them by band** with
  a counting sort into a reusable array (band minus the first band is the bucket index). Then it plans band by band,
  as today. Shadows and overhangs are bucketed the same way.
- **3/4 keeps its row-by-row path,** with no bucketing, chosen by whether the projection's bands are rows (a
  projection member, `BandsAreRows`). So the 3/4 walk keeps its measured cost.
- **The rectangle is about twice the visible tiles** in isometric, but the occupancy read is a bitmask per column and
  visits only occupied cells, so the extra area is cheap. Phase 3 measures it.
- **Within one band, things are sorted by the depth of their footprint's centre,** x + y with fractions, as Stone Crypt's
  own rule does, after floor-level things (corpses, piles, shadows). A 3x3 creature's centre is a tile and a half deeper
  than its top-left tile, and a wall slab's centre sits on its edge of the cell, not at the cell's middle, so neither is
  drawn over a neighbour in its band that stands in front of it. Ties go to the greater x, then the entity id, so the
  order never flickers. A band holds a handful of things, so an insertion sort over the bucket is enough.
- **Why the band alone isn't enough:** two things in one band can both be bigger than a tile, or not a whole tile
  (slabs). Classic engines either cut large sprites into one-tile slices or sorted by footprint. Sorting by the
  footprint's centre inside the band is that rule, kept to the few items one band holds, and the reach box (Decision 4)
  keeps the cases it must decide few.
- **A moving entity** draws in the band of the tile it is moving into (Decision 14), at the depth its slide has reached.

### Decision 3: placement in isometric

- **The pivot lands on the footprint's south corner.** That is Stone Crypt's rule, and our default pivot
  (bottom-centre) already is it. Pixel Crawler creatures stand on the same point.
- **`PixelsPerTile` counts source pixels per tile width.** Stone Crypt @128 sprites are 128. Pixel Crawler creatures are
  re-tuned for isometric (Phase 6): 32 is the starting value, so a 16-pixel-wide character stands half a diamond wide.
- **A larger footprint scales uniformly by its screen width over one tile's:** (width + height)/2. So a 2x2 or 3x3 is
  scaled 2 or 3 times, and a 2x1 sarcophagus or a 1x2 staircase 1.5 times. A sprite authored for its own footprint, like
  the sarcophagus or stairs, sets `PixelsPerTile` so its footprint draws at 1 (the sarcophagus at 192: its 230-pixel
  width across a 2x1 diamond's 192). Per-axis scaling has no meaning on a diamond.
- **The shrink-to-fit rule stays:** a sprite that scaling carries out of the reach box is shrunk about its pivot until it
  fits.
- `SpriteBoxOnScreen` is already the projection's, so this is `IsometricProjection`'s own code plus a scale rule
  the projection answers (`SpriteScaleFor(footprintTiles)`).

### Decision 4: the isometric reach box

- **The box counts what a 2:1 view needs:** `RowsAbove` in tile heights (w/2) above the anchor's south corner,
  `ColumnsBeside` in tile widths either side of it, `RowsBelow` 0. `SpriteReachBox` keeps its fields, and each
  projection documents its units, since only the projection and the walks read them.
- **From the art:** the tall wall rises 3.7 tile heights above its pivot, the torch 2.7, the corner pillar 3.3. The
  widest sprite beside its pivot is the stairs, about 1.1 tile widths. A 3x3 footprint alone is 1.5 tile widths either
  side and 3 tile heights up.
- **Proposed box: 4 rows above, 2 columns beside, 0 below.**  (Now 8 above: Phase 3 and Phase 6 notes.) Phase 1 checks every Stone Crypt sprite and every re-tuned
  Pixel Crawler sprite against it, with the numbers in the phase's notes.
- **The Huge 3x3 cap stays.** The test holding `ResolvedBlueprint.MaximumFootprintTiles` to the box asks the projection
  whether a footprint of that size fits its box (`ITileProjection.FitsFootprint`) rather than comparing numbers, so
  it holds in either view.
- **The overscan is the box** (`TileOverscan.Reaching`), turned into tiles of the grid by the projection.

### Decision 5: walls are slabs on a wall cell's open edges

The game keeps whole-cell walls. What is drawn for a wall cell depends on which of its neighbours are open.

- **A slab on each open edge, inside the wall cell.** For each cardinal neighbour that isn't a wall of its link group,
  the cell draws a slab on that edge: the x slab on its north or south edge, the y slab on its west or east edge. That
  is exactly the pack's room rule seen from the wall's side: a room's north wall is the slab on the south edge of the
  wall cell above the room (`y0 = y − 0.25`).
- **Tall or cut by which way it faces:** a slab on a wall cell's south or east edge faces the camera from the far side
  of a room (a room's north or west wall): tall. One on a north or west edge stands between the camera and the room (a
  room's south or east wall): cut. This is the pack's cutaway rule, and it is static, so these go in the cached image
  when they cover only walls.
- **Corner pillars** fill the 0.25 square where two slabs meet at a room's corner. That takes the diagonal neighbours:
  a wall cell whose two cardinal neighbours on one corner are walls and whose diagonal there is open draws a pillar in
  that corner. The mask grows from 4 bits to 8 (`MapTerrainCells` computes it from the copied cell buffer, as today;
  still never stored).
- **Under a wall, nothing.** No floor is drawn under a wall cell, so the part of the cell no slab covers is the map's
  black fill: solid rock reads as darkness, which suits the oppressive feel (answered).
  A one-thick wall between two rooms shows a tall slab, a black strip and a cut slab.
- **The back wall the player is behind is cut.** A tall slab is three tile heights, so one on the far wall of the room
  to the south covers the cells just north of it. A live tall slab whose picture covers the player's watched area
  (`OverhangFade.PlayerRectangle`: the footprint grown by a tile, joined with the drawn sprite) draws its cut piece
  instead, as the pack prescribes. The inspected entity's keeps today's 0.7 fade, with the tall piece.
- **Static and live as today:** a piece whose picture touches only walls and off-map tiles is cached; one over a tile
  something can stand on is drawn live in its wall cell's band. `MapWallPlan` asks the projection where each piece is
  drawn, and the 3/4 face-and-top plan stays as it is for 3/4.
- **In the format:** a new linking, `SpriteLinking.Edges`, for one entry holding a wall's pieces in fixed slots per
  variant set: x slab tall, y slab tall, x slab cut, y slab cut, pillar tall, pillar cut (6 slots; the cut and pillar
  slots may be empty, falling back to the tall slab and to nothing). The slab thickness (0.25) is the entry's
  (`EdgeThickness`), so the plan places each piece's pivot on its own footprint's south corner. Variant sets and
  chances work as for any linked part. The Workshop's picker lays the slots out like a Cardinal set's
  (`SpriteLinkLayout`).
- **Doors and doorways** are left out: the game has no doors. They stay registered for a doors feature.
- **Light:** a wall cell is lit by `PlayerSight.LightTileOf` (the brightest open tile beside it in view) as today, so
  no slab shows light from behind it.

### Decision 6: ground marks, overlay, Tiny and shadows on diamonds

- **`FillGround` fills a diamond:** a white diamond texture (the `FillRectangle` texel's counterpart, anti-aliased edges)
  drawn in each tile's box. The conformance suite already holds fills to their own tiles.
- **The Tiny sub-grid is three by three small diamonds** (`SubdivisionOnScreen`), each lit along its tile.
- **The selection ring** (`MapGroundRing`) is an ellipse in the footprint's box. A 2:1 ellipse under a diamond is what
  isometric games draw, so it needs nothing.
- **The overlay** already reads tiles in tile space through the affine transform, so its washes and rings are
  diamonds. The fill's rise (a windup charging) goes from the south corner toward the north corner (x + y in the tile),
  and the ring's fade is measured from the diamond's edges. The overlay's per-tile pixel sizes come from the
  transform's scale, as part 1 left them.
- **Path lines and the destination outline** (`MapGroundLines`) are already projected. The outline is the footprint's
  diamond.
- **Flying shadows become a soft diamond per covered tile,** darker where the tile's four neighbours are also covered
  (the same mask, a generated texture of 16 shapes), drawn after what stands in that band. The 3/4 `Shadows` set stays
  for 3/4.
- **Bars, badges and floating text** sit where they do today, relative to the drawn sprite's top and the footprint's
  box. In isometric the box is the diamond's, so the loot badge sits at its right corner. Checked in Phase 3.

### Decision 7: an upright sprite reads light and glow at one ground point

- **Today** a standing sprite reads the glow and the light along its ground row: a pixel at x reads the tile at x on
  that row. In isometric, x on the screen crosses several tiles' ground along no row, so a tall sprite would be striped
  by the tiles beside it.
- **Instead,** each upright draw carries one ground point in its vertex (the footprint's centre, in screen pixels), and
  the shader reads glow and light there. The whole sprite takes the light of the ground it stands on, which is how the
  wall rule already works (one light per wall cell). A wall piece's point is its light tile's centre.
- **Floors and everything lying flat** read per pixel, as today: that is what makes light pool on the ground.
- In 3/4 the ground point is a single point on the ground row, so a wide 3/4 sprite stops showing a light edge across
  it. That is a visible change in 3/4 only, which the game no longer draws; the Workshop's 3/4 code paths and tests keep
  working.
- `SpriteUber.fx` is recompiled through `fxc`, with the `.fxb` and its hash.

### Decision 8: smooth sheets

- **A sheet record gets `Smooth`** (`"sm": true`, default false): its texture is loaded with mipmaps and sampled
  `LinearClamp` with mipmaps. Pixel Crawler stays point-sampled. The Sheets tab shows it as a checkbox.
- **No extra pass:** the batch already flushes when its texture changes, so the sampler is set per flush from the
  texture's sheet. The UI's one pass through the sprite effect is unchanged.
- **The cached terrain image** is rendered at the camera's scale, then blitted 1:1, so its floors are sampled once,
  smoothly, at build time.
- **Mip generation** is done once at load, on the main thread as textures are created today. Phase 2 measures startup.

### Decision 9: what each thing is drawn with

| Game thing | Drawn with | Notes |
|---|---|---|
| Stone floor | `floor_flag` x3 and `floor_cracked` x1 (25%) | today glyph-only |
| Dirt | `floor_broken` | |
| Grass | `floor_moss` | |
| Lava, Holy Ground | glyph, glow and light, as today | no art in the pack |
| Wall | the `Edges` wall entry (Decision 5) | |
| Treasure Chest | `chest_closed` | `chest_open` once emptied is a follow-up (a state the game would have to report) |
| Item Pile | `sacks` | |
| Wall Torch | `wall_torch` on the wall behind it (answered) | hung in Phase 4 |
| Player, every creature, fairies, ghosts, Test Dummy | Pixel Crawler, re-tuned (Decision 3) | the pack has no characters |
| Shrines, shops, shop stand, aura anchors | Pixel Crawler | |
| Loot bags, icons, the UI | unchanged | Stone Crypt icons stay out of this plan (answered) |

- **Each is a sprite record named by Guid,** and the terrain and blueprints point at the new records. The old 3/4 wall
  and floor records stay in the table, unreferenced, for 3/4.
- `barrel`, `crates`, `table`, `rubble`, `stalagmites`, `bone_pile`, `sarcophagus`, `spike_trap`, `lever` and
  `stairs_down` get sprite records in Phase 3, but no blueprint uses them yet. Decorative fixtures for the starting area
  are a follow-up (they would be new blueprints, and each must be a Blocking fixture so paths treat it as a wall).

### Decision 10: entities are picked by what is drawn

- **In 3/4 a creature's sprite reaches two rows up; in isometric, three to four tile heights** over tiles behind it. A
  click on a goblin's head would pick the tile behind it, and the press would walk there instead of attacking.
- **Rule:** the pointer picks the front-most seen entity whose drawn sprite box holds the cursor, its box trimmed to the
  sprite's opaque columns' extent (a box, not pixels). Otherwise it picks the tile under the cursor, as today. Front-most
  is the last drawn: the later band, then the later in its band.
- **One rule for every pointer reader:** hover, Ctrl+click select, a left press on a creature or container, the context
  menu, a double-click, a drop onto a container or corpse, Target mode's mark under the cursor, and the hover highlight.
  It is one method beside the sight check (`MapViewState`'s hit test), so they can't disagree.
- **The ground still picks by tile** for walking, Ground mode aiming and drops onto the ground.
- **Walls are never picked.** A cut wall is low enough not to matter, and a tall one in front of the player is cut
  (Decision 5).
- **Tiny entities** pick by their sub-diamond, and Phasing ones by their box like anyone else.

### Decision 11: animation is deferred

- **fx and vfx need animation entries** (frames, fps, loop, blend, anchor), a clock in the resolver, and one-shots spawned
  from game events (a hit spark on `DamageTaken`). That is the "Walking and action animations" TODO's foundation.
- **Part 4 draws every sprite still**, though steps slide (Decision 14). The torch flame is already painted on `wall_torch` and `brazier`. The torch glow is
  the Torch Light aura's light and glow, which part 2 already draws.
- **The strips are registered in Phase 3 as sheets** of their frame size, so the animation plan finds them cut and ready.

### Decision 12: floor transitions are deferred

- **They need a terrain per tile corner,** and the game keeps one per tile. The usual answer is a dual grid: floors
  drawn half a tile offset, each drawn tile's four corners read from the four world tiles around that point. It changes
  what a floor picture means, the terrain image's walk and the Workshop's previews, and needs a new linking
  (`SpriteLinking.Corners`, 16 slots).
- **Without it** moss and broken floor meet flagstone on a hard diamond edge, which reads fine for test art.
- So: deferred to a TODO, "Floor transitions on a dual grid", as answered.

### Decision 13: the Diablo fixes

- **Walls cut away in front of the player:** Decision 5.
- **The player seen through what covers them:** after the row walk, the player is drawn again as a flat silhouette (a
  new `SpriteDrawMode.Silhouette`: the sprite's alpha, one colour, 35%), so a tall creature or prop in front shows the
  player's outline through it. The same for the inspected entity. Only those two, so the cost is two draws.
- **The hovered tile:** a thin diamond outline on the tile under the cursor (a ground mark, so it lies under what
  stands), shown only where the player has explored. While an entity is picked (Decision 10) the outline goes around its
  footprint instead.
- **Item labels on Left Alt** (answered): every item pile and lootable corpse in view gets its contents' name over it
  while Left Alt is held, and a click on a label acts on its pile. Labels never overlap: each is pushed up until it is
  clear.
  - **Alt+click stays Force Move.** A press with Alt held goes to a label when it lands on one, else it is a Force Move,
    as today. A label is drawn over the map, so it is hit first.
  - **The targeting mode switch moves to T** (a tap, `TargetingModeKeyInputHandler`, with the new mode shown at the
    cursor, refused mid-windup as today). T is unbound in the game, and T for Target. It is a held-back printable hotkey,
    so typing in a text box never switches it. The Left Alt tap and its "a press while held cancels the tap" rule go.

### Decision 14: steps slide, and the camera follows after a pause

In 3/4 a step is one tile across. In isometric it is a diagonal jump of half a diamond each way, and the whole map jumps
with the camera. Every isometric game slides characters between tiles and eases its camera, with or without walking
animation.

- **A step is drawn as a slide.** When an entity's tile changes by one step, its drawn position moves from the old tile
  to the new one over the step's time: the frames until it may step again (its movement interval), capped at 0.25 s
  so a slow creature doesn't lag far behind where it really is. It is presentation only: Game still moves a whole tile at
  once, and every rule (targeting, sight, paths, contacts) reads the tile.
  - **What slides:** the sprite, its health bar and badges, its selection ring, its flying shadows and its silhouette.
    What marks a tile (washes, the path, the hovered-tile outline) stays on tiles.
  - **Draw order:** a sliding entity is drawn in the band of the tile it moves into, at its slid depth (Decision 2), so it
    never pops between bands mid-step.
  - **Jumps aren't slid:** a teleport, a spawn, a move of more than one tile and anything stepping while unseen go
    straight to the new tile.
  - **A Dodge slides too, 2.5 times as fast** (asked 2026-12-22 in Phase 8's check; first built as a jump).
  - **What a walk came to do waits for the slide** (asked 2026-12-22): a chest or shop opens once the player is drawn
    beside it, not the frame Game puts them there.
  - **Where it lives:** `MapEntityMotion` (Presentation), keyed by entity, fed from the frame's moves through a view
    (no store access), reset when the map's sight or layer changes. Picking (Decision 10) reads the drawn position, so a
    click lands on the sprite where it is drawn.
- **The camera follows after a pause, then eases** (asked 2026-12-18). The point is tile selection: a press picks what is
  under the cursor, and the click lands on release, so the map must not move under the cursor in between.
  - **The pause:** when the player's tile changes, the camera waits `CameraFollowDelay` (0.2 s, a constant to tune in
    Phase 7) before it moves. While a mouse button is held over the map from a press that didn't start a walk (a
    Ctrl+click, a right tap, an armed confirm, a drag), it waits until the release, however long, so whatever the press
    picked is still under the cursor when the click lands. A press that walks or a hold that steers never holds the
    camera, or the player would walk off screen.
  - **The ease:** it then moves toward centring the player's drawn position with a critically damped spring (about 0.3 s
    to settle), through `TileMapCamera`'s sub-tile pixel offset, so it moves smoothly between whole tiles. It never lets
    the player's footprint leave a margin of the view (two tiles from each edge), whatever the delay.
  - **Unchanged:** Admin Mode still pans by hand and Home still snaps to the player; a teleport or the camera homing after
    Admin Mode snaps at once.
  - **Benchmarks:** `--benchmark-camera-pan` moves the camera itself and stays as it is, so its figures still compare.
- **Part 3's note** on smooth following ("belongs with part 4's animation work") is met here without flipbooks.
  Walking animation frames stay with the animation TODO.

### Decision 15: measuring

- **Phase 0 baseline:** a Release build of today's code saved as `baseline-build-release-pre-isometric`, and through the
  `phase-performance-testing` skill: windowed with `--benchmark-camera-pan`, windowed with `--benchmark-player-walk`, and
  headless, seed 1, frames 600-3600, the same window size every time.
- **Rows to watch:** `Draw.Base.MapWindow`, `Draw.GameLoop.Shell.Draw`, `Update.Base.MapWindow` (the image rebuilds) and
  the whole frame; `EcsContext.Update` headless, which part 4 shouldn't move.
- **A/B runs after Phase 3** (the walk and the switch), **Phase 4** (walls), **Phase 7** (slides and the camera's
  ease, walking), and **Phase 10** (the close). A row past the
  runs' noise is found and fixed in the phase that made it.
- **Expected costs:** about 20% more tiles in view, the band bucketing, a few hundred wall slabs where 3/4 had faces and
  tops, and textures switching per flush now that each sprite is its own PNG. If the flushes show (`Shell.Draw` rising
  with no row to blame), Stone Crypt's PNGs are packed into a few atlases by a tool in the Workshop (answered: only then).

## Phases

Each phase ends with the full test run, the in-game and Workshop checklist below it, and a stop for your check. The
final regression list after Phase 10 covers everything again.

### Phase 0: the baseline

- **The baseline build and runs** (Decision 15).
- **The sheets and sprites wait for Phase 3** (answered): I add them there, through the Workshop's codecs, so nothing
  in the content tables changes until the game draws them.

**Checklist:** nothing visible. The saved baseline and its runs are listed in the Debug tab's Reports.

- **Built 2026-12-18.** Release, seed 1, frames 600-3600, map 3072, one sitting:
  - **Baseline build:** `Log/phase-benchmarks/baseline-build-release-pre-isometric` (commit 2db7e311; the untracked
    Stone Crypt folder and this plan were the only changes, so the code is that commit's).
  - **Headless, 5 runs** (`20261219-020707.json`): `EcsContext.Update` 1.312 ms/frame, `NpcDecisionSystem` 0.509,
    `AuraSystem` 0.378, `SightSystem` 0.001. Fingerprint `0F5936A6D0B3D2CE`, worst frame 8.6 ms.
  - **Windowed, `--benchmark-camera-pan`, 2 runs back to back** (`20261219-020832.json`, `20261219-020942.json`):

    | Row | Run 1 | Run 2 |
    |---|---|---|
    | `EcsContext.Update` | 1.761 | 1.760 |
    | `Draw.GameLoop.Shell.Draw` | 0.248 | 0.253 |
    | `Draw.Base.MapWindow` | 0.179 | 0.184 |
    | `Update.Base.MapWindow` | 0.098 | 0.099 |
    | `Update.Map.Terrain cache rebuild` | 0.043 | 0.042 |

    Worst frame 14.3 ms; real time kept.
  - **Windowed, `--benchmark-player-walk`** (`20261219-021053.json`): `EcsContext.Update` 1.739, `Shell.Draw` 0.327,
    `Draw.Base.MapWindow` 0.242, `Update.Base.MapWindow` 0.017, terrain rebuild 0.002 (the tour's player stands
    staggered most of the range, so the camera barely moves: the pan run is the one that measures image rebuilds).
    Worst frame 13.8 ms; within 3.4% of part 3's last walk run on every map row.
  - **What later phases compare against:** the pan run's map rows for the drawing, the walk run's for Phase 7's slides
    and ease, and the headless figure for the simulation, which part 4 shouldn't move. Each A/B also reruns this build
    in its own sitting, since the machine drifts between sittings.

### Phase 1: the isometric projection, with no callers

- **`IsometricProjection`** (Decision 1), with its reach box (Decision 4), its scale rule (Decision 3),
  `FitsFootprint`, `BandsAreRows`, and `FillGround`/`SubdivisionOnScreen` on diamonds (Decision 6).
- **The conformance suite runs against it** (round trips, a tile's centre picks it, the region holds every pixel's tile,
  overscan by side, bands and anchors, directions, footprint boxes, fills never overlapping, scroll limits), at 64 and at
  128 pixels a tile. `StretchedThreeQuarterProjection` stays as the test-only second 3/4.
- **The reach check over the art:** a test reads the sizes of the Stone Crypt @128 PNGs Phase 3 will register (from
  the files, since no record exists yet) and of the Pixel Crawler creature sprites at their proposed isometric scale, and
  holds each inside the isometric box at 1x1 and at its largest footprint (or shrunk to fit, as the rule allows). Phase 3
  points it at the records. The numbers go in the phase's notes.
- `GameMapView` still names 3/4.

**Checklist:** nothing visible. The game and the Workshop look and behave exactly as before.

- **Built 2026-12-18.**
  - **`IsometricProjection`** (`Cadence/UIEngine/TileMaps`): the transform of Decision 1, band x + y, the south tile
    as anchor, the diamond's box with its south corner as ground anchor, light read at the anchor tile's centre
    (`GroundRowY`, until Decision 7's ground point), the four grid steps, three-by-three Tiny diamonds, and a ground
    fill of one diamond per tile. Its visible region is the view's rectangle mapped to the grid, row by row, plus one
    tile along each grid axis for a drag; overscan widens the rectangle in tile widths and tile heights, the box's own
    units. Scroll limits let any map tile sit at the view's centre.
  - **The scale rule is a placement frame** (`SpritePlacementFrame`, SpriteFormat), not `SpriteScaleFor`: each
    projection answers `PlacementFrameFor(footprint)` -- the footprint's own area, where the pivot lands, how far a
    sprite's `PixelsPerTile` pixels span on each axis, and the reach box as room -- and one rule,
    `SpritePlacementTiles.DrawnTiles(frame, ...)`, sizes, scales and shrinks in any view. The 3/4 frame is today's
    rule exactly (the old call builds it); the isometric frame measures from the south corner in tile widths and tile
    heights, scaled uniformly by (width + height)/2. `SpritePlacementMath.DrawnRectangle` asks the projection for it.
  - **`FitsFootprint` is the frame's `HoldsItsFootprint`.** The Huge-cap test asks the game's projection whether a
    3x3 footprint stays inside its box (in 3/4 a 4x4 doesn't; in isometric it would, so the cap is Game's choice, not
    the box's).
  - **`BandsAreRows`** (3/4 true, isometric false), for Phase 3's walk.
  - **Diamonds:** `ISpriteDrawTarget.FillDiamond`, drawn by the batch from a 256 x 128 hard-edged diamond it makes
    (a pixel is in when its centre is), so neighbouring diamonds never share a pixel.
  - **The conformance suite runs on isometric** at 64, 128, 36 and 23.5. Its subdivision, fill and whole-footprint
    checks now hold for any shape: each Tiny cell over its own ninth of the tile, fills compared pixel by pixel, a
    footprint's fill exactly its tiles' fills, the whole-footprint sprite read through the frame, and a pivoted sprite
    landing on the ground anchor.
  - **The reach check over the art** (`IsometricReachOverArtTests`): sizes from the PNGs, footprints from the pack's
    description, each at its own footprint with no shrinking, and at every footprint to 3x3 shrunk as the rule allows.
    Every Stone Crypt sprite fits the 4 / 2 / 0 box. The tallest are the tall wall and doorway (3.66 tile heights
    above, 0.91 tile widths either side), the corner pillar (3.28), the door (2.75) and the wall torch (2.73); the
    widest is the stairs on 1x2 (1.06 either side). The only Pixel Crawler creature sprite with a placement is the
    player (16 x 32): at 32 px a tile it reaches 2 tile heights and a quarter width either side. The goblin draws
    stretched (no placement), so Phase 6 gives it one.
  - **Left for Phase 3:** the manifest's load check (`SpriteReach`, `SpriteManifestValidation`) and the Workshop's
    previews still measure the 3/4 way; they move to the projection's frame when the game switches.

### Phase 2: smooth sheets

- **`SpriteSheetRecord.Smooth`** (Decision 8): the codec field, the Sheets tab's checkbox, mipmaps at load, and the
  sampler set per flush. The Stone Crypt sheets are added with it ticked in Phase 3.
- **Startup measured:** the startup report with and without mipmaps on every sheet, as an upper bound.

**Checklist:**
- The Sheets tab shows a Smooth checkbox. Ticking it is one undo step; Save and Publish keep it.
- Tick it on a Pixel Crawler sheet: its sprites look soft in the picker and, after Publish and Play, in game. Untick
  it: crisp again. (Leave it unticked.)
- The game looks exactly as before with every sheet unticked.
- Startup time on the F3 window and the startup report is within noise.

- **Built 2026-12-18.**
  - **`SpriteSheetRecord.Smooth`** (`"sm"`, omitted when false), a Boolean in the sheet codec's schema, so the Sheets
    tab's inspector shows it as a checkbox with no code of its own; the inspector's sheet drawing reads it too.
  - **Loading:** `SpriteSheet` carries the flag, and `SpriteSheetService` keeps one texture per path and smoothness.
    A smooth sheet is premultiplied by its alpha and given every mip level, each the average of the one above
    (`SmoothTextures`). A crisp sheet loads exactly as before. The Workshop's `SpriteCellDrawer.TextureOf` takes the
    sheet record, so its pickers and sheet pane turn smooth as the box is ticked.
  - **Sampling:** the batch already draws one run per texture; it now sets `LinearClamp` for a run whose texture has
    more than one level and `PointClamp` otherwise, only when that changes. Every texture made today has one level,
    so nothing else changes.
  - **Startup measured:** sheets load on first draw, after the startup report closes, so the loads were timed in the
    game itself (a stopwatch, since removed), Release, all nine sheets the opening view draws: **38 ms crisp, 94 ms
    with every sheet smooth**, spread over the first frames. With every sheet unticked the code path is the old one,
    so startup is unchanged. Phase 3's Stone Crypt sprites are one small PNG each; their load is measured there.

### Phase 3: the switch to isometric

- **The walk buckets by band and sorts each band by footprint depth** (Decision 2), and its A/B run in 3/4 first: the
  3/4 walk must not move. New rule tests: a 3x3 creature beside a 1x1 one in the same band, on each side; a creature on
  the tile diagonal to a wall slab; two 2x2 creatures touching corner to corner. In each, what stands in front is drawn
  after what stands behind.
- **The ground point** for upright draws (Decision 7), with the shader recompiled.
- **Placement in isometric** (Decision 3), ground fills, Tiny, overlay rise, flying shadows (Decision 6).
- **`GameMapView` names `IsometricProjection` at 64,** and GameShell takes `--map-tile-scale=` with its field in the
  Debug tab's launch options (Decision 1).
- **The Stone Crypt sheets and sprites are added** (answered: mine, through the Workshop's codecs). One sheet per @128
  PNG, its cell the whole image, offsets and spacing 0, `Smooth` ticked, named as its file without `.png`:

  | Folder | Files | Cell (W x H) |
  |---|---|---|
  | `floors` | `floor_flag`, `floor_cracked`, `floor_moss`, `floor_broken` | 128 x 64 |
  | `walls` | `wall_tall_x`, `wall_tall_y` | 232 x 234 |
  | `walls` | `wall_cut_x`, `wall_cut_y` | 232 x 87 |
  | `walls` | `corner_tall` | 136 x 210 |
  | `walls` | `corner_cut` | 136 x 63 |
  | `props` | `chest_closed` | 86 x 99 |
  | `props` | `chest_open` | 114 x 126 |
  | `props` | `sacks` | 128 x 113 |
  | `props` | `wall_torch` | 94 x 175 |
  | `props` | `brazier` | 60 x 122 |
  | `props` | `barrel`, `crates`, `table`, `bone_pile`, `rubble`, `stalagmites` | 86 x 120, 78 x 112, 168 x 110, 92 x 56, 194 x 104, 134 x 150 |
  | `props` | `sarcophagus_closed` | 230 x 127 |
  | `fx` | the four strips, cut at their frame size, for the animation plan | `fx_flame` 28 x 48, `fx_sparkle` 32 x 32, `fx_dust` 80 x 44, `fx_loot_ring_*` 64 x 32 |

  The sprites, each `PixelsPerTile` 128 with the default pivot unless noted, no linked sets (the wall waits for Phase 4):

  | Sprite | Cells | Notes |
  |---|---|---|
  | Crypt Flagstone | `floor_flag` x3, `floor_cracked` | four options, so cracked is 25% |
  | Crypt Moss, Crypt Broken | `floor_moss`; `floor_broken` | |
  | Crypt Chest, Crypt Chest Open | `chest_closed`; `chest_open` | the open one drawn once the chest has been opened |
  | Crypt Sacks | `sacks` | |
  | Crypt Wall Torch, Crypt Wall Torch Mirrored | `wall_torch`; the same, flipped horizontally | for walls along y and along x |
  | Crypt Brazier | `brazier` | unused yet |
  | Crypt Barrel, Crates, Table, Bone Pile, Rubble, Stalagmites | one cell each | unused yet |
  | Crypt Sarcophagus | `sarcophagus_closed` | `PixelsPerTile` 192 (Decision 3), unused yet |

  The reach check from Phase 1 now reads these records.
- **Floors and fixtures point at them** (Decision 9): the terrain records' `sp`, and the chest's, pile's and torch's
  sprite ids. Walls are drawn for this phase as plain black cells (no floor under them, nothing on them), so rooms read
  but walls are flat, and the torch stands on its tile until Phase 4 hangs it. The creature sprites keep their 3/4
  `PixelsPerTile` until Phase 6, so they may stand too large.
- **The draw rules** (`MapRendererDrawRuleTests`) run in both projections, each scene drawn through each, and at 64 and
  128.
- **A/B run** against the baseline, windowed panning and walking, at 64 and at 128.

- **Built 2026-12-18.**
  - **The walk:** `MapDrawOrder` keeps its row walk where `ITileProjection.BandsAreRows` (3/4) and buckets by band
    otherwise, each bucket ordered by `MapBandItem.CompareWithinBand` (overhangs, then what lies on the floor -- corpses,
    piles, Tiny, shadows --, then what stands; each by doubled footprint-centre depth, then x, then the order planned).
    `BandsAreRows` is also the one switch for the 3/4-only art paths: the wall plan (faces, tops, overhangs) plans
    nothing in isometric, and the Shadows linked set is used only in 3/4.
  - **Ground point** (Decision 7): `TileFootprintScreen.GroundPoint`, carried on each vertex (`SpriteEffectVertex`
    version 8) and read when a draw's glow is `AtGroundPoint`; it replaces the ground row in 3/4 too, which reads the same
    there. **Overlay rise** (Decision 6): the shader's `TileOverlayRise`, from the projection (`SpriteEffectTileOverlay.RiseOf`),
    so a fill rises from each tile's lowest point on screen in either projection.
  - **Walls** are black cells with no face or top (`MapRenderer` fills a structure cell with the off-map colour in
    isometric), and **flying shadows** soft diamonds from a texture of sixteen joined shapes made once
    (`FlyingShadowShapes`, which 3/4 uses too since 2026-12-22), drawn with the shadow mode.
  - **Placement and reach:** `ITileProjection.PlacementRules` (`SpritePlacementRules`, SpriteFormat: the reach box and the
    view) replaces the bare reach box wherever the manifest is checked; `SpriteReach` measures a sprite through its
    projection's placement frame, so isometric reach is in tile widths across and heights up from the south corner
    (`SpritePlacementFrame.Isometric`). The Workshop's placement and link previews still draw 3/4 (Phase 9).
  - **Scale:** `GameMapView.DefaultTileScale` 64, `MapTileScaleArgument` (`--map-tile-scale=`, even, 8 to 512), the
    Debug tab's "Map tile scale" field (0 = the game's own, saved with the options, an invalid value a warning that
    passes nothing).
  - **Tests** that measure 3/4 geometry pin it through `ThreeQuarterTestView` (Tests/Fixtures, 3/4 at 36) rather than
    `GameMapView`. The draw rules run each scene through both projections at 64, 128, 32 and 64 mid-drag; walls and the
    wall room are 3/4 scenes, isometric has its own black-cell rule. New order rules in isometric: a 1x1 beside a 3x3 on
    each side, a creature diagonal to a wall slab, two 2x2s corner to corner, floor items and shadows under what stands.
  - **Content:** 29 sheets and 16 sprites added through the codecs, additions only. The loot bag and chest constants
    (`BuiltInSpriteIds.LootBag`, `Chest`) now name Crypt Sacks and Crypt Chest, and a `WallTorch` constant names Crypt
    Wall Torch for the wall torch blueprint. `SpriteManifestFileTests` hold the checked-in table free of problems in
    both projections.
  - **First in-game check (2026-12-20)** found five things; four are changed:
    - **Entities stood too low.** A sprite's pivot now lands on its footprint's centre, not its south corner
      (`SpritePlacementFrame.Isometric`; `GroundAnchor` stays on the corner, which everything else measures from). The
      reach box grows one tile height to (5, 2, 0), so what stood inside it still does. Stone Crypt art stands its
      bottom edge on its south corner, so its records' pivots were moved too (the wrong way: corrected in Phase 6). Floors were never placed (a
      terrain sample in Item Details now stretches them too).
    - **Health bars touched heads**: `SpritePlacementMath.CueGapPixels` (3) above the drawn sprite.
    - **Floating text drifted up and right**: it moved in tile units, and "up a tile" is up-right in isometric. It now
      starts at the top (or bottom) of its footprint on screen and moves in screen pixels (tile widths,
      `TileMapCamera.TileScale`), straight up or down in either projection.
    - **Lava's colour washed out** beside the torch and the crawler's light. Lava has no glow; its look is its light, and
      a tile's light colour was a blend leaned half way to white. The blend now weights each source by its saturation
      squared, and the lean grows from 0.5 to 0.9 with the square of the blend's saturation
      (`MapLightTexels.SaturatedLightTintStrength`), so lava stays orange while the crawler's pale light stays gentle.
    - **Large creatures popping at the top edge** no longer happens in game (the second check); never reproduced in
      tests, which now hold a 3x3 planned and drawn at every scroll position, mid-drag or not.
    - **Second check:** the player stood right, but NPCs were worse: their sprites (the goblin's) have no placement, so
      they filled the diamond's box, feet on its south corner. In isometric a sprite with no placement now stands upright
      one tile wide at its own aspect, feet on the centre (`SpritePlacementMath.UprightPlacement`, for the map's draws and
      what overhangs fade around); Tiny occupants stand that way in their sub-diamonds. 3/4 is unchanged.
  - **Measured** (Release, seed 1, frames 600-3600, map 3072, ms/frame, one sitting):

    | Run | EcsContext.Update | Shell.Draw | Draw MapWindow | Update MapWindow |
    |---|---|---|---|---|
    | Headless A/B against pre-isometric | 1.741 -> 1.774 (+1.9%, same fingerprint) | | | |
    | Pan, baseline exe | 2.066 | 0.374 | 0.281 | 0.125 |
    | Pan, this build forced to 3/4 at 36 | 1.855 | 0.385 | 0.290 | 0.117 |
    | Pan, isometric 64 (three runs) | 3.92, 1.90, 3.67 | 0.653, 0.355, 0.514 | 0.520, 0.279, 0.402 | 0.261, 0.135, 0.185 |
    | Pan, isometric 128 | 3.47 | 0.380 | 0.274 | 0.101 |
    | Walk, baseline exe | 1.859 | 0.386 | 0.294 | 0.026 |
    | Walk, isometric 64 (two runs) | 4.06, 4.10 | 0.904, 0.946 | 0.686, 0.715 | 0.048, 0.047 |
    | Walk, isometric 128 | 1.834 | 0.327 | 0.236 | 0.019 |

    The 3/4 walk doesn't move (the forced-3/4 pan reads as the baseline's), and the simulation is the same world at the
    same cost. **Isometric at 64 mostly runs about twice as slow on every row**, simulation systems included, while one
    64 run and the 128 walk read as the baseline: a cost that lands on systems that draw nothing looks like the machine
    (clocks, the GPU's load on the frame's pacing) rather than the map's code, but it holds in four of five runs at 64
    and isn't explained yet. Phase 10 measures it properly; if the in-game F3 rows at 64 show it too, it is looked at
    before Phase 4.

**Checklist (in game):**
- **The new sheets and sprites** show in the Sheets and Sprites tabs, whole and smooth, and the Error List is empty.
- **Both scales:** play once at 64 (the default) and once with the Debug tab's tile scale set to 128: everything below
  holds at both, the art crisp at 128 and smooth at 64, and the map shows about a quarter as many tiles at 128.
- The map is diamonds: flagstone with some cracked tiles, moss where grass was, broken where dirt was. Seams don't show
  between floor tiles; moving the camera doesn't shimmer them.
- Lava and Holy Ground show their glyph, glow and light on a diamond.
- Walls are black diamonds the player can't walk into; rooms and corridors read.
- The player stands on their footprint's diamond, their feet on its south corner. A 3x3 player covers a 3x3 diamond.
- **Each footprint size:** a 1x1 goblin, a 2x2 and a 3x3 creature (Admin "Spawn here >") each stand on their own
  diamond, a later band covering an earlier one: a creature south of another covers its feet, never the reverse.
- **Big beside small:** put a 1x1 goblin against each side of a 3x3 creature (east, north-east, north, ...): whichever
  stands nearer the bottom of the screen is drawn over the other, and the 3x3's shoulder never covers a goblin standing
  in front of it.
- **Tiny goblins** stand in a three-by-three of small diamonds on their tile; **Phasing** fairies are see-through.
- **Corpses** lie under anything standing on the same tiles; **item piles** (sacks) lie under creatures in their band.
- **A flying creature** casts soft diamond shadows on exactly the tiles it covers, under creatures standing there, only
  where you can see.
- **Health bars, the charging badge** sit above the drawn sprite; **the loot badge** at the footprint's right corner;
  **layer badges** after every occupant.
- **Floating damage text** rises from the creature hit and is culled off screen.
- **The selection ring** is an ellipse under the selected footprint, under what stands on it.
- **The path** is a red line through step centres with a red diamond outline on its end, under what stands.
- **Targeting:** arm an area spell; its washes are diamonds; a Delayed windup's fill rises from each tile's south corner;
  telegraph rings fade in from the diamond's edges.
- **Dodge hints** sit on the right diamonds.
- **Light:** the player's light pools on the floor around them; torches and lava light their surroundings in their
  colours; unexplored is black, remembered tiles grey, seen tiles lit. A creature stands in the light of its own tile,
  not striped by its neighbours'. No light shows through a wall cell.
- **Glow:** Holy Ground's and the healing shrine's glow tint the floor in diamonds.
- **Screen edges:** pan along every edge (Admin Mode): nothing pops in or out as it crosses the edge; tall sprites
  anchored just off the bottom edge still draw their upper part.
- **Underground and Flying** layer switching still shows each layer's occupants.
- **Admin Mode** shows everything fully lit.
- The F3 window's map rows are close to Phase 0's.

### Phase 4: walls

- **`SpriteLinking.Edges`** and `EdgeThickness` in SpriteFormat (codec, load checks, `SpriteLinkLayout`), and the
  Sprites tab's picker for it.
- **The wall entry** (mine, through the codecs): "Crypt Wall", Linking Edges, slots `wall_tall_x`, `wall_tall_y`,
  `wall_cut_x`, `wall_cut_y`, `corner_tall`, `corner_cut`, `PixelsPerTile` 128, thickness 0.25. The Wall terrain then
  points at it.
- **The wall torch hangs on its wall** (answered, as recommended): the torch fixture draws Crypt Wall Torch on the wall
  cell north or west of it (north first; the mirrored one on a north wall, along x), at that wall's slab, in the wall's
  light. A torch with no wall north or west of it stands on its tile as in Phase 3. Which wall is a display rule over the
  copied cells, never stored (the wall-mounted items TODO is the real feature).
- **The isometric wall plan** (Decision 5): slabs on open edges, tall or cut by facing, pillars from the 8-bit mask,
  cached or live, the tall-to-cut swap near the player, the inspected entity's fade.
- **A/B run** against Phase 3, panning and walking.

**Checklist:**
- **Every room's far walls** (north and west) are tall stone; **near walls** (south and east) are cut low, so the
  room's floor and whoever is in it show.
- **Corners:** every room corner has a pillar filling the join; no gap shows between two slabs meeting there.
- **Corridors and the hallway cross:** one-wide corridors show a tall wall on one side and a cut one on the other; their
  ends and crossings join without gaps or doubled slabs.
- **Thick walls** show slabs only on their open sides, and black rock behind them.
- **A one-thick wall between two rooms** shows a tall slab, black, and a cut slab, never a hole.
- **Walk behind a tall wall** (into the room north of a room's north wall, if there is one; else spawn a creature
  there): the wall in front of the player turns cut while the player is behind it and back to tall once they leave.
- **Inspect a creature behind a tall wall** (Admin Mode): that wall fades to 0.7.
- **Light on walls:** a wall's face shows the light of the room the player is in, never a torch's on the far side;
  walls bounding the lit area are seen in their neighbour's light.
- **Walls run off the loaded map or into an unloaded neighborhood** with no end cap popping as it loads.
- **Admin "Build stone wall" and "Remove wall"** re-plan the slabs around the changed cell at once.
- **Wall torches** hang on the wall north or west of them, the right way round on each, lighting the room they face;
  clicking the tile in front of the wall picks its fixture (clicking the picture is Phase 8).

**Built 2026-12-22:**

- **The format:** `SpriteLinking.Edges` (six slots), the thickness in source pixels (`EdgeThicknessPixels`, `"et"`; Crypt
  Wall's is 32 of 128), a fallback per slot, `SpriteLinkLayout.Edges`, and load checks. The Sprites tab's picker shows
  the six pieces, tall over cut; its linked-set preview, which is square tiles, leaves Edges out (Phase 9).
- **Which pieces a wall has** is one pure function, `SpriteEdgeSlabs`, from the eight neighbours: also what a terrain
  sample draws. The pillar nearest the viewer (north-west of its wall cell) is cut; the other three are tall.
- **Every piece is drawn live, none cached** (Decision 5 had some cached). A cached image is lit pixel by pixel as it is
  drawn, so a tall slab's top would take the light of the tiles behind it. Live, each takes one light, its wall's.
- **The draw order** sorts slabs and creatures together by the depth of the centre of the ground each stands on.
- **A near wall is cut only while the player sees the floor it faces** (after the first in-game check, 2026-12-22; it was
  always cut, as Decision 5 had it, so walls the player had left or teleported away from stayed low). Seen by the
  player themselves: Admin Mode, which shows everything, doesn't keep it cut (`IMapSight.IsInPlayersView`).
- **A wall is cut on every side or none** (second in-game check, 2026-12-22): decided per wall tile before drawing
  (`MapRenderer.CollectCutWalls`). A wall two tiles thick is two walls to this rule.
- **"In front of the player" is where the piece stands, never the draw order** (same check): a wall running past their
  side is drawn after them but hides nothing, and used to be cut (`MapWallSlab.IsInFrontOf`).
- **With no player (the Workshop's Map tab) every wall is tall.** Whether the editor wants them low is Phase 9's.
- **A tall piece in front of the player is cut**, and a torch hanging on it isn't drawn meanwhile. A slab facing a tile
  not yet explored isn't drawn, so a wall never tells of a room behind it.
- **Torches:** `WallMounts`, a display rule. Clicking one means clicking its tile until Phase 8 picks by picture.
- **3/4 has no picture for an Edges wall**: it draws the wall's glyph.
- **Measured 2026-12-22**, windowed Release, seed 1, frames 600-3600, ms per frame, against
  `baseline-build-release-pre-walls` (the 2026-12-18 Release build of Phase 3, before its position fixes):

  | Run | Map draw before | Map draw after | Simulation before | Simulation after |
  |---|---|---|---|---|
  | Panning | 0.254 | 0.344 | 1.81 | 1.83 |
  | Walking | 0.330, 0.314 | 0.374, 0.524, 0.823 | 2.19, 2.09 | 1.70, 1.92, 3.66 |

  Drawing the walls live costs about 0.1 ms a frame of the 16.67 available, so nothing is cached. The map's update is
  unchanged within noise (panning 0.129 to 0.147, walking about 0.02 either way), and so are the worst frames (14-17 ms
  in every run). The 0.823 run was slow on every row, simulation included: the unexplained slow state Phase 3 noted,
  left to Phase 10. Runs of one build differ by up to 40% on a draw row, so the 0.1 is an estimate.

### Phase 5: Stone Crypt art in place of Pixel Crawler (Sprites Phase 2)

**Built and checked 2026-12-22.** The user added three packs: `iso-dungeon-collection-full` (seven dungeon styles),
`DungeonMagicVFX_FULL` and `StoneCrypt_LITE`. The game now draws the collection's **Gothic Crypt** style.

- **Everything is registered:** 1,777 sheets and 1,807 sprites, named by pack ("Gothic Crypt ...", "Arcane Library ...",
  "Emberforge ...", "Neon Vault ...", "Smugglers Cove ...", "Sun Tomb ...", "Sunken Jade Temple ...", "Stone Crypt ...",
  "Magic VFX ..."). Each piece once, at 128 px a tile: the packs' double-size copies, single frames, previews and engine
  projects are left out. An effect's strip is one sprite holding each frame as a cell, in order (no animation yet, Decision 11).
- **LITE is kept:** none of its pictures is in the other packs. All 428 of FREE's were in LITE, so FREE's folder is
  deleted and its records draw LITE's files.
- **Walls.** The gothic pack has no low walls and its slabs are drawn for its own grid, so the Gothic Crypt set is made
  from its two straight walls and its pillar (`Spritesheets/gothic-crypt-walls`), the low pieces by taking the middle
  out. About one tile width tall, against Stone Crypt's one and a half.
- **Pixel Crawler stays for three sprites:** the player, the goblin (every creature draws one of the two) and the 3/4
  view's shadows. No pack has a character or a creature. Its 11 other sheets and the unused Dirt, Grass, wall-stone and
  Shop-1x1 records are gone.
- **Loot boxes** are a different style's chest each: Bronze Emberforge, Silver Gothic, Gold Smugglers Cove, Platinum Neon
  Vault, Legendary Sun Tomb tinted orange, Celestial Neon Vault tinted violet.
- **Only registered sheets are copied to a build** (`Content.csproj` reads `Sheets.jsonl`): about 70 MB of the packs' 380.
- **Licences:** `Spritesheets/LICENSES.md`, copied beside each pack's own. The three paid packs forbid sharing the files.

Added by the user 2026-12-22. The game's art comes in three phases of its own: **Sprites Phase 1** was Pixel Crawler,
**Sprites Phase 2** (this phase) is Stone Crypt, and **Sprites Phase 3**, the last, is custom generated sprites (not
planned here).

- **First, the user's step:** buy and download the rest of the Stone Crypt art and put it under `Content/Spritesheets`.
  The phase can't start before it. What the FREE pack's `LITE.txt` says the paid LITE pack ($7.99) adds: 31 more props
  (altar, statue, bookshelf, locked chest, great pillar and more), 28 more loot icons, wall variants, a second biome, FX
  and VFX, with FREE's file names and pivots unchanged.
- **Then, an inventory of what arrived against what Pixel Crawler still draws,** agreed with the user before any record
  changes. What there is to replace, by the art the FREE pack or `LITE.txt` names:

  | Sprites today | Likely replacement |
  |---|---|
  | Health Potion, Mana Potion, Default Potion, Scroll, Hammer, Currency-Gold | loot icons `potion_health`, `potion_mana`, a potion, `scroll`, `mace`, `gold` (in FREE) |
  | Shrine and its two null-zone kinds, Shop-1x1, shop-stand | LITE's altar and statue; `table` and `crates` (in FREE) |
  | Loot boxes (six rarities), LootBag-Red, Inventory | the chests, tinted or framed by rarity; `sacks` |
  | Wand - Red, Magic Missile, Punch, the two Spell scrolls, AbilityScore, AchievementCenter, Currency-Credit | LITE's 48 icons, once seen; `staff`, `spellbook`, `gloves` in FREE |
  | **Player, Goblin** | **none known: neither `LITE.txt` nor the FREE pack lists a character or creature.** They stay Pixel Crawler until a pack that has them is bought, or Sprites Phase 3 |
  | Dirt, Grass, wall-stone, Shadows | already replaced or generated in isometric; only 3/4 draws them |

- **Each replacement is made on the existing record** (its Guid, and so everything that names it, unchanged): new cells,
  pixels per tile and pivot, its sheet registered smooth. A name that describes the old picture is corrected.
- **Pixel Crawler sheets no record uses any more are removed** from the Sheets table; the pack's files are deleted only
  when the user says so.
- **To settle at the inventory:** whether the four 3/4-only records go too (the Workshop and tests still draw 3/4), and
  whether icons take the plain or the framed art.

**Checklist:**
- Every item, spell, loot box, currency and menu icon is Stone Crypt art, readable at the hotbar's and the grids' sizes.
- Shrines (telling the three apart at a glance), shops and the shop stand stand on their footprints.
- The six loot box rarities are told apart as easily as today.
- Startup writes no missing-sprite or manifest line, and the Sprites tab lists what still uses Pixel Crawler: only what
  the inventory agreed.

**Follow-ups from the user's check, built 2026-12-22, checked the same day:**
- `Content/Spritesheets` is local-only; a checkout without it draws glyphs, floors, walls and creatures included.
- Flying shadows need no sprite in either view (`FlyingShadowShapes`, a soft shape made in code).
- Lava draws the Emberforge lava floor.
- Loot boxes are one chest in a frame of its rarity's colour, replacing the chest per rarity above. Item rarities will
  use the same frames.
- The Workshop's inspector starts a sprite at the size the game draws it.

### Phase 5b: isometric characters

Moved out 2026-12-22 to TODO.md ("Isometric characters", Game, High): no suitable pack has been found.

### Phase 6: creatures and fixtures re-tuned

- **`PixelsPerTile` set** on each Pixel Crawler sprite the map draws (Player, Goblin, shrines, shop stand, test dummy,
  ...), starting at 32 and checked against the reach box. I list each sprite and its value; you judge them in game, and
  any you want changed is a field in the Sprites tab.
- **The chest, sacks and torch** are checked against their footprints.

**Checklist:**
- A 1x1 player and goblins stand taller than a cut wall and shorter than a tall one.
- A 3x3 creature is three times a 1x1 one, shrunk only if it would leave the box.
- Shrines and the shop stand on their footprints, their base across the middle of the diamond.
- The chest sits on its tile; sacks lie on a pile's tile.
- Pixel Crawler sprites stay crisp; Stone Crypt ones smooth.

**Built and checked 2026-12-22** (before Phase 5). Sizes, as drawn on a 1x1
diamond in tile widths (a cut wall rises 0.35, a tall one 1.5):

| Sprite | `PixelsPerTile` | Drawn size | Before |
|---|---|---|---|
| Player | 32 | 0.5 wide, 0.94 tall | 16: 1 wide, 1.88 tall |
| Goblin | 32, pivot moved a pixel left to its own centre | 0.63 wide, 0.94 tall | the same, by default |
| Shrine and its two kinds | 20 | 0.7 wide, 0.75 tall | 0.88 wide, 0.94 tall |
| Shop stand (2x2) | 40 | 1.6 wide, 1.4 tall | 2 wide, 1.75 tall |

- The test dummy, fairies, ghosts and the plain Human have no sprite, so there is nothing to tune.
- **Stone Crypt props stood half a tile width too high,** since Phase 3's first check: their pivots were put a quarter
  of a tile below the image instead of above its bottom edge. Now `py` = height - 32 at 128 (- 48, and `px` 83, for the
  2x1 sarcophagus), which stands the image's bottom-centre on the footprint's south corner as the pack paints it. The
  chest, sacks and wall torches all move down.
- So these props reach below their pivot, which 3/4 never allows: 3/4 leaves them out, and the tests hold the shipped
  table to the game's own projection (`GameMapView.PlacementRules`).
- **3x3 creatures at full size** (the user's decision, 2026-12-22, over Decision 4's box): the box was 5 tile heights
  above the south corner, which shrank a 3x3 goblin to 1.64 tile widths, shorter than a 2x2's 1.88. It is 8 now, so a
  3x3 is three times its 1x1 size (2.8). Windowed Release, player walk, two runs a side
  alternating: map draw 0.418 and 0.404 ms/frame before, 0.562 and 0.429 after; worst frames 8.5 to 9 ms either way.
- **The player is 1x1 again:** `Player.cs`'s temporary 3x3 size is gone. Tests that need a large player spawn one.
- Tests: `MapSpriteSizeTests`.

### Phase 7: steps slide and the camera follows after a pause

- **`MapEntityMotion`** (Decision 14): one-step moves slide over the step's time (capped at 0.25 s), jumps don't; the
  sprite, bar, badges, ring, shadows and silhouette follow the slid position; the walk draws a sliding entity in the band
  it moves into at its slid depth; picking reads the drawn position.
- **The camera's follow:** `CameraFollowDelay` (0.2 s to start), held until release after a press that didn't walk, then
  a spring ease through the sub-tile offset, with the two-tile margin. Snaps stay for teleports and Home.
- **Rule tests:** a sliding creature crossing in front of and behind another never changes order mid-slide in a way the
  depth rule forbids; the camera never lets the player leave the margin; a press that walks never holds the camera.
- **A/B run** against Phase 4, windowed walking (`--benchmark-player-walk`), where the slides and the ease run every
  step.

**Built and checked 2026-12-22.** Where it differs from the text above:
- The camera's pause comes once per walk, not on every step, or a long walk would stop and start.
- Slides need no reset when the sight or layer changes: each counts only while its entity stands on the tile it slid to.
- Picking finds the ground a sliding creature is drawn on. Picking by the whole sprite is Phase 8's.
- The silhouette doesn't exist until Phase 8.
- What lies on the floor under a sliding creature is drawn before it the whole way, whatever its band.
- **Measured** (windowed Release, `--benchmark-player-walk`, seed 1, frames 600-3600, old/new/new/old, ms/frame): map
  draw 0.471 and 0.405 before, 0.430 and 0.459 after, so no difference beyond the runs' own spread; map update 0.041 and
  0.037 before, 0.046 and 0.049 after, about 0.008 more.

**Checklist:**
- **Walking** (click-to-move, a hold, WASD): the player glides from tile to tile, never jumping; the camera starts after a
  short pause and eases after them; nothing on the map jitters or shimmers while it moves.
- **Goblins and other creatures** glide between tiles too; a slow one keeps up with where it really is.
- **Sorting while moving:** walk past a creature, in front of it and behind it: neither pops over the other partway
  through a step. A 3x3 creature walking beside a 1x1 one never covers it from behind.
- **Tile selection while the player moves:** keep walking, then Ctrl+click a creature or right tap a tile at once: the
  thing under the cursor when you pressed is the one selected or whose menu opens, even if you hold the button for a
  second (the camera waits for the release).
- **An armed action** confirmed while walking lands on the tile that was under the cursor at the press.
- **A hold to walk** still has the camera follow; the player never leaves the view's margin, even at the start of a long
  walk.
- **Jumps** (since Phase 8's check a Dodge slides, quickly)**:** an Admin teleport, a spawn and leaving Admin Mode (homing) move at once, no slide.
- **Marks stay on tiles:** the path, the hovered-tile outline and targeting washes don't slide; the selection ring and
  bars slide with their creature.
- **Floating text** rises from where the creature is drawn.
- **Paused:** nothing slides while paused, and a step finishes its slide when the game resumes.
- **Tuning:** say whether 0.2 s feels right for the pause and 0.3 s for the ease; both are constants.

### Phase 8: input on the isometric map

- **Picking by what is drawn** (Decision 10), as one hit test every pointer reader uses.
- **The hovered tile outline, the player's silhouette, item labels** (Decision 13).
- **WASD and Dodge's keys** need no code (part 1), but are checked here.

**Built and checked 2026-12-22.** Two changes came out of the check, built and checked the same day: a chest or
shop opens only once the player's last step has finished sliding, and a dodge slides, 2.5 times as fast as a step. Where
the phase differs from the text above:
- A press, a hold and the hover outline pick through the player, so the ground behind them stays clickable. Ctrl+click,
  the context menu and Target mode can pick the player.
- The silhouette is drawn only while something in front covers the player or the inspected creature. Drawing it always
  would tint them in the open.
- Chests get no item label: they are seen for what they are.
- **Measured** (windowed Release, `--benchmark-player-walk`, seed 1, frames 600-3600, old/new/new/old, ms/frame): map
  draw 0.458 and 0.432 before, 0.476 and 0.454 after; map update 0.048 and 0.045 before, 0.050 and 0.047 after. The
  simulation, whose systems this phase doesn't change, read 1.77 and 1.69 before, 1.88 and 1.93 after. A headless A/B
  put it at 1.362 before and 1.415 after (3.9%, the runs' own spread 1.9%), nearly every system up by a few percent
  together, in the same simulated world: unexplained, and under the script's 10% flag. The runs don't move the mouse, so
  a hover's own cost isn't measured.
**Checklist** (each in Ground mode and in Target mode where it applies):
- **Left press** on the floor walks there; on a creature, walks up to it; on a chest or pile in reach, opens it, else
  walks to it and opens it.
- **Hold** the left button on the floor and move the mouse: the walk follows the cursor once it has moved; hold on a
  creature: the walk keeps that creature even when the cursor leaves it.
- **Click a creature's head** (the top of its sprite, over the tiles behind it): it picks the creature, not the tile
  behind. Click just beside its sprite: it picks the tile.
- **Two overlapping creatures:** the one drawn in front is picked.
- **A 2x2 and a 3x3 creature:** clicking anywhere on their sprite picks them; their footprint is outlined on hover.
- **Tiny and Phasing:** a Tiny goblin is picked by its small diamond; a Phasing fairy by its sprite.
- **Alt+click** Force Moves (ignoring path costs, e.g. across Holy Ground or lava's cost), unless the press lands on an
  item label, which loots that pile. **A tap of T** switches the targeting mode with the new mode shown at the cursor,
  refused mid-windup; T typed in a text box (the inventory's search) never switches it; a tap of Left Alt no longer does.
- **Shift+click** with nothing armed walks nowhere; with an action armed, uses it from where the player stands (in reach
  on the clicked tile, else toward it), and the preview shows that while Shift is held.
- **Ctrl+click** selects (inspects) the creature under the sprite, without walking.
- **Right tap** opens the context menu for what is picked; try every option: Walk here, Loot, Shop, and in
  Admin Mode Spawn here >, Apply >, Build stone wall, Remove wall, Regenerate. Each acts on the picked thing or tile.
- **Armed actions:** arm a melee and a ranged action and click a creature out of range: the player walks into range and
  uses it; the ranged one never walks into melee. In Target mode the mark follows the creature picked by its sprite.
  In Ground mode the aimed tiles are the diamonds under the cursor.
- **Toggles in Ground mode:** a toggle item put down lands on the aimed diamond; a toggle aura anchors there.
- **Dodge** on its key toward the cursor goes the way the cursor is on screen; with W, A, S or D held, it goes that way on
  screen.
- **WASD:** W moves up the screen (north-west in the grid), D right, S down, A left; W+D moves up-right, and so on for
  each pair. Movement keys end a walk.
- **Drag and drop:** drag an item from the inventory onto the floor (a pile appears on the aimed diamond), onto a chest
  or corpse by its sprite (it goes in), onto a pile; the green and red container wash shows on the right diamonds; a
  menu Drop behaves the same. Drag from a chest window onto the map.
- **Double-click** on a container or creature does what it did in 3/4 (part 3 left it free; nothing new is bound).
- **The hotbar and sidebar keys** (1-0, Y U I O P) arm or use as before; re-pressing an armed slot confirms at the cursor.
- **Escape** disarms first, then stops the walk.
- **Hovered tile:** a thin outline on the diamond under the cursor, never on unexplored tiles; around a creature's
  footprint while one is picked.
- **Silhouette:** walk the player behind a tall creature or a chest: their outline shows through it. Inspect a creature
  behind something: its outline shows too.
- **Item labels:** hold Left Alt: every pile and lootable corpse in view names what it holds, no two labels
  overlapping, none for anything unseen; click a label to loot that pile (walking to it first if it is out of reach).
  Releasing Left Alt hides them.
- **Admin Mode:** right-drag pans the map, Home returns to the player, and switching Admin Mode off homes the camera.
- **Zoom** (the Workshop only; the game has none): see Phase 9.
- **Paused:** a press queues its walk, which starts on unpause; a walk into range is refused with "Denied while Paused".

### Phase 9: the Workshop

- **The Map tab:** its grid, hatching, markers and hover outline drawn as diamonds (`ITileProjection.FillGround`, an
  outline counterpart), the area fitted by its region's screen box, and the wheel and Zoom buttons stepping the scale
  around the cursor.
- **The Sprites tab's placement and link previews** draw through the game's projection (a diamond footprint, the pivot on
  its south corner, an `Edges` wall shown as a small room's corner).
- **The Lighting preview** reads the wall's facing tile through the projection's screen-down step, as today.

**Checklist:**
- The Map tab draws the starting area in isometric, with diamond grid lines, placements and markers on the right
  diamonds, and the hovered diamond outlined.
- The wheel zooms in and out about the cursor; Zoom in/out step; an area opens fitted whole.
- Lighting on: the area's torches and lava light it; walls show the light of the side they face; Lighting off: fully lit.
- The Sprites tab's placement preview shows a Stone Crypt chest standing on a diamond, its pivot at the south corner; a
  Pixel Crawler creature likewise at its `PixelsPerTile`.
- The wall entry's preview shows tall and cut slabs and a pillar joined at a corner.
- Play (F5) and Build and Play (Ctrl+F5) start the game in isometric.

**Built and checked 2026-12-22.** One bug came out of the check, fixed and checked the same day: with Lighting on
only terrain lit a preview, since a torch's aura enters the field on the next simulated frame and a preview runs none
(`AuraField.PlaceEntitySources`). Where it differs from the text above (IMPLEMENTATION-NOTES "The Workshop in
isometric"):
- A sprite's pivot is shown on the footprint's centre, not its south corner: Phase 3's check moved it there.
- Cells an area leaves alone are marked with a dot, not a wash.
- Zoom steps by 4 pixels a tile, so tiles stay on whole pixels.
- Added: a "Low walls" button on the Map tab, off at first, so every wall is tall until it is pressed (the question
  Phase 4 left).
- In the Lighting preview, a wall facing a dark tile takes the light of the brightest open tile beside it, as in the game.
- Fixed: the Sprites tab checked records by the 3/4 view's rules, so a sprite could be reported as fitting when the game
  would refuse it, or the reverse.

### Phase 10: measure and close

- **After runs** against the Phase 0 baseline (Decision 15), and anything past noise fixed.
- **Docs:** IMPLEMENTATION-NOTES "Isometric view and the Stone Crypt tiles", CLAUDE.md's map drawing bullets (bands,
  the isometric walls, the ground point, smooth sheets, picking by what is drawn), and TODOs for what is deferred
  (animation, floor transitions, decorative fixtures, chest states, doors).
- **The full regression list below,** in game and in the Workshop.

**Built and checked 2026-12-22.** The figures are in IMPLEMENTATION-NOTES "Isometric view and the Stone Crypt tiles".
- The simulation is no slower. The map's draw is past noise, +0.25 ms/frame walking and +0.15 panning, and accepted:
  more tiles, live walls and an easing camera. Four pieces of waste found on the way were removed.
- No atlases: submitting the map's batch takes 0.025 ms/frame, so packing the PNGs can't pay for itself.
- The slow state seen in Phases 3 and 4 is the machine's: the build from before part 4 shows it too.
- TODOs added: "Chests that show whether they are open or empty", "Decorative fixtures", and the dual grid for floor
  transitions, under "Autotiling with terrain sets". Animation and doors already had theirs.

## Final regression list

### Input on the isometric map
- [x] Left press walks to the floor; to a creature it stops beside it; to a container in reach it opens, else walks and
  opens.
- [x] Holding steers by the cursor once it has moved; a hold that started on a creature keeps it.
- [x] Alt+click Force Moves, or loots when it lands on a label; a tap of T switches Ground and Target modes, never from a
  text box; Left Alt switches nothing.
- [x] Shift+click stands: nothing armed walks nowhere; armed uses from where the player stands, previewed while held.
- [x] Ctrl+click selects without walking.
- [x] Right tap opens the context menu for the picked creature, container or tile; every option works, Admin ones
  included.
- [x] Armed actions in Ground mode aim at diamonds; in Target mode mark the creature picked by its sprite; out of range
  they walk into range then use; the walk carries the action through re-arming.
- [x] Dodge toward the cursor and toward held WASD go the screen's way; "Can't dodge that way" when blocked.
- [x] WASD and every pair move the screen's way.
- [x] Drag and drop onto the floor, a chest, a corpse, a pile, and from a chest window; the menu's Drop behaves the
  same; refusals show the refusal cursor.
- [x] Double-click does nothing new.
- [x] Hotbar and sidebar keys arm, use, re-press to confirm; Escape disarms then stops the walk.
- [x] Admin Mode: right-drag pans, Home homes, off homes; the game has no zoom; the Workshop's wheel zooms.
- [x] The camera pauses, then eases after the player; it waits for the release after a Ctrl+click, a right tap, an armed
  confirm or a drag, so the thing under the cursor at the press is the one acted on; a walk's press or hold never holds
  it; the player never leaves the view's margin.
- [x] Picking: a creature's head over the tile behind it picks the creature; the front one of two overlapping; 2x2 and
  3x3 anywhere on their sprite; Tiny by its sub-diamond; Phasing by its sprite; unseen creatures never.
- [x] The hovered diamond is outlined, never on unexplored tiles.
- [x] Item labels while Left Alt is held; a label's click loots its pile.
- [x] Paused: walks queue, walks into range are refused.

### Draw layering
- [x] Floors first, filling the view; no seams; no shimmer while the camera moves.
- [x] Far walls tall, near walls cut, pillars at corners, black rock behind; nothing doubled at joins.
- [x] A tall wall turns cut while the player is behind it; an inspected creature behind one fades it.
- [x] Every footprint size stands on its diamond, a later band over an earlier one; within a band, things lying down
  before things standing.
- [x] Corpses and piles under what stands on them; Tiny on their sub-grid; Phasing see-through.
- [x] Within a band, the deeper footprint is drawn over the shallower: a 3x3 beside a 1x1 on every side, a creature
  diagonal to a wall slab, two 2x2s corner to corner.
- [x] Steps slide: the player and creatures glide between tiles and never pop between bands mid-step; a Dodge
  glides faster; teleports and spawns jump.
- [x] Flying shadows on exactly the covered, seen tiles, after what stands there.
- [x] Health bars and badges after their entity; floating text above everything on the map.
- [x] The selection ring and the path under what stands on them.
- [x] Targeting washes, windup fills and telegraph rings on diamonds, over the ground and under creatures; telegraphs
  shown when the player sees the creature or a tile it will land on.
- [x] Underground and Flying layers each show their own occupants and badges.
- [x] The player's silhouette shows through what covers them.
- [x] Panning along each screen edge, nothing pops in or out, tall sprites included.

### Light
- [x] Seen tiles lit by their light, remembered tiles grey, unexplored black.
- [x] A wall shows the light of the player's side, never a source behind it.
- [x] Light colour: torches warm, lava red-orange; glow colours: Holy Ground, the healing shrine, the null zones.
- [x] Torches, lanterns (Torch, Lantern items) and lava light the floor around them, and stop at walls.
- [x] No light bleeds through a wall cell, including the one-thick wall between two rooms.
- [x] Creatures take the light of the ground they stand on, without stripes.
- [x] Admin Mode: everything fully lit and seen.
- [x] The Workshop's Lighting preview matches the game's look for the starting area.

### Workshop
- [x] Map tab: diamonds, markers, hover, zoom, fit, Lighting.
- [x] Sprites tab: isometric placement and link previews; the `Edges` wall entry edits as one undo step per change.
- [x] Sheets tab: Smooth checkbox; the Stone Crypt sheets whole.
- [x] Play and Build and Play start the game in isometric.

### Performance
- [x] The after runs against the baseline are within noise, or each difference is explained and accepted in the notes.

## Answered questions

Settled 2026-12-18:
1. **Scale:** 64 pixels a tile across, with 128 one switch away for testing (`--map-tile-scale=`, and its field in the
   Debug tab's launch options; Decision 1).
2. **Wall cells:** black under the slabs, so solid rock is darkness (Decision 5).
3. **Tall walls near the player:** swapped to the cut piece while the player is behind one (Decision 5).
4. **Picking:** creatures are picked by their drawn sprite (Decision 10).
5. **fx and vfx animation:** deferred to the animation work, the strips registered as sheets in Phase 3 (Decision 11).
6. **Floor transitions:** deferred (Decision 12).
7. **Wall torches:** the `wall_torch` sprite hung on the wall behind the fixture, north first, mirrored for walls along x
   (Phase 4).
8. **Item labels:** on Left Alt held. The targeting mode switch moves to a tap of T (Decision 13).
9. **Item icons:** Stone Crypt icons stay out of this plan.
10. **Smooth sheets:** a `Smooth` flag per sheet, linear with mipmaps (Decision 8).
11. **The silhouette:** the player and the inspected entity (Decision 13).
12. **Sheets:** one per PNG, packed into atlases later only if the benchmark shows texture switches (Decision 15).
13. **Phase 0:** the sheets and sprites are mine, added through the codecs in Phase 3.

Added 2026-12-18, after a comparison with other isometric games:
14. **Draw order inside a band** is by footprint depth, fractions included (Decision 2).
15. **Steps slide** between tiles, and **the camera pauses before it follows**, then eases, so a press's tile or entity is
    still under the cursor at the release (Decision 14, Phase 7).
