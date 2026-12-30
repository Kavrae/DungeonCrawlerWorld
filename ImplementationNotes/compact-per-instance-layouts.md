# Compact per-instance layouts (phase 4)

Phase 4 of "Deferred-build NPCs and shared definition data" (`TODO.md`), landing one component group
at a time. Each step is A/B'd for pool memory and frame cost; the pool kinds themselves turned out to
cost more than the values in them.

- **Appearance is packed, not direct** (2026-09-22). `SpriteComponent`, `DisplayTextComponent` and
  `GlyphComponent` were Direct pools, sized by entity capacity (654k) while only the ~73k built
  entities hold them: 65 -> 15 MB with no change to what is stored or to naming semantics. A Direct
  pool is only right for a component most entities have, and since skeletons landed almost nothing is
  in that category.
- **Ability scores are one struct per entity** (2026-09-22). `AbilityScoreComponent` was a
  MultiComponentPool entry per `AbilityScoreType`, so an entity's seven scores cost seven chain
  entries and their per-entity bookkeeping: 36.6 MB for 3 MB of values. `AbilityScoresComponent` holds
  every score as two `[InlineArray]`s of `ushort` (bases and precomputed totals) plus a `granted`
  bitmask, in a packed pool -- 9.1 MB. The bitmask is what keeps "never granted" distinct from zero,
  which readers like `DodgeEffects` and `PotionCooldownEffects` fall back on. Reads still go through
  `AbilityScoreQueries.TryGetComponent`, now a pool lookup plus an index instead of a chain walk, and
  hand back an `AbilityScoreValue` so call sites were untouched. `SimpleHealthRegenSystem` and
  `ComplexHealthRegenSystem`, which read Constitution on every visit, came down 24% and 13%.
- **Race and class are slots of definition ids** (2026-09-22). `RaceComponent`/`ClassComponent` each
  repeated a Guid, a name and a description per entity -- 12.1 MB for four distinct races.
  `RaceSlotsComponent`/`ClassSlotsComponent` hold two `ushort` `EntityDefinitions` ids instead (a
  creature has one or two of each; a third is dropped rather than growing the component for a case
  that doesn't exist), and names come from the definition. A blueprint writes its own id, so
  `BlueprintContext` carries the session's `EntityDefinitions` -- which also means a race blueprint
  built against definitions that never registered it now throws instead of silently producing a
  raceless creature. `TestCombatBehaviorSystem` compares slot ids rather than walking a chain for a
  Guid (-5%), and `InspectionWindowContent` resolves both names through the definitions.
  The membership pool the player's runtime classes need was not here yet: nothing granted a class at
  runtime then, so two slots held everything that existed (see IMPLEMENTATION-NOTES "Runtime classes").
- **Actions come from race and class definitions** (2026-09-22). Every Goblin held three
  `ActionInstanceComponent`s naming the same three actions with the same shared overrides: 219,619
  entries, 13 distinct values, 34.3 MB. Those grants moved onto the definition as `ActionGrant`
  (`RaceDefinition.Actions`/`ClassDefinition.Actions`), so a creature holds nothing for them --
  `ActionInstanceComponent` survives only for an action granted to one entity alone (a wand, a
  learned scroll: 4 entries in a full world). `EntityActions` is the single read surface, resolving
  an entity's own grant first, then its races', then its classes', and falling back to the catalog
  definition; `ActionInstanceQueries` is gone. Cooldowns left the action entirely: nothing holds a
  deadline until an entity actually uses an action that has one, and then it is an
  `ActionCooldownComponent`. `TestCombatBehaviorSystem` -16%, the whole `EcsContext.Update` -9%.
  Two consequences worth remembering: a definition-granted action is not a component, so it does not
  appear in the admin component dump (its race does), and `EntityFactory` grants mana for a
  definition's mana-costing action the way `ActionGrantEffects` does for an explicit one.
- **Class membership is storage beside the slots** (2026-09-22). `ClassMembershipComponent`
  (class id, grant kind, acquisition order, expiry floor) sits beside `ClassSlotsComponent` for the
  player's rules that two slots cannot express, with `ClassQueries` reading slots and memberships as
  one ordered set. Since 2026-12-29 every class the player gains at runtime is a membership, even with a
  slot free: a slot can't say how or when a class was gained, and only the player ever loses one, so slots
  hold just what is held for good (spawn classes, and an NPC's two).
- **Body parts are a race's templates plus what a fight changed** (2026-09-22). `BodyPartComponent`
  held a name, type, vertical position, maximum health and vitality per part per creature -- 167,937
  components, 26.4 MB, for 3,439 distinct values. Those fields are the race's body plan, so they moved
  to `RaceDefinition.BodyParts` (`BodyPartTemplate`, which the race blueprints already authored), and
  a creature holds only `BodyPartStateComponent`: current health, a disabled bitmask and a regen
  lockout per part, in `[InlineArray]`s capped at 16 parts, created the first time anything happens to
  it. An untouched creature holds nothing and reads as every part at full health.
  `EntityBodyParts` is the one read and write surface (`Parts` walks templates and state together
  without allocating), and a part's handle is now its id -- its index in its own body plan, stable for
  its lifetime and already what `BodyPartBurningTimerComponent` names -- rather than a pool dense
  index. `BodyPartSelection` returns part ids; `ComplexHealthDamage`/`ComplexHealthHeal`/
  `BodyPartDamageEffects`/`MaximumHealthShift`/`ComplexHealthRegenSystem`/`BodyPartEffectsSystem`/
  `BodyPartBurningSystem`/`PoisonSystem` and the health UI all follow.
  Two consequences: `ComplexHealthRegenSystem` and `BodyPartEffectsSystem` are now driven by the state
  pool rather than "has a body plan", so their per-frame population is the creatures something has
  actually happened to, not every Complex creature; and `MaximumHealthShift` takes the session's
  `EntityDefinitions`, because a shift has to know the body plan to move each part with its own
  maximum.

  A first cut of this regressed the whole simulation 20%: reading a part went through TryGetReadonly,
  which copies the 132-byte state component, once per part, and the templates were indexed through
  IReadOnlyList. Reading state by its dense slot (a ref, no copy), resolved once per enumeration, and
  holding the templates as an array put it back -- worth remembering for any other flyweight read on a
  hot path.
- **A creature is named and drawn by its race** (2026-09-23). Every creature carried a
  `DisplayTextComponent`, `GlyphComponent` and often a `SpriteComponent` holding what its
  `CreatureAppearance` already said -- 65 MB of pools for a dozen distinct values. `CreatureAppearance`
  is now only read, never applied: `CreatureNaming` resolves a name and description (own component,
  else race appearance plus class names) and `MapViewQuery`'s existing skeleton fallback became the
  general path for drawing. Holding one of the three now means "called or drawn differently from its
  race" -- the player, a shop, a chest, a renamed corpse, a test fixture: 73,207 holders became 7.
  `ActionSource.FromEntity` takes the session's `EntityDefinitions` so a killer is still named, and
  it resolves through a static, allocation-free path because it runs on every hit.
- **The memory report had to learn about inline arrays.** Its fieldwise comparer used
  `EqualityComparer<TField>.Default` per field, and every built-in equality on an `[InlineArray]`
  struct throws; those fields are compared and hashed over their bytes instead, which is exact for
  them (contiguous elements, no padding) while ordinary fields stay field-by-field so struct padding
  still can't read as a change.

Phase 4 complete: pools 397.7 -> 238.7 MB, peak working set 1,717 -> 1,508 MB, allocation building the
world 1,922 -> 1,602 MB, one collection fewer at every generation, and steady-state `EcsContext.Update`
down 9-12% across runs, with `TestCombatBehaviorSystem` -15% and no regression above threshold.

The last two steps each cost a round of measurement before they were clean, in the same way: body
parts made every melee hit and burning tick build a BodyPartView per part to pick one (BurningSystem
+20% once the machine was quiet enough to see it), fixed by selecting over a disabled-bits mask; and
the first naming cut built a resolver object per damage source, fixed by a static resolve. A flyweight
read is only free if reading it allocates nothing and copies nothing.

Body parts also changed the order parts are visited in -- a race's template order rather than the
pool's chain order -- so random and tie-broken part picks land differently and the seed-1 world
diverges slightly: 0.9% fewer deaths over 50 s, every other pool within a few percent. Beyond that,
the headless fingerprint covers each pool's name and count, so a change of pool kind or shape changes
it even when the simulation is identical -- compare the per-pool counts in the two memory reports to
tell those two cases apart.
