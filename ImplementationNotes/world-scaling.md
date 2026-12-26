# World scaling: the 3x3 neighborhood window

Landed 2026-09-15 to 2026-09-16 in seven phases, each checked in-game. Replaced a fixed 4000x4000 map
that measured 29.6 GB, 47.7 s startup and 12 ms/frame.

- **Shape:** 1024x1024 neighborhoods (`Game.World.Neighborhoods`). Local = Chebyshev radius 80, on every MapLayer, around
  the player, every frame. The window centre's neighborhood = Neighborhood tier (divisor 8). The 8
  around it = Borough, loaded but frozen (`SimulatedTierCount = 2`, `SimulationScope`). Further =
  Beyond, unloaded. Terrain and walls are flyweight `TerrainCell`s in `Map`, not entities.
- **Transitions:** `NeighborhoodMembershipIndex`, `ProcessingTierTransitionQueue` (256 entities per
  frame, thaw first), `ProcessingTierQuery` for the seam. Promotion out of Borough runs
  `TimerCatchUp` over each module's `ICatchUpTimers`. Periodic first deadlines are staggered by entity
  id (`FrameDeadline.AfterStaggered`) so timers created together don't fire together.
- **Streaming:** `Map.Unbounded` + `NeighborhoodStreamer` (first system in the frame, 256 units per
  frame). `NeighborhoodRecords` keeps a record per coordinate, its seed derived from the session seed, floor and coordinate (see "Deterministic world generation"); `TestMapBuilder.GenerateNeighborhood` is
  the stand-in generator. Stable `EntityKey`s and `EntityIdentities` let references outlive an unload.
- **Startup reservation:** `WorldSessionBootstrapper` reserves (9 + 3) / 9 of the startup population
  plus 10% before the first frame (136 ms spikes without it, when dense pools still grew linearly).

Decisions (don't re-litigate):
1. Borough is the 8 neighborhoods around the middle one, and it is frozen.
2. Every tier transition is smeared across frames through one budgeted queue.
3. Promotion out of Borough, by any route including teleport, catches up every effect with an active
   timer before the entity rejoins the simulation.
4. No targeting across the simulated/frozen boundary; the player only interacts with Local. NPCs
   can reach the seam, so every tile-targeted effect skips frozen occupants: actions
   (`ActivationEffectResolver`), NPC target choice (`TestCombatBehaviorSystem`), and potions, scrolls and
   wands (`ItemActivationSystem`, added 2026-09-26 after a potion reached an unbuilt skeleton).
5. Exact timers at every simulated tier. Neighborhood speed 1/8, settled in-game.
6. Other MapLayers take the (x, y) neighborhood's tier but are never Local.
7. Population is defined per MOB population template (dense or sparse); neighborhood placement is
   randomized, with relationships between neighbors generated dynamically.
8. Chunk = neighborhood = 1024x1024 tiles; the loaded window is 3072x3072.
9. Catch-up: aura and contact-damage exposures don't accrue while frozen (only effects already
   active catch up); deaths are allowed during catch-up; pending windups are cancelled at freeze;
   regen interleaves between owed ticks, matching live play. No player-only "Local only" targeting
   rule: Local's radius exceeds every action range, so the seam holds by construction.
10. Neighborhood records are kept after their contents are deleted, so a return regenerates the
    same layout with a fresh population, until save/load replaces it.
11. Window shift hysteresis: 64 tiles past the centre's edge. One centre drives both loading and
    tiers.
12. Cache of the 3 most recently dropped neighborhoods, oldest evicted.
13. Stable 64-bit entity keys, never reused. Long-lived references (status-effect sources, killers,
    parties, logs) hold keys; runtime ids recycle immediately (no generations, no quarantine).
    Short-lived references (AI targets, windups, trade, the inspector's selection) stay runtime ids.
    Names and crawler numbers live in an interned identity table addressed by a handle.
    `ActionSource` stays 8 bytes (4-bit kind, 24-bit identity handle or terrain type, 36-bit
    key); a 16-byte source measured ~50% slower `BurningSystem`. Parties are session records of
    member keys, so a member unloaded by distance stays a member.
14. Crawler numbers never recycle or change for an entity, including across unload.
15. Stand-in generation: random terrain and creatures from each neighborhood's own record seed. The
    hallway cross, fixtures, shops and spawn exist only in neighborhood (0, 0). No border walls.
16. Debug-build pacing during streaming (~3 fps while a neighborhood regenerates) is accepted: the
    budget is a fixed, deterministic unit count tuned for Release.

Measured at the end (headless Release, seed 12345, 3072², teleporting 70 tiles into the next column
of neighborhoods at frames 700 and 1400): first shift worst frame 32-35 ms (the teleport frame itself),
second shift worst 12-15 ms with none over 16.67 ms; a shift takes 8-17 s. Steady state
`EcsContext.Update` 1.34 ms/frame. Remaining then: occasional ~17-19 ms gen-1 GC frames (next
paragraphs). A further 17-24 ms frame near a background gen-2 GC was a runtime wait rounded up to
Windows' 15.6 ms timer tick; SDL3 sets a 1 ms timer in the windowed game, and the headless benchmark
now does too.

**Gen-1 pauses during a shift** (closed 2026-11-12, same measurement, world fingerprint unchanged). A
gen-1 pause tracks how many objects survive, not how many bytes: every gen-1 during a shift promotes
about 15 MB, and pauses ran from 1 ms after a burst of large arrays to 10-21 ms after 80-200 frames
of small per-entity objects alone.
- **A cell's one occupant lives in the cell's own slot** (`MapNeighborhood.OccupantSlotByCell`: -1
  empty, an entity id, or below -1 an index into the lists a cell holding several uses). Each
  occupied cell used to hold a `List<int>` and its backing array -- about 216k lists and 258k small
  arrays per 150k skeletons spawned, all kept. Gen-1 pauses went from 5.7-6.7 ms on average (worst
  10-21) to 2.5-2.8 (never over 6.0 in ten runs), the two-shift run from 579 to 525 MB allocated and
  its mean frame from 1.70 to 1.54 ms.
- **Per-frame garbage removed, with no effect on pauses** (it died young): the status-effect damage
  label built on every Burning and Poison tick is cached, and the boxed enumerators in
  `EntityBuilder`, `ManaUse` and `ActivationEffectResolver` are index loops. Steady allocation
  107 -> 62 MB over frames 700-3600 with no shift.
- **Left as they are:** `TimerWheel` slot lists (`TimerEntry[]`, 54 of those 62 MB, kept; promotion
  falls away after frame 4100, which fits each 4096-slot wheel filling once), and about one string
  per spawned skeleton whose source was not found. Server GC and a 256 MB gen-0 budget were tried
  earlier and were worse (55-120 ms pauses).
- **The session's first streamed load** (30 updates after the first teleport) is still 10-29 ms
  headless and was left: 4.8-7.2 ms is the JIT compiling the streamed-load path's 11 methods on the
  main thread, once a session, and 0.7-9 ms is waiting for the plan worker, which happens only
  headless (30 updates pass in 35-90 ms of wall time there, 500 ms windowed).
- **Measuring a shift:** nothing scripts a teleport. A temporary probe in `HeadlessBenchmark` called
  `GameSession.Internals.Teleporter.TryTeleport` before a frame's update, logged
  `GC.GetGCMemoryInfo` per collection and counted `GCAllocationTick` samples by type, beside the
  benchmark skill's `-Gauges`. Three loads take about 750 frames and a shift with evictions about
  2100, so teleport at frames 700 and 1600 over 600-4200.
