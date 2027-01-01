# A session owns its floor; starting a new game

Landed 2027-01-01. The exe used to make the streamer, a second map builder and the records by hand, so any other way to build a session
would have silently lost streaming.

- **A floor is one input to the build**: `GameBootstrapper.Build(floor: new SessionFloor(records))`. `GameBuildPass` makes the one
  `TestMapBuilder` and `NeighborhoodStreamer` over those records, registers the streamer first in the frame, and its gauges.
  `GameSessionInternals.Floor` (`BuiltFloor`) holds all three, so population and the streamer count a neighborhood's visits in one place.
- **No floor, no streamer**: the Workshop's sessions and most tests. Modules' trial and staging builds can't be given one. `AdminTools` and
  `NewGameStart` refuse a session without one.
- **The caller makes the records**, fresh for a new game or a next floor, restored for a load. They carry their seed and floor number;
  the build refuses records of another seed.
- **Budget and start delay are build inputs, not settings**: a player's setting would change what a seed gives. Only tests change them.

**`NewGameStart.Run` is the one start of a new game**, for the exe and the tests that play one. Its order is part of what a seed gives:

1. Reserve the player (entity 0: player-only pools stay small) and the two trade offers.
2. Set the tier reference, and the window's centre on a map that streams, so creatures are born in their tier (`CentreWindowOn`).
3. Populate, create the player, enter the dungeon and the floor.
4. Reserve the settled population's room (`ReserveWindowCapacity`), on a map that streams.
5. Compact the heap, then build the aura field: the other way round, peak memory is about 210 MB higher. Only the exe compacts; the forced
   collection would slow every test.

What must hear the player spawn (`PlayerActivityLog`) is made before it, and `BeginSession` comes after: both are the host's, with the
files, the save and the reports. A load needs `CentreWindowOn` and `ReserveWindowCapacity` without the rest.

**Tests that run whole frames must not also update the streamer**: it runs in the frame, as in the game. Run outside it, it hid a bug
`SkeletonAccessGuard` stops a Debug game for: `PathFixtureChanges.IsFixture` asked for a loading skeleton's `MovementComponent`.
It asks whether the entity is a skeleton first.

Checked against the build from before: the same fingerprints on the window (streaming across five neighborhoods), a fixed map and the
benchmark walk; startup and peak memory unchanged.
