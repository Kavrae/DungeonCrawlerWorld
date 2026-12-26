# Field of view and darkness (2026-12-16)

Part 2 of the isometric overhaul: the player sees only what is in view and lit,
remembers what they have seen, and walls stop light and every aura. The dungeon is dark by default.

- **One sight rule.** `Engine.Tiles.LineOfSight` (a digital line crossing no wall and no diagonal step between
  corner-touching walls) answers a pair (`IsVisible`, `IsVisibleFromFootprint`) and an area
  (`ComputeVisibleFromFootprint` into a `TileVisibility`, a bit per tile of a rectangle), and the two always agree.
  - **Footprints of any size:** only the edge columns and rows facing each quadrant are swept: 8 sweeps for 1x1, 40
    for 3x3, growing with the edges, not the area.
  - **Walls are read as bits:** `Map.BlocksSight` reads a bit per cell (`MapNeighborhood.SightBlockingBits`, built
    with the layout on the worker that planned it -- `NeighborhoodLayout.BuildSightBlockingBits`, else when first asked --
    and kept by `SetStructure`): building them on the main thread was a 3-million-cell pass in the frame a neighborhood
    loaded.
- **The player's sight** (`Game.Modules.Sight`: `SightModule`, `PlayerSight` on the context, `SightSystem`, `SightView`):
  - **When it is recomputed:** only when the player's position, footprint, `World.SightVersion` or the light over the
    view changes. A frame where nothing did costs well under a microsecond.
  - **Range:** radius 32 tiles, swept only as far as anything is lit (`LightField.LitReachFrom`).
  - **What counts:** a tile is seen when it is in view and lit to `SeenLightLevel` (0.1, `LightField.DefaultSeenLightLevel`;
    an instance value on the field, read through `SightView`/`IMapSight.SeenLightLevel`, never a static, so it can become
    a setting). Explored means seen once, kept per neighborhood for the session. Flying shares Ground's sight;
    Underground is its own.
  - **A wall shows the light on the player's side** (`PlayerSight.LightTileOf`): its level and colour are the brightest
    open tile beside it in view, never its own, which sources on both sides reach. A torch behind a wall once lit its
    face, and the floor in front filtered toward that brighter texel.
- **Walls stop every aura**, its effects, glow and light alike: a source reaches the tiles of its Manhattan diamond it
  can see from its tile.
  - **Field sources** sweep on every raise and removal; the sweeps are not kept, since one at size 4 costs
    microseconds.
  - **Terrain loaded in bulk** (the first scan, a neighborhood loading) sweeps no source whose eight surrounding tiles all
    radiate the aura with at least its power and size (`AuraField.AddLoadedTerrainSource`): any line of sight out of it
    goes through one of them, which sees the rest of the line from nearer, so it holds no cell but its own. Four cardinal
    tiles are not enough: from size 11 a tile can be seen through a diagonal one alone. It helps lava in pools; lava
    scattered in single tiles, and torches, are swept as before. **Light never uses it** (`LightField`): light adds, so
    every source counts. A single tile that changes is always swept.
  - **When walls change:** a wall written or removed (`StructureChangedEvent`) clears and raises again everything one
    reach around it (`AuraField.ReachChangedAroundWall` exposes whoever an opened wall lets in). A neighborhood
    populated raises again the sources standing within their reach outside its edges, since off the map blocked sight
    until it loaded; loading only opens sight, so nothing is cleared.
  - **A removal raises its cells again** only from the sources that would beat what they now hold, asking sight pair
    by pair while those cells are fewer than the source's size (`AuraGrid.RaiseCells`), so ending a ring of lava doesn't
    sweep every lava tile around each one it takes out.
  - **Pulse sources** check each target they find (`AuraSystem.DistanceToSeenFootprint`). One sweep per pulse instead
    was measured at +117% and rejected.
  - **Moves** take a source out and put it back whole, since a tile in both diamonds may be seen from one place and
    not the other.
- **Light is an aura property** (`AuraDefinition.EmitsLight`, `"li"`): Lava, Torch Light, Lantern and Crawler's Light
  (power 4, size 4, no glow, on the `Player` blueprint) emit it, so every way to place an aura places light.
  - **`LightField`** works light out only over the player's view. Light adds and caps at full (`FullLightPower` 8),
    and its colour is the sources' glow colours weighted by what each gives; an aura's effects still use strongest
    wins. How it fades and how far past the aura it reaches: "Aura look".
  - **The light's colour is blended in Game**, the one exception to "Game reports power, never a colour blend"
    (`AuraGlowBlend` mixes auras' glows in Presentation). Light is a hot path: the field keeps a power-weighted colour sum
    per tile, changed source by source as light comes and goes, so a tile's colour is one division. Blending in
    Presentation would need every source's share of every tile handed out and summed again each rebuild. The colour
    decides nothing in play (seeing reads the level alone). `LightField.LightAt` reads level and colour in one look
    (`LightSample`), and `PlayerSight.TryGetSeenLight` answers seen, level and colour from it, so the light texture reads
    the field once per tile.
  - **Two layers:** standing light (terrain and field sources), gathered again only when the region, walls or
    a light-emitting field source near it change (`AuraField.SourceReachChanged`), never for another aura or a source
    far away; the region is the view plus 16 tiles each side, moved only when the view leaves it, so a step lays
    the standing light out no more (the moving light is kept for the view alone: over the margin it cost the aura
    stress run 82% more in `SightSystem`); and moving light (pulse carriers), changed source by source. Before moving light was
    incremental, the aura stress run spent 1.86 ms a frame in `SightSystem`.
  - **Ambient light:** `SightModule.AmbientLight` (default 0) is added everywhere.
  - **Wall torches:** ten `WallTorch` fixtures (non-blocking, Torch Light 8/5) light the starting area from the floor
    in front of its walls.
- **Drawing the dark** (Presentation and the sprite effect):
  - **The light texture:** `MapLightTexels` holds one texel per tile: the light's colour times its level for a seen
    tile (35% to full brightness, tinted 30% toward the light), a 22% grey for a remembered one, and black for
    unexplored.
  - **The shader:** it reads the light texture through the glow's transform (sampler s3) for draws flagged
    `SpriteDrawStyle.LitByLight`. Only the map's world draws set the flag, so windows and the cues over the map
    (health bars, badges, rings) never darken.
  - **No bleeding:** the shader reads the draw's own tile first and filters only when that tile is fully seen, so light
    never bleeds through a wall.
  - **Cached images** are drawn unlit and lit as they are put on screen. A light aura draws no glow, since its light
    tints the floor instead (its edge, when it does something, is drawn as any aura's), and flying shadows scale by the light under them.
- **What the player can't see can't be read**:
  - **One sight object for what is shown:** `MapViewState.Sight` (an `IMapSight`) is asked by the renderer, the map
    window's pointer hit (selection, double-click, context menu), the overlay's rings, the inspector and floating text.
    Flying shadows and churned ground are drawn only on seen tiles.
  - **Rules are Game's:** what acts only on what is seen asks Game's `IEntitySight` (`PlayerSight.Sees`: the player by
    their sight, anyone else everything), never Presentation. Target mode's mark (`TargetResolution`, given the sight at
    construction) and which container takes a drop (`DropReceivers`, shared by `ItemDrops` and
    `IMapViewQuery.FindDropReceiverAt`, which takes the tile and reads its occupants itself) both do, so the armed drop
    hover and a drag show Game's decision and a drop never lands in a container the preview didn't show.
  - **Floating text** asks the sight when a text is released, in `Update` after the frame's `SightSystem`, never as
    its event is published mid-frame against the frame before's sight.
  - **Target mode** marks only what the player sees: `TargetingView.Select`/`MarkingPriorityAt` take the viewer's id and
    Game asks its sight; an NPC's aim is never limited. The rest of the player's aim shows only what they know too ("The
    player's aim shows only what they know"). A windup is telegraphed when the player sees the creature or
    any tile it will land on (`MapGameOverlay.IsTelegraphSeen`).
  - **The inspector:** an inspected entity out of sight shows "Out of sight" and stays inspected.
  - **Admin Mode** sees everything, fully lit, in Game: `GameLoop` carries the F12 flag to
    `AdminTools.SightAdminCommands.SeesEverything` (`PlayerSight.SeesEverything`), which makes `CanSee` and `Sees`
    true for every entity and `PlayerMapSight` draw everything lit; `IsSeen`, `IsInView` and `IsExplored` keep the
    player's own sight for the inspector's Admin readout.
  - **The rule is held by a test:** `MapReadersAskTheSightArchitectureTests` names every Presentation file that reads
    what stands on the map.
- **The Workshop** draws with `FullMapSight` (everything seen, fully lit). The Map tab's Lighting toggle
  (`AreaLightingSight`) previews an area's own light over its box through `GameSessionInternals.LightPreview` (Flying lit
  as the Ground under it), never a view: its `Refresh` points the session's one `LightField` at the tool's rectangle,
  which would fight `PlayerSight` in a session a player plays. With no player's side, a wall shows the light of the
  brightest open tile beside it (`LightPreview.BrightestLightAt`).
- **The view is swept one tile past the farthest lit tile** (`PlayerSight.SweepRadiusFor`), so the walls bounding the
  light are in view and seen in their neighbour's light.
- **NPCs ignore light**: their sight, darkvision and the rest wait for perception.
- **Measured** (Release, seed 1, frames 600-3600; ms/frame) against `baseline-build-release-pre-sight`, the code before
  the plan, 2026-12-16:

  | | pre-sight | After | |
  |---|---|---|---|
  | Headless A/B (5 interleaved runs each), `EcsContext.Update` | 1.509 | 1.528 | +1.3%, inside the 23% spread that sitting; `SightSystem` 0.004 |
  | Aura stress A/B (5 each), `EcsContext.Update` | 8.085 | 8.768 | +8.5%, inside the 10% target |
  | Aura stress, `AuraSystem` | 5.658 | 6.140 | +8.5%: the per-target sight checks |
  | Aura stress, `SightSystem` | -- | 0.197 | stress creatures carry moving lights; ordinary play carries few |
  | Windowed, camera pan, back to back: `EcsContext.Update` | 1.814 | 1.779 | noise |
  | Windowed, camera pan: `Draw.GameLoop.Shell.Draw` | 0.298 | 0.309 | noise: the shader's light read doesn't show |
  | Windowed, camera pan: `Draw.Base.MapWindow` | 0.233 | 0.229 | unseen occupants aren't drawn |

  - **A step** (sight and light, a 3x3 player, about 54 light sources in reach) costs about 0.24 ms, inside the
    0.3 ms budget.
  - **Worst frames** read higher on the new build in the headless A/B (median 12.8 against 9.9 ms). A gauge run's
    slowest frame (10.9 ms) held no collection and no streaming, so nothing points at the change.
  - **Different worlds:** the two sides simulate different worlds, since walls stopping auras changes fights.
