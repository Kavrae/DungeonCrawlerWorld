# Creature skeletons: building an NPC when it is first simulated

Landed 2026-09-22 as phase 3 of "Deferred-build NPCs and shared definition data" (`TODO.md`). What a
skeleton holds, when it is built and what may touch one is in `DungeonCrawlerWorld/Game/Blueprints/CLAUDE.md`.

- **Appearance moved into the race definition** (`CreatureAppearance`): glyph, sprite set, names and
  description, with the per-creature variant hashed from its seed rather than drawn from its rolls.
  That is what lets a skeleton draw and name itself exactly as it will once built, and why the race
  blueprints no longer roll a name or sprite. A race's intrinsic `NonBlockingComponent` (Ghost's
  phasing) moved there too: occupancy can't wait for a build.
- **The build hook is `TierChanging`, a new event ahead of `TierChanged`.** Found by the Debug guard on
  its first run: `LocalTierRoster` handles `TierChanged` and reads the movement pool, so building
  inside a `TierChanged` handler was already too late for whoever subscribed earlier.
- **Spawn moves are recorded a frame later.** `CreatureSkeletons` is registered first in the frame and
  replays each build's spawn move then; recording during the tier drain throws, because that runs
  after the consumers have read this frame's moves. Each pending move carries its `EntityKey`, so one
  whose creature was destroyed in between is skipped instead of searched for on every destruction.
- **Aura exposures:** `AuraSystem`'s occupant scan now skips unsimulated occupants, which
  is what decision 9 of the world-scaling work already said; a promoted creature is granted when its
  build records its spawn.
- **Evictions before promotions** (`PromotionsHeld` / `IsEvictingBuiltCreatures`): without it, a shift
  built the new centre before the old one was destroyed, peaking at four built neighborhoods instead of
  three and needing a bigger startup reserve to avoid resizing the largest pools mid-drain (one 30-60
  ms frame on each of the first three shifts). Holding for the *whole* eviction cost 11 s before the
  new centre came alive, so an eviction destroys its built creatures first, ahead of its other work,
  and only that part holds promotions.

Measured (Release, seed 1, 3072², against the pre-phase-1 baseline): pools 1,498 -> 398 MB, live heap
2.42 -> 1.19 GB, peak working set 5.34 -> 1.72 GB, allocation building the world 9.7 -> 1.9 GB. Six
teleport-driven window shifts: worst frame after the teleport 14-15 ms (baseline 14-25), p99 9.5-10 ms
(baseline 9.5-12.7), promotions complete ~5.4 s after a shift (2.4 s without the eviction hold).
Steady-state `EcsContext.Update` +2.6%, nothing flagged, different worlds either side.
