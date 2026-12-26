# Loading content by id (2026-12-26)

A game indexes its tables and decodes a record the first time it is asked for. What
does that is Engine's, over any record type; what the tables are is Game's.

- **The pieces.** `IndexedContentTable<T, TSummary>` (`Engine.Content`) is one table: its index, what is decoded so far,
  and the fall back to the record beneath when a save's fails. `CatalogTableLoader<T, TSummary>` checks a record and
  registers it, what it holds first (its auras, a scroll's spell). `LoadingCatalog<T, TSummary>` (`Engine.Modules`) is a
  catalog that asks its sources, in the order added, for a Guid it doesn't hold: `ActionCatalog` and `ItemCatalog` are
  ones, and `ItemCatalog` asks `LootboxCatalog` before the content. A save's tables are `ContentStoreTable<T>`
  (`Engine.Persistence`).
- **Game keeps** the table and file names, `DefinitionSummary`, the tables read whole and the sprite reference check
  (`GameContent`), and the order of it all (`ContentCatalogLoader`: a save's auras, then actions, then items).
- **One load lock for all the tables of a read** (`ContentReadState`), and it must stay one: decoding nests (an item
  decodes its scroll's spell, which decodes its auras), so with a lock per table two workers could each hold what the
  other waits for. `IndexedContentTableTests.RecordsOfTwoTablesNamingEachOthers_LoadFromTwoThreadsWithoutDeadlock` holds
  it.
- **Auras load the same way and register their own.** `AuraCatalog`'s byte ids, its 256 limit and "the first registration
  wins" are rules of the aura field, not of loading, so it isn't a `LoadingCatalog`.
- **Measured** (Release, headless, seed 1): no difference in frame cost or startup, and no missed loads.
- **Actions, items, auras and effects themselves stay in Game**, looked into when this moved:
  - `Effect`, `IEffectEntry` and `EffectContext` name body parts, stat modifiers, immunities, auras and scrolls, and
    24 of `EffectServices`' 28 members are Game types. What is generic is a few hundred lines of lists and loops.
  - The definitions and `IActionActivator` hold effects, and the definitions use XNA's `Color`, which Engine doesn't
    reference (TODO.md "Remove XNA from Game and Presentation, starting with a colour wrapper").
  - The aura field's storage waits for a second user (TODO.md "Generalize the aura field's pieces when Explosions and
    Traps land").
  - A shared abilities project in `Cadence` is worth designing only once a second game exists to shape it.
