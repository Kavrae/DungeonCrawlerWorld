# Terrain as content -- a Terrain table and the fourth editing tab

Plans the TODO.md entry "Terrain as content". It follows two earlier plans and reopens neither:
- `PLAN-workshop-edit-items.md`, "Code-held references: the interim and the end state", sized this as "Small: comparable
  to the Auras table".
- `PLAN-workshop-edit-auras.md` (complete 2026-12-08) left terrain as the last code-held dependent of an aura, apart
  from blueprints.

IMPLEMENTATION-NOTES "Workshop content editing" has the list for adding an editing tab, and Phase 2 follows it.

Written 2026-12-08 from a read of the code. Revised 2026-12-08 to cover:
- a terrain holding one effects list, as an action does, so it can carry several contact effects and several auras
  (Decisions 5 and 7);
- the aura definition codec moving out of Core into `AurasModule` (Decision 10);
- Decision 3 checked against map areas becoming an editing tab later.

**Status:** confirmed 2026-12-08, Decisions 1-10 as written here. Phase 0 built 2026-12-08 and tested; Phases 1 and 2 built 2026-12-09, awaiting in-game testing.

**The measure:** once this lands, the reference question has one source for terrain: the schema walk. The catalog index
keeps only blueprints and the world generator's own choices. Disabling Lava's aura lists lava as a content dependent
that Cascade can disable.

## What the code says today

### 1. Already in place, at no cost to this plan

- **`TerrainDefinition` is declarative** (`Game/Terrain/TerrainDefinition.cs`): key, name, description, glyph, glyph
  colour, sprite name, `TerrainContact`, `TerrainAura`, `BlocksMovement` and `LinkGroup`. Nothing in it is code.
- **A contact's effects are `Effect` lists.** They already have codecs and inspector support, and `EffectFormatting`
  already words them.
- **Where an entry lands is already the entry's own statement** (`IEffectEntry.Placement`). An action splits one
  effects list by it: `OnEachTarget` entries go to each entity reached, and `OncePerActivation` ones such as
  `AuraSourceGrant` once. A terrain's single list splits the same way (Decision 5).
- **Auras already follow replacements.** Since the Auras plan's Phase 0, `AuraCatalog` follows the content's aura
  redirects, so a replaced aura already reaches terrain.
- **The cell stores only a `ushort` type id** (`TerrainCell`). Nothing in the map, the aura field, contact exposure or
  `ActionSource.FromTerrain` holds a key or a definition, so the identity can change without touching per-cell storage.
- **`AreasModule` already `Requires TerrainModule`.** Area codecs are `AreasModule`'s.
- **Immunities are the model for a small table read whole** (`GameContent.Immunities`, `ImmunityCatalog`), and the
  Auras tab is the model for the Workshop side.

### 2. What the code says against it

| Found | Consequence |
|---|---|
| Terrain's identity is a **string key** (`"core:lava"`). The registry is keyed by it (`TryGetId(string)`/`GetId(string)`) | Every other table is keyed by Guid. `ContentField.Reference` is Guid-typed, and redirects, `off`, Cascade and the reference walk all work on Guids. A key can't be a `Reference` field |
| Content names terrain **by key, as plain text**: `TerrainChange`'s `"tr"` (`ContentField.Text`; Ring of Lava in `Actions.jsonl`), and an area legend's `"ter"`/`"st"` (`ContentField.OptionalText`; `AreaPalettes.jsonl`, `Areas/starting-area.json`) | These references are invisible to the schema walk. The Workshop's `ContentReferenceIndex` builds `UsesTerrain` from the catalog by key, and `GameInspectorSource.TerrainKeys` offers a dropdown of keys for `TerrainChange` |
| Built-ins are `static readonly` C# (`BuiltInTerrain`: Stone floor, Dirt, Grass, Lava, Wall, Holy Ground), registered in `TerrainModule.Configure` | The Workshop can't open them, and terrain is "can't be disabled here (code)" in the disable dialog |
| A **mod replaces terrain by registering its key again** in `Configure` (`TerrainRegistry.Register` replaces in place and bumps `Version`) | That is the last definition replaced by code rather than by a content layer. `Version` exists only for it, and `World.SightVersion` adds it in |
| Code names built-in terrain **by key**: `TestMapBuilder` (dirt, lava, grass), `StructureAdminCommands` (wall, grass) and `AreaPreviewBuild` (grass and dirt fills) | These are code-held references to terrain records. They stay code-held after this plan (Decision 6) |
| `ContentReferenceIndex` records terrain as `ContentRecord(Terrain, Guid.Empty, name)` | A terrain can't be selected, opened or linked to as a record |
| A terrain has **one contact and one aura** (`TerrainContact?`, `TerrainAura?`). The aura field keeps one aura per type id (`AuraField.TerrainAurasByTypeId`, `TerrainAuraSources.AurasByTypeId`/`TryGetAura`) | Several auras on one terrain need the per-type lookup to become a list. Everything downstream of a cell's sources (strongest wins, attribution, the glow) already handles several auras at a cell |
| Terrain is special-cased wherever content is walked: `EffectContent`, `ContentTagValidation` and `AuraContentRegistration` each read `TerrainDefinition.Contact` or `.Aura` themselves | With one effects list, terrain becomes one more effect holder, and those branches go |
| **Core registers the aura definition codec** (`CoreModule.DeclareContentTypes` → `AuraContentCodecs.RegisterDefinitions`), with the reason given in its remarks: "terrain and blueprints name their auras" whatever modules a build holds. `AuraSourceGrant`'s codec is already `AurasModule`'s | Once terrain names its auras through `AuraSourceGrant` entries, terrain no longer needs Core to own auras. That leaves blueprints (Decision 10) |
| `GameEntitySnapshots.TerrainPersistence` saves a terrain type **by key** | It has to save by Guid, as every other meaning does |
| `EffectTextNames.TerrainNameOf(string key)` falls back to the key | It takes a Guid |

## Decisions

1. **A terrain's identity is its Guid, and the key goes.** Each record has an `id` like every other table. Code names
   built-ins through `BuiltInTerrainIds` (Guid constants, as `BuiltInAuraIds`). References in content are `Reference`
   fields to the `Terrain` table: `TerrainChange`'s `"tr"`, and an area cell's `"ter"`/`"st"`.
   - The built-ins' Guids are chosen so that `ContentGuid.FileOrder` puts them in today's registration order (Stone
     floor, Dirt, Grass, Lava, Wall, Holy Ground). Runtime type ids stay the same.
   - Where `LinkGroup` falls back past `SpriteName`, it uses the Guid instead of the key.
   - *Alternative:* keep the key as the identity and teach the Workshop a key-typed reference. Rejected: it would be a
     second identity beside the Guid that every table already uses, and redirects, `off` and Cascade would each need a
     key path.
2. **Content files change format, with no reader for the old one.** The project has no releases or dependents yet. The
   owning modules' content versions go up (`ContentTypeDeclarations.ContentVersion`, the header's `"ver"`). Master and
   the ExampleMod are rewritten in the same change.
   - A save whose `Definitions` holds a crafted record naming terrain by key fails that record, which leaves it out, as
     any failing save record is.
3. **`TerrainModule` owns the table and its codec. The registry is filled from content in its `Configure`**, read whole
   (`GameContent.Terrain`, a `LoadedTable` like Immunities). A disabled record's replacement redirect is followed
   (`GameContent.TerrainRedirects`).
   - It `Requires AurasModule`, whose `AuraSourceGrant` codec its records decode through, and keeps
     `Requires BurningModule` because lava's content grants Burning.
   - A build without `TerrainModule` has no terrain, as today.
   - **This holds when map areas become an editing tab.** `AreasModule` already `Requires TerrainModule`. After this
     plan an area's floor and wall are `Reference` fields to the Terrain table, which is exactly what an editing tab
     needs: a picker, "New...", Used By and Cascade. Areas never decode a terrain record. They resolve a Guid through
     the registry when stamped, so the dependency between modules stays one-way. One thing is left for that plan: the
     Map tab's preview builds (`AreaPreviewBuild`) fill their registry from the session's content. A preview that
     should follow an unsaved terrain edit would give its build the workspace's held terrain records as a Drafts
     layer. That is a Workshop change, not a module one.
   - *Alternative:* Core owns it. Rejected: Core is for the vocabulary every table decodes (Decision 10), and terrain is
     a table of its own.
4. **No code registers terrain.** `TerrainRegistry.Register` becomes internal, called only by the fill. A mod adds or
   replaces terrain through its `Definitions/Terrain.jsonl`, by Guid, as it does an aura.
   - Nothing replaces a definition after the fill, so `TerrainRegistry.Version` goes, along with its part in
     `World.SightVersion`.
   - An architecture test holds that no `new TerrainDefinition(` appears outside codecs and tests, as
     `AurasAreContentArchitectureTests` does for auras.
5. **A terrain holds one effects list, as an action does.** `TerrainContact` and `TerrainAura` go.
   `TerrainDefinition.Effects` is an `IReadOnlyList<Effect>`, and each entry's own placement says what it does there:
   - **An `OnEachTarget` entry is a contact.** It is applied to each entity that steps onto, and stays on, the terrain,
     as `TerrainContact.Effects` are today. Any number of them, in list order.
   - **An `AuraSourceGrant` is an aura every cell radiates,** at its own power and size. Any number of them, one per
     aura (Decision 7). Terrain reads the grant's aura, power and size as data and never calls its `Apply`. It is
     unscaled, as a terrain aura is today, because there is no source entity.
   - What stays per terrain, as an action's tags do, is the contact's **tags** (`t`), **repeat** (`re`, every N frames,
     optional) and **ground contact body part** (`bp`). They apply to every contact entry. The repeat stays one per
     terrain, as CLAUDE.md's rule says ("stepping on is per tile, the repeat per terrain").
   - *Alternative:* two lists, contact effects and auras. Rejected: placement already says where an entry lands, and
     one list is what an action holds.
   - *Alternative:* a repeat per `Effect`. Rejected for now: contact exposure is keyed by terrain
     (`TerrainContactExposureComponent`), so a cadence per effect would need an exposure per effect. Nothing needs one
     yet (see "Not built").

   The record (codec `TerrainContentCodecs.TerrainDefinitionCodec`):

   | Key | Field | Kind |
   |---|---|---|
   | `id` | Guid | required |
   | `n` | Name | text, required |
   | `d` | Description | text, multiline |
   | `g` | Glyph | text |
   | `gc` | Glyph colour | colour |
   | `sp` | Sprite | optional text |
   | `lg` | Link group | optional text |
   | `bm` | Blocks movement | boolean |
   | `fx` | Effects | list of `Effect` |
   | `t` | Contact tags | tag set, `GameTagDomains.Activation` |
   | `re` | Contact repeat, frames | optional integer |
   | `bp` | Ground contact body part | optional enum, by name |

   Lava then reads as one list: `DirectDamage` (Fire, feet), `StatusEffectGrant` (Burning, feet) and
   `AuraSourceGrant` (Lava, 8, 3). *Phase 0 verifies the contact tags' domain:* lava's is `Damage.Fire`, read as an
   activation tag by modifiers conditioned on it.
6. **World generation and the admin commands stay code-held.** `TestMapBuilder`, `StructureAdminCommands` and
   `AreaPreviewBuild` name built-ins through `BuiltInTerrainIds`. The Workshop's catalog index keeps them as "code"
   dependents. Delete and Cascade are refused for the six built-ins. Confirm With Replacement works, because the
   registry follows redirects. This is the same position blueprints hold for auras today.
   - *Alternative:* make generation's choices content too. Rejected for this plan: it would be world generation as
     content, which is a plan of its own.
7. **What a terrain's effects may hold** (`TerrainContentValidation`, per record through `ContentChecks` and per build):
   - entries placed `OnEachTarget`, the contacts;
   - `AuraSourceGrant` entries with no duration. A timed grant is refused, because a cell radiates for as long as it
     lies there;
   - at most one `AuraSourceGrant` of each aura. Two would be two sources of one aura on the same cell, where only the
     stronger counts;
   - nothing else. `TerrainChange` and any other `OnEachTile` or `AtLocation` entry are refused, worded as
     `AuraContentValidation` words its refusals.

   The Workshop marks an entry the moment its type is chosen, as the Auras tab does (`PlacementOfEntryType`).
8. **The Terrain tab follows the list for adding an editing tab.**
   - **Table:** `ContentEditingTable<TerrainDefinition>`, built after Auras. That order is required now, because a
     terrain decodes its `AuraSourceGrant`s through the Auras table, so an aura edit re-evaluates the terrain naming it.
     No limit is shown (65,535).
   - **Look:** the row's look is the sprite, else the glyph in its colour.
   - **Sections:** Floors (no `BlocksMovement`) and Structures.
   - **Preview:** Terrain Details, an `IDetailsContent` (`TerrainDetailsContent`) so that Compare Previews and the
     draft-to-master compare work. It shows the tile drawn with `SpriteFit.Fill`. A structure also gets a 3x3 of itself
     joined by its link group. Then the description, the contact lines through `EffectFormatting` (on stepping on, then
     every N seconds while standing), and one line per aura: name, power, size and falloff.
   - **`GameInspectorSource`:** the sprite picker, as items have. The `TerrainChange` key dropdown goes, because a
     `Reference` row has its own picker and "New...".
   - **Elsewhere:** `ContentSession.TabTitleOf` maps `Terrain.jsonl`, and `SessionContentTables` gains the table.
9. **References come from the schema walk.** `ContentReferenceIndex` stops listing terrain from the catalog. Each
   terrain is a `ContentRecord(Terrain, its Guid, name)`. The references the walk finds are `Reference` fields:
   - a terrain's `AuraSourceGrant` naming its aura;
   - a `TerrainChange` naming its terrain;
   - an area's floor or wall.

   Dependents, the disable dialog and Cascade then treat terrain like any record. The index keeps only Decision 6's
   code-held users. The Auras tab's Terrain section reads the same references.
10. **The aura definition codec moves from Core to `AurasModule`, with the aura registration.** Core keeps what every
    table decodes: the effect and entry codecs, redirects and text colour names. A table belongs to the module that
    owns its definitions, as Terrain does `TerrainModule` here and Areas `AreasModule`.
    - After Decision 5, the remaining reason Core holds auras is blueprints' `AuraGrant` (`BlueprintsModule` is a
      foundation module). But a blueprint's aura can't radiate without `AurasModule` either: the source pool is
      `AurasModule`'s. So `AuraContentRegistration.RegisterAll` runs only in a build holding `AurasModule`. It is
      called by the build after `AurasModule`'s `Configure`, through a hook the module registers, not by a test for the
      module. A build without it has an empty catalog, and spawning a blueprint that grants an aura there was already
      not possible.
    - `AuraCatalog` stays on `GameModuleContext`, as `ImmunityCatalog` does, so readers don't change.
    - `Auras.jsonl`'s header names `AurasModule` instead of `CoreModule` for the definitions' version.
    - *Phase 0 verifies* that `BuiltInModulesTests.EveryBuiltInModule_BuildsWithOnlyWhatItRequires` still passes. A
      module that reads the aura catalog must then `Require AurasModule`, and the test names any that doesn't.
    - Immunities are in the same position (Core's codec, "every build reads it, as auras"). They are left for a step of
      their own and named in "Not built".
    - *Alternative:* leave auras in Core until "Blueprints as content". Rejected: terrain was half the reason, this plan
      removes that half, and the other half doesn't hold (above).

## Phases

### Phase 0 -- Game: the Terrain table replaces `BuiltInTerrain`; auras leave Core

1. Record a baseline before any change, in two parts:
   - the fingerprint line `--headless --seed=N --benchmark-frames=...` prints (`HeadlessBenchmark.Fingerprint`). It
     hashes entities and pools, not terrain cells;
   - each starting neighborhood's planned terrain by type id, through `WorldGenerationIndependenceTests`'
     `PlanFingerprint`, saved by a throwaway test, which covers the cells.
2. The aura definition codec and `AuraContentRegistration.RegisterAll` move to `AurasModule` (Decision 10).
   `Auras.jsonl`'s header is rewritten. `BuiltInModulesTests` pass.
3. `BuiltInTerrainIds`, the codec (Decision 5) and `TerrainModule.DeclareContentTypes`. `TerrainModule` gains
   `Requires AurasModule`. `GameContent` gains `TerrainTable`/`TerrainFileName`, `Terrain`, `TerrainRedirects`, and an
   entry in `TableNames`.
4. `TerrainDefinition.Effects` replaces `Contact` and `Aura`, and `TerrainContact`/`TerrainAura` go:
   - `TerrainRegistry.TryGetContact` becomes the contact entries plus the per-terrain tags, repeat and body part;
   - `TerrainAuraSources` and `AuraField` keep a list of auras per type id, so a cell may radiate several, and a
     terrain change swaps all of the old terrain's out and all of the new one's in;
   - `EffectContent`, `ContentTagValidation` and `AuraContentRegistration` lose their terrain branches. Terrain is an
     effect holder like the rest.
5. `Master/Terrain.jsonl`, written once from today's `BuiltInTerrain` definitions by a throwaway test through
   `GameContent.WriteMaster`'s path. Each contact and aura becomes entries of the one list. Then `BuiltInTerrain` is
   deleted.
6. `TerrainRegistry`:
   - keyed by Guid, following redirects (`TryGetId(Guid)`/`GetId(Guid)`);
   - `Register` internal (Decision 4) and `Version` gone;
   - filled in `TerrainModule.Configure` from `GameContent.Terrain`.
7. References by Guid (Decisions 1-2):
   - `TerrainChange(Guid TerrainId)`, with `IEffectEntry.ReferencedTerrainKeys` becoming `ReferencedTerrain` (Guids)
     and `TerrainReferenceValidation` following;
   - `AreaCell.Terrain`/`Structure` and `AreaContentValidation`;
   - `TerrainPersistence` and `EffectTextNames.TerrainNameOf`;
   - `TestMapBuilder`, `StructureAdminCommands` and `AreaPreviewBuild`;
   - master's `Actions.jsonl`, `AreaPalettes.jsonl` and `Areas/*.json`. The ExampleMod's content names no terrain
     today;
   - module content versions bumped.
8. `TerrainContentValidation` (Decision 7).
9. `TestContent.Terrain` and `TestWorlds` read master's table. Tests that named keys name `BuiltInTerrainIds`.

**Tests:**
- The seed's fingerprint line and the planned terrain both equal the baseline. Determinism and
  `WorldGenerationIndependenceTests` pass.
- `ContentCodecTests` round-trips every master terrain to the same bytes.
- Lava radiates, glows and burns exactly as before: power and reach per distance, its burn and damage on the feet, and
  the repeat.
- A terrain with two `AuraSourceGrant`s of different auras radiates both. Each is credited to the terrain and ends when
  the terrain is changed.
- A terrain with two contact entries applies both on stepping on and at each repeat.
- Refused, each at its entry and in the build: a `TerrainChange` in a terrain, a timed `AuraSourceGrant`, and two
  grants of one aura.
- A mod layer replacing Lava by Guid: lava draws, burns and radiates as the replacement. Disabling Lava with Dirt as
  its replacement: generation's lava cells are Dirt, and a `TerrainChange` naming Lava lays Dirt.
- A `TerrainChange` or area cell naming a Guid no layer holds fails at its file, line and column.
- Architecture test: no `new TerrainDefinition(` outside codecs and tests.
- `BuiltInModulesTests` pass. A change to run order or requirements is listed in the phase notes.

**In game:**
- Same seed, same world, compared with a screenshot taken before.
- Lava burns and glows, Holy Ground blesses and heals, walls join, and Ring of Lava lays lava.

**As built (2026-12-08):**

- **Baseline held.** Headless `--seed=7 --benchmark-frames=60-600` printed fingerprint `7BE71D88121DF9BD` before and
  after. The planned terrain of neighborhoods (0,0), (-1,0), (1,1) and (0,-1) matched exactly: type ids, aura cells and
  aura hashes, spawns, and cells per terrain. Two throwaway tests were used and then deleted: one recorded the baseline,
  the other wrote `Terrain.jsonl` through the codec.
- **Deviations from the steps:**
  - `TerrainRegistry.Register` stays public, not internal (step 6). Tests fill standalone registries, and Game has no
    `InternalsVisibleTo`. The rule is held by `TerrainIsContentArchitectureTests`: no `new TerrainDefinition(` outside
    `TerrainContentCodecs.cs`. Registering a Guid twice throws, because a definition is fixed for the session. Two tests
    that replaced a terrain in place mid-session were deleted for the same reason (`ActionSourceNamingTests`,
    `TerrainContactSystemTests`).
  - Decision 10's hook is `GameBuildPass.CheckConfiguredContent`: aura registration and `AuraContentValidation` run
    when the `AuraDefinition` codec is declared (`ContentTypes.TryGetValueCodec`).
  - `AuraContentRegistration` still walks terrain first, through `TerrainDefinition.Auras`, so aura ids keep their
    order. This is what kept the world byte-identical. The rest of its terrain branch is gone.
  - Content versions: Core 3 to 4 (`TerrainChange`'s `"tr"`) and Areas 1 to 2 (`"ter"`/`"st"`). A table header names
    only the modules whose codecs wrote it, so the Actions, Items, Auras, Immunities and Terrain headers read
    `CoreModule: 4`, and the AreaPalettes and AreaPlacements headers read `AreasModule: 2`. Area documents carry no
    versions.
  - `World.SightVersion` is now `Map.StructureVersion` alone, because `TerrainRegistry.Version` is gone.
  - Phase 1's Workshop work was done in part so the solution builds:
    - `SessionContentTables` lists Terrain, so `TerrainChange.tr` picks from it as a Reference field. The inspector's
      terrain-key text choices are gone.
    - `ContentReferenceIndex` gives terrain records their Guid. A terrain radiates each `AuraSourceGrant` in its
      effects and grants the auras its contacts name.
    - `MapDetailsWindow` and `AreaPreviewBuild` read Guids.
  - Engine content gained `ContentField.OptionalEnum`, `ContentObject.OptionalEnum` and `ContentWriter.OptionalEnum`,
    for `bp`.
- **Tests:**
  - `TestTerrain` (fixture) makes test terrain from a readable key: a Guid derived from it, with contact and aura laid
    into one effects list.
  - `TestContent` gains `Terrain`, `TerrainRegistry`, `WithTerrain` and `WithContent` (auras and terrain in one mod
    layer).
  - New: `TerrainContentTests` (round-trip, master canonical in file order, built-in ids, lava's list, mod replace,
    disable to Dirt, unknown aura at `Terrain.jsonl:2`, refusals singly and in a build), `TerrainIsContentArchitectureTests`,
    a two-aura terrain in `AuraFieldTests`, contacts beside an aura grant in `TerrainContactSystemTests`, and redirect
    hops and cycles in `TerrainRegistryTests`.
  - `EffectContentValidationTests` builds over every built-in module, its bog terrain in content.
  - `BuiltInModulesTests` pass unchanged: `TerrainModule` was already among the built-ins its new `Requires` name.
  - Results: Tests 5586, Workshop.Tests 444, Analyzers.Tests 47, all passing.

### Phase 1 -- Workshop: terrain records and references

1. `ContentReferenceIndex` changes per Decision 9: terrain records by Guid, and only the code-held users left in the
   catalog half.
2. `GameInspectorSource` loses the terrain-key dropdown. `TerrainChange` and area cells get `Reference` rows.
3. The Map tab's `MapDetailsWindow` names a legend's terrain by Guid. `AreaCellReadout` already reads by type id and
   is unchanged.

**Checks:**
- Disabling Lava's aura lists Lava as a content dependent, not "code", and Confirm With Cascade is offered.
- Ring of Lava's Uses lists Lava. Lava's Used By lists Ring of Lava and "World generation (code)". Holy Ground's lists
  the starting area's palette.
- `Workshop.Tests` pass. The Map tab's previews are unchanged.

**As built (2026-12-09):**

- **References.** `ContentReferenceIndex` reads three kinds of terrain reference:
  - an effect entry's `IEffectEntry.ReferencedTerrain`, alongside its auras (`AddEntryReferences`), as `UsesTerrain`
    ("lays");
  - area legends;
  - each terrain's `AuraSourceGrant`s.

  A terrain record's name is its own record's. A Guid the session holds no record of its own under (left out, or
  disabled and redirected) keeps its Guid as its name, as actions' do.
- **Code-held users** are declared beside the code that lays them:
  - `TestMapBuilder.TerrainUsed`, `StructureAdminCommands.TerrainUsed` and `AreaPreviewBuild.TerrainUsed`;
  - they are listed as `ContentRecordKind.Code` records ("World generation", "Admin Mode commands", "Map tab
    previews"), `LaysTerrainInCode`, "lays it, in code";
  - `TerrainIsContentArchitectureTests` fails Game code that names a `BuiltInTerrainIds` constant without listing it,
    and a Workshop test holds the previews' list to their source.
- **A fix in `ContentWorkspace.UsesOf`.** The index's Uses are now deduplicated against the record's own fields by the
  named Guid. Before, they were deduplicated by the row's tab id, which terrain has none of, so Ring of Lava would have
  listed Lava twice.
- **Deviation: Cascade on Lava's aura is still refused in this phase.** The dialog lists Lava as a Terrain record
  ("radiates it"), not as code. Cascade can't run until a tab edits terrain, so that half of the check moves to Phase 2.
- **Already done in Phase 0:** step 2 (`GameInspectorSource` and the `Reference` rows, from the schema) and step 3
  (`MapDetailsWindow`).
- **Tests:** Tests 5587, Workshop.Tests 448 and Analyzers.Tests 47 all pass.

### Phase 2 -- The Terrain tab edits; the wrap-up

1. The table, the tab, Terrain Details and its `IDetailsContent`, the sprite picker and `TabTitleOf` (Decision 8).
2. The ExampleMod gains `Definitions/Terrain.jsonl`: one new terrain (say, Moss) laid by the Example room. That
   exercises a mod's terrain named by a mod's area, through the Workshop and the game.
3. Bookkeeping (below).

**Checks:**
- Change Lava's burn stacks and contact damage in the Workshop, then Publish and Play. Stepping on lava shows the new
  numbers, and so does the Health window's row.
- Add a second aura to Holy Ground (say, Torch Light) in the Workshop. Its preview lists both, and the game glows and
  applies both after Publish.
- Edit Lava's aura in the Auras tab. Lava's preview follows it before anything is saved.
- Change Grass's glyph colour and sprite. The Map tab's preview and the game both show it.
- Disable Lava with Cascade. Ring of Lava is disabled with it, and Lava's code-held users refuse Delete.
- A new terrain, laid by an area palette edited in a text editor and named by a new `TerrainChange` action, appears in
  the game after Publish.
- Compare Previews of two terrains lines up their contact and aura rows.

**As built (2026-12-09):**
- The tab follows IMPLEMENTATION-NOTES' list. Its table is built after Auras' and before Actions', so a terrain decodes
  its grants through the held auras, and an action may name a terrain held here and not yet published
  (`ContentChecks.ResolvingTerrainThrough`).
- Sections Floors and Structures; the filter is what the effects hold (contacts and auras, contacts only, auras only,
  neither). An entry a cell can't apply is an error the moment it is chosen (`TerrainTab.EntryTypeProblemsOf`).
- Terrain Details: a 3x3 sample drawn as the map draws it (`TerrainSampleElement`), the contacts under "On stepping on"
  and the repeat, "Radiates" with each aura's section, the description and the contact tags.
- The codec's glyph, colour and blocking keys are public constants (`TerrainContentCodecs`), for the tab and the sprite
  picker (`GameInspectorSource.AppearanceTypeNames`).
- ExampleMod: Moss (`Terrain.jsonl`), a contact slowing movement briefly, along the Example room's walls.
- **Deviation:** "Disable Lava with Cascade" is refused, not carried out. World generation lays Lava in code
  (Decision 6), so Cascade from Lava, or from Lava's aura, reaches a user it can't disable. Disable with a replacement
  works. Cascade runs only when every user is a record a tab edits; an area or code naming the terrain refuses it.

## Order against other plans

- After `PLAN-workshop-edit-auras.md` (complete).
- Before "Blueprints as content". After this plan, blueprints and world generation are the catalog index's only
  code-held users.
- Before map areas as an editing tab. That plan inherits terrain `Reference` fields and needs only the preview change
  noted in Decision 3.
- Independent of "Data tables for content".

## Not built by this plan

- **World generation's choice of terrain as content** (`TestMapBuilder`'s dirt, grass and lava). It stays code-held
  (Decision 6).
- **A repeat per contact effect.** One repeat per terrain, as today (Decision 5).
- **A rule that structures hold no effects.** Effects are read from floors only, and the same record can be laid as
  either. Left as it is.
- **Immunities out of Core.** The same move as Decision 10, for its own step.
- **Markup in terrain descriptions.** They stay plain text. Aura descriptions are markup, so this may follow if an
  inspected tile ever shows both.
- **Showing the 65,535-terrain limit.**

## Bookkeeping

- TODO.md:
  - "Terrain as content" deleted, and "Blueprints as content" no longer lists terrain beside blueprints;
  - a short entry for Immunities' codec leaving Core.
- IMPLEMENTATION-NOTES:
  - "Workshop content editing": the Terrain tab is the fourth user;
  - "Auras as edited content": terrain is a content dependent, and the definitions' codec is `AurasModule`'s;
  - a short "Terrain as content" entry covering Guids, one effects list, the format change and the code-held
    generator.
- CLAUDE.md:
  - "Auras and terrain contact": a terrain's auras and contacts are entries of its one effects list; the aura codec is
    `AurasModule`'s, not Core's;
  - "Terrain definitions are fixed the same way: a mod replaces one while modules configure" becomes a sentence on the
    `Terrain.jsonl` table and layers;
  - "Map drawing rules": the `LinkGroup` fallback becomes the Guid, not the key;
  - the Workshop paragraph: the Terrain tab joins Items, Actions and Auras.
