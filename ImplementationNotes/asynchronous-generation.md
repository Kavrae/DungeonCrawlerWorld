# Asynchronous neighborhood generation

Landed 2026-09-26 in three phases. A window shift in the Debug build dropped the game below 60 fps
for ~6 s (90 ms frames), most of it the streamer; a probe showed ~55% of its work was decidable
without touching the world.

- **Plan on a worker, apply on the main thread.** `TestMapBuilder.Plan` decides a neighborhood as
  a `NeighborhoodPlan` -- its layout written into detached stores (`Map.CreateLayout` ->
  `NeighborhoodLayout`, which reads only the map's fixed depth and bounds), each row's aura cells
  (`TerrainAuraSources.ByRow`), and the ordered spawn list -- from the record alone. The streamer then
  loads the stores whole (`Map.LoadNeighborhood(layout)`; an already loaded neighborhood copies the
  terrain in and keeps its occupants, for startup), announces each row with `TerrainLoadedEvent`
  carrying its aura cells (both aura grids splat from the list, nobody scans), and spawns the list
  under the same unit budget. `TerrainRegistry`'s sprite-variant cache is filled at builder
  construction so the worker only reads it.
- **Fixed start.** A load is planned from the moment it is queued and may start `StartDelayFrames` (30)
  streamer updates later; if the worker isn't done then, the main thread waits. So streaming depends on
  frames only: a seeded run is identical every time, and Debug and Release now simulate the same world.
  Readiness counts the streamer's own updates, not `EngineTime.FrameCount`, which is the same in the game
  and lets tests pump the streamer directly.
- **Workers start at the next streamer update**, not in the shift handler: starting them mid-frame put
  them alongside the teleport frame's ~10 ms Local walk and cost it ~7 ms (Release).
- **Cancellation.** A load dropped before it starts cancels its worker; the plan uses the record's
  `PendingPopulationSeed` and counts it (`NextPopulationSeed`) only when the load starts, so turning back
  leaves the neighborhood's next population unchanged, as before async.

Decisions (don't re-litigate):
1. The budget stays in deterministic units, not wall-clock time (a time budget makes shifts
   non-reproducible).
2. The delay is 30 updates, ~500 ms at 60 fps (~483 ms of it for the worker, which starts an update
   late). Slowest plans measured: 317-325 ms windowed Debug, up to 390 ms headless Debug, 110-131 ms
   Release; 20 updates (317 ms) would stall windowed Debug. A longer delay only makes the frozen ring
   appear later, so err long. It counts frames, and a headless run goes faster than real time, so a
   headless Debug run can occasionally wait (once in three runs, 14 ms); the paced game doesn't.
3. Unloading still scans rows for aura terrain on the main thread (only evictions pay it).
4. The aura splats stay on the main thread. Precomputing each neighborhood's aura-grid contribution on
   the worker and merging it was considered (~2.2 ms/frame in Debug after a shift) and rejected.
5. Both per-frame caps are halved, `NeighborhoodStreamer.DefaultBudgetPerFrame` and
   `ProcessingTierSystem.DefaultTransitionsPerFrame` 512 -> 256: what remained after async was main-thread
   work only (spawns, builds, splats), so the lever left was spreading it thinner. The same work over
   twice the frames: the simulation settles ~568 frames after a shift instead of ~284, loads finish at
   ~980 instead of ~520. Hiding the longer settle is the countdown TODO, which waits on a teleport visual
   effect.

Windowed Debug, after a teleport, simulation ms/frame average / worst per 2 s, caps 512 -> 256:

| Seconds after | 512 | 256 |
|---|---|---|
| 0-2 (includes the teleport frame) | 14.9 / 40.0 | 11.3 / 38.2 |
| 2-4 | 11.2 / 30.9 | 9.3 / 13.4 |
| 4-6 | 6.4 / 13.3 | 9.6 / 15.0 |
| 6-8 | 9.0 / 23.2 | 9.0 / 20.8 |
| 8-10 | 5.5 / 11.5 | 6.3 / 15.5 |
| 10-12 | 4.9 / 7.9 | 8.2 / 21.6 |
| 12-14 | 5.0 / 8.4 | 6.8 / 11.4 |

Frame cost across a whole range is unchanged (headless A/B, Release, nothing flagged).

Measured (headless, seed 1, 3072², teleports east and back, A/B against the pre-async build): streamer
-58% Release / -62% Debug, `TerrainLoadedEvent` -41% / -51%, other systems flat, worst frame unchanged
(the teleport frame). Windowed Debug: worst frame 90 -> 40 ms, and the run keeps real time. Streaming
settles 31 frames later (the delay); the tier drain is unchanged. The world differs from before (loads
start later), identically every run.
