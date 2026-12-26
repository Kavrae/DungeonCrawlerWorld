# Creature definitions, spawn records and BlueprintContext

Landed 2026-09-18 as phase 2 of "Deferred-build NPCs and shared definition data" (`TODO.md`).

- `Game.Creatures`: `EntityDefinitions` (race and class tables, `ushort` ids from 1, 0 = empty slot,
  keyed by Guid, a re-registered Guid replaces in place) filled by `EntityPartsModule`;
  `SpawnRecipe` (two race and two class slots); `SpawnRecordComponent` (recipe + `uint` seed,
  12 B, Direct pool).
- `EntityFactory.Build(recipe, seed)` reseeds one `SeededRandom` (xoshiro256**, reseedable without
  allocating; `System.Random(seed)` allocates its state per construction) and runs race parts, then
  class parts, then writes the spawn record. The main population spawns through it with a seed drawn
  from the neighborhood's population sequence. Every other entity went through this too once the
  one entity factory landed -- see "One entity factory: every entity is parts plus a seed".
- `IBlueprint.Build(BlueprintContext)`: component manager, entity id, `Rolls`, `EntityKeys`. Blueprints
  take nothing a build depends on through their constructors, so definitions hold one shared,
  stateless instance each. Replaced blueprints that captured a `MathUtility`/`EntityKeys` at
  construction, which made "roll only from the creature's sequence" a convention instead of a type
  guarantee.
- `CreatureDefaults` rebuilds a spawn record in a staging world: every module configured and built a
  second time before the real configuration (the dry-run pattern), with its own random sequence and
  key table, systems never run. `CreatureDefaultsTests` proves populated creatures rebuild exactly,
  apart from what population writes after the build (position, action-lock stagger, tier, crawler
  number), with a negative control so the comparison can fail.

Decisions: composition archetypes were rejected (dozens of races and classes, 1-2 each, and ability
scores 1-300 explode any shared race+class key); data is classified by what it varies with -- see the
`TODO.md` entry. The class-slot model (`ClassSlots`/`ClassMembership`/`ClassQueries`, the class-grant
`ActionSource` kind, advancement rules) moved to phase 4 because nothing consumes it before then.

Changing how creatures roll changed the world once: seed 1's headless fingerprint went from
`454135E5C67D1588` to `E2D7F9B469DCAB34`. Pools +13 MB (the spawn-record pool); frame cost unchanged.
