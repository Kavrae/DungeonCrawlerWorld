# Data storage: the world

(TODO.md "Data storage". Written 2026-12-31. This is the order of work and what is missing today; each stage needs a plan of its own.
Where windows open is built: IMPLEMENTATION-NOTES "Window placement".)

A save holds the seed, the definitions the game made and its drafts. Nothing in it says what happened.

## Already built

- The folder, the writer's thread, finished saves, crash recovery, checksums ("Saves are finished copies").
- `GameEntitySnapshots`: saves and restores any built entity's components, timers, links and item overrides. Only tests call it.
- Half of the first step of the TODO entry's fail hierarchy. A disabled record's replacement is followed by the catalogs. The `Redirects`
  table, for records removed outright, is read but nothing applies it yet: loading a save is what will.
- Module content versions in `save.json`, which a migration would branch on.

## Missing

| State | Where it is now | What is needed |
|---|---|---|
| Neighborhood records, the streamer | made by the exe (`WorldSessionBootstrapper`) | made by the session's build, which takes saved records |
| Creatures never built (skeletons) | `SpawnRecordComponent`; snapshots refuse them | the spawn record with blueprint Guids, not session ids |
| Random streams | `RandomStreams`, and sequences owned by `EntityFactory`, `LootboxOpener` and others | `SeededRandom`'s position readable and settable: it only has `Reseed` |
| Item "recently acquired" order | a static counter, starting at 1 in each process | moved past the highest loaded; otherwise new items sort as older than loaded ones |
| Explored tiles | `PlayerSight`, for the session only | its bits saved per neighborhood |
| Terrain and walls changed in play | the map | the changes since generation, per neighborhood |
| The clock, floor progress, unique entities, crawler numbers | the build's context | each saved by the module that owns it |

## Order of work

1. **The session owns its streamer and records** (`PLAN-session-owned-streaming.md`; TODO.md "NeighborhoodStreamer and
   neighborhood records built with the session").
   Nothing can be loaded without it, and "Game flow" and the next floor need it too.
2. **State that isn't components.** A module registers what it saves and its version, so a mod's state is saved without the save system
   knowing of it. Covers the clock, the random positions, counters, floor progress and explored tiles.
3. **The loaded neighborhoods.** Built entities by snapshot, skeletons by spawn record, terrain changes, into `Current`; and a build
   that starts from them instead of generating. Done when a game saved and loaded matches the one that was saved.
4. **A start goes on from the newest save**, which makes "a character is exactly one game" true. Auto-saves during play, with their
   interval and frame cost measured against 16.67 ms. What is missing from a save is told to the player.
5. **Neighborhoods left behind** (TODO.md "Save and load Beyond neighborhoods"): written as they unload, read back on return.

## To decide in those plans, not now

- Whether a loaded game must play on exactly as the saved one would have, or only hold the same state. Exact needs entity keys and the
  frame number kept, because decisions are derived from both; a snapshot issues new keys today.
- How a capture is spread out so that no frame passes the limit: everything in one frame, or the game held for it.
- When content is gone: what counts as load-bearing for an entity, and whether a mod names a fallback for each of its records.
