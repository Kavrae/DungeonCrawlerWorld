# Field of view and darkness

Plans part 2 of the isometric overhaul:
- **The dungeon is dark.** A tile is drawn at the light that reaches it. Torches, lanterns, lava and the crawler's own
  light hold the darkness back, and walls cast real shadows.
- **The player sees only what is in view and lit.** Everything else is either remembered (terrain the player has
  seen, dimmed, with nothing standing on it) or unexplored (black).
- **What can't be seen can't be read.** An unseen creature isn't drawn, hovered, inspected or marked by Target mode.
- **The sight rule is Game's**, because targeting reads it. Field of view and light spreading are Engine tile math;
  drawing the light is the sprite effect's, through part 1's affine tile transform, so part 4's isometric view gets
  it for free.

The other parts, for context: 1 the projection seam (built 2026-12-15), 3 pathfinding and click-to-move, 4 the
isometric projection with the Stone Crypt test tiles.

Written 2026-12-15 from a read of the code and TODO.md's "Field of view and perception", "Fog of War", "Visual 2D
lighting" and "Torch reveal" entries, which this plan builds the first half of.

**Status:** questions answered 2026-12-15 (see the end); Decisions 1-14 as revised, accepted 2026-12-15. Phases 0-3 built 2026-12-15, awaiting your check.

## What the code says today

### 1. Already in place

- **One sight rule.** `Engine.Tiles.LineOfSight` is symmetric digital sight: `IsVisible` per pair, and
  `ComputeVisible` sweeps an area along every line at once (`DigitalSight`), always agreeing with `IsVisible`.
  CLAUDE.md already says field of view must use the same rule. It reads walls through `ISightBlockers`, whose
  `Version` changes when any answer may change (`World.SightVersion`, the map's structure version).
- **Walls block sight; terrain never does** (`World.BlocksSight`: a structure that blocks movement, or off the map).
- **Light sources already exist, as auras.** Torch Light (`Light`, cast by the Torch spell and its scroll) and
  Lantern are glow-only auras; Lava radiates its own. They reach every source path auras have: blueprints, terrain,
  toggles (a lit lantern), anchors (Torch on the ground), carriers that move (pulse sources).
- **Auras ignore walls.** An aura's reach is a Manhattan diamond (`AuraGrid` over `ManhattanDiamond`). Light can't
  be: a torch must not light the room behind a wall. A wall written announces itself (`StructureChangedEvent`).
- **The glow is a per-tile texture the shader reads** (`MapGlowTexels`, `SpriteEffectGlow`), through part 1's
  `SpriteEffectTileTransform`, with an own-tile rule so light never bleeds onto a tile with none, read along a
  sprite's ground row for anything standing. Darkness is the same kind of read.
- **NPCs see by the sight rule already**, over 3 tiles (`NpcDecisionContext.HostileSightRadius`).
- **`NeighborhoodBits`** is a dense yes/no per cell per neighborhood, the shape explored memory needs.
- **The renderer reads no world** (`MapRenderer`: `IMapViewQuery`, `AuraView`, camera, manifest), so the Workshop's
  Map tab draws through it.

### 2. What is missing

| Found | Consequence |
|---|---|
| The player sees the whole map | A player's sight in Game: in view, lit, remembered (Decisions 2-3) |
| `ComputeVisible` fills a `HashSet<Vector3Int>` from one tile | A non-allocating visible set over a region, seen from a footprint (Decision 1) |
| Auras reach through walls (a Manhattan diamond, `AuraGrid`) | Every aura stops at walls, effects and light alike (Decision 4) |
| No light level anywhere; Torch and Lantern only tint | Light as an aura's property (Decisions 5-6) |
| The starting area has no light | Wall torches, as fixtures in front of the wall (Decision 8) |
| The map is drawn uniformly lit | A light texture multiplied over the map, black where unexplored, dimmed where remembered (Decision 11) |
| Hover, tooltips, inspection, selection, Target mode and floating text read every entity | One "can the player see it" rule they all ask (Decision 8) |
| The Workshop's Map tab has no player | It draws everything seen and fully lit, with a lighting preview (Decision 12) |

## Decisions

### Decision 1: field of view is the sight rule, swept from a footprint into a reusable set

- **Engine.Tiles gains a visible set over a region** (`TileVisibility`: one bit per tile of a rectangle on one layer,
  cleared and refilled, never reallocated once large enough) and `LineOfSight.ComputeVisibleFromFootprint`. A tile is
  in view if some footprint tile sees it, matching `IsVisibleFromFootprint`.
- **Walls in view count as seen**, so the faces of a room are drawn.
- **Tests hold it to the pair rule:** for random wall layouts, every tile in the set is `IsVisibleFromFootprint`, and
  every tile in radius that is visible is in the set.

### Decision 2: the player's sight lives in Game and changes only when its inputs do

- **A new built-in module, `SightModule` (`Game.Modules.Sight`)**, holds `PlayerSight`: the tiles in view and seen
  this moment on the player's layer, and the tiles explored.
- **Recomputed, never per frame**, when one of these changes: the player's position or footprint, `SightVersion`, or
  the light over the view (Decision 6's version). A plain `ISystem` after movement checks the three numbers and does
  nothing when none changed.
- **Radius 32 tiles** (40 at first; shrunk for cost after Phase 2): wider than half the screen at 36 px on a
  1920-wide window, inside Local's 80, so nothing seen is ever throttled or frozen. Light is what limits sight in
  practice.
- **Read through a view** (`GameViews.Sight`, `SightView`): `IsSeen(tile)`, `IsExplored(tile)`, `CanSee(entityId)`,
  and its `Version` for the caches that draw from it.
- **Layers:** sight is computed on the player's layer. What flies is over the ground under it, so the Flying layer
  reads the Ground layer's sight. Underground is its own.

### Decision 3: seen means in view and lit; the crawler carries its own light

- **One rule:** a tile is seen when it is in view and its light level is at least `SeenLightLevel` (a small
  fraction of full).
- **The crawler's own light is an aura**, Crawler's Light, on the `Player` blueprint: small and dim (size 4, falling
  off linearly), so a crawler with no torch sees a few tiles around them and no further. Being an aura, its size
  already scales by the modifiers that scale aura size, so a "light radius" item or spell needs nothing new.
- **Darkvision is left to the perception work** (TODO "Field of view and perception"): a race that sees without
  light is a later feature, not part 2.

### Decision 4: walls stop every aura, effects and light alike

- **An aura reaches a tile only if its source can see it**: the tiles of its Manhattan diamond that the sight rule
  sees from the source's footprint (Decision 1's sweep). One reach for everything an aura does: its effects, its
  glow, its light, what the inspector says reaches a tile. Lava no longer burns through a wall; a Healing Shrine no
  longer heals the next room.
- **Field sources** (`AuraGrid`, which walks `ManhattanDiamond` today) raise and clear the cells their sweep sees.
  A move scans what changed sides as it does now, the sweep deciding which side a tile is on.
- **Pulse sources** (carriers that move) reach a target only if the sight rule sees it from the carrier's footprint,
  checked per target found in the diamond (`LineOfSight.IsVisibleFromFootprint`) -- a few targets, not a sweep.
- **A wall written or removed** (`StructureChangedEvent`) re-sweeps the field sources whose diamonds hold that tile,
  through the source index; a neighborhood loaded or unloaded already recomputes the band around it.
- **Kept per source:** a source that can't move keeps its seen tiles until a wall in its reach changes, so a lava
  lake costs its sweeps once.
- **What a placed aura already refuses stays:** nothing is placed inside a wall (`TargetLineOfSight.PlacementWalls`),
  so no source sweeps from inside one.

### Decision 5: light is a property of an aura

- **`AuraDefinition.EmitsLight`** (content, a field on the Auras table, written above version 1 by AurasModule's
  codec, so old files read unchanged). An aura that emits light lights the tiles it reaches with its own power and
  falloff, in its glow colour.
- **Why on the aura:** every way to place a light already exists for auras (a blueprint's torch-bearer, lava, a lit
  lantern carried or put down, Torch cast at a creature or the ground, a light radius scaled by modifiers), and the
  Auras tab edits it with nothing added. With Decision 4, light and effects share one reach, so they can never
  disagree.
- **Content:** Torch Light, Lantern, Lava and Crawler's Light emit light. Holy Ground, the shrines and Radiant
  don't, until you say so.

### Decision 6: light levels add up, and are worked out only where the player can look

- **Light adds, capped at full:** a room with four braziers is brighter than one with one. A tile's colour is the
  sources' glow colours weighted by what each gives. This is not auras' strongest-wins rule; an aura's effects still
  use theirs.
- **Each source gives** its falloff's value over `FullLightPower` on every tile it reaches (Decision 4).
- **Only around the player** (`LightField`, in `SightModule`): the sight radius plus the largest light size, so every
  light that can reach a tile in view is counted. Nothing else in the world has a light level yet; NPC sight and
  light-weakness damage need it more widely, later.
- **Sources** come from what the glow already queries: field sources through the aura source index, pulse carriers
  through `CopyPulseSourcesReaching`, terrain from the map. A field source's lit tiles are its kept sweep; a carrier
  is swept again when it moves.
- **`LightField.Version`** changes whenever a tile's level does; Decision 2 recomputes sight on it.

### Decision 7: an ambient level, dark by default

- A module setting, `SightModule.AmbientLight` (0 to 1, default 0), added to every tile. 0 is the dungeon's
  darkness; a test or a lit level sets more.

### Decision 8: wall torches in the starting area, as fixtures in front of the wall

- **The starting area is lit by wall torches,** so the game opens in light and the dark begins at its edge.
- **A wall torch is a fixture standing on the floor tile in front of a wall** (a `WallTorch` blueprint: non-blocking,
  not Tiny, carrying the Torch Light aura), drawn up on the wall's face: its sprite reaches up into the row above, as
  the reach box allows. Its light spreads from the floor tile, so it lights the room it faces and never the one behind
  the wall. Placed by the area's fixed placements (`AreaEntityPlacement`), so the Map tab places and moves them.
- **True wall-mounted items** -- something placed on a wall itself, taken down, hung back, facing a side -- are their
  own feature, added to TODO.md, not part 2. The fixture is what that feature would later replace.
- **Part 4 note:** in isometric a wall's face is drawn differently; the torch's sprite is placed then.

### Decision 9: explored stays explored, and shows terrain as it is now

- **Explored bits** per neighborhood per layer (`NeighborhoodBits`, 128 KB a layer), kept on the
  `NeighborhoodRecord` while the neighborhood is unloaded, as item piles are, for the session. There are no world
  saves yet; saving them waits for one.
- **A remembered tile shows its current terrain and walls**, in a fixed dim grey (tuned in game), and nothing that
  is an entity (TODO "Fog of War"'s choice; a last-seen snapshot is a later change if play wants it).

### Decision 10: what the player can't see can't be read

- **One rule:** `SightView.CanSee(entityId)`, true when any tile of the entity's footprint is seen. Every reader in
  Presentation that names an entity on the map asks it:
  - the row walk (occupants, health bars, badges, charge, shadows of flyers);
  - hover, tooltips, the map's context menu, selection and the inspector;
  - floating text;
  - Target mode: Game's `TargetResolution` marks only an entity the player can see, for the player only (an NPC's
    targeting is unchanged).
- **Windups are shown when any part is seen**: a creature's telegraph is drawn when the player sees the creature or any
  tile it will hit (`MapGameOverlay.IsTelegraphSeen`), the creature itself still hidden, so an attack from the dark
  onto what the player sees can be dodged; one wholly in the dark shows nothing.
- **Admin Mode (F12) sees everything,** fully lit, as the Workshop does.
- **An architecture test** names the map readers that must go through the rule, so a new one can't skip it.

### Decision 11: darkness is drawn as one light texture the shader multiplies by

- **`MapLightTexels`** (Presentation), beside `MapGlowTexels`: one texel per tile over the same region, holding the
  light colour times level for a seen tile, the fixed remembered grey for a remembered one, and black for unexplored.
- **Read by the sprite effect** through the same affine draw-to-tile transform the glow uses, with the same own-tile
  rule (light never filters through a wall onto a tile it doesn't reach), along the ground row for standing sprites.
  A new style flag says a draw is lit by it; only the map's draws set it, so windows never darken.
- **Order in the shader:** the sprite's colour, then the glow tint, then multiplied by the light. A light aura's glow
  is not drawn: its light is its look. Other glows (poison, healing) are darkened like the floor they lie on.
- **Remembered tiles are also greyed** (the shader's existing desaturation), so memory never reads as dim light.
- **Flying shadows** already scale by one minus the glow; in the dark they scale by the light too, so no shadow
  is drawn where nothing lights the ground.
- **Cached images:** the terrain image doesn't change; the light is applied as it is drawn, so the terrain cache
  stays keyed as it is. The light texels rebuild on `SightView.Version` or a camera move.

### Decision 12: the Workshop sees everything, and can preview the light

- **`MapRenderer` takes an `IMapSight`** (Presentation): the game hands it the player's sight; the Workshop's Map tab
  hands it "everything seen, fully lit" by default.
- **A Lighting toggle on the Map tab** previews the area as it would be lit: its own light sources (wall torches
  included) and the ambient level, with every tile in view, so a designer can see where shadows fall without walking
  there.

### Decision 13: NPCs ignore light in part 2

- NPCs keep their 3-tile sight and are not blinded by darkness. Making them see by light is the perception work
  (darkvision, hearing, memory, factions), changeable later.

### Decision 14: runtime performance is measured before and after

- **Before:** a baseline build of today's code, `pre-sight`, with headless, windowed and panning runs, as part 1 did,
  plus the aura stress run (`-ExtraArguments "--setting=AurasModule.StressAuraCreaturePercent=100"`, 8.15 ms/frame
  headless Release on 2026-12-08), since Decision 4 changes every aura's reach.
- **Targets:**
  - nothing per frame while nothing changes;
  - a player's step, sight and light together, under 0.3 ms at Release;
  - the aura stress run within 10% of its baseline once walls stop auras (the sweeps are kept, so the cost should
    land when sources are placed, not per frame);
  - the shader's extra read invisible in the whole-frame time.
- Measured after Phases 3, 4, 5 and 7.

## Phases

Each phase ends with the full test run, an in-game check where something is visible, and a stop for your check.

### Phase 0: baseline

- `-SaveBaseline -BaselineName pre-sight` (Release), then headless, windowed, `--benchmark-camera-pan` and aura
  stress runs.
- **Built 2026-12-15** (Release, seed 1, frames 600-3600; ms/frame). Baseline build:
  `Log/phase-benchmarks/baseline-build-release-pre-sight` (commit e688ca5c; only the plan files uncommitted).

  | Run | Result | Saved |
  |---|---|---|
  | Headless, 5 runs | `EcsContext.Update` 1.306 (`NpcDecisionSystem` 0.517, `AuraSystem` 0.369); worst frame 9.2-10.0; fingerprint 24343DA1BB65C1F1 | 20261216-023238 |
  | Windowed | `EcsContext.Update` 1.854, `Shell.Draw` 0.322, `Draw.Base.MapWindow` 0.252, `Update.Base.MapWindow` 0.015; worst frame 14.1 | 20261216-023350 |
  | Camera pan (second of two) | `EcsContext.Update` 1.956, `Shell.Draw` 0.336, `Draw.Base.MapWindow` 0.265, `Update.Base.MapWindow` 0.113 | 20261216-023613 |
  | Aura stress, headless, 5 runs | `EcsContext.Update` 7.210, `AuraSystem` 5.036; worst frame 13.2-18.0; fingerprint C741D509C7ED8B1F | 20261216-023844 |

  - An expensive program was running during the first headless run (1.62); it was closed and every run above taken
    after. The whole table moved about 20% together, which is the machine.
  - The first pan run read every map and shell row about 22% higher (map draw 0.335) with the simulation up 9%; the
    same build run again read 0.265, in line with part 1's Phase 7 (0.257-0.275). Pan runs vary that much, so a
    later phase compares pan runs back to back, never against this table alone.
  - Later phases measure headless and aura stress by `-Compare -BaselineName pre-sight`, which runs this build
    beside the new one, so drift falls on both sides.

### Phase 1: the visible set (Engine)

- `TileVisibility` and `ComputeVisibleFromFootprint`, with the pair-rule tests (Decision 1) and an allocation test.
- No callers; nothing visible changes.
- **Built 2026-12-15.**
  - **Footprints of any size** (you asked for 1x1, the common 2x2, 3x3 and larger): `LineOfSight.ComputeVisibleFromFootprint`
    takes the footprint's `Vector2Byte` size (an empty size counts as one tile) and fills a `TileVisibility` over the
    footprint widened by the radius on every side -- the tiles within that Chebyshev distance of any footprint tile.
  - **Only the edges facing each quadrant are swept.** A line from an inner tile leaves the footprint through an edge
    tile, and the rest of it is a digital line past the same walls, so the edge tile sees what the inner one does. Each
    quadrant's two octants are swept from the column and row facing it, out to the far corner: 8 sweeps for 1x1, 24
    for 2x2, 40 for 3x3, 4 x (2 x side - 1) x 2 for larger, growing with the edges, not the area. The sweeps share one
    wall cache (`SightBlockerCache.Around`).
  - **`TileVisibility`**: a bit per tile of one rectangle on one layer, refilled in place (`Reset`), `IsVisible`,
    `Count`; nothing outside the rectangle or on another layer is visible.
  - **Tests** (`FootprintVisibilityTests`): nine footprints (1x1, 2x2 twice, 3x3 twice, 2x3, 5x2, 4x4, 6x6) over random
    walls agree with `IsVisibleFromFootprint` on every tile of the rectangle and one past it; one tile matches
    `ComputeVisible`; open ground sees the whole rectangle; a 3x3 peeks past a pillar that hides the tile from its
    middle-right tile; boxed in, it sees its footprint and the walls beside it but not the corners (a diagonal step
    between two walls) or past; radius 0; another layer; a refill forgets the last viewer; no allocation once warm, at
    radius 40, for 1x1, 2x2 and 3x3. Sweeping from the columns alone (dropping the rows) fails 12 of them.
  - **Cost**, Release, radius 40, once warm (a throwaway timing, not kept): random walls at 12% density -- 1x1 0.04
    ms, 2x2 0.21, 3x3 0.26, 5x5 0.53, 8x8 0.92; at 30%, 0.01, 0.03, 0.05, 0.09, 0.14. Only the player's sight sweeps in
    part 2, once per step, so a 2x2 or 3x3 player fits the 0.3 ms step budget in open rooms. If NPCs sweep later
    (perception), the larger sizes are where to look first.
  - Test results: Tests 5779/5779 (the core-actions test that failed through part 1 passes now), Workshop.Tests
    568/568, Analyzers.Tests 47/47; the solution builds with 0 errors.

### Phase 2: the player's sight (Game)

- `SightModule`, `PlayerSight`, explored bits kept across unloads, `SightView`, with everything counted as lit for
  now (no light yet), so sight is "in view within 40".
- Tests: walls hide, a step reveals, explored stays, a neighborhood unloaded and loaded keeps its explored bits,
  nothing recomputed on a frame where nothing changed.
- Admin Mode's inspection shows the tile's sight state (in view, explored).
- Nothing drawn differently yet.
- **Built 2026-12-15.**
  - **`SightModule`** (`Game.Modules.Sight`, Requires Core, RunsAfter Movement; the last module but Areas) registers
    `SightSystem`, which calls `PlayerSight.Refresh` every frame. `PlayerSight` is on `GameModuleContext`, built with
    it, as `NpcDecisionState` is. Refresh compares the player's id, position, footprint size and `SightVersion` with
    what it last worked out from and does nothing when all match.
  - **The game's player is 3x3** (the `Player` blueprint's `Size`), so the footprint sweep matters from the start:
    the session test builds a real 3x3 player and walls it in.
  - **Explored:** a `NeighborhoodBits` of three layers held by `PlayerSight`, never cleared. It is keyed by
    neighborhood, so an unload keeps it with no copying into the `NeighborhoodRecord` (simpler than Decision 9
    said); a test unloads and reloads a neighborhood. Only tiles on the map are explored.
  - **Layers:** Flying shares Ground's sight both ways (a flying player sees the ground below), Underground is its own.
  - **`SightView`** (`GameViews.SightView`): `Version`, `IsSeen`, `IsExplored`, `CanSee`. Every tile in view counts as
    seen until light exists.
  - **Admin Mode:** the tile inspection adds "Sight: in view", "explored, out of view" or "unexplored" while Admin
    Mode is on.
  - **Tests:** `PlayerSightTests` (16: radius, walls, a step revealing, explored kept, nothing redone when nothing
    changed, a wall changing, footprints 1, 2, 3 and 5 wide, a footprint growing, Flying and Underground, an entity
    seen by any footprint tile, the player leaving the map, an unload and reload, off-map never explored) and
    `SightModuleTests` (a real session: the 3x3 player, real walls, the system, the view); `SightSystem` added to the
    pinned system order. Tests 5798/5798, Workshop.Tests 568/568, Analyzers.Tests 47/47.
  - **Cost.** Headless A/B against `pre-sight`: `EcsContext.Update` 1.357 both sides, same fingerprint,
    `SightSystem` 0.0002 -- but the benchmark's player never moves, so it measures only the no-change check. A
    throwaway timing on a generated 1024 neighborhood, Release, 400 open spots, once warm: a refresh (sweep and
    explore) takes 0.11 ms for 1x1, 0.25 for 2x2 and 0.35 for 3x3. The generated floors are open enough that every
    tile within 40 was in view at every spot, which is the sweep's worst case; the explore half is about 0.05 ms. So
    the real 3x3 player's step is over the 0.3 ms budget Decision 14 set for sight and light together, before light.
    Paid once per step, not per frame, it is about 2% of a frame on the frames the player steps. What would bring it
    down, for your choice: a smaller radius (32 tiles still covers a 1920-wide window at 36 px, and is about 35%
    fewer tiles), or sweeping only as far as light reaches once light exists (Phase 4).
  - **Your answer: both.** The radius is now 32 (`PlayerSight.RadiusTiles`), and the cost is revisited in Phase 4. Re-timed
    the same way: 0.08 ms for 1x1, 0.15 for 2x2, 0.25 for 3x3 -- the real player under the budget, with 0.05 ms left
    for light. Tests 5798/5798.

### Phase 3: walls stop auras (Game)

- Decision 4: field sources reach through their kept sweeps, pulse sources check sight per target, a wall written
  re-sweeps the sources around it.
- Tests: a wall between a source and an entity stops its effects and its glow; removing the wall lets them through
  the next tick; a carrier's aura stops at a wall; a large creature is reached on the footprint tile the source sees;
  the aura tests that assumed open diamonds are given open ground or walls on purpose.
- In-game check: lava, the Healing Shrine and the null zones stop at walls; the glow follows.
- Measured, aura stress included.
- **Built 2026-12-15.**
  - **Field sources** (`AuraGrid`): every raise and every removal sweeps the source's sight first
    (`LineOfSight.ComputeVisibleFromFootprint` from its one tile, radius its size) and writes only the tiles of its
    diamond it sees. **Not kept per source**, unlike the decision said: a sweep at size 4 costs microseconds, and terrain
    sources are many, so each raise and removal sweeps again. That is only exact if the walls never change under a
    raised source unannounced, so `AuraField` raises again whatever a wall change can touch:
    - **A wall written or removed** (`StructureChangedEvent`): the square one reach around it is cleared on every layer
      and every source reaching it raised again (a tile whose sight of a source the wall changes lies within the
      source's reach of the wall); then `ReachChangedAroundWall`, so `AuraSystem` exposes whoever an opened wall lets an
      aura reach. A closed wall ends exposures at their next tick, as any aura leaving does.
    - **A neighborhood populated** (`NeighborhoodPopulatedEvent`): off the map blocks sight like a wall, so a source at
      the window's edge no longer writes its reach into the unloaded neighbor ahead of time; once the neighbor loads,
      the strips one reach either side of its edges are cleared and raised again. Unloading already recomputed its band.
    - The raw `AuraField.AddSource` is known only by its cells (the terrain scan and tests use it); gameplay adds
      entity sources and terrain, which the field can find again.
  - **Moves** take a source out and put it back whole, and the exposure scans walk both whole diamonds: a tile in
    both may be seen from one place and not the other, so the changed-sides shortcut (and `SourcePlacement.ExposedOccupants`)
    went.
  - **Single-cell questions** ask `LineOfSight.IsVisible` (which always agrees with the sweep): the source index's
    strongest contributor, terrain's value at a cell, inspection of pulse sources.
  - **Pulse sources** check each target they find: the distance to the nearest footprint tile the carrier sees
    (`AuraSystem.DistanceToSeenFootprint`), so a large target is reached on the tiles in sight.
  - **Glow:** a pulse source's glow is laid out over its sight (`AuraView.FillPulseSourceSight`, read by
    `AuraGlowBlend`); the field's is already right. `AuraField.Version` moves on every wall change, so the glow image
    rebuilds.
  - **`World.BlocksSight`** finds the neighborhood once per tile (`Map.TryGetStructureTypeId`), not twice: about 22%
    off every sight check (0.65 to 0.5 microseconds for a line of up to 15 tiles on a generated floor).
  - **Sight bits** (built 2026-12-16 on request): `Map.BlocksSight` reads a bit per cell, kept per neighborhood
    (`MapNeighborhood.SightBlockingBits`, built from its structure ids the first time it is asked, kept up by
    `SetStructure`, dropped when a layout loads over it), so a check reads 16 times less memory. Measured against the
    one-lookup type ids on the aura stress run, same world, 5 runs a side: `AuraSystem` 2% faster, inside the
    machine's 8.5% spread that sitting. Against `pre-sight` that sitting: frame +8.3%, `AuraSystem` +11.7% (0.64 ms
    a frame, the same absolute cost as before: the machine was slower, so the percentages fell). The structure ids
    were not the cost: what remains is walking the line, a call per tile through `ISightBlockers`.
  - **Tests:** `AuraWallTests` (a field source behind a wall neither heals nor glows, opening the wall lets it through by
    the next tick; a wall built between stops it; a carried source stops at a wall, in its effects, inspection and
    glow layout; a 2x2 target is reached on the footprint tile the carrier sees, and not when every tile within reach
    is hidden; a source removed after walls changed leaves nothing behind); the seam test now says off the map blocks
    until the neighbor is populated. The test map stand-in has walls of its own. Tests 5803/5803, Workshop.Tests
    568/568, Analyzers.Tests 47/47.
  - **Cost**, Release, headless, against `pre-sight` (both sides simulate different worlds now: auras stopped by walls
    change fights):
    - Ordinary run: `EcsContext.Update` 1.575 to 1.621 (+2.9%, inside A's own 11.7% spread that sitting),
      `AuraSystem` +5.5%, nothing flagged.
    - **Aura stress**, 5 runs a side on a quiet machine (spread 0.5%): `EcsContext.Update` 6.595 to 7.232 (**+9.7%**,
      inside the 10% target), `AuraSystem` 4.599 to 5.241 (**+14%**). With the pulse sight check switched off in a
      throwaway build, `AuraSystem` was +0.5%: the per-target check is the whole cost. Every stress creature carries
      three moving auras of reach 3, 8 and 15, and on the generated floors nearly every target within 15 is in sight,
      so each check walks the whole line.
    - **Tried and rejected:** one sight sweep per pulse instead of a check per target: `AuraSystem` +117%. A pulse
      finds few enough targets that lines are cheaper than an area.
    - **What would cut it further:** a sight-blocking bit per tile beside the structure ids (the ids are 6 MB a
      neighborhood, so a check misses cache on most tiles; bits would be 16 times smaller), which every sight check --
      the player's, light's, targeting's -- would share.

### Phase 4: light (Game and content)

- `EmitsLight` on the aura and its codec, flagged on Torch Light, Lantern and Lava; Crawler's Light added and given
  to the player; `LightField`; `AmbientLight`; sight now requires light.
- The `WallTorch` blueprint and its placements around the starting area (Decision 8).
- Tests: light adds and caps, walls cast shadows, a carried lantern moves its light, Torch on the ground lights from
  where it lies, a wall torch lights its own room only.
- **Revisit sight's cost** (asked after Phase 2): time a 3x3 player's step, sight and light together, against the 0.3 ms
  budget, and if it is over, sweep sight only as far as light can reach.
- Measured, still drawing nothing new.
- **Built 2026-12-16.**
  - `AuraDefinition.EmitsLight` (`"li"`), on Lava, Torch Light and Lantern. Crawler's Light (`BuiltInAuraIds.CrawlersLight`)
    is power 4, size 4 on `PlayerKit`, with no glow (`go: 0`): it lights without tinting the map.
  - `LightField` (`GameModuleContext.Light`, `ILightLevels`): whole sums of power and colour per tile over the rectangle
    `PlayerSight` hands it (the player's footprint plus `RadiusTiles` each way). It keeps two layers.
    - Standing light (terrain, field sources) is gathered again when the rectangle, walls or `AuraField.Version`
      change, and laid out only if what was gathered differs.
    - Moving light (pulse carriers) is gathered again when a source is added or removed, or a light carrier moves near
      the rectangle. It is changed source by source: a source gone is taken out, a new one put in.
    - `FullLightPower` 8, `SeenLightLevel` 0.1. `SightModule.AmbientLight` (default 0) is added to every tile.
  - Sight sweeps only as far as anything is lit (`LightField.LitReachFrom`): in the dark it costs what the crawler's own
    light reaches. So "in view" now stops there too; past it nothing is in view, since nothing could be seen.
  - Explored now means seen, not in view.
  - `AuraPulseSources`' carrier scans skip unsimulated carriers (`SimulationScope`), as the skeleton guard requires.
  - `WallTorch` is a non-blocking fixture with Torch Light 8/5, a glyph and no sprite yet. There are ten in the
    starting area.
  - Tests: `SightModuleTests` (the crawler's light alone, it goes with the player, a wall torch's side of the wall, two
    torches add and cap, ambient) and `PlayerSightTests` (dark, light arriving, explored stays). Torch on the ground is
    covered by the pulse/field split already tested in Phase 3: a lying item's source is in the field, and `LightField`
    reads the field.
  - **Cost of a step** (a throwaway Release timing over 400 random spots on a generated neighborhood, about 54 light
    sources in reach):
    - Sweeping the whole 32 radius plus light: 0.28-0.39 ms, over the 0.3 ms budget.
    - Sweeping only as far as light reaches: 0.24 ms, plus the light's own work, which is most of it.
    - A frame where nothing changed costs well under a microsecond.
  - A/B against `pre-sight` (Release, seed 1, 5 runs per side, 2026-12-16):

    | | pre-sight | Phase 4 | |
    |---|---|---|---|
    | Headless, `EcsContext.Update` | 1.248 | 1.251 | +0.2%, nothing flagged |
    | Headless, `SightSystem` | -- | 0.003 | |
    | Aura stress, `EcsContext.Update` | 6.777 | 7.286 | +7.5%, nothing flagged |
    | Aura stress, `AuraSystem` | 4.733 | 5.094 | +7.6% (Phase 3's walls) |
    | Aura stress, `SightSystem` | -- | 0.157 | 1.857 before moving light became incremental |

### Phase 5: drawing the dark (Presentation, shader)

- `MapLightTexels`, the shader's light read and style flag (recompiled through fxc), remembered tiles greyed, light
  auras' glow dropped, flying shadows in the dark, `IMapSight` with the Workshop's full light and its Lighting toggle.
- Draw-rule tests over the existing scenes: a lit tile's draws are lit, an unexplored one's are black, a remembered
  one has no occupants.
- In-game check: the starting area lit by its wall torches; walk out into the dark with no torch, light a lantern,
  cast Torch on the ground and walk away, stand by lava. Workshop: the Map tab's Lighting toggle on the starting area.
- Measured.
- **Built 2026-12-16.** As planned, with these deviations:
  - **Light is a style flag of its own** (`SpriteDrawStyle.LitByLight`, `SpriteEffectVertexStyle.LitByLightFlag`), not
    part of the glow: a draw can be lit with no glow (a wall top, an overhang) and a glow-lit draw can be a cue. The
    light texture rides on `SpriteEffectGlow.LightTexture` (sampler s3), so it shares the glow's transform and is
    white whenever no map is drawing. The shader reads the own tile first and filters only when the own tile is fully
    seen, so light never bleeds through a wall.
  - **Cached images are drawn unlit and lit as they are blitted**: the ground image at each pixel, the tops image too
    (so a wall top is darkened at its own pixel, not along a ground row). `MapRenderer` lights `DrawVisual` only while
    `DrawMap` draws to the screen.
  - **Cues are never darkened**: health bars, loot and charging badges, ground rings, the corpse X, the dodge glow.
  - **The row walk's part of Decision 10 was done here**: an occupant `IMapSight.CanSee` refuses isn't drawn, nor its
    marks. Hover, tooltips, menus, the inspector, floating text and Target mode wait for Phase 6.
  - **Seen brightness**: a tile lit just enough to be seen is drawn at 35% (`MinimumSeenBrightness`), full light at
    100%, tinted 30% of the way toward the light's colour; remembered is a 22% grey with its colour taken away.
  - **The Workshop's Lighting toggle** (`AreaLightingSight`) works the light out over the area's box, or the whole
    map for a neighborhood, through `SightView.RefreshLightOver`; every entity stays drawn.
  - Tests: `MapRendererDrawRuleTests` (`TheWorldIsDrawnInTheLight_AndTheCuesOverItAreNot`, every scene and camera;
    `AnEntityTheSightCannotSee_IsNotDrawn_NorItsMarks`), `MapLightTexelsTests` (unexplored black, remembered grey,
    seen brightness and tint), `SpriteEffectServiceTests` (the shader's flags match the vertex's).
  - Measured windowed against `pre-sight` (Release, seed 1, `--benchmark-camera-pan`, back to back, 2026-12-16):

    | | pre-sight | Phase 5 | |
    |---|---|---|---|
    | `Draw.Base.MapWindow` | 0.2749 | 0.2459 | -10.5%: unseen occupants aren't drawn |
    | `Draw.GameLoop.Shell.Draw` | 0.3476 | 0.3191 | -8.2% |
    | `EcsContext.Update` | 1.876 | 1.897 | +1.1%, noise |
    | Worst frame | 19.8 ms | 15.3 ms | |

### Phase 6: hiding what isn't seen

- Decision 10's readers, Target mode's rule in `TargetResolution`, telegraphs still shown, Admin Mode's bypass, and
  the architecture test.
- Tests: an unseen creature isn't drawn, hovered, inspected or marked, its windup telegraph is drawn; Admin Mode sees
  it.
- **Built 2026-12-16.**
  - **One sight for every reader:** `MapViewState.Sight` (an `IMapSight`; the game sets `PlayerMapSight`, which sees
    everything, fully lit, while Admin Mode is on, its `Version` changing with it so the light rebuilds). The renderer,
    the map window, the overlay, the drop hover, the inspector, floating text and Target mode all read that one object.
  - **The map window** names only seen occupants in its pointer hit, so a click, a double-click, the context menu and a
    drop onto the map all skip what the player can't see. An armed drop's hover does the same.
  - **The overlay:** the selection ring and the inspected entity's ring skip what isn't seen, and overhangs no longer
    fade around an inspected entity the player can't see. Windup telegraphs are drawn as before.
  - **The inspector:**
    - A tile shows occupants only if they are seen, its terrain and walls only once explored, and auras and a flyer's
      shadow only while the tile is seen.
    - An inspected entity that goes out of sight shows "Out of sight" (title too), stays inspected, and is shown again
      as soon as it is seen. This wasn't in the decisions: the window doesn't close or minimize when a creature walks
      into the dark.
  - **Floating text** for an event where no tile of the footprint is seen is dropped as it happens, so nothing shows
    later either.
  - **Target mode:** `TargetResolution.Select`, `PickMarked` and `MarkingPriorityAt` take an optional `ITargetSight`
    (Game, `Game.Modules.Actions`); `IMapSight` is one. `TargetingView` (the player's aim) requires one; an NPC's aim
    passes none. An unseen Blocking entity is skipped for a seen Tiny or Phasing one on the same tile, and with none
    seen Target resolves as Ground. A projectile still meets what the player can't see.
  - **Architecture test** (`MapReadersAskTheSightArchitectureTests`): every Presentation file that reads occupants or
    subscribes to floating text is named, either asking the sight or saying why it needn't (the drop handler reads the
    already-filtered hit, the draw-order planner is filtered by the renderer, flying shadows share the ground's sight,
    the targeting controller hands the sight to Game).
  - **Not covered** (outside Decision 10's list): the activity log still names an attacker the player can't see.
  - **Tests:**
    - `PlayerMapSightTests`: a real session; a goblin in the dark is neither seen nor marked, Admin Mode sees and marks
      it.
    - `TargetResolutionTests`: marks only what a sight sees, falling back to the next kind; an unseen target resolves
      as Ground.
    - `MapWindowTests`: an unseen occupant is neither hit nor offered.
    - `WindupTelegraphTests`: an unseen caster's windup is still telegraphed.
    - `FloatingTextControllerTests`: no text where nothing is seen; text when any footprint tile is.
    - The architecture test.
  - **Results:** Tests 5851/5851, Workshop.Tests 568/568, Analyzers.Tests 47/47. The game starts and runs.

### Phase 7: close

- After runs against the baseline, aura stress included; fix anything measurable.
- Docs: IMPLEMENTATION-NOTES "Field of view and darkness" with the measurements, and the aura sections told that
  walls stop auras; CLAUDE.md (the sight rule, auras stopped by walls, light as an aura property, the readers' rule);
  TODO.md's "Fog of War", "Visual 2D lighting" and "Torch reveal" trimmed to what is left, "Field of view and
  perception" told that the player's half and light exist, and a new "Wall-mounted items" entry (Decision 8).
- **Built 2026-12-16.**
  - **After runs** (Release, seed 1, frames 600-3600, against `pre-sight`):
    - Headless A/B, 5 runs a side: `EcsContext.Update` 1.509 to 1.528 (+1.3%; A's own spread 23% that sitting),
      nothing flagged; `SightSystem` 0.004. Saved as `ab-20261216-195248`.
    - Aura stress A/B, 5 runs a side: `EcsContext.Update` 8.085 to 8.768 (+8.5%, inside the 10% target),
      `AuraSystem` +8.5%, `SightSystem` 0.197 (stress creatures carry moving lights).
    - Windowed with the camera panning, back to back: simulation 1.814 to 1.779, `Shell.Draw` 0.298 to 0.309, map
      draw 0.233 to 0.229. All noise, so the shader's light read doesn't show. Saved as `20261216-200001` (baseline)
      and `20261216-200108`.
    - Worst frames read higher on the new build in the headless A/B (median 12.8 against 9.9 ms). A gauge run's
      slowest frame held no collection and no streaming, so nothing points at the change.
  - **Fixed:** nothing; no row past noise or the targets. The one cost worth a later look is `SightSystem` under the
    stress run's hundreds of moving lights.
  - **Docs:**
    - IMPLEMENTATION-NOTES: "Field of view and darkness" (with the measurements), and the two aura sections that said
      a move scans only the cells that changed sides.
    - CLAUDE.md: a "Sight and light" section, Target mode's rule, the readers' rule, and the light auras.
    - TODO.md: "Fog of War" and "Visual 2D lighting" trimmed to what is left; "Torch reveal" renamed "Light-weakness
      damage, Scroll Mastery power-scaling"; "Field of view and perception" told the player's half and light exist;
      "Wall-mounted items" added.
  - **Part 2 is complete,** pending your checks of Phases 4-6 in game.

## Answered questions

1. **NPCs and darkness:** NPCs ignore light; this can change later (Decision 13).
2. **Lit areas:** wall torches in the starting area. Items placed on walls may be their own feature (Decision 8:
   a fixture in front of the wall for now, wall-mounted items in TODO).
3. **Light auras' effects and walls:** changed -- light and every aura's effects follow one rule, blocked by walls
  (Decision 4).
4. **Unseen windups:** shown when the creature or any tile it will hit is seen (Decision 10).
5. **Remembered tiles:** a fixed dim grey, tuned in game (Decision 9).
