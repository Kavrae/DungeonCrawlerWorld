# Skeleton data and applied blueprints

Landed 2026-09-26, one phase, following the composition work above.

- **One skeleton list, in the factory** (`EntityFactory.SkeletonComponentTypes`), read by the access
  guard and startup's pool reservation. A type is on it only if its value is declared on the definition
  or set by the spawn, and something needs it on unbuilt entities. `BuildSkeleton` writes those from
  definitions -- now including an unplaced transform on the blueprint's layer and size -- and no build
  step writes one: the seven blueprints that merged a `TransformComponent` stopped, `EnsureBuilt` no
  longer puts the skeleton's transform back, and `BlueprintSkeletonTests` fails if a build step ever
  changes a skeleton component (with a negative control, and an unusual footprint so even a same-sized
  transform merge shows). `BuildBody` became `BuildComplete`.
- **Race and class stayed off the skeleton.** Considered and dropped: no reader needs them on an
  unbuilt entity (drawing and naming go through the spawn record; everything else only sees built
  entities), and they would have cost ~4-5 MB of race slots.
- **Applied list.** `AppliedBlueprintComponent` (Multi pool: part id + application order) records every
  part `Apply` builds; `Apply` skips what the entity spawned with or already had applied, so a part is
  never built twice -- merge policies that aren't idempotent (averaging, concatenation) would otherwise
  merge a part into itself. Different parts still merge as before. Applied parts' actions, class names
  and name suffixes are read through the list, so `Apply` no longer grants per-entity actions and
  `EntityActions`/`CreatureNaming` (now `EntityNaming`) no longer read class slots or memberships. Action order is now own
  grant -> applied parts (latest first) -> spawn blueprint: an applied part is later than everything
  the entity spawned with, so it wins, which reverses the earlier "runtime classes after the blueprint".
- **Crawler numbers wait for simulation.** `SpawnRecordComponent` became (blueprint id, `SpawnFlags`,
  seed), still 8 B with the flags byte in former padding; `BuildComplete` assigns the number on first
  build. The allocator got its own sequence (session seed, salted): assigning at promotion from the
  session's shared sequence would have made later neighborhoods depend on when the player walked where.
  Admin inspection of an unbuilt crawler (the staging rebuild) shows no number.
- **`Game.Creatures` became `Game.Spawning`** afterwards: everything in it (the factory, spawn requests
  and records, `SpawnMoves`, the applied list, admin commands) serves every entity, not only creatures.
  `CreatureNaming` became `EntityNaming` and `CreatureDefaults` became `SpawnRecordRebuilder`;
  `CreatureSkeletons` and `SkeletonAccessGuard` kept their names, since only creatures are deferred.
  Older notes use the old names. The fingerprint hashes each pool's full type name, so
  the move alone changed it (to `75A930BD5397AB52`) with the world unchanged.
- **Fingerprints.** Adding the applied pool alone changed the headless fingerprint, because it hashes
  every pool's type and count; with the pool left unregistered the world reproduced `C7216D808D8BF25F`
  exactly, so the step changed nothing else. With the pool: `C2C11D769611C48C`. After the crawler
  change (its own allocator sequence): `67F682054CEECEA2`.

Measured (Release, seed 1, 3072², frames 600-3600) against a baseline saved immediately before: frame A/B
`EcsContext.Update` 1.448 -> 1.439 ms/frame (-0.6%), nothing flagged; memory: `CrawlerComponent` holders
13,063 -> 1,451, pools 174.3 -> 171.9 MB, allocation before the range 1,478.8 -> 1,475.3 MB, collections
30/18/6 -> 28/17/5.
