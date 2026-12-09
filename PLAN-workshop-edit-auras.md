# Workshop: edit Auras -- the third editing tab

Plans the TODO.md entry "Workshop: edit Auras" (Engine, High). The machinery is `PLAN-workshop-edit-items.md`'s, with the
Actions tab (`PLAN-workshop-edit-actions.md`, complete 2026-11-26) as its second user. Neither is reopened.
IMPLEMENTATION-NOTES "Workshop content editing" has the list for adding an editing tab, and this plan follows it.

Written 2026-12-08 from a read of the code. Revised 2026-12-08 to cover:
- every aura defined in `Auras.jsonl`, as items and actions are: the benchmark's test-only auras removed, and the
  benchmark picking from the content's (Decision 9);
- the 256-aura limit shown above the list, with New refused at it (Decision 10).

**Status:** confirmed 2026-12-08, Decisions 1-10 as written here. **Complete 2026-12-08:** Phases 0-2 built and checked (Phase 0 in game, Phases 1-2 and the follow-ups in the Workshop).

**The measure:** the 2026-11-14 template check put an Auras tab at about forty lines. That still holds for the tab.
Everything else here is one of three kinds of work:
- machinery that turned out to be activatable-shaped (Decisions 2 and 5), fixed in the machinery;
- a Game gap that editing makes reachable (Decision 3);
- a check that editing makes worth having (Decision 4).

## What the code says today

### 1. Already in place, at no cost to this plan

- **Every aura the game plays with is a record** (verified 2026-12-08). `Auras.jsonl` holds 12, with one codec (`AuraContentCodecs.AuraDefinitionCodec`:
  name, description as markup, glow colour, effects, tags, magnitude, falloff, glow opacity). The generated inspector
  edits all of it, nested `Effect` lists included, with no new controls.
- **A grant holds its decoded aura.** `AuraSourceGrant` reads its aura through `ContentObject.Reference<AuraDefinition>`.
  `ContentWorkspace.TryResolve` already looks in the held tables first, and re-evaluation (the Actions plan's
  Decision 5) already re-decodes every held record naming a changed one. So once the Auras table is held, the Toxic
  Idol's and Torch's previews follow an aura as it is edited. The TODO asks for nothing more here.
- **Per-record checks exist.** `ContentChecks.ProblemsOf(AuraDefinition)` covers tags, markup and references.
- **References and code-held dependents.** `ContentReferenceIndex` already lists terrain (Lava, Holy Ground) and
  blueprints (the shrines, Radiant) as radiating their auras, and a grant as granting one. The disable dialog's
  "code" marker and Cascade's refusal cover them as they stand.
- **The read-only tab** (`AurasTab` on `RecordBrowserTab`) has sections by source (Terrain, Fixtures, Items and
  actions, Unused), a Source filter, a glow-swatch row and Aura Details.

### 2. What the code says against it

| Found | Consequence |
|---|---|
| The read-only tab lists the **catalog** (`AuraCatalog`). The catalog holds only the auras something names (`AuraContentRegistration`) | A new aura, or one nothing grants yet, would never be listed. `GameContent.Auras` lists every record |
| `ContentChecks.ProblemsOf` runs `AuraContentRegistration.ProblemsOf(catalog, namedAuras)`. That refuses a named aura that differs from the definition the **session's catalog** registered under its Guid | Once the Auras table is held, editing Torch Light makes the Torch spell, the Scroll of Torch and every other holder fail with "names an aura the session already holds another definition of". The catalog is stale by design in the Workshop: it holds the session's definitions, not the edits |
| `AuraCatalog.TryGetId`/`GetId` match the Guid exactly. `GameContent.TryLoadAura` follows a disabled record's replacement and returns the replacement, so the catalog registers the **replacement's** Guid. `TerrainAuraSources` and `EntityBuilder` then call `GetId` with the **old** Guid | Disable Lava's aura with a replacement and publish: as read, the game throws `KeyNotFoundException` the first time lava radiates. The same applies to a shrine or Radiant. Items and actions are unaffected, because a grant holds the decoded replacement |
| `IDetailsContent.Definition` is an `ActivatableDefinition`. `ContentEditingTab.DetailsContentOf` (Compare Previews, and the draft-to-master compare) requires an `IDetailsContent` | An aura has no `IDetailsContent`. `AuraDetailsWindow` builds its rows itself. This is the activatable-shaped part of the machinery |
| `ContentSession.TabTitleOf` maps only areas, `Items.jsonl` and `Actions.jsonl` | A broken line in `Auras.jsonl` opens nothing from the Error List |
| An aura tick applies every entry to each entity (`EffectSequence.Apply`). Nothing refuses an `AuraSourceGrant` or `TerrainChange` in an aura's `fx` (TODO.md "Aura content: refuse effect entries an aura tick can't place") | The inspector's Add makes adding either a two-click mistake |
| An aura's **power and size** belong to its source (an `AuraSourceGrant`, `TerrainAura`, `AuraGrant`), never to the aura | The TODO's first check, "change the Toxic Idol's aura power", is an edit to the Toxic Idol **item's** grant on the Items tab. That works today. The checks below are reworded to edit the aura itself |
| `AuraStressTest` (the `StressAuraCreaturePercent` benchmark) builds 42 `AuraDefinition`s in C# -- 14 kinds of effect at three sizes, Guids `...0900` up -- and registers them straight into the catalog. It is the only aura made outside content. Code names every other aura by Guid only (`BuiltInAuraIds`: terrain, the shrines, Radiant), as `BuiltInItemIds`/`BuiltInActionIds` name items and actions | Auras aren't all content the way items and actions are. The benchmark's are test-only and never pass the codec, the content checks or the Workshop. They go, and the benchmark picks from the content (Decision 9) |
| `AuraCatalog.Capacity` is 256 (a `byte` id). A build or a `Register` past it throws; `AuraContentRegistration.ProblemsOf` reports a record that would pass it. Nothing in the Workshop shows how near a table is | An author can't see the limit coming. New aura records can be added past it, and only the publish's trial build would refuse them (Decision 10) |
| The ExampleMod has no `Auras.jsonl` | A mod's aura, new or replacing master's, has never been through the Workshop |
| "Afterwards the data-driven plan's 'indented copy for reading' can go" | It was never built: Phase 1's notes say "No indented copy was added", and the exporter it belonged to was retired on 2026-11-14. There is nothing to remove, only the TODO sentence |

## Decisions

1. **The table opens every aura record, not the catalog.** `ContentEditingTable<AuraDefinition>` is built over
   `Session.Content.Auras` (every layer's winning record, decoded). Records that fail are opened by the table itself
   from master and Drafts, as for any table. It is built **first** in `BuilderTabs.Create`, before Actions and Items,
   because their grants decode through it. No look (`appearanceOf: null`): two auras may share a colour.
   - *Alternative:* keep the catalog and add unlisted master lines. Rejected: a mod's unused aura would still be
     missing.
2. **The Workshop checks a named aura against the held one, not the session's catalog.**
   - `AuraContentRegistration.ProblemsOf` takes a lookup (`Func<Guid, AuraDefinition?>`) in place of the catalog. The
     game passes the catalog, unchanged in effect. The Workshop passes `ContentWorkspace.TryResolve`.
   - In the Workshop every reference decodes through that same lookup, so the "different definitions under one Guid"
     rule can't fire on an edit. It still fires on what it exists for: a definition made in code.
   - The capacity part (256 auras) stays on the catalog's count plus the Guids it doesn't hold.
   - *Alternative:* skip the aura clash check in the Workshop. Rejected: one rule, one answer, everywhere.
3. **The aura catalog follows the content's replacements, as `Catalog<T>.Get` does.**
   - `AuraCatalog.TryGetId` resolves a Guid through the session's aura redirects (`GameContent.AuraRedirects`, given to
     the catalog when the build fills it) before matching. Terrain, blueprints and anything else holding a Guid then
     radiate the replacement.
   - Phase 0 starts with a failing test that reproduces the throw. If it doesn't throw, this decision shrinks to that
     test.
   - Terrain and blueprints stay code-held: Delete and Cascade are refused for Lava, Holy Ground, the shrines' and
     Radiant's auras. Confirm With Replacement works (that is what this decision makes true). "Terrain as content"
     lifts the terrain half.
4. **An aura's effects hold only entries an aura tick can apply: one placed `OnEachTarget`.**
   - `AuraContentValidation.ProblemsOf(aura)` refuses an entry whose `IEffectEntry.Placement` is anything else
     (`AuraSourceGrant`, `TerrainChange`, and any future `AtLocation` entry), at its field: "an aura's tick applies to
     each entity it reaches; an entry placed once or per tile means nothing there".
   - It runs in `ContentChecks` and in the build's content checks. That is the whole of TODO.md's "Aura content:
     refuse effect entries an aura tick can't place", which this plan deletes.
5. **Aura Details gets a details content, so Compare Previews works for auras. This is the machinery fix.**
   - `IDetailsContent` stops requiring an `ActivatableDefinition`. What the comparison reads from it becomes what is
     compared: the stats extracted from its effects and tags. Today that extraction is
     `ItemComparisonStatExtraction` over an activatable; an aura's are its effects, tags, and its Strength lines
     (magnitude and falloff).
   - `AuraDetailsContent` builds the Header, Effects ("Each tick") and Tags sections plus a Strength section, and
     `AuraDetailsWindow` hosts it as `ActionDetailsWindow` hosts `ActionDetailsContent`.
   - Better and worse marks: an aura's effect lines compare as an item's do. Magnitude, falloff and glow colour are
     marked changed only, never better or worse.
   - *Alternative:* make `DetailsContentOf` optional, and give the Auras tab no Compare. Rejected: the draft-to-master
     compare is most of what makes a draft safe to save, and auras are no different.
6. **Inline aura definitions: not built. Every aura stays a record, and a grant's Aura row offers "New aura".**
   - **Why not inline.** An inline aura's Guid would come from its content, so:
     - every edit would make it a different aura;
     - two holders with identical inline auras would silently become one aura, where the stronger wins. The Toxic Idol
       and Toxic Aura were given separate Guids precisely so they don't;
     - an inline aura couldn't be disabled, replaced or listed under Used By on its own.

     The 256-aura session cap would also be spent per variant.
   - **What inline would have bought** is authoring an action's aura without leaving the action. That comes from a
     generic **"New..." on a Reference row**:
     - it creates a record in the named table (that tab's `NewRecordFields`) and points the reference at it;
     - it is one undo step across both tables (`ContentWorkspace.ApplyStep`, as Cascade is);
     - it stays on the current tab.

     A scroll's Spell row gets it too.
   - This is recorded in IMPLEMENTATION-NOTES. `PLAN-aura-scaling.md`'s "Not built" entry is answered by it.
7. **A new aura is a name and a white glow with no effects.** That decodes and passes every check at once: a
   glow-only aura, like Light. The stand-in for an undecodable line writes the same.
8. **The ExampleMod gains auras** (`Definitions/Auras.jsonl`), each to exercise one path:

   | Record | What it is | What it tests |
   |---|---|---|
   | **Lantern, replaced** | Master's Guid, a green glow | A mod replacing a master aura: "replaced by ExampleMod" on the Auras tab, and the master Lantern action lighting green in a game with the mod |
   | **Example Chill** | A new aura: `Scaling` (was `Power`), `Linear`, a short `MovementSpeed` debuff `StatModifierGrant` with `RefreshFromAnySource` | A mod's own aura: listed "[ExampleMod]", read-only, with Used By |
   | **Example Chill Stone** (in `Items.jsonl`) | A toggle item granting Example Chill (power 6, size 3) | A mod item resolving an aura in its own layer, and its preview |

   `ModContentTests` and the Workshop's mod tests are updated for the new counts.
9. **Every aura is defined in `Auras.jsonl`. The benchmark's own auras are removed, and it picks from the content's.**
   Content drives the benchmark, never the other way round, so no aura exists only for a test.
   - `StressEffects()`, its 42 code-built definitions and their `...0900` Guid range (`GuidOf`, `AuraCount`) are
     deleted. No content record is added for the benchmark.
   - **What it radiates now:** each built creature still gets three aura sources, one small, one medium and one large
     (the same `BaseSizes`, powers and `StressAuraSizePercent` scaling). Its spawn seed picks each one's aura from
     **every aura the session's content holds** (`GameContent.Auras`: the winning, enabled record per Guid, in Guid
     order, `ContentGuid.FileOrder`, so a seed picks the same auras whatever was loaded first).
   - `AuraStressTest.Wire` registers every aura it can pick when the setting is on (12 today, well inside the limit).
     Since it names none by Guid, it has nothing to be code-held for, and the Workshop doesn't list it anywhere.
   - **The benchmark follows the content.** An aura added, edited or disabled in master changes what it stresses, as
     it would change the game. A content set with no auras gives the benchmark nothing to pick: it writes one
     `Console.Error` line and adds no sources, rather than failing the run.
   - **Its numbers change once.** The mix of effects is the shipped auras' now (burning, poison, healing, null zones,
     dread and five glow-only ones), not the old 14 kinds, so this phase's run is a new stress baseline, not an A/B
     against the old one. The skill's saved stress baseline is replaced and the reason recorded with it.
   - *Alternatives:* making the 42 master records (rejected in review: test-only content), or a content layer only the
     benchmark stacks (a second way for auras to be content).
10. **The 256-aura limit is shown above the list, and New is refused at it.**
    - The browser's title reads **"Auras 12/256"**: the aura records the Workshop holds that a game could register at
      once, over `AuraCatalog.Capacity`. Narrowed by a search or filter it reads "Auras (3 of 12) 12/256".
    - **What counts:** every record that isn't disabled or deleted, from master, the mods and Drafts:
      - a draft counts, because it is one publish from master;
      - a mod record replacing a master one counts once;
      - a disabled record doesn't count, because the catalog registers its replacement, never it.
    - **New is refused at the limit.**
      - A table may have a capacity: `ContentEditingTable`'s optional `capacity`, from `AuraCatalog.Capacity` for
        auras, none for the other tables.
      - The workspace decides (`ContentWorkspace.NewRefusal`, beside `DeleteRefusal` and `DisableRefusal`).
      - The New button is disabled with the refusal as its tooltip: "The game holds at most 256 auras in a session;
        disable or delete one to add another."
      - Insert reports it on the status line, and Decision 6's "New..." on a Reference row asks the same refusal.
      - **Enable** is refused the same way at the limit.
    - **What it can't see:** a save's crafted auras (`ContentStore.CreatePersistent`) are added during play, so a
      session can still reach the limit with fewer than 256 records. `AuraContentRegistration.ProblemsOf` keeps
      refusing a crafted aura past it, as today. The counter's tooltip says so.

Settled by the code, with no choice in it:
- Mod records are read-only, and a mod-replaced master record is edited as master's.
- Disable, Enable, Replacement and Cascade are the workspace's. Nothing about them is aura-specific.
- A published item or action can't name an aura that is only a draft (the existing reference rule).
- **Definitions are fixed per session.** The Workshop's session rebuilds after a save. A running game keeps what it
  loaded, so an edit shows in the next game started.

## The design

| Piece | Where | What |
|---|---|---|
| `AuraContentRegistration.ProblemsOf`, `ContentChecks` | Game | Decision 2: a lookup in place of the catalog |
| `AuraCatalog` | Game (`Auras`) | Decision 3: Guids resolved through the content's aura redirects |
| `AuraContentValidation` | Game (`Auras`) | Decision 4: entries placed once or per tile refused in an aura's effects |
| `IDetailsContent`, the stat extraction, `ComparisonLineStyles` | Presentation (`UI/Details`) | Decision 5: what is compared, not an activatable |
| `AuraDetailsContent`, `AuraDetailsWindow` | Presentation | Decision 5 |
| `ContentEditingTable<AuraDefinition>`, `AurasTab` on `ContentEditingTab` | `Builders` | Decisions 1 and 7, the tab. `AuraBrowserSections` reads documents |
| `GameInspectorSource` | `Builders/Editing` | The Workshop's `ContentChecks` given the workspace lookup (Decision 2); the "New..." button on a Reference row (Decision 6) |
| `ContentWorkspace` | `Builders/Editing` | "New..." from a Reference row as one step across two tables (Decision 6) |
| `ContentSession` | `Workshop/App` | `Auras.jsonl` problems open the Auras tab |
| ExampleMod `Auras.jsonl`, `Items.jsonl` | Mods | Decision 8 |
| `AuraStressTest` | Game (`Auras`) | Decision 9: its own auras removed; three per creature picked from the content's |
| `ContentEditingTable` capacity, `ContentWorkspace.NewRefusal`, `RecordBrowserTab`'s title and New button | `Builders/Editing`, `Builders/Browsing` | Decision 10 |

## Phases

Each phase ends with the game and the Workshop running, then stops for testing before the next.

### Phase 0 -- Game: replacements reach terrain and blueprints; aura effect placement

Built and checked in game 2026-12-08. As built, and where it differs from what follows:
- The throw was real: `AuraReplacementTests` failed with `KeyNotFoundException` for Lava (terrain) and the Healing
  Shrine (a blueprint) before the fix. `AuraCatalog.AddRedirect`/`TryGetId` now follow the content's aura redirects,
  added by `AuraContentRegistration.RegisterAll` before it registers anything.
- `AuraContentRegistration.ProblemsOf(auras, heldDefinitionOf, named, heldBy)`; `ContentChecks` takes an optional
  `heldAuraOf` and offers `ResolvingAurasThrough(lookup)` for the Workshop (Phase 1 passes the workspace's).
- `AuraContentValidation` (Auras): only an aura's own entries are checked -- a nested entry (inside a `ChainedEffect`)
  is applied per target, as its chain is. The message names "effects each tick", so `ContentProblemLocator` finds the
  field. `EffectContentValidationTests`' aura-naming-an-aura case now nests its grant in a `ChainedEffect`.
- `AuraStressTest`: `PickableAuras` is `GameContent.Auras` in `ContentGuid.FileOrder`; each creature's three picks are
  **three different auras** (a later pick steps past an earlier one), since an entity may hold one unkeyed source of an
  aura. Differs from Decision 9: with no aura in the content, `Wire` **throws** rather than writing a line -- Game has
  no console output, and a benchmark that radiates nothing would report numbers that measure nothing.
- `AurasAreContentArchitectureTests`: no `new AuraDefinition(` anywhere under `DungeonCrawlerWorld/`.
- `BuiltInTestModules.Build` takes optional content layers; `TestContent.Auras` lists master's.
- New stress baseline (headless Release, 3 runs, same world each): 8.15 ms a frame, `AuraSystem` 5.70, saved as
  `Log/phase-benchmarks/20261208-165425.json`; recorded in IMPLEMENTATION-NOTES "Aura scaling" and the skill.

1. A test disabling Lava's aura with Holy Ground's as its replacement, in a built session over a map with lava: it
   reproduces the throw (Decision 3). Then the catalog follows the redirects.
2. `AuraContentRegistration.ProblemsOf` takes a lookup (Decision 2). The game passes the catalog.
3. `AuraContentValidation` and its place in `ContentChecks` and the build (Decision 4). TODO.md's "Aura content:
   refuse effect entries an aura tick can't place" deleted.
4. `AuraStressTest`'s own auras removed; it picks each creature's three from the content's auras (Decision 9). The
   skill's saved stress baseline replaced.

**Tests:**
- Lava's aura disabled with a replacement: lava radiates the replacement, glows its colour, and applies its effects. The
  same for the Healing Shrine (a blueprint) and Radiant (a part).
- An aura holding an `AuraSourceGrant` or a `TerrainChange` fails its check at that entry, and fails the build.
- Every master aura passes.
- The clash check, given the catalog, still fails two code-made definitions sharing a Guid.
- `BuiltInModulesTests`, Determinism and `WorldGenerationIndependenceTests` pass, unchanged.
- No `new AuraDefinition(` outside codecs and tests: an architecture test, as `WholeCatalogReadsArchitectureTests`
  holds catalog reads.
- With the stress setting on, every aura a creature is given is a content record, and each creature holds one small,
  one medium and one large source. The same seed gives every creature the same three auras, whatever order the content
  was loaded in.
- With the setting off, the session holds exactly the auras it held before this phase.
- With content holding no auras, the benchmark adds no sources and writes its one line.

**Check (game):**
- Run the aura stress benchmark headless (`phase-performance-testing`,
  `-ExtraArguments "--setting=AurasModule.StressAuraCreaturePercent=100"`) and save it as the new stress baseline.
  Expect `AuraSystem` to stay the largest share of frame cost; record its ms/frame beside the old baseline's in
  IMPLEMENTATION-NOTES, with the reason they differ.
- Run it windowed with the stress setting: expect creatures glowing in the shipped auras' colours (lava orange, poison
  green, the null zones' and Dread's).
- Nothing else is visible: no content disables an aura yet.

### Phase 1 -- The Auras tab edits; Compare Previews for auras

Built and checked 2026-12-08. As built, and where it differs from what follows:
- `IDetailsContent` gives `ComparisonStats(mode)` in place of `Definition`/`Preview`: each content says what its lines
  are (Item and Action Details through `ItemComparisonStatExtraction.Extract`, unchanged).
- `AuraDetailsContent`: Header (the swatch), Effects (Strength, then Each tick), Description (new: the record has one,
  and the Workshop edits it), Tags. `StrengthLines`/`FalloffText` moved here from `AuraDetailsWindow`, which now only
  hosts the content. Strength lines are comparison lines with no value, so they line up and are never marked: there
  is no "changed" mark, so magnitude and falloff are never better or worse, and a changed one reads only as its text.
- `AurasTab` derives `ContentEditingTab`; the table opens `GameContent.Auras`, built and evaluated before Actions and
  Items. Sections read `ContentWorkspace.RecordsNaming` (held records as they are now, then the session's index), so
  `AuraBrowserSections.Build` takes the naming kinds per Guid. Filters: Magnitude, Falloff, Effects (any of).
- The limit: `IContentEditingTable.Capacity`/`CountTowardCapacity`, `ContentWorkspace.NewRefusal` (Enable reads it
  too), `RecordBrowserTab.NewRecordRefusal` (the New button disabled with it as its tooltip, Insert to the status line)
  and `BrowserTitleSuffix` (" 12/256", also after "(3 of 12)"). Duplicate is refused at the limit too. **Differs:**
  UIEngine has no tooltip on a window title, so the note on crafted auras is in the New button's tooltip.
- `ContentWorkspace.Checks`: the session's checks resolving named auras through `TryResolve`, rebuilt with the
  session; every table's checks use it.
- After the first look: `AuraMagnitude.Power` renamed `Scaling` (the opposite of `Flat`; the content's default, so no
  line changes). An entry its tick can't place is an error at the entry the moment its type is chosen, decoded or not:
  `ContentEditingTable`'s `treeProblemsOf` (the aura table's `AurasTab.TickPlacementProblemsOf`, reading
  `AuraContentValidation.PlacementOfEntryType`), and the same message from the decoded check isn't listed twice.
- ExampleMod: **differs** from Decision 8 -- there is no `MovementSpeed` target, so Example Chill is a
  `MovementLockFrames` debuff (+50%, 2 s, fixed duration), and it is `Flat`: a stat modifier's amount is never scaled by aura power, so `Scaling` would show "Effects scale with its strength" falsely. Lantern's green is (64, 224, 96).

1. `IDetailsContent` without an activatable, `AuraDetailsContent`, and `AuraDetailsWindow` hosting it (Decision 5).
   Item and Action Details and the in-game Comparison window are unchanged.
2. The table over `Session.Content.Auras`, built first; `AurasTab` on `ContentEditingTab`, with the read-only tab
   removed (Decisions 1 and 7):
   - **Sections:** as today, by what puts the aura in the world, read from the documents (a new aura goes under
     Unused).
   - **Filters:** Source (as today), Magnitude (Scaling, Flat), Falloff (Linear, None), and Effects ("Has effects",
     "Glow only").
   - **Row:** the glow swatch.
   - **Compare:** through `AuraDetailsContent`.
   - **Limit:** the title's count over 256, and New refused at the limit (Decision 10).
3. The Workshop's checks resolve named auras through the workspace (Decision 2).
4. `ContentSession` maps `Auras.jsonl` to the tab.
5. The ExampleMod's auras and the Chill Stone (Decision 8), and their tests.

**Tests:**
- Every shipped aura opens as a master document and writes back to its own line byte for byte.
- One changed field publishes as one changed line.
- A new aura decodes with no problems, and so does the stand-in for a broken line.
- An aura that nothing names is listed under Unused.
- The title reads "Auras 12/256" over master, and 13/256 with the ExampleMod (its Lantern replaces master's and counts
  once; Example Chill is new).
- With 256 counted: New is disabled with its refusal, Insert puts the refusal on the status line, and Enable of a
  disabled record is refused.
- A disabled record doesn't count toward the limit; a draft does.
- Editing the Poison aura's falloff re-evaluates the Toxic Idol's document. The Idol's definition holds the new aura
  before any save, and has no problems (Decision 2).
- An aura given an `AuraSourceGrant` entry goes to Drafts with Decision 4's problem.
- Compare Previews of an aura with a draft: two columns, the Each tick lines lined up.
- The Workshop opens the ExampleMod's records with the right labels: Lantern replaced, Chill "[ExampleMod]".

**Check (Workshop):**
- Select Lava: expect the inspector, and Aura Details reading "Each tick: Burning..." and "Strength fading to the edge
  of its reach".
- Select the Poison aura and set Falloff to None. Open the Items tab: expect the Toxic Idol's Item Details to show it,
  with no problem in the Error List. Ctrl+Z.
- Change Poison's glow colour, then Ctrl+S: expect a line in `Drafts/Auras.jsonl` and master unchanged. Play: expect
  the Idol's glow unchanged in the game.
- Publish it: expect `git diff` to show one line of `Auras.jsonl` and none of `Items.jsonl`. Play, switch the Idol on
  (Admin Mode's item list): expect the new colour. Revert and publish.
- Add an `AuraSourceGrant` to Light's effects: expect an error at that entry. Publish: expect it in Drafts. Revert
  All, Save All.
- New: expect "New aura" listed under Unused and decoding at once. Compare against master: expect "Not in master" in
  that column. Delete it.
- Expect the list's title to read "Auras 12/256", and 13/256 after New. Hover New: expect its tooltip to mention
  crafted auras.
- Filters: Glow only, Falloff None: expect Radiant Steady alone.
- Hand-break a line of `Auras.jsonl` and restart: expect an Error List line that opens the Auras tab at its stand-in.
  Revert the file.
- With the ExampleMod installed: expect Lantern "replaced by ExampleMod" and editable, Example Chill "[ExampleMod]" and
  read-only. Game with the mod: cast Lantern and expect a green light. Hold the Chill Stone near a goblin and expect
  it slowed.

### Phase 2 -- Disabling across tables, "New..." from a reference, and the wrap-up

Built and checked 2026-12-08. As built, and where it differs from what follows:
- **"New..."** is a button between a reference row's picker and its revert (`FieldEditorDescription.ActionLabel`,
  `FieldRow.ActionRequested`), offered by `IContentInspectorSource.NewRecordOffer` for every held table that makes
  records (`ContentNewRecords`, moved from the tabs onto the table, so the workspace can make one for another tab) and
  disabled with the refusal as its tooltip at the auras' limit. `ContentWorkspace.CreateReferenced` makes the record
  and points the reference as one step; undo now puts a step's records back last first, so the new record outlasts
  the reference while it is undone. A reference held as a list element doesn't get it: only a field row does.
- **After the checks** (user, 2026-12-08): "New..." now opens the new record's own tab with it selected and its name
  field focused, rather than staying put. A searchable picker (`SearchableChoiceField`: every reference and the
  Replacement row) now draws the list arrow, as every field that opens a list does.
- **After the checks** (user, 2026-12-08): "New..." now opens the new record's own tab with it selected and its name
  field focused, rather than staying put. A searchable picker (`SearchableChoiceField`: every reference and the
  Replacement row) now draws the list arrow, as every field that opens a list does.
- **Disabling Poison can't Cascade.** The Toxic Idol names it, and blueprints give the Idol as loot in code, so
  Cascade is refused naming them; Confirm With Replacement is the way. The plan expected Cascade offered; the test and check below say so now.
- **Tests:** `AuraCrossTableTests` (the three below, and "New..." refused at the limit) and two `ContentInspectorTests`
  pressing the real button on the Torch's Aura row.

1. "New..." on a Reference row, one step across two tables (Decision 6).
2. The checks below, as `Workshop.Tests/Editing` cases over a copy of master, as the Actions plan's Phase 3 did.
3. Wrap-up.

**Tests:**
- "New..." on the Torch spell's grant creates an aura, points the grant at it, and undoes as one step on the Actions
  tab.
- Disabling Poison lists the Toxic Idol under its dependents (Cascade refused: code gives the Idol as loot). Confirm With Replacement (Toxic) leaves the Idol's line
  unchanged and its definition holding Toxic.
- Disabling Lava's aura lists Lava terrain as "code", with Cascade refused and Replacement offered.

**Check:**
- Disable the Poison aura: expect the dialog to list the Toxic Idol, and Cascade refused naming the blueprints that give
  the Idol as loot. Cancel.
- Disable it again with Confirm With Replacement, picking Toxic. Publish, Play, switch the Idol on: expect the Toxic
  aura's glow and poison around it. Enable Poison and publish: expect `git diff` on `Auras.jsonl` empty.
- Disable Lava's aura: expect Lava terrain under "Can't be disabled here", Cascade off. Confirm With Replacement,
  picking Holy Ground. Publish, Play, walk to lava: expect Holy Ground's glow and healing over it, and nothing thrown
  (Decision 3). Enable and publish.
- Actions tab, Torch: press "New..." on its grant's Aura row. Expect the Actions tab to stay open with the grant naming
  "New aura", and the Auras tab listing it under Items and actions. Ctrl+Z once: expect both gone.

**Wrap-up:**
- IMPLEMENTATION-NOTES "Workshop content editing": the Auras tab as the third user; details content not activatable;
  "New..." from a reference. A short "Auras as edited content" section for Decisions 2-4 and 6.
- CLAUDE.md: the Workshop paragraph ("the Items, Actions and Auras tabs edit"). In the Auras section, the replacement
  rule (Decision 3) and the placement rule (Decision 4).
- TODO.md:
  - "Workshop: edit Auras" deleted.
  - `PLAN-aura-scaling.md`'s inline-definitions line answered by Decision 6.
  - "Terrain as content" told that terrain auras are the last code-held aura dependents besides blueprints.

## How the Actions tab does it differently

Every difference is listed so it stays a decision, not drift.

| | Actions tab | Auras tab, as planned | Why |
|---|---|---|---|
| Records opened from | The catalog's definitions | Every content record (`GameContent.Auras`) | The aura catalog holds only named auras (Decision 1) |
| A limit | None | 256, shown in the title; New and Enable refused at it | The aura id is a `byte` (Decision 10) |
| Built in `BuilderTabs.Create` | Before Items | First | Actions and items decode through it |
| A new record | Name, glyph, a Direct activator | Name and a white glow | Nothing else is required (Decision 7) |
| Look and the same-look warning | Glyph, colour, sprite | None; the row is a glow swatch | Two auras may share a colour |
| Browser filters | Type, Timing, Core | Source, Magnitude, Falloff, Effects | Each table's own |
| Preview | Action Details, no user | Aura Details, from the definition alone | An aura has no user either |
| Compare Previews | `ActionDetailsContent` | `AuraDetailsContent`, with the details content no longer activatable-shaped | Decision 5 |
| Code-held dependents | Blueprints' `UsesActions` and grants | Terrain's and blueprints' auras | Neither is content yet |
| What a replacement means | The catalog redirect plus grants keyed by the resolved id | The aura catalog's redirect, new in Decision 3 | Terrain and blueprints hold Guids |
| Fields that can't be set | None | Entries placed once or per tile in `fx` | Decision 4 |

## Order against other plans

- **After `PLAN-workshop-edit-actions.md`** (done). Its re-evaluation is what makes previews follow an aura.
- **Independent of "Auras granted by spells: Intelligence scaling and spell tags".** That changes what a grant does,
  not what an aura record holds.
- **Before "Terrain as content".** That plan would make terrain's aura a `Reference` field and lift its code-held
  refusal, and it reuses Decision 3.
- **Before "Workshop: edit map areas".** That is the next tab, and the first that isn't a JSON Lines table.

## Not built by this plan

- Inline aura definitions (Decision 6 says why).
- Editing an aura's power or size on terrain or blueprints: those are C# until terrain and blueprints are content.
- Spell scaling of aura size, and spell tags on aura effects (their own TODO entry).
- A live map preview of an aura in the Auras tab. The Map tab draws terrain auras over a real build, which is enough
  for now.

## Bookkeeping

- TODO.md's "Workshop: edit Auras" points here until Phase 2's wrap-up deletes it.
- Memory: a project memory once the decisions are confirmed, and again when the plan lands.
