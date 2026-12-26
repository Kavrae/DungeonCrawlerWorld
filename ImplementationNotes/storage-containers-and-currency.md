# Storage containers and Currency

- `TreasureChest` (`Game/Blueprints/Objects/`): a `Wall`/`Lava`-style stationary prop (no creature
  identity) marked `ContainerComponent` (`Game/Modules/Containers/`) -- lootable via the map's "Open"
  context menu option even while alive, unlike a corpse (`MapWindow.AddEntityGroup` now gates on
  `_deadPool` OR `_containerPool`). 100 starting health, immune to Poison/Paralysis
  (`StatusEffectImmunityComponent`, permanent) but not Burning. Starts with 1-10 random items
  (stacks of 1-5, `CoreItemsModule`'s definitions) and 0-5 Gold. Uses the existing global
  `InventoryCapacity.MaxNonPlayerStackCount` (20), not a bespoke per-container cap.
- `ContainerDestructionSystem` reacts to the same `EntityDiedEvent` `DeathSystem` does (both
  subscribe independently, no ordering dependency): clears the container's inventory stacks and
  overwrites its `DisplayTextComponent` to "Destroyed" -- a creature's corpse keeps its name/items
  intact, a destroyed container does not. See TODO.md's Destroyed items entry for the eventual
  "mark destroyed instead of delete" follow-up.
- **An opened chest is drawn open** (2026-12-23). Open means opened at least once (`LootedComponent`), whether or not
  anything was taken; it never closes again.
  - The open picture is the blueprint's, `AppearanceFacet.OpenedSpriteId` beside its `SpriteId`: a later facet that sets
    another sprite and no opened one leaves none. `MapViewQuery.TryGetVisual` chooses between them, so everything that draws
    or picks the chest agrees.
  - A standing container drawn open shows no loot bag, even with something left in it. A closed one keeps the plain bag. The grey bag
    remains for corpses, for an opened container with no open picture, and for a destroyed one that still holds currency.
  - `OpenedContainerKeeping` (the Containers module) keeps each opened container a neighborhood's unload destroys in
    `NeighborhoodRecord.KeptOpenedContainers`, as `ItemPileKeeping` does piles, contents and currency included: a chest that
    came back open but refilled would make the picture a lie. On load it is matched by tile and blueprint to the chest the
    population brought back; one the population doesn't bring back (spawned from Admin Mode) isn't made again, and a
    destroyed one isn't kept. An unopened chest comes back fresh, as before.
- `CorpseLootedComponent`/`CorpseInventoryWindow` renamed to `LootedComponent`/
  `SecondaryInventoryWindow` -- both now apply to containers (and, later, shops), not just corpses.
  `SecondaryInventoryWindowController` (unrenamed, already generically named) is unaffected.
- `Game/Modules/Currency/`: `CurrencyComponent` (`Gold`/`Credits` ints, packed pool, overwrite merge).
  Player grants 1-10 starting Gold only (`StartingCurrencyGrant.GrantRandomStartingGold`);
  Goblin/Fairy grant 1-10 Gold + 0-1 Credits (`GrantRandomStartingGoldAndCredits` -- one `Merge`
  call for both fields together, never two sequential grants, since the overwrite merge policy
  would let the second silently zero what the first just set); `TreasureChest` grants 0-5 Gold +
  0-1 Credits inline. `ToString()` follows `DeadComponent`/`ManaComponent`'s own "Label : Value"
  per-line convention for the admin inspection dump.
- Live-testing find: `TextWindow.Build` reset `OriginalText`/`TextColor`/`Bold` on every pooled
  reuse but never `ContentFont` -- a size set by one consumer (e.g. `HealthWindow`'s bigger buff
  font) leaked into whatever next reused that pooled `TextWindow` (confirmed via
  `InspectionWindowContent`'s admin dump rows rendering at a stale size). Fixed at the same
  pool-reset choke point, not per call site.
