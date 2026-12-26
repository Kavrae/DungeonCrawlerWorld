# Blueprint composition: one definition kind, includes, one-id spawn records

Landed 2026-09-25, replacing the "Blueprints, SpawnRecipe and EntityFactory are too rigid to build on"
`TODO.md` entry. The four-slot `SpawnRecipe`, the race/class/object tables and `CompositeBlueprint` are
gone; what replaced them is in `DungeonCrawlerWorld/Game/Blueprints/CLAUDE.md`. Six phases, each tested in game.

- **One kind of definition.** A race is a `BlueprintDefinition` with a race facet, a class one with a
  class facet; everything else -- a whole entity, a shop's stock, a trait -- is a plain definition.
  Composition is `Includes`, to any depth: `GoblinEngineer` = Goblin + Engineer + its own step,
  `GoblinForeman` = GoblinEngineer + Boss. That also absorbed `CompositeBlueprint` (a shop is its shell
  plus its stock by include) and ended "first race wins / append every class" as conventions spread over
  readers: `ResolvedBlueprint` computes them once.
- **Interned records, not inline slots.** `SpawnRecordComponent` is (blueprint id, seed) = 8 B, down from
  12, and has no part limit. The alternatives priced in the TODO entry (inline slots plus overflow,
  composite ids in slots) were dropped once composites existed: one id already stands for any list.
  Runtime combinations are interned by `BlueprintRegistry.Compose` under a SHA-256-derived v8 Guid of
  the ordered include Guids, so the same combination is the same blueprint in every session and a save
  can record its includes.
- **Decisions confirmed by the user before it started:** "required components" (Transform, DisplayText,
  Glyph, Sprite, ProcessingTier) means *resolvable*, not stored -- appearance lives on the definition and
  is checked at spawn (`IsSpawnable`), and the per-entity display components mean per-instance overrides
  only; applying a blueprint at runtime never rewrites the spawn record (a built entity saves its deltas
  on top of it anyway); deferral stays "includes a race" (a skeleton shop would have no `ShopComponent`
  while visible in the frozen Borough).
- **Appearance rules.** Each field an `AppearanceFacet` sets replaces what came before, except that a
  second race is ignored, so a hybrid looks, is named and spawns on the layer of its first
  race (its size too, until "Changing size" averaged the two, 2026-12-24) -- chosen over blending glyph colours, which the plan had proposed, for one predictable rule. An
  explicit `Name` replaces the composed one outright (the player, the shops); otherwise the seeded
  display name is followed by each class and `NameSuffix`. The player's and the shops' sprite variants
  moved from `Rolls` to the seed hash, which shifted later rolls: seed 1's headless fingerprint went
  `DA8D46E71253AA29` -> `C7216D808D8BF25F` (phase 2) and stayed there through phase 5.
- **Actions from any definition.** `ResolvedBlueprint.Actions` merges every part's grants, later
  replacing earlier by action id, so a composite can override its race's attack. `EntityActions` reads
  the entity's own grants, then its blueprint's (through the spawn record, no race slots), then classes
  gained at runtime that its blueprint didn't build -- a class slot also holds spawned classes, and a
  composite's override of a class action must not come back un-overridden through the slot.
- **The call side.** `SpawnRequest` (blueprint + x/y; layer, size and seed default from the blueprint and
  the factory's own runtime sequence; `Crawler`; a reserved id). The crawler allocator and a runtime seed
  reach the factory through `GameBootstrapper.Build`; a Crawler request without an allocator is refused,
  not silently left uncrawlered. Population still passes its own seed, then its crawler roll, in the same
  draw order as before, so worlds were unchanged by this.
- **Runtime.** A `FrameEventBuffer` throws on a write after its read, so a spawn from a system mid-frame
  used to be impossible. `SpawnMoves` (first in the frame, over `FrameEventBuffer.TryRecord`) records a
  spawn move now if the frame's moves are unread, else first thing next frame; it replaced
  `CreatureSkeletons`' own replay. `EntityFactory.Apply` layers a blueprint onto a live entity -- see
  `DungeonCrawlerWorld/Game/Blueprints/CLAUDE.md` for what it skips and what takes effect. `GameModuleContext.EntityFactory` is set after
  every `Configure`. Adding to a stripe set mid-iteration is safe (a system iterates a span over the
  bucket's current array), so no deferral was needed there.
- **Admin tools, kept.** Admin Mode's map context menu has "Spawn here >" and "Apply >"
  (`Game.Admin.BlueprintAdminCommands`, one of `AdminTools`' command sets). `ContextMenu` gained submenus for them (`ContextMenuOption.Opening`),
  swapped in on the menu's next update rather than inside the click, which would recycle the row being
  clicked. The user asked to keep these as a standing test tool.
- **`IBlueprint` is gone.** Every blueprint is a static class holding `Id`, `Name` and its `Definition`;
  a build step is its own `private static void Build(BlueprintContext)`, referenced as `Build = Build`
  (`BlueprintDefinition.Build` is an `Action<BlueprintContext>`), and a pure composition leaves it null.
  Before this, a blueprint with a step was a sealed class implementing `IBlueprint` and one without was a
  static class, so a file's shape depended on whether it had a step. A static method also makes "a
  blueprint holds no state" a compiler guarantee rather than a convention.
- **Moved while here:** the definition types from `Game/Creatures` to `Game/Blueprints`; `SpriteManifest`
  from `Game/Blueprints` to `Game/Sprites` (a sprite catalog shared by Game and Presentation, not a
  blueprint); `EntityPartsModule` became `BlueprintsModule` (same module Guid).

Measured (Release, seed 1, 3072², frames 600-3600). Memory against the one-entity-factory figures above:
pools 178.0 -> 174.3 MB (the spawn-record pool 15.6 -> 11.9 MB), peak working set 1,391 -> 1,372 MB,
allocation before the range 1,477 -> 1,479 MB; `DisplayTextComponent`/`GlyphComponent`/`SpriteComponent`
hold nothing in a populated world. Frame A/B, headless, 3 runs per side against the saved 2026-09-22
baseline (which predates the skeleton and one-factory work too, and simulates a different world):
`EcsContext.Update` 1.84 -> 1.68 ms/frame (-9%), no system flagged as a regression. The action-lookup
systems (`TestCombatBehaviorSystem` -16%, `ActionActivationSystem` -16%) got cheaper, not dearer.
