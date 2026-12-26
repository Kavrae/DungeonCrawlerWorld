# Plan: Move the generic content and Workshop editing code into Cadence

**Status:** approved 2026-12-25. Phase 1 complete 2026-12-25; Phase 2 complete 2026-12-26; Phase 3 complete 2026-12-26; Phase 4 complete 2026-12-26; Phase 5 complete 2026-12-26; Phase 6 complete 2026-12-26. The plan is complete. From the former TODO.md item "Common game elements in Engine: actions, auras, items and the activator
base": the three parts of it worth doing now. What stays in Game, and why, is under "Not in this plan".

## Goal

Another game on Cadence gets three things without copying them from this one: saving definitions made or overridden during a
session, loading a table's records by Guid, and a Workshop table that edits, checks, saves and publishes records.

Nothing the player or the Workshop's user sees changes. No content file or save file changes. This isn't a performance change either:
the aim is no measurable difference.

## Today

| Move | What is there | What ties it to Game |
|---|---|---|
| 1. Save tables | `ContentStoreTable<T>` (280 lines), used only by `ContentStore` | Nothing: it uses only `Engine.Content` and `Engine.Persistence`. Its constructor and its rules record are `internal` |
| 2. Loading by Guid | `ActionCatalog`, `ItemCatalog`, `ContentCatalogLoader`, and the by-id half of `GameContent` | Each step is written once per table: `TryLoadAction`/`TryLoadItem`/`TryLoadAura`, the same three again with `Beneath`, `TryResolveAction`/`TryResolveItem`, two source interfaces, two copies of the summaries code |
| 3. Workshop tables | `ContentEditingTable<T>` (1,142 lines), `ContentRecordDocument<T>` (191), `ContentSaver` (372) | They import almost nothing from Game, but the table takes a `ContentWorkspace`, and that holds a `GameSession` |

What the code shows beyond the TODO item:

- **Move 3 needs an interface first.** The table can't move while its constructor takes `ContentWorkspace`. It uses 14 of the
  workspace's members, plus the two reference interfaces the workspace already implements, both of them in Cadence.
- **`ContentSaver` has one real tie to Game**, `GameContent.IsFileOf`. Its other tie is `ContentSaving`, whose `BuildSession` returns a
  `GameSession`, but the saver never calls that.
- **`GameContent` is already generic inside.** `LoadedTable<T>`, `TryLoad<T>`, `TryLoadBeneath<T>` and `TryDecodeDownFrom<T>` name no
  game type except `DefinitionSummary`. Only the public methods over them are written per table.
- **`ItemCatalog` has two sources, asked in order**: `LootboxCatalog`, added by `GameModuleContext`'s constructor, then the content
  loader, added when `CoreItemsModule` is configured. The order must stay.
- **Resolving an item does one thing resolving an action doesn't**: a scroll's spell is registered in the action catalog before the
  scroll is.

## Decisions

### 1. Where each piece goes

| Piece | New home |
|---|---|
| `ContentStoreTable<T>`, its rules, result and outcome | `Engine.Persistence`, beside `SaveFolder`. That namespace already uses `Engine.Content`, so no new direction |
| `LoadingCatalog<T, TSummary>`, `ICatalogDefinitionSource<T>` | `Engine.Modules`, beside `Catalog<T>` |
| `IndexedContentTable<T, TSummary>`, `ContentReadState`, `CatalogTableLoader<T, TSummary>`, `ContentRecordLocation`, `LocatedRecord<T>`, `ContentTableCounts` | `Engine.Content` |
| `IContentEditingTable`, `ContentEditingTable<T>`, `ContentRecordDocument<T>`, `ContentRecordState`, `ContentSaver` and the records they pass | `Cadence/Workshop/Editing` (`Workshop.Editing`) |

No new project. An optional `Cadence/Gameplay` project was considered for shared abilities; none of this code is about abilities.

### 2. Catalogs that load get a class of their own

`LoadingCatalog<T, TSummary> : Catalog<T>` holds the sources, the summaries and their cache. `ActionCatalog` and `ItemCatalog` derive
from it and keep what is theirs: Core actions, and each one's derived definitions.

`Catalog<T>` itself doesn't change, so achievements and loot box types, which load nothing, carry none of this. A lookup still tries the
registered definitions first and reaches the sources only on a miss.

`DefinitionSummary` stays in Game (`CanTrade`, `IsCore`). The catalog is given how to summarise a definition and how to read a
summary's Guid.

### 3. `GameContent`'s by-id half moves with the loader

This goes a little past what I first described. The loader needs to load a record, load the one beneath it, find where it came from and
know whether it was decoded. If those stay in `GameContent`, a generic loader needs a delegate for each, per table. Moving the table
reader gives the loader one object to hold.

- **`IndexedContentTable<T, TSummary>`** is one table: its index, what is decoded so far, `TryLoad`, `TryLoadBeneath`, `Has`,
  `IsDecoded`, `TryGetLocation`, `RecordIdsIn`, `OverridingRecordIdsIn`, `CountIn` and `Redirects`.
- **`ContentReadState`** is what the tables of one read share: the layers, the content types, the failures, whether one of them stops the
  build, and **the one load lock**. The lock stays shared because decoding nests: an item decodes its scroll's spell, which decodes its
  auras. A lock per table could deadlock two workers.
- **`CatalogTableLoader<T, TSummary>`** is one table's loader: decode, check, fall back to the record beneath when a save's fails, then
  register. It takes the per-record checks and an optional step to run before registering (the auras, and a scroll's spell).

`GameContent` keeps the table names and file names, `Summarize`, the tables read whole (terrain, immunities, areas, palettes,
placements, redirects), the sprite reference check and `WriteMaster`. `ContentCatalogLoader` stays as the game's thin front: an action
loader, an item loader, the save's auras, and `MissedPlanLoads` as the two loaders' sum.

**Auras keep `AuraCatalog`.** Its byte ids, its 256 limit and "the first registration wins" are rules of the aura field, not of loading.
Auras use `IndexedContentTable` and the loader's check-and-fall-back step, and register as they do now.

### 4. The editing table is given an interface, not a workspace

`IContentEditingWorkspace` (in `Workshop.Editing`, extending `IContentReferenceLookup` and `IContentReferences`) holds exactly what the
table uses:

- **Reading:** `Types`, `FilesOf`, `AllAppearances`, `ReplacementProblem`, `ResolvesToNothing`, `IsMarked`.
- **Recording steps:** `Record`, `RecordCreation`, `RecordCreations`, `RecordRemoval`, `RecordRemovals`.
- **Telling the other tables:** `Register`, `ReevaluateRecordsNaming`, `RefreshCrossRecordProblems`.

`IsMarked` replaces the table reaching through `Marks`. `ContentWorkspace` implements the interface and otherwise stays in the game's
Workshop. Following a chain of replacements (`NameReaches`, `FollowReplacements` and their hop limit) needs only the table, so it moves
to a small static class, `ContentReplacements`, that both sides call.

### 5. Saving is split from rebuilding

`ContentSaving` splits in two:

- **`ContentSaveSource`** (Cadence): `FilesOf`, `ReadMasterFiles`, `TrialBuild`. This is all `ContentSaver` takes.
- **`ContentSaving`** (game): a `ContentSaveSource`, plus `BuildSession` and the paths of the TODO marks and folders.

`IsFileOf` becomes a comparison with the table's own file name (`ContentTableFiles.FileName`). For every table that can be edited the
answer is the same: only `Areas` is a folder, and it isn't an editing table.

### 6. Moved types become public, with no new guards

`ContentStoreTableRules` and `ContentStoreTable`'s constructor become public, since Game now calls them from another assembly. Null
guards stay at the mod-facing boundary only, and this isn't part of it. `ContentSaver` becomes public for the same reason.

### 7. Each move is a move

A type keeps its name and behaviour when it changes home. Files are moved with a plain move, never `git mv`, so nothing is staged.
Nothing is left behind to forward to the new place, since the game has no outside dependents.

## Phases

Each phase builds, passes its tests and stops for your in-game check. The phases for moves 1, 2 and 3 are independent of each other;
within a move, the order matters.

### Phase 1: Save tables (move 1)

1. Move `ContentStoreTable<T>`, `ContentStoreTableRules<T>`, `ContentStoreResult<T>` and `ContentStoreOutcome` to `Engine.Persistence`.
2. Reword the comments that name actions, items or `ContentChecks` so they describe any table.
3. `ContentStore` stays in Game: the three tables, their Guid namespaces, the lower layers and the references. **The namespaces must not
   change**, or a definition crafted again would no longer match the one already saved.

Check in game:
- Start with `--save=<name>`, quit and continue it: it loads, and the `[Content]` lines read as before.

No UI creates a definition during play yet, so tests cover creating, overriding and drafts.

### Phase 2: Catalogs that load (move 2)

1. Add `ICatalogDefinitionSource<T>` and `LoadingCatalog<T, TSummary>`, with the summaries' merge and cache.
2. Derive `ActionCatalog` and `ItemCatalog` from it. Delete `IActionDefinitionSource`, `IItemDefinitionSource` and
   `CachedDefinitionSummaries`. `DefinitionSummaries` keeps only its two "summary of" functions.
3. `LootboxCatalog` and `ContentCatalogLoader` implement the new interface. The loader implements it twice, for actions and for items.

Check in game:
- Open a loot box, and check that the inventory shows its name and its frame.
- Use an action, a potion and a scroll.
- In Admin Mode, inspect a creature and open a field that lists actions or items.

### Phase 3: Loading a table by Guid (move 2)

1. Move `ContentRecordLocation`, `LocatedRecord<T>` and `ContentTableCounts` to `Engine.Content`.
2. Add `ContentReadState` and `IndexedContentTable<T, TSummary>` from `GameContent`'s private parts. `GameContent` exposes `Actions`,
   `Items` and `Auras` as tables, and callers move from `TryLoadAction(id, ...)` to `ActionTable.TryLoad(id, ...)`. The per-table
   methods go.
3. Add `CatalogTableLoader<T, TSummary>`, and reduce `ContentCatalogLoader` to the front described in Decision 3.
4. Run the A/B benchmark and compare startup (see Measuring).

Check in game:
- Start a new game and walk into the next neighborhood: creatures have their actions and loot.
- Cast a spell from a scroll never used that session.
- Start with ExampleMod installed: Health Potion is the mod's.
- In the Workshop, open Items, Actions and Auras: the same records, with nothing new in the Error List.

### Phase 4: The workspace interface (move 3)

Everything stays in `Builders`; only the ties are cut.

1. Add `IContentEditingWorkspace`, and have the table take it.
2. Split `ContentSaving` (Decision 5) and give `ContentSaver` the `ContentSaveSource`.
3. Move the replacement-chain functions to `ContentReplacements`.

Check in the Workshop:
- Edit an item, then Undo, Redo and Save. Restart: the draft is there.
- Publish it, then publish it back to what it was. `Items.jsonl` ends with no difference.
- Disable an action that something names, with Cascade, then undo.
- Edit a spell: its scroll's preview follows.

### Phase 5: Move the table and the saver (move 3)

1. Move to `Cadence/Workshop/Editing`: `IContentEditingTable`, `ContentEditingTable<T>`, `ContentRecordDocument<T>`,
   `ContentRecordState`, `ContentNewRecords`, `ContentSaver`, `ContentSaveSource`, `ContentReplacements`, `IContentEditingWorkspace`
   and the records they pass (`ContentSaveEntry`, `ContentSaveResult`, `ContentSaveReport`, `ContentRecordKey`,
   `ContentTrialOutcome`, `ContentAppearance`).
2. Stays in `Builders`: `ContentWorkspace`, `ContentEditing`, the tabs, `ContentSaving`, `GameInspectorSource`, `SessionContentTables`,
   the row markers and filters, and `ContentDisablePlan`, `ContentDependent` and `ContentRefusal`, which only the workspace and tabs use.
3. Add tests of the table and saver over a made-up record type, with no `GameSession` (see Tests).

Check in the Workshop: the Phase 4 list again, plus
- New, Duplicate, Delete and Restore on a sprite.
- The browser markers and the Show only filters.
- A TODO mark and a folder change are both saved.

### Phase 6: Documentation

- CLAUDE.md: the Workshop bullet, "Content as data" and Saves say where each type now lives.
- IMPLEMENTATION-NOTES: "Where it lives" under "Workshop content editing", and a short section on by-id loading in Engine.
- TODO.md: delete "Common game elements in Engine". Its reasons for leaving the rest in Game go to the IMPLEMENTATION-NOTES section, so
  the question isn't researched again.

## Tests

Existing tests are the safety net for behaviour, and should need only new names and `using` lines:

| Area | Tests |
|---|---|
| Save tables | `ContentStoreTests`, `ContentMarkupTests`, `SaveFolderTests` |
| Loading | `ContentByIdLoadingTests`, `GameContentLayersTests`, `ContentLayersTests`, `ScrollSpellTests`, `BlueprintContentDeclarationTests`, `ModContentTests`, the `Lootbox*` tests |
| Workshop | Everything in `Workshop.Tests/Editing`, and `MapTabTests` |
| Architecture | `EngineRootArchitectureTests`, `WholeCatalogReadsArchitectureTests`, `WorkshopArchitectureTests` |

New tests, each over a small made-up record type, which also shows that another game could use the code:

- **`LoadingCatalog`**: sources asked in the order added, registered definitions first, redirects followed, and summaries rebuilt only
  after a registration.
- **`IndexedContentTable`**: one instance per Guid from several threads; a save's bad record falls back to the one beneath; a master
  record that fails stops the read; two tables whose records name each other's load from two threads without deadlock.
- **`CatalogTableLoader`**: a save's record that fails its checks is reported and replaced, a master's throws, and a load nothing
  planned is counted once.
- **`ContentStoreTable`**: the same definition twice is one record, and a draft that now passes is published.
- **`ContentEditingTable` and `ContentSaver`**: edit, undo, save to drafts, publish, and a refused trial build that changes nothing.

`WholeCatalogReadsArchitectureTests` scans only the game's folders, and `LoadingCatalog` reads `Definitions` in Engine to build its
summaries. That is the one intended whole-catalog read, so its comment says so.

Each phase runs the filtered tests for its area while building, then the whole of `Tests` and `Workshop.Tests` before the check.

## Measuring

Only Phase 3 touches anything that runs during play:

- **Frame cost**: a headless A/B through the `phase-performance-testing` skill, on seed 1, frames 600 to 3600. Both sides must report the
  same world fingerprint. Expected: no difference past the spread between runs.
- **Startup**: whole headless runs that exit after frame 2, alternating the two builds. A headless run writes no startup report.
- **Missed loads**: `Content/MissedPlanLoads` is the same before and after.

Measured 2026-12-26 (Release, headless, seed 1, medians; every run had the same world fingerprint):

| | Before Phase 3 | After | Spread before |
|---|---|---|---|
| `EcsContext.Update`, 3 runs each | 1.234 ms/frame | 1.191 | 1.162 to 1.255 |
| Worst frame, 3 runs each | 5.22 ms | 5.56 | 5.08 to 5.53 |
| Start to exit, 5 runs each | 3,741 ms | 3,793 | 3,678 to 3,842 |
| Missed loads | 0 | 0 | |

The frame average and startup are inside the spread. The worst frame is a single frame per run and just past it, a third of the 16.67 ms limit.

## Risks

- **The load lock.** Splitting it by table is the obvious tidy-up and the wrong one (Decision 3). The two-thread test holds it.
- **Order of registration.** Auras before their action or item, a scroll's spell before the scroll, loot boxes before content. Each has a
  test today or gets one in Phase 2 or 3.
- **An interface shaped by one user.** `IContentEditingWorkspace` has a single implementation, so a second game may want it different.
  It is limited to what the table calls today, and nothing is added in advance.
- **Large files changing folder.** Edits you make in parallel to `ContentEditingTable` or `GameContent` would conflict. Phases 3 and 5
  are best started with a clean working tree.

## Not in this plan

- **Effects** (`Effect`, `IEffectEntry`, `EffectContext`). They name body parts, stat modifiers, immunities, auras and scrolls, and 24
  of `EffectServices`' 28 members are Game's. What is generic is a few hundred lines of lists and loops.
- **Action, item and aura definitions, and `IActionActivator`.** The definitions hold effects, and use XNA's `Color`, which Engine
  doesn't reference (TODO "Remove XNA from Game and Presentation").
- **The aura field's storage.** TODO "Generalize the aura field's pieces when Explosions and Traps land" waits for a second user.
- **`ContentWorkspace`, `ContentEditing` and `ContentEditingTab`.** They read a `GameSession` and show Presentation's windows. Moving
  them needs a session interface, worth designing only once a second game exists.
- **An abilities project in Cadence**, for the same reason.

## Answers (2026-12-25)

1. **`GameContent`'s by-id half moves too** (Decision 3, Phase 3).
