# The session owns its streamer and records

(Stage 1 of `PLAN-data-storage.md`; TODO.md "NeighborhoodStreamer and neighborhood records built with the session". Written 2027-01-01,
awaiting confirmation.)

Nothing the player sees changes. Afterwards a session that has a floor always streams it, whoever built the session, so loading a save and
entering the next floor only have to say which records to use.

## Today

`WorldSessionBootstrapper.Build` (the exe) does all of this by hand, in an order that matters:

1. Makes the `NeighborhoodRecords` and the map, and builds the session.
2. Reserves the player's entity (it must be id 0) and the two trade-offer entities.
3. Reports failures, begins the save, and makes the activity log, which must be listening before the player spawns.
4. Sets the tier reference, and the window's centre on an unbounded map, before anything spawns.
5. Populates the floor, then creates the player and enters the floor.
6. Reserves room for the sliding window.
7. Makes the streamer with a second `TestMapBuilder`, and registers it and its nine gauges.
8. Compacts the heap, then builds the aura field. The other way round, peak memory is about 210 MB higher.
9. Begins the session.

Five places in the tests repeat parts of it: `NeighborhoodStreamerTests` (twice), `AuraEvictionWalkTests`,
`PlayerWalkTierDeterminismTests` and `TestAdminTools`. Each makes its own streamer, so a session that had one would stream everything twice.

## Decisions

1. **A floor is one optional input to the build**: `GameBootstrapper.Build(..., SessionFloor? floor = null)`, passed on to
   `GameBuildPass.Run`. `SessionFloor` holds the records, and the streaming budget and start delay, which default to today's 256 and 30.
   - Left out, there is no streamer. That is right for the Workshop's sessions and for most of the 40 or so test files that build one.
   - `BuildModules` never takes one, so a mod's trial and the staging world can't stream.
   - Budget and delay are build inputs, not module settings. Only tests change them, and a player's setting would change what a seed builds.
2. **The caller makes the records**: `new NeighborhoodRecords(seed, floor)` for a new game or the next floor, restored ones for a load. They
   expose their seed and floor number, so neither is given twice, and the build refuses records whose seed isn't the session's.
3. **The session exposes one object**, `Internals.Floor`: the records, the one `TestMapBuilder` and the streamer. It is null when no floor was
   given. Population and the streamer share its builder and records. Nothing is set after the build.
4. **Starting a new game moves into Game**: `NewGameStart.Run(gameSession, compactsHeap)` does steps 2, 4, 5, 6 and 8 and returns the
   `ReservedEntityIds`. This is the part a load or the next floor would otherwise copy.
   - Setting the window, reserving room and building the aura field are methods of their own, because a load needs them without the
     spawning.
   - The exe keeps the files, the reports, the save, the activity log and `BeginSession`. The log is made just before the call, so it
     still hears the player spawn.
   - `compactsHeap` is true only for the exe. The forced collection would slow every test that starts a game.
5. **`AdminTools(gameSession)`** takes the streamer from the session, and throws for a session with no floor. The Admin menu's tests
   give theirs one.
6. **Not in this stage**: a saved form of the records, the streamer's unfinished jobs and its cache of up to three neighborhoods. Nothing
   could use or test them yet. Stage 3 needs the records listed and restored, and must decide whether a save finishes the jobs first.
   How the next floor replaces the map is "EndOfLevelStairs".

## Phase 1: the build makes the streamer

- Save a baseline build before the first edit, for the comparison below.
- Add `SessionFloor` and `Internals.Floor`. `GameBuildPass.Run` makes the streamer, registers it at
  `GameFrameStartOrder.NeighborhoodStreaming` and registers its gauges, moved from the exe.
- `BudgetPerFrame` and `StartDelayFrames` become constructor parameters.
- The exe passes a floor and drops its own streamer and builder. `AdminTools` changes as above.
- The five test sites use the session's streamer. Where a test runs whole frames, its own `Streamer.Update` call goes, or streaming
  would run twice a frame.
- Tests:
  - With a floor, the pinned order starts with `NeighborhoodStreamer`, then `SpawnMoves`. This replaces the stand-in test. Without one, the
    order is as it is now.
  - With no floor, there is no streamer and none of its gauges.
  - Records with another seed are refused.
  - Population and the streamer use the same records: a neighborhood regenerated after population is on its second visit.

**In-game check:** walk far enough in one direction for new neighborhoods to load, then back. Drop an item before leaving and find it on
return. In Admin Mode, regenerate a neighborhood.

## Phase 2: starting a new game moves into Game

- Add `NewGameStart`. `WorldSessionBootstrapper` becomes: read, build, report, log, start, begin.
- `AuraEvictionWalkTests` and `PlayerWalkTierDeterminismTests` start through it. Their maps are bounded, so they set the window's centre
  themselves first. `NeighborhoodStreamerTests` and the tests of `FloorBuilder` itself keep calling its methods, since they test the parts.
- Tests:
  - The player is entity 0, and the trade offers are 1 and 2.
  - Every creature has its tier from birth.
  - The player's spawn is published after a listener subscribed before the call.
  - The floor is entered once.
  - A session with no floor is refused.
- Documents: an implementation note for who owns what and the order; the `FloorBuilder` lines in `Game/World/CLAUDE.md`, and
  `GameShell/CLAUDE.md` if it names the steps. Remove the TODO entry and the three "Requires" lines that name it, mark stage 1 done in
  `PLAN-data-storage.md`, and delete this plan.

**In-game check:** start a new game and one with `--save=`. The player stands in the starting area, the first achievements arrive, the activity
log has the spawn line, and a trade with a shop works.

## Proof that nothing changed

After each phase:

- **The same seed gives the same world.** A headless run prints a fingerprint of every entity's position and health. It must match the
  baseline's exactly for the normal map, a fixed-size map, and `--benchmark-player-walk`. That last run only counts if its gauges show
  neighborhoods loading; if the tour is too short, the comparison needs a longer range.
- **Frame cost and startup** are compared with the baseline through the `phase-performance-testing` skill, peak memory included. No
  difference is expected, since the same work runs in the same order.
- Every test suite, `TestCategory=Determinism` included.

## Risks

- **Order.** Moving a step past another can change entity ids or random draws without an error. The fingerprint catches it. Phase 1 moves only
  where the streamer is made, and making it draws nothing and creates nothing.
- **Startup failures.** The map builder looks up its terrain and creatures as it is made, now inside the build. A missing one stops
  the start as it does today, and the error still names it, but the exe no longer gets to print which mods were dropped first. Master
  always has them, so this is accepted.
