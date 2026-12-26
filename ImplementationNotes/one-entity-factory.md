# One entity factory: every entity is parts plus a seed

The last phase of the same entry (2026-09-23). Population creatures spawned through `EntityFactory`
with a spawn record; fixtures, shops, the chest, the test dummy and the player called blueprints
directly and got none, so they could never be deferred, rebuilt or saved as "definitions + seed".
Now there is one path for all of them.

- **One id space for every kind of part.** `EntityDefinitions` (was `EntityDefinitions`) still holds
  a typed `Races`/`Classes` table and gained `Objects`, but all three draw ids from one shared
  allocator, so a recipe slot can hold any of them without saying which kind it is. Each table keeps
  its own lookup array over that shared space, holding null where another kind's definition sits, so
  reading a race by id is still an array index and an id of the wrong kind reads as "not registered
  here" with no type check. `ICreatureDefinition` became `IEntityPartDefinition`, with `NonBlocking`
  on the interface (an object part can make an entity phase or share a cell too) and a nullable
  `Blueprint` for a part that only declares shared data.
- **`ObjectDefinition`** is anything that is neither a race nor a class: a whole entity with no race
  (`GeneralShop`, `PotionShop`, `TreasureChest`, `TestDummyBlueprint`), or a modifier layered on top
  of race and class parts (`PlayerKit`, `StationaryPart`, `LongDescriptionPart`, `GoblinEngineerPart`,
  and the blueprint-less `OccupancyParts` Tiny/Phasing, which are nothing but a `NonBlockingKind`).
  An object part grants no definition-level actions: those are reached through the race and class
  slots an entity holds, and an object part is in neither.
- **`SpawnRecipe` became `SpawnRecipe`**: the same four `ushort` slots, now generic parts in build
  order rather than two races and two classes, so `SpawnRecordComponent` stays 12 bytes for every
  entity in the world. A shop is one part; the player is Human, Tank, `PlayerKit`; a tiny goblin is
  Goblin plus Tiny. `EntityDefinitions.TryGetAppearance`/`NameFor` scan the slots for the first race
  (or, for a name, the first object) instead of reading fixed positions.
- **`EntityFactory` became `EntityFactory`** and grew the spawning half: `Spawn` creates the entity
  through `ProcessingTierResolver.CreateEntityAt` (so it is born tiered), builds it or defers it to a
  skeleton, places it, records the spawn move and destroys it again if it landed off the map;
  `SpawnInto` does the same into an id the caller already reserved (the player). The build half is
  unchanged in shape and still works with only a `ComponentManager`, which is what lets
  `CreatureDefaults` rebuild a record in its staging world. `GameBootstrapper` builds the one instance
  and wires `Skeletons` onto it afterwards, since `CreatureSkeletons` is built around the same factory.
  Only a recipe with a race can be deferred -- a skeleton draws and names itself from a race's
  appearance -- so shops and the dummy are always built at spawn.
- **`TestMapBuilder` and `FloorBuilder` stopped touching blueprints.** Every fixture is a recipe
  spawned like the bulk population; the ~90 lines that hand-built entities and then removed a
  component, retyped a description or added a `NonBlockingComponent` are gone, along with
  `StaggerActionLock`, `PlaceAt`, `CreateEntityAt` and `ContextFor` (the factory owns all of them).
  A fixture's layer is now named at its call site rather than inherited from whatever its parts
  merged, because the position has to be known before the entity exists for it to be born tiered.
- **The player is a recipe too.** `PlayerKit` became `PlayerKit`, the last part of
  `FloorBuilder.PlayerRecipe`, and no longer allocates the crawler number -- `CreatePlayer` merges
  `CrawlerComponent` after the spawn, the way `TestMapBuilder` already did for a rolled NPC crawler,
  since a session's number range is a property of the run rather than of what the player is made of.
  That also leaves `PlayerKit` stateless like every other blueprint.
- **`BlueprintVariantSet` is gone** (no production caller since it was written). `CompositeBlueprint`
  stays, narrowed to composition *within* one definition's blueprint -- a shop's shell plus its stock;
  composing definitions is the recipe's job now. `GoblinEngineerPart` became `GoblinEngineerPart`,
  holding only the name and the extra cooldown reduction that the Goblin and Engineer parts don't.

The starting neighborhood's fixtures now draw their rolls from their own per-entity seed rather than
from the neighborhood's shared population sequence, so a seeded world differs slightly from before in
that neighborhood. Pools, working set and allocation are unchanged (178.0 MB, 1,391 MB, 1,477 MB) and
the frame A/B showed no regression (`EcsContext.Update` -3.9%, inside the baseline's own spread).

The spawn record is also the save format for an untouched Beyond neighborhood (part ids + seed), with
a built entity saving its per-instance deltas on top. See `TODO.md`'s "Save and load Beyond
neighborhoods".

Decisions from the entry that still govern this area: a frozen entity holds only what it needs to
exist until it is promoted or interacted with (interaction = any gameplay read or write; presentation
never builds one); a built entity is never returned to a skeleton; admin inspection shows a frozen
entity's defaults rather than building it; and data is classified by where its variation comes from --
definition-level data in the definition tables, seed-derivable instance data regenerated rather than
stored, and only genuinely mutable instance data in compact per-entity structs.
