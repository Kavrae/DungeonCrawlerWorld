---
name: phase-performance-testing
description: Run a live benchmark of DungeonCrawlerWorld's ECS systems using the built-in Diagnostics engine, measured over a fixed range of simulation frames on a fixed seed -- windowed, headless, or as a headless A/B of a saved baseline build against the current one -- save the per-system ms/frame results to a timestamped file, and diff them to surface regressions. Use this whenever the user asks to benchmark, profile, or performance-test the game (or specific systems), asks "how fast is X now", wants per-system or per-phase timing, mentions Log/diagnostics / the diagnostics engine / PerformanceProfile console output, or wants to check whether a recent change regressed frame cost -- even if they just say "run a benchmark" without naming the engine explicitly. Do not use this for the separate MSTest performance suite (`dotnet test --filter "TestCategory=Performance"`, e.g. AbilityScorePerformanceTests) -- that's a narrow unit-level check asserting how two code paths scale with entity count; this skill is for the live, whole-game, per-ECS-system profile.
---

# Phase performance testing

The game's `--benchmark-frames=START-END` flag (see `Program.cs`, `Engine/Diagnostics/BenchmarkFrameRange.cs`) makes `FrameRangeBenchmark` total every instrumented cost -- each system in `SystemManager`, each `EventBus` event, each window's Update/Draw -- across simulation frames `[START, END)`, then write one `Log/diagnostics/benchmark-<timestamp>-<pid>.json` the moment frame END-1 ends. This is the only way to see real per-system cost at the game's actual scale (`FloorBuilder.PopulateFloor` populates the same TestMapBuilder map `GameLoop.InitialEntityCapacity` is sized for) -- the checked-in `AbilityScorePerformanceTests` only measures two isolated code paths, not the whole system graph under load.

## Why frames and a seed, not wall-clock samples

Frame cost depends on what the world is doing -- map layout, which NPCs meet, how fights go. Two things used to make runs incomparable:

- **No seed.** Without `--seed=N`, `RandomSeed.Parse` picks a random one, so every run was a different world. Every benchmark before 2026-09-10 had this problem.
- **Wall-clock sampling.** The old workflow polled `latest.json` (a rolling one-second window) every 5 real seconds. Startup time varies run to run, so those samples landed on different simulation frames. Two same-seed runs of the same code still differed by up to 57% per system (2026-09-11).

A fixed seed makes the simulation repeat frame for frame; a fixed frame range makes the measurement cover exactly those frames. What's left is machine noise (GC, CPU clocks, other processes). **Update** costs are the comparable part. **Draw** costs per frame also depend on frame pacing -- a game that falls behind real time runs several Updates per Draw -- so the report records wall-clock time for the range and the script warns when the run fell behind.

**Compare within one session, not across days.** Same code, same seed, same frames measured 4.05 ms/frame for `EcsContext.Update` on the evening of 2026-09-10 and 2.3-2.5 the next morning -- the machine itself (power plan, thermals, background load) moved everything ~40%, all systems together. Back-to-back runs agree within ~4% on the total and ~10% on individual mid-sized systems. So the saved "previous" run is only a valid baseline if it was recorded in the same sitting; to measure a change, record a fresh baseline immediately before it. A whole-table shift where every row moves by the same percentage is the machine, not the code. (`--diagnostics=frame` itself costs ~4%, measured the same morning.)

`latest.json` (from `--diagnostics=frame`) still works for watching live costs while playing; it just isn't the benchmark.

## Headless vs windowed

`--headless` (see `DungeonCrawlerWorld/GameShell/HeadlessBenchmark.cs`) builds the same world with the same seed and runs the simulation back to back with no window, no Presentation and no 60fps pacing, then exits.

| | Windowed | Headless |
|---|---|---|
| Time per run (population + frames 600-3600, 3072x3072) | ~80-90s | **~20s** |
| Measures Draw / Presentation | yes | no |
| Run-to-run spread, same session | ~4% total, up to ~12% | **~0.2-2.5% total, ~1-2% per system** |
| Determinism check | no | **yes** (world fingerprint) |

Headless numbers read **about half** the windowed ones for the same code (`EcsContext.Update` 1.12 vs 2.2-2.5 ms/frame, 2026-09-11) and some systems far more (ActionLock 0.046 vs 0.21). Likely causes: Draw between frames evicts simulation data from cache, and a paced game idles long enough for the CPU to downclock -- the ECS here is memory-latency-bound, so both hit it hard. Neither is proven. So: **headless for comparing simulation code, windowed for what the player actually pays.** Never compare a headless number with a windowed one; the script keeps them apart.

Headless requests the same 1 ms Windows timer resolution SDL3 sets for the windowed game (since 2026-09-16). Without it, runtime waits round up to Windows' default 15.6 ms tick -- a background gen-2 GC finishing showed up as a 17-24 ms frame the player never gets. Averages are unaffected, but a baseline build from before that date still has the old timer, so compare worst frames only against a baseline saved since.

Each headless run prints a fingerprint of the final world (entity count, pool sizes, every position, every health value). Same build + same seed must give the same fingerprint; the script warns if not, because then the runs measured different workloads.

## Step 1 — build

```bash
dotnet build DungeonCrawlerWorld.sln
```

## Step 2 — pick the mode

All modes run through one script (always with `-NoProfile`: without it the user's PowerShell profile can change the starting directory, and the script's relative paths then aren't found):

```powershell
powershell -NoProfile -File .claude/skills/phase-performance-testing/scripts/Invoke-FrameBenchmark.ps1 [mode]
```

**Before/after a change -- A/B (preferred).** Machine drift hits both sides equally, so this is the one comparison that holds up across a session:
1. Build the *before* code, then `-SaveBaseline`. Copies the built `bin` folder to `Log/phase-benchmarks/baseline-build/` (gitignored), with its commit noted. No git commands involved.
2. Make the change, rebuild, then `-Compare`. Runs baseline and current builds headless, interleaved (A B, B A, A B), 3 per side by default (~50s total), and prints per-system medians, delta %, and A's own run-to-run spread. `REGRESSION`/`IMPROVED` needs ≥10%, ≥0.02 ms/frame, **and** B's median outside A's min-max range. It also says whether A and B simulated the same world: if the change altered gameplay, the fingerprints differ and some rows differ because the game did different things. Saved as `Log/phase-benchmarks/ab-<timestamp>.json`.

**"How fast is the simulation now" -- `-Headless`.** 5 runs (~40s), medians with per-row spread, diffed against the last saved headless run of the same seed and range.

**"What does the player pay" -- no flag (windowed).** One paced run with Draw included (~70s), diffed against the last saved windowed run. That saved run is only a valid baseline if made in the same sitting (see above) -- the script says so every time.

**Extra game arguments -- `-ExtraArguments`.** A string of further game arguments, separated by spaces, passed to every run (both sides of an A/B). It is saved with the run, and only a run with the same arguments counts as the previous one. The aura stress benchmark is `-ExtraArguments "--setting=AurasModule.StressAuraCreaturePercent=100"`: every built creature then radiates three different auras of the content's, one small, one medium, one large (`AuraStressTest`, Game; 8.15 ms/frame headless Release at 100% on 2026-12-08, since the benchmark picks from `Auras.jsonl` -- runs before that date stressed 42 code-built auras and never compare). Add `--setting=AurasModule.StressAuraSizePercent=50` to halve every reach. `-ExtraArguments "--benchmark-camera-pan"` (windowed only) moves the map's camera one tile diagonally every 6 frames, back and forth, so the map's cached images rebuild as they do while the player runs (`Update.Base.MapWindow` 0.100 ms/frame against 0.016 still, Release, 2026-12-15); a build from before that date ignores it.

**Debug or Release -- `-Configuration`.** Defaults to `Debug`; `-Configuration Release` measures `bin/Release` (build it first with `dotnet build DungeonCrawlerWorld.sln -c Release`). Release reads roughly half of Debug (headless `EcsContext.Update` 0.68 vs 1.23 ms/frame, 2026-09-11) and weights costs differently -- a tight sequential loop gains far more than scattered lookups -- so use Release for any decision about what ships. Results, previous-run lookups and saved baselines (`baseline-build-debug`/`baseline-build-release`) are kept per configuration and never compared across.

**More than one baseline -- `-BaselineName`.** `-SaveBaseline -BaselineName pre-aura` saves to `baseline-build-<configuration>-pre-aura`, and `-Compare -BaselineName pre-aura` (also `Invoke-MemoryReport.ps1 -Compare -BaselineName pre-aura`) runs against it. For a feature measured over several phases: one baseline from before it, another from the phase before the one being isolated. The unnamed baseline is separate and untouched. A build saved before 2026-12-24 ran with tiered compilation off, which alone costs ~10% (IMPLEMENTATION-NOTES "Staged compilation"): compare against one saved since.

Shared defaults: `-Seed 1`, `-StartFrame 600` (frames before it are JIT warm-up and the opening moves; headless they cost about twice what they do paced, on code not yet optimised, and the average keeps falling until about frame 4000 as the rest is), `-EndFrame 3600` (3000 frames = 50 simulated seconds), `-MapSize 3072` (the 3x3 of neighborhoods, FloorBuilder's default map since 2026-09-15; always passed as `--map-size=`, so every report records its real size). Change them only deliberately -- a different seed, range or map size starts a new baseline. Saved runs recorded as map size 0 are the old 1000x1000 default and never match. `-MapSize 1024` measures a single neighborhood (everything Local or Neighborhood); larger sizes need a longer `-TimeoutSeconds`. A baseline build from before `--map-size` existed ignores the flag and runs its own default, so an A/B against one compares different maps. `-Repeat N` sets runs per side. Units are **ms per simulation frame**.

**The limit is 16.67 ms a frame, a steady 60 fps.** Every run prints its measured processor time against it, on average and at worst, says `OVER BUDGET` when either is past it, and saves `withinBudget`. Headless that is the simulation alone; windowed it is `EcsContext.Update`, `Shell.Update`, `Shell.Draw` and `SpriteBatch.End` together (its worst adds each part's own worst, so it is the most a frame could have cost). Both are medians over the runs, so a spike in one run of several doesn't fail it; the run list above still shows it, and one that comes back is worth a look, and the fell-behind warning says the same of the whole game, graphics card included. The game is expected to get gradually slower as it gains features, and that is accepted while it holds 60: there is no limit on drift. The per-row flags of an A/B are there to find a change's cost, not to refuse it. A periodic cleanup takes the drift back: A/B against an old saved baseline, then review what grew.

**Worst frame.** Every run also prints its slowest single `EcsContext.Update` frame (the report's `WorstMilliseconds`), which a per-frame average hides.

**What the world was doing -- `-Gauges`.** Adds `gauges` to `--diagnostics` (with `-Headless` or windowed; not `-Compare`). The game then samples every named gauge once per frame -- GC collections per generation, GC pause time, bytes allocated, heap, entity/built/skeleton counts, pool fill, the streamer's job and plan queues and units spent -- and writes `Log/diagnostics/gauges-<timestamp>-<pid>.json` (per-frame series, compact) and `.txt` (summaries) beside the benchmark report. The script prints each gauge's summary and the slowest `-WorstFrameCount` (10) frames with every gauge that moved more than it usually does that frame (beyond its own 95th percentile: a counter's value, a level's change) -- the way to tell a GC frame from a streamer frame from a promotion. Only the first run's gauges are printed: the same seed plays the same world. Sampling runs after each frame's cost is taken, so the per-system rows stay comparable with runs made without it (measured 2026-09-29: `EcsContext.Update` and wall clock unchanged, same fingerprint). Don't combine with `--diagnostics=memory` when reading allocation: `PoolMemoryReport` copies every pool at the range's first frame, and that allocation lands in that frame's `AllocatedBytes`.

The script refuses to start if a `DungeonCrawlerWorld` is already running (it may be someone's session, and two instances skew each other), matches each report to *its own* process id and to a file written after that run started (ids are reused, so the id alone once picked up a six-day-old report), and checks the report's seed and range match what it asked for. If a windowed run times out with the window open, the game is probably paused or showing a blocking notification -- simulation frames only advance while `GameLoop.Update`'s pause/menu gate is open.

**Memory -- `Invoke-MemoryReport.ps1`.** When the question is memory rather than frame cost (pool sizes, what an entity holds, allocation during world build), run the memory report instead:

```powershell
powershell -NoProfile -File .claude/skills/phase-performance-testing/scripts/Invoke-MemoryReport.ps1 [-Compare]
```

It runs one headless game with `--diagnostics=memory` (`PoolMemoryReport`, driven by `DiagnosticsEngine` over the same benchmark range) and prints `Log/diagnostics/memory-<timestamp>-<pid>.txt`: per pool its count, estimated MB, distinct values when the range opened, and the share of holders whose values changed by its close. Also: bytes allocated and collections before the range (the world build plus warm-up), live heap after a full collection at the end, and peak working set. `-Compare` runs the saved baseline build (the same one `-SaveBaseline` copies) and the current build once each and prints the per-pool MB difference; memory is deterministic for a seed, so one run per side is enough. It defaults to `-Configuration Release`. The report copies every pool at the range start, so a memory run is never a timing run -- don't read frame costs from it. A baseline build from before `PoolMemoryReport` existed writes no report.

## Step 3 — confirm the game is gone

The script closes the game in a `finally`, including on failure. Check anyway:

```bash
tasklist | grep -i DungeonCrawler   # should print nothing
```

## Reporting results

Show the user the printed comparison table (or the baseline table on a first run), call out any flagged regressions by name with their current/previous ms/frame and %, and note the saved file path. Say how the average and the worst frame stand against the 16.67 ms budget: over it is a failure, a slower row within it isn't. Say which mode it was (headless or windowed, A/B or against a saved run), and pass on any determinism or different-world warning -- those change what the numbers mean. If the script warned that a run fell behind real time, say Draw numbers aren't comparable for it. If nothing regressed, say so plainly rather than just dumping the table -- "no regressions above threshold" is itself the useful answer most of the time. With `-Gauges`, say what the slowest frames had in common (a GC, streamer work, nothing unusual) rather than listing them all.
