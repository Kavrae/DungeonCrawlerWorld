# Workshop: edit sprites and retire SpriteManifestBuilder

Plans the TODO.md entry "Workshop: edit sprites and retire SpriteManifestBuilder". It builds on the editing tabs and
reopens none of their decisions:
- `PLAN-workshop-edit-items.md`, `PLAN-workshop-edit-actions.md`, `PLAN-workshop-edit-auras.md` and
  `PLAN-terrain-as-content.md`: the workspace, drafts, Publish, Disable, the generated inspector and Used By;
- `PLAN-workshop-draft-to-master-compare.md`, `PLAN-workshop-browser-filters.md` and
  `PLAN-workshop-browser-row-symbols.md`: Changes, revert, Compare Previews, the browser's filter and markers.

IMPLEMENTATION-NOTES "Workshop content editing" has the list for adding an editing tab, and Phase 1 follows it.

Written 2026-12-11 from a read of the code. **The brief: the Sprites tab is an editing tab like the other four** --
the same drafts, Publish, layout and colours -- and where that and parity with the WinForms tool disagree, the tab
follows the other tabs. The manifest's file format and data change where that needs them to.

**Status:** confirmed 2026-12-11. Decisions 1, 2 and 4-12 accepted as first written; Decision 3 revised the same day
(sprites are referenced by Guid, as every other content reference is), with Decisions 9-11 and the phases following it.
Phase 1 tested 2026-12-12: Decisions 13-15 and Phase 1b accepted the same day ("Revision after testing Phase 1",
below the Decisions), with the WinForms tool deleted in 1b rather than Phase 3. Phase 1b built and tested 2026-12-12; **its revisions (below 1b) built the same day, awaiting
its checks.**

**The measure:** once this lands, a sprite is edited exactly as an item is. It is a record of a table, saved to Drafts
with Ctrl+S, published with Ctrl+Shift+S, undone step by step, compared with master, disabled with a replacement, and
listed in Used By. `Cadence/Tools/SpriteManifestBuilder` is gone, and nothing names it.

## What the code says today

### 1. Already in place, at no cost to this plan

- **The read-side rules are shared.** `SpriteManifestValidation` (what the game refuses, with its messages),
  `SpriteEntryRules` (spans and misfits), `SpriteLinkLayout`, `SpriteLinks`, `SpriteReach` and the cell transforms
  (`SpriteManifestCell.RotatedClockwise`, `MirroredHorizontally`, `CanQuarterTurn`) are all in SpriteFormat.
- **The drawing is done.** `Cadence/Workshop/Sprites` has the sheet (`SpriteSheetView`: grid, cells marked, zoom and
  pan), the placement preview with its footprint and reach box, and the link preview. All draw through the sprite
  effect, in `SpritesTabPalette`'s colours over `WorkshopColors`.
- **One undo log, one save path, any table.** `ContentEditingTable<T>`, `ContentEditingTab<T, TPreview>`,
  `ContentWorkspace` and `ContentSaver` edit any table that has a codec. A tab is about forty lines plus its preview.
- **The browser takes an extra window.** `RecordBrowserTab` has an optional details window
  (`CreateDetailsWindow`/`ShowInDetails`) beside the inspector and the preview, and a tab may widen its preview
  (`PreviewWidth`).
- **Engine references nothing.** `Engine.csproj` has no package or project references, so SpriteFormat can build on
  `Engine.Content` and still not reference FNA. Game never references SpriteFormat, and still won't.
- **The sprite picker exists.** `GameInspectorSource` offers the resolver's sprite names on a sprite field, and draws
  the appearance icon above it, for items, actions and terrain (`AppearanceTypeNames`).

### 2. What the code says against it

| Found | Consequence |
|---|---|
| The manifest is **one JSON array** (`Content/SpriteManifest.json`) in SpriteFormat's own model, read and written by `System.Text.Json` with no codec and no schema | The editing machinery needs a table: Guid ids, one line per record, a codec whose `ContentSchema` the inspector is generated from. None of that exists for sprites |
| Entries are **keyed by name**. `SpriteEntryView.Id` is a Guid derived from the name, only for the Error List | A rename is a new entry. The workspace keys records by table and Guid (`ContentRecordKey`) |
| Everything **names a sprite by its name**, and some names are computed: content's `"sp"` fields (items, actions, terrain, `ContentField.OptionalText`), blueprints' `AppearanceFacet` in code, a loot box's `"{base}-{Rarity}"` (`LootboxCatalog.SpriteNameFor`), the flying shadows' linked set (`Shadows`), Presentation's own icons (menu commands, held effects, characteristic icons) and UIEngine's (`IconElement`, `Button.SetIcon`) | Every other content reference is a Guid (`ContentField.Reference`: auras, terrain, a scroll's spell). Sprite names are the one reference by text: invisible to the schema walk, broken by a rename, and computed in places. About 30 files in Game, Presentation and UIEngine name one (Decision 3) |
| **Content types are declared by modules** (`IModule.DeclareContentTypes`), and modules are Game, which never references SpriteFormat | The sprite codec can't be declared by a module. The workspace's inspector reads `Workspace.Types`, which is the session's registry today |
| A publish is **checked by a trial build** of the game over master (`ContentSaving.TrialBuild`) | The game build never reads sprites, so a trial build can't refuse a sprite. Sprites need a check of their own at publish |
| The Workshop reads the manifest **from its output copy** (`Program.cs`: `AppContext.BaseDirectory`), while every other table is read from the source tree's master | An edit published from the Workshop would not be what the Workshop reads next |
| The WinForms tool's **model is mutable editing state** (`EntryPart`: options, variant sets, tints and chances in parallel lists, span, placement), turned into an entry only at save | The editing tabs hold a record as its JSON and decode it after every edit. A second model beside the JSON would be a second source of truth |
| The read-only Sprites tab is **engine-side** (`Cadence/Workshop/Sprites/SpritesTab`), and the editing machinery is **game-side** (`Builders/Editing`) | An editing Sprites tab on that machinery is game-side. Another game on Cadence keeps the drawing and editing pieces, but not a ready-made tab (Decision 6) |
| The tool deletes **several entries at once**; no editing tab selects several records | Decision 12 |

## Decisions

1. **Sprites take drafts: the manifest becomes a content table.** This settles the TODO's "Decide first".
   - Ctrl+S writes every changed sprite to `Definitions/Drafts/Sprites.jsonl`, never touching master. Publish writes
     master. The game reads master only, so a half-made linked set sits in Drafts until it is done, as an unfinished
     item does.
   - An entry that breaks a rule of `SpriteManifestValidation` can still be saved, to Drafts, with the reason. It can't
     be published. Unfinished linked sets (empty slots) are still allowed in master, as today: the game treats an empty
     slot as a miss, so publishing one is not an error.
   - *Alternative:* save straight to the manifest, as the WinForms tool does. Rejected: it would make the Sprites tab
     the one editing tab with no Drafts, no Publish and no compare with master, which is the opposite of the brief.
2. **The format: `Definitions/Master/Sprites.jsonl`, written by a codec in SpriteFormat.** `SpriteManifest.json` goes,
   with no reader for it (the project has no releases or dependents).
   - SpriteFormat gains a project reference to Engine, for `Engine.Content` and `Engine.Json`. Game still never
     references SpriteFormat. `SpriteFormat_ReferencesOnlyTheRuntime` becomes "references only Engine". The reason for
     the old rule was the WinForms tool, which this plan deletes.
   - A header line, then one compact record per line, defaults omitted, Guids base64url, enums by name, in Guid order
     (`ContentGuid.FileOrder`), as every table. `SpriteManifestEntry`, `SpriteManifestPart` and `SpriteManifestCell` stay
     the model: the codec reads into them and writes from them, and they lose their `System.Text.Json` attributes.
   - The record (codec `SpriteContentCodecs.SpriteCodec`; a part's codec reads both the entry's own fields and `top`):

     | Key | Field | Kind |
     |---|---|---|
     | `id` | Guid | required |
     | `n` | Name | text, required, unique in the table |
     | `c` | Cells | list of cell, an empty linked slot written as `null` |
     | `ppt` | Pixels per tile | optional integer, absent = stretch to footprint |
     | `px`, `py` | Pivot | optional integers, absent = bottom-centre |
     | `lk` | Linking | enum, `None` omitted |
     | `cs`, `rs` | Span the part was authored at | integers, 0 omitted |
     | `vw` | Variant set chances, percent | optional list of integers |
     | `top` | A wall's top | optional object: the part fields above |

     A cell: `sh` sheet path (relative to `Spritesheets`), `x`/`y` column and row, `w`/`h` cell size in pixels,
     `cs`/`rs` span (0 omitted), `rot`, `fh`, `fv`, and `tn` tint (`ContentFieldKind.Color`).
   - *Phase 0 verifies* that a content list can hold `null` elements. If it can't, an empty slot is written as `{}` and
     read as empty, and the table above says so.
   - *Alternative:* keep the JSON array and teach the workspace a whole-file table. Rejected: every per-record feature
     (a line in place, Changes per record, a draft per record, Disable) would need a second path.
3. **A sprite is referenced by its Guid, everywhere, as every other content reference is.** The user chooses by name;
   what is stored is the Guid.
   - Each record has an `id` like every table. The conversion derives it from the name (as `SpriteEntryView.Id` does
     today), so the conversion is reproducible.
   - **The name is a label.** `n` stays unique across the table, so pickers and the browser can tell sprites apart: a
     second record with a name already used is an error at its `n` field (a cross-record problem,
     `RefreshCrossRecordProblems`). Renaming is an ordinary edit and touches nothing that names the sprite.
   - **Content:** the sprite field of items, actions and terrain becomes `ContentField.Reference("sp", "Sprite",
     Sprites)`. The inspector gives it the `Reference` row every reference has: a picker by name, "New..." and the
     appearance icon. Master and the ExampleMod are rewritten in the same change, and the owning modules' content
     versions go up (Core, Terrain), with no reader for the old text form, as terrain's keys went.
   - **A reference to a sprite no layer holds fails its record** at its file, line and column, as a reference to a
     missing terrain or aura does. The game build reads the Sprites table's index (Guids and redirects only, nothing
     decoded: `ContentLayers.IndexTable`) to check them; Game still never references SpriteFormat. *Phase 0 verifies*
     the seam: a reference to a table no module declares a codec for. A sprite missing from what was loaded at run time
     (left out for breaking a rule) still draws its glyph.
   - **Code names sprites through named constants, never a Guid literal**:
     - `BuiltInSpriteIds` (Game, as `BuiltInAuraIds`) for what game definitions and systems name: blueprints'
       appearances, the flying shadows' set, loot boxes;
     - `PresentationSpriteIds` (Presentation) for the game's own interface icons: menu commands, held effects,
       characteristic icons;
     - the Workshop's own icons beside the Workshop code that draws them.
   - **What holds a sprite name today holds a Guid:** `SpriteName` on `ActivatableDefinition`, `TerrainDefinition`,
     `EntityAppearance` and `LootboxTypeDefinition` becomes `SpriteId` (`Guid?`); `SpriteComponent`'s per-instance
     override holds a Guid (a component meaning already persisted by Guid); `SpriteManifestResolver` resolves a Guid
     with a seed, following a disabled sprite's redirect; UIEngine's `IconElement` and `Button.SetIcon` take a Guid;
     `ContentSpriteNames`/`MissingSpriteCheck` become `ContentSpriteIds`/by Guid.
   - **Loot box rarity tints stop being computed names.** A loot box type names one sprite per rarity
     (`LootboxTypeDefinition.SpriteIds`, by `LootboxRarity`), and the default type's are `BuiltInSpriteIds`
     constants (`LootboxCommon`, ...). `LootboxCatalog.SpriteNameFor` goes. A tinted variant is still its own sprite
     record, as CLAUDE.md requires.
   - **The transition is accepted as rough.** Blueprints and map areas still name sprites from code (through the
     constants) until "Blueprints as content" and "Workshop: edit map areas" turn them into `Reference` fields with
     pickers. Until then the constants are what a reader sees, and Used By lists them as code (Decision 9).
   - *Alternative (first draft):* keep names as the reference, renaming across namers in one step. Rejected at review:
     it is the one text reference among Guid references, and computed names would keep sprites outside the schema
     walk.
4. **Sprites are presentation content: a table the game build never decodes.** It reads only the table's index, to
   check content's sprite references (Decision 3).
   - The codec is declared by the host, not by a module: the Workshop adds `SpriteContentCodecs` to the registry its
     workspace and inspector read (`ContentWorkspace.Types` becomes the session's types plus the Workshop's
     presentation types), and the game shell reads the table through SpriteFormat alone. *Phase 0 verifies* the seam
     in `ContentTypeRegistry`: a declaration from outside the module list, with its own owner name and version in the
     table header (`"ver": {"Sprites": 1}`).
   - Because no trial build reads it, a table can say how it is checked at publish (`IContentEditingTable.PublishCheck`,
     null for the game's tables, which keep the trial build). Sprites check each record with
     `SpriteManifestValidation.FindProblem` and the table for duplicate names. A failing record goes to Drafts with its
     reason, exactly as a record the trial build fails.
   - Not a save layer, and not read from mods yet: a save never crafts a sprite, and a mod's sprites need a mod's own
     sheets folder first (see "Not built").
   - *Alternative:* a module in Presentation declaring it. Rejected: modules are Game's, and the game build has no use
     for sprite definitions.
5. **Disable, Delete and Duplicate are the other tabs'**, with one difference: no Cascade.
   - Disable writes `off` (and `rep` for a replacement) into the record, an undo step, as everywhere. The resolver
     follows a disabled sprite's replacement, as `Catalog<T>.Get` does, so a sprite can be retired
     in favour of another without touching what names it.
   - Disabling a sprite that is named asks between a replacement and none (the namers draw their glyph). Cascade is not
     offered: a missing sprite fails nothing, so there is nothing a namer needs disabling for (the table says so,
     `IContentEditingTable.OffersCascade`).
   - Delete follows the existing rule: a draft freely, a published sprite only while nothing names it (Decision 9).
6. **The tab is an editing tab, game-side; the pieces stay engine-side.**
   - `Builders/Sprites/SpritesTab : ContentEditingTab<SpriteManifestEntry, SpriteDetailsWindow>`. Its table is built
     first in `BuilderTabs.Create`, since the other tabs' icons read sprites (Decision 10).
   - **Layout, as the other tabs:** the browser on the left, the inspector, then Sprite Details as the preview. The
     sheet is the tab's details window (`CreateDetailsWindow`), between the browser and the inspector, and takes the
     width left over. *Checked in game at 1920x1080 and at the IDE's minimum size; if the four columns don't fit, the
     sheet and Sprite Details share one column split by a `SplitPane`.*
   - **Browser:** sections Options, Linked sets and Walls (the kinds of `SpriteEntryView`); the row's look is the sprite
     itself; the filter is Kind (any of) and the existing Show only choices (`ContentRecordState`), with "Has warnings"
     for misfits and missing sheets; the row markers are the shared ones (`ContentRecordMarkers`).
   - **Sprite Details** (`SpriteDetailsContent`, an `IDetailsContent`, so Compare Previews and the compare with master
     work): the summary (`SpriteEntrySummary`), the placement preview with its 1x1-3x3 footprint choice, and the link
     preview. Comparison stats: kind, cells, pixels per tile, pivot, footprint reach.
   - **Colours:** `SpritesTabPalette` over `WorkshopColors` for everything drawn on the sheet and in the previews (face
     and top outlines, misfits, the selected slot, the pivot, the reach box); `WindowPalette` and the editing tabs'
     chrome for everything else. No colour is chosen in the tab.
   - **Engine-side, in `Cadence/Workshop/Sprites`:** the drawing (`SpriteCellDrawer`, `SpriteSheetView` gaining its
     gestures, the previews) and the editing rules moved from the tool (Decision 7). The read-only engine tab
     (`SpritesTab`, `SpriteEntryFilters`) goes. Another game on Cadence gets a ready-made Sprites tab when the editing
     machinery moves engine-side ("Not built").
7. **The record is the model; a gesture is an edit.**
   - Every gesture on the sheet or in the slot grid is a function from the part as it is to the part as it will be
     (`SpritePartEdits`, in `Cadence/Workshop/Sprites`, with no UI in it), written back into the record's JSON
     through the codec and applied through `Table.Apply`: one `ContentEditStep` each. Undo, Redo, Changes, revert and
     the unsaved marker then work with no sprite-specific code.
   - What is left of `EntryPart` is view state, never saved and never undone: which part is being edited (face or
     top), the selected slot, the selected variant set, the selected options, the sheet shown and its cell size, the
     background shade. It is kept per record while the IDE runs, so reselecting a record keeps its place.
   - `SlotFiller` and `EntryRules`' gestures move unchanged in behaviour, from `System.Drawing` types to the tab's own
     (`Point`/`Size` become small records). Fill empty slots and Copy to slots are one step each.
   - *Alternative:* move `EntryPart` as it is and write the entry on each change. Rejected: two models of one record,
     and undo would have to snapshot the second.
8. **The inspector shows the fields; the sheet places the cells.**
   - The inspector is generated from the schema, as every tab's. Name, Pixels per tile, Pivot, Span and Chances are
     rows, each with its revert and change bar. The cells are a list, closed by default, each cell's sheet, position,
     size, turn, flips and tint a row: rarely typed, always correct, and the compare with master names a moved cell
     exactly.
   - The tab's inspector source (`SpriteInspectorSource`) adds decorations:
     - **Kind** (Options, Linked set, Wall) at the top: changing it is one step that reshapes the cells (options to an
       empty set, a set to its filled slots as options, a wall's face and top), as the tool's kind box does;
     - **the slot grid** above a linked part's cells: pick a slot, then click or drag on the sheet to fill it; the
       variant sets as a row of tabs with their chance and tint (`ColorField`), Add and Remove set; Clear slot, Copy
       to..., Fill empty...;
     - **Turn, flip and tint** for the selected options or slot: one step for all of them; a quarter turn of a
       non-square cell is refused at that cell with the tool's message, and the rest turn.
   - Copy to... and Fill empty... are `ModalDialog`s with the tool's choices.
   - Pivot by click: a "Set pivot" toggle over the placement preview; a click there writes `px`/`py`, one step.
9. **Used By comes from the schema walk, and from declared code users.** The index (`ContentReferenceIndex`) lists, for
   a sprite:
   - every content record whose `sp` reference names it (items, actions, terrain), as "draws it": the walk finds them
     as it finds an aura's or terrain's users, with no sprite-specific code;
   - code-held users, declared beside the code as terrain's are (`TerrainUsed`): each `BuiltInSpriteIds` and
     `PresentationSpriteIds` constant's users ("Blueprints (code)", "Loot boxes (code)", "Interface (code)"). An
     architecture test fails code that names a constant without listing it, as `TerrainIsContentArchitectureTests`
     does. These refuse Delete, as code users of terrain do.
   - A sprite's Uses is empty. The "already used" warning (the same pixels in another entry) is a Warning on the cell,
     naming the other sprites, as the tool's label does today.
10. **The Workshop draws what is held; the game draws what is published.**
    - The Workshop reads the source tree's master (fixing today's read of the output copy) and builds its
      `SpriteManifestResolver` from master plus every held sprite that differs from it, rebuilt when the Sprites
      table's `ProblemsVersion` moves. Item icons, Terrain Details, the Map tab's previews and the sprite picker show an
      unsaved edit at once, as an aura edit shows on terrain before it is saved.
    - The resolver is swapped between frames (`SpriteSheetService.ReplaceSprites`), so nothing holds a stale one; a
      cached terrain image whose sprites changed is invalidated (`MapRenderer.InvalidateTerrain`).
    - The game shell reads its output's master as today (`Content.csproj` copies `Sprites.jsonl` with the other master
      tables); Play from the Workshop passes `--master-content=`, which now covers sprites too.
11. **Picking a sprite: Select.** The sprite field on items, actions and terrain is a `Reference` row (Decision 3): its
    picker lists sprites by name and stores the Guid, and "New..." makes a sprite as for any reference. It also gains a
    "Select..." button beside the appearance icon (`FieldEditorDescription.ActionLabel`, as "New..." is), for choosing
    by looking:
    - it opens the Sprites tab in pick mode with the field's sprite selected; the command bar shows **Select**, disabled
      until a sprite is selected, and **Cancel**;
    - in pick mode the tab works as always: new, edit, delete, before choosing;
    - Select writes the sprite's Guid into the field as one step in the one log and returns to the tab and record it came from
      (`TabNavigator.RequestOpenRecord`), the field focused; Cancel returns with nothing changed;
    - Select is refused, with its reason, on a disabled or deleted sprite.
12. **One record at a time.** Delete, Disable and Publish act on the selected record, as on every tab. The tool's
    delete-several goes; selecting several records is a browser feature for every tab, TODO.md's "Multi-select in
    lists and the Workshop" (Engine, High).

## Revision after testing Phase 1 (accepted 2026-12-12)

Testing Phase 1 showed the tab is the other tabs' in form but not usable for sprites. Each cell carries its sheet's
grid (`w`/`h`) as if it were the cell's own, so one sheet's size is repeated in every cell drawn from it and can
disagree between them. And Sprite Details describes the whole sprite when the work is on one cell at a time.

The data supports moving the grid to the sheet. Every sheet in master is read at exactly one cell size: 16x16 for
twelve sheets, 24x24 for the Player's and 32x32 for the Goblin's. So the conversion is exact.

13. **A sheet is a record of its own, and its grid is its cell size.** A new table, `Sheets.jsonl`, one record per
    PNG under `Spritesheets`:

    | Key | Field | Kind |
    |---|---|---|
    | `id` | Guid | required (the conversion derives it from the path) |
    | `p` | Path, relative to `Spritesheets` | text, required, unique in the table |
    | `w`, `h` | Cell width and height in pixels | integers, 16 omitted |

    - A cell names its sheet by Guid (`sh` becomes a `Reference` to Sheets) and keeps its column, row, span, turn, flips
      and tint. `w`/`h` leave the cell. A cell's pixels are its sheet's cell size times its span.
    - Changing a sheet's cell size re-reads every cell on it, which is what fixing a wrong grid should do. Used By
      lists the sprites it affects before the change is published.
    - **A Sheets tab, beside Sprites, edits them.** Browser: the sheets by path. Inspector: path and cell size.
      Preview: the whole sheet with its grid drawn. Used By: the sprites drawing from it. New offers the PNGs under
      `Spritesheets` that no record holds yet. Delete works only while nothing draws from the sheet. Disable is not
      offered: a sprite is retired, a sheet is just unused.
    - The game reads both tables: `SpriteManifestResolver` takes the sheets with the sprites, and `Content.csproj`
      copies `Sheets.jsonl`. A cell naming a sheet no record holds is an error at that cell, the same check as Phase 1's
      sprite rules (so the sprite stays in Drafts).
    - *Alternatives.* A file beside each PNG (`Grass.png.json`) has no drafts, no undo and no Used By. Keeping `w`/`h`
      on the cell but editing them only from the sheet pane's toolbar keeps the duplication this decision removes.
    - The deferred "grid margin and offset" ("Not built") become two more sheet fields whenever a sheet needs them.
14. **Sprite Details is about one cell, the selected cell.**
    - **What selects a cell:**
      - in the inspector, clicking or focusing any field inside a cell;
      - in Sprite Details, the ‹ › arrows beside "Cell 2 of 5";
      - in the sheet pane, clicking a marked cell.

      All three set one selection, kept per record while the IDE runs.
    - **Sprite Details shows:**
      - the placement preview drawing that cell;
      - the cell's own lines: sheet, column and row, span, its size in pixels, turn and flips, tint;
      - under them, what belongs to the whole sprite: kind, pixels per tile, pivot, reach, the link preview, the summary.
    - **The sheet pane** shows the selected cell's sheet, every cell of the sprite marked, and the selected one in its
      own colour (`SpritesTabPalette`).
    - **For a linked set,** the selection is a slot ("Slot N+E, set 1"), and the link preview marks it.
    - **Compare Previews and the compare with master** line up the whole-sprite lines and each side's selected cell.
    - *Alternative:* every cell's preview stacked in Sprite Details. Rejected: a wall's top alone is sixteen slots.
15. **The inspector says less, and the cells are its last section, closed.**
    - The part's authored-at span (`cs`/`rs`) and the variant chances move under a closed "Advanced" heading. They
      are authoring aids the sheet gestures of Phase 2 set, not values to type.
    - A cell's Sheet row is a picker of sheets by path (the `Reference` row, with "New..." making a Sheets record).
    - Cells stay listed for exact edits and for Changes, but closed by default. The sheet pane (Phase 2) is where they
      are placed.

## Phases

### Phase 0 -- SpriteFormat: the Sprites table replaces SpriteManifest.json

1. Record a baseline: a screenshot of a seeded start (`--seed=7`) with the Inventory and the Map tab's starting area
   open, and the resolver's answer (entry, cell) for every name the content declares and every manifest name.
2. SpriteFormat references Engine. `SpriteContentCodecs` (Decision 2) with its schema; the model loses its JSON
   attributes. The null-element check (Decision 2).
3. The registry seam for a declaration from outside the modules, with its owner and version (Decision 4).
4. `Master/Sprites.jsonl`, written once from today's manifest by a throwaway test (ids derived from the names), then
   `SpriteManifest.json` deleted. `Content.csproj` copies it with master.
5. `SpriteManifest.Load` reads the table (`ContentLayers` over master only), leaving out a failing or duplicate record
   with its problem as today, and recording disabled records' redirects; `SpriteManifestResolver` follows them.
   `UiEngineBootstrapper` and both exes name the table, not the file. The resolver keeps a by-name lookup for this
   phase only, so nothing that names a sprite changes yet.
6. The Workshop reads the source tree's master table (Decision 10, first half).

**Tests:**
- Every resolver answer equals the baseline.
- `ContentCodecTests`-style round trip: every master sprite reads and writes to the same bytes; master is canonical in
  file order.
- A record breaking each `SpriteManifestValidation` rule is left out with the same message as today; a duplicate name
  is left out after the first.
- A disabled sprite resolves to its replacement; one disabled with none draws its glyph.
- `SpriteFormat_ReferencesOnlyTheRuntime` holds the new rule.

**In game:** the same screen as the baseline screenshot; walls join, shadows draw, loot boxes keep their rarity tints.

**As built (2026-12-11):**
- The baseline is the resolver's answers alone (every loaded entry: placement, linking, spans, weights, each part's
  cells with their effective spans, turn, flips and tint, and the problems), dumped before and after by a throwaway
  test: identical, 141 lines. No screenshot (CLAUDE.md: look, don't capture), so the look is the in-game check.
- Engine gained what the table needed: `ContentField.ListOfOptional` with `ContentWriter`/`ContentObject.ListWithEmpties`
  (an empty slot is `null` in its place; a field must say it allows them), `OptionalIntegerList` (variant weights),
  and `IContentTypeOwner` with `ContentTypeRegistry.ForOwners` -- types declared by something other than a module,
  under its own name. `SpriteManifest.Types` is the Sprites owner's registry alone.
- Codec details: a cell's `w`/`h` are omitted at 16; its tint is a `Color` field, packed RGBA with white meaning none,
  and a tint that isn't `#RRGGBB(AA)` can't be written (validation refuses it on load first). The table is written
  whole in `ContentGuid.FileOrder`; within the file the last line for a Guid wins.
- **Redirects are by Guid, not name**: a disabled record isn't decoded, so it has no name to redirect from.
  `SpriteManifest.TryGetEntry(Guid)` follows `Redirects` (a cycle is a miss); the resolver, still by name this phase,
  doesn't see them -- they take effect when Phase 0b moves it to Guids. A disabled sprite's name simply isn't loaded.
- `SpriteManifest.Parse(json)` is `Read(text, fileName)` (a table) and `FromEntries` (a list, checked the same way);
  `UiEngineBootstrapper` takes the table's path. GameShell reads its output's master copy or `--master-content=`'s;
  the Workshop, its Sprites tab and the WinForms tool the source tree's master.
- The WinForms tool keeps an existing entry's Guid and derives a new one's from its name (`SpriteManifestEntry.IdFor`).
  It reads only enabled records and writes the whole table, so it would drop a disabled line -- accepted, since
  nothing disables a sprite until Phase 1 and the tool is retired in Phase 3.
- `SpriteFormat_ReferencesOnlyTheRuntime` is `SpriteFormat_ReferencesOnlyTheRuntimeAndEngine`.

### Phase 0b -- Sprites referenced by Guid

1. `BuiltInSpriteIds` and `PresentationSpriteIds`, one constant per sprite code names, written from the converted
   table's ids (Decision 3).
2. Content: `sp` becomes a `Reference` to the Sprites table in the item, action and terrain codecs; content versions
   bumped; master and the ExampleMod rewritten by a throwaway test (each name to its Guid); the game build checks the
   references against the table's index (the seam Phase 0 verified).
3. Code: `SpriteName` becomes `SpriteId` on the definitions, blueprints' appearances, `SpriteComponent` and loot box
   types (one sprite per rarity, `SpriteNameFor` gone); Presentation's and UIEngine's icons take Guids; the resolver
   loses its by-name lookup; `ContentSpriteIds` and `MissingSpriteCheck` by Guid.
4. The Workshop: the sprite field's `Reference` row (picker by name, the appearance icon; "New..." once Phase 1 makes
   the table edited); `GameInspectorSource`'s name dropdown goes.
5. The code-held users declared (Decision 9) and their architecture test; no Guid literal for a sprite outside the
   constants (an architecture test, as terrain's).

**Tests:**
- Every resolver answer, now asked by Guid, equals Phase 0's baseline asked by name.
- A record naming a sprite Guid no layer holds fails at its file, line and column; one naming a disabled sprite draws
  its replacement.
- Each loot box type and rarity draws the tinted sprite it drew before.
- Entity snapshots save and restore a `SpriteComponent` override by Guid.

**In game:** the same screen as the baseline screenshot again; the Inventory's icons, the hotbar, held-effect icons and
the menu commands' icons unchanged.

**As built (2026-12-11):**
- **The reference check runs over the indexes, at build time, not as each record decodes.** `sp` is a `Reference` to
  the Sprites table (actions, items, terrain; ActionsModule, InventoryModule and TerrainModule content version 2,
  headers rewritten through the codecs). `GameContent` indexes the Sprites table with every other
  (`HasSprite`: index only, a disabled sprite resolving to its replacement), each record's summary carries its
  `SpriteId`, and `SpriteReferenceValidation.EnsureHeld` (in `GameBuildPass`, after the terrain check) fails each
  master or mod record naming a sprite no layer holds at its file, line and the value's column (the record's own
  `JsonSourceMap`), naming its layer -- a by-id game decodes nothing for it. A collecting build (the Workshop) reports
  them and keeps the records. A save's record, and one made in a session, are held to it by `ContentChecks`
  (`spriteExists`). A build without TerrainModule doesn't read terrain for it.
- Content naming sprites the table never held -- Dodge, Power Attack, Quick Attack, Wand -- lost its `sp` (they drew
  their glyphs already); so did the Tome items (code: "Tome") and Tiny's characteristic icon. Status effect icons had
  a computed `StatusEffect-{type}` name with no record: they are glyphs (`SpriteId: null`) until art is made.
- **Code-held users** are lists beside the constants, by who draws: `BuiltInSpriteIds.UsedByBlueprints`,
  `UsedByLootboxes`, `PresentationSpriteIds.UsedByTheInterface`. `SpritesByGuidArchitectureTests` holds every file
  naming a constant to its folder's list (Game/Blueprints, Game/Modules/Lootboxes, Presentation), every constant to
  some list, and no sprite Guid as a literal anywhere else under `DungeonCrawlerWorld/`. The shadows' set moved to
  `PresentationSpriteIds` (only the map renderer draws it).
- Loot box types hold one sprite per rarity (`LootboxTypeDefinition.SpriteIds`, `SpriteIdFor`; the default
  `BuiltInSpriteIds.Lootboxes`), the six records the table already had.
- The Workshop's sprite row is the generic Reference picker: `GameInspectorSource.ReferenceChoices` lists the loaded
  manifest's entries by name (`SpriteManifestResolver.Entries`) until Phase 1 holds the table, and
  `ContentWorkspace.Exists` asks the session's index. The name dropdown (`TextChoices`) is gone, and the duplicate
  sprite warning reads "This sprite is also used by ...".
- The resolver is by Guid only (`Contains`, `TryGetFirst`, `FirstOrNull`, `TryGetForEntity`, `TryGetTerrainSprites`);
  a retired Guid is entered under its replacement's entry at construction. Presentation's per-name sprite caches went
  with the names. The baseline comparison is `TryGetFirst_EveryShippedEntry_IsItsFirstCell`, asked by each entry's
  Guid (the table's Guids are its names' `IdFor`, so the shipped answers are Phase 0's).
- Tests: `SpriteReferenceTests` (index, file/line/column, build stops, record checks), the resolver's disabled sprite,
  every rarity's sprite, `MissingSpriteCheckTests` by Guid (the built-ins miss none now),
  `EntitySnapshotTests.ASpriteOverride_IsSavedByItsGuid_AndRestoresTheSameSprite`, and the Workshop's sprite
  Reference row.

### Phase 1 -- The Sprites tab on the editing machinery

1. `ContentEditingTable<SpriteManifestEntry>` built first in `BuilderTabs.Create`, with `PublishCheck` and
   `OffersCascade` (Decisions 4-5), the duplicate-name cross-record problem, and `ContentNewRecords` (a new sprite: a
   name and no cells, an Options entry -- saved as a draft until it holds a cell).
2. `SpritesTab`, `SpriteDetailsWindow` and `SpriteDetailsContent` (Decision 6). The sheet as the details window, still
   showing marks only.
3. The inspector over the schema (Decision 8, rows only). `ContentWorkspace.Types` adds the presentation types.
4. Used By and the warnings (Decision 9), and Delete refused for code-held sprites.
5. The resolver following held edits (Decision 10).
6. The engine-side read-only tab and `SpriteEntryFilters` deleted; the App stops adding it.

**Checks:**
- Change Grass's pixels per tile in the inspector: the placement preview, a Terrain tab row and the Map tab's preview
  follow before saving; Ctrl+S writes `Drafts/Sprites.jsonl`; Publish writes one line of master; Undo walks it back.
- Changes lists the edit; revert puts it back; Compare Previews shows master and unsaved side by side.
- Rename a sprite an item uses: the item still draws it and its Sprite row shows the new name; nothing else changes.
- Lava's sprite lists Lava (terrain) in Used By, a blueprint's lists "Blueprints (code)", and Delete is refused for a
  code-held sprite.
- Disable Grass with Dirt as its replacement: grass cells draw Dirt's sprite in the game after Publish.
- A record left with a reach problem stays in Drafts with the tool's message in the Error List.

**As built (2026-12-11):**
- No `PublishCheck`: the game's rules are the record's checks (`SpriteRecordProblems.ChecksOf`), so a failing sprite
  has errors and stays in Drafts through the path every table already has. A new sprite with no cells is held there by
  a check too. Duplicate names and the misfit/missing-sheet warnings go through a new table hook,
  `crossRecordProblemsOf`.
- `ContentTypeRegistry.WithOwners` copies the session's registry and adds the Sprites owner; the workspace makes it
  per session.
- The sheet is the details pane right of Sprite Details (where `RecordBrowserTab` places one), not between browser and
  inspector: Sprite Details 380 wide, the sheet 480, the inspector the rest.
- Lava has no sprite, so the Used By check reads Grass (terrain) instead.
- The Map tab's preview makes its renderer again when the manifest changes, rather than `InvalidateTerrain`, since
  the renderer keeps the shadows', loot bag's and terrain cells' resolved sprites.
- Tests: `Workshop.Tests/Editing/SpritesEditingTests` (the engine tab's `SpriteEntryFiltersTests` went with it).

### Phase 1b -- Sheets as records; Sprite Details per cell

**Fixed while testing Phase 1** (2026-12-12; not part of 1b, listed so the checks below can rely on them):
- **Enable drew the replacement still.** `IconElement` resolved its sprite once, when it was configured. It now looks
  the sprite up again whenever `SpriteSheetService.SpritesVersion` moves. That was the cause, not Enable.
- **Undo didn't undo an added cell.** A required text field with no value yet was given `default(FieldValue)`, whose
  `Text` was null. The row then always found "typed text" to put back, and every Ctrl+Z stopped there. `FieldValue.Text`
  is never null now. This affected every tab, wherever an added element has a required text field.
- **The sheet pane was off-screen.** The inspector's width never left room for a details pane.
  `RecordBrowserTab.HasDetails` makes it do so.

1. **The Sheets table** (Decision 13):
   - SpriteFormat's `SpriteSheetRecord` and its codec;
   - the conversion of master: one record per sheet path, its size from the cells, and the cells' `sh` rewritten to
     Guids with their `w`/`h` dropped;
   - `SpriteManifest` reading both tables, and `SpriteManifestValidation` checking a cell's sheet;
   - `Content.csproj` copying `Sheets.jsonl`, and GameShell and the Workshop loading it.
2. **The Sheets tab:** browser, inspector, the whole-sheet preview with its grid, New from the unregistered PNGs, and
   Used By. `HeldSprites` builds from both tables, so a size change shows at once.
3. **The cell selection** (Decision 14):
   - the selection itself, set by any of its three places;
   - Sprite Details rebuilt around it;
   - the sheet pane's selected-cell colour;
   - the comparison lines.
4. **The inspector** (Decision 15): the Advanced heading, the cells closed by default, and Sheet as a picker.

**Tests:**
- the conversion is exact: every sprite draws the same pixels before and after, through `SpriteManifestResolver`;
- a cell naming a missing sheet is an error at that cell;
- a sheet's size change moves its sprites' drawn rectangles;
- Delete is refused for a used sheet;
- the cell selection follows each of its three places, and is kept per record.

**Checks:**
- The Sheets tab lists fourteen sheets: Player's at 24x24, Goblin's at 32x32, the rest at 16x16.
- Change Dungeon_Tiles to 32x32: Grass and the stone wall change in the Sprites tab and on the Map tab at once. Undo
  puts them back.
- Select Grass's third cell in the inspector: Sprite Details says "Cell 3 of N" and previews it, and the sheet pane marks
  it in the selected colour. The arrows and a click on the sheet pane move the selection the same way.
- Open a wall's top: the selection reads as a slot, and the link preview marks it.
- Add a cell, then Undo: it goes in one step (the fix above).
- Disable Grass with Dirt, publish, Enable, publish: the browser row and the terrain draw Grass again (the fix above).

**As built (2026-12-12):**
- **The tool went first.** `Cadence/Tools/SpriteManifestBuilder` was deleted here, not in Phase 3: it wrote cells with
  sizes, so it could only have been kept by teaching it the Sheets table. Phase 3's step 2 is done but for the epic,
  which keeps its history.
- **Geometry takes the sheet.** `SpriteManifestCell` holds the sheet's Guid, position, span, turn and tint, nothing else;
  every size question is asked with the `SpriteSheetRecord` (`SourceRectangleOn`, `PlacementFor(cell, sheet)`,
  `HeightRows(sheets)`, `CanQuarterTurnOn`), found through `SpriteSheets.SheetOf(cell)`. `SpriteManifest.Read`,
  `Load` and `FromEntries` take the sheets; a cell on a sheet no record holds leaves its sprite out with a problem naming
  the sheet's Guid.
- **The conversion.** Master and Drafts were rewritten once (the Sprites header now version 2): fourteen sheets, Player's
  idle sheet 24x24, the Orc's 32x32, the rest 16x16. All 104 cells were checked to draw the same rectangle before and after.
- **Sprites follow sheets through references.** `sh` is a `Reference` to the Sheets table, so the workspace's
  `ReevaluateRecordsNaming` re-checks every sprite on an edited sheet; `HeldSheets` caches the held `SpriteSheets` on the
  table's `ProblemsVersion` and `HeldSprites` rebuilds on either version.
- **The Sheets tab** is a `ContentEditingTab<SpriteSheetRecord, SheetDetailsWindow>` grouped by folder. New is a menu of
  the unregistered PNGs at the cursor (`SpritesheetFiles`); Delete is refused while any sprite draws from the sheet,
  Disable always.
- **The selection** is `SpriteCellSelection` (Cadence/Workshop/Sprites), kept per record by `SpritesTab`. The inspector's
  focus moves it only when the focused path changes (`InspectorFocusedPath`, `SpritesTab.CellAt`), so the arrows and a
  click on the sheet stay where they put it.
- **The inspector** gained `IContentInspectorSource.StartsClosed` and `GroupOf`, both defaulting to nothing; Sheet is a
  picker because it is a reference, with no extra code.
- **Tests:** the format, file, resolver, placement and wall tests build cells through `TestSpriteSheets` (Tests.Support);
  new ones check the checked-in sheets (canonical, every cell on one), a cell on an unknown sheet, a sheet's size change
  and its Undo, Delete and Disable refused for a used sheet, the selection's order, wrap and description, `CellAt`, and
  a list that starts closed and an Advanced group in the inspector.

### Phase 1b revision -- after testing 1b (2026-12-12)

The user tested 1b and asked for the following, all built the same day and awaiting checks:
- **Long names.** The browser's folder headings are one line, cut with "...", with the full heading as their tooltip.
  The Sprites sheet pane's title and sheet choice show file names, with the full paths in the choice's tooltip.
- **Command bar.** At four columns, the Changes Only checkbox, Compare and Delete overlapped. Every browser's commands
  now wrap onto as many rows as the inspector's width needs, the view options right-aligned on the last row (or a row
  of their own). This was taken as the "two columns of header controls" asked for, done for every tab.
- **Sprite Details** is only the name, the cell arrows (now both one width) and the previews: the Cell and Sprite
  sections, the description and the problems are gone, since the inspector shows them. A click on a piece of either
  preview selects that cell (`CellClicked`).
- **Compare** is no longer on the details preview's title bar, in every tab; the command above the inspector stays.
- **The cell picker.** Below Id and Name, after the sprite's Linking, the inspector draws every part's cells as tiles,
  a face's and a wall top's alike (`SpriteCellPicker` through the new `IContentInspectorSource.PickerFor`). A click
  picks a cell, whose fields are built under the picker; "+" adds one. The cell lists are no longer shown as lists
  (`IsShownByPicker`), so the "top" heading is gone. Going to a field inside a cell picks it (`FocusingField`), which
  replaces following the inspector's focus each frame. A part's Linking comes before its cells. `StartsClosed` no
  longer applies to sprites.
- **Sheets** has no Sheet Details window and no preview column. The sheet is drawn in the inspector beneath its fields
  (`SheetInspectorSource`). New opens the system's file picker at Spritesheets, filtered to PNG, for one or more files
  (`FileOpenDialog`, over SDL's). Each file under the folder not yet a sheet is added, all in one undo step; any other
  is named on the status line.

### Phase 1b revision 2 -- after testing the revision (2026-12-12)

Built the same day, awaiting checks:
- **Inspector width.** Rows were built at the inspector's width when the record was first shown, before the window
  reached its full size, and kept it until something rebuilt them. They now rebuild whenever the width changes.
- **A picker per part, laid out by use.** Each part's cells sit under that part's own Linking: the face's at the root,
  the top's under Top. A linked part's variant sets are laid out by where each slot is used, as the WinForms builder
  did. A line under each heading says whether a tile picks a cell at random or by its neighbours. Linking's tooltip
  explains None, Horizontal and Cardinal, and Top's says it has its own Linking.
- **Sheets.** A sheet can be named, and its row menu offers Copy Location and Open Location. The Sheets tab comes
  before Sprites. The Workshop now reads sheets from the source tree's `Content/Spritesheets`, not the build's copy, so
  New, Copy Location and Open Location name the repository's files.
- **TODO:** tags for sprites, sheets, map areas, auras and terrain, with every tab filterable by tag (Medium).
- **Then (same day):** row markers move clear of the scrollbar in every browser; Linking's tooltip is a bold-led paragraph
  per kind; status messages fade after a few seconds and stay on one line.
- **Then (same day, again):** tooltip markup uses the engine's `[b]` tags; a linked part's variant set chances are
  percent fields on the sets in the picker (one changed, the rest shared in proportion, always 100:
  `SpriteInspectorSource.Rebalanced`), and New variant set below the sets copies the last as one step; Advanced is gone --
  a cell's spans are Width and Height, defaulting to 1 and showing 1 (written as absent), and the part's are Expected
  width and height, optional (none: what most cells have) and overriding nothing, beside its other fields; a hint's
  "None:" is bold on its own line, as "Unset:" is; slot tiles' tooltips are a bold-led line per fact; every sprite, cell and sheet field has a short tooltip, and an
  unset field's "Unset:" is bold, after an empty line, under the hint.

### Phase 2 -- Editing on the sheet

1. `SpritePartEdits`, `SlotFiller` and the gestures moved (Decision 7), with their tests in `Workshop.Tests`.
2. The sheet's toolbar: the sheet (a Sheets record, type-ahead), the span and the background shade. The cell size is
   the sheet record's (Decision 13), shown and not edited here.
   Click places a span-sized option or fills the selected slot; drag places exactly the dragged
   cells; a click inside an option removes it.
3. The decorations: Kind, the slot grid and variant sets with chances and tints, Turn/flip/tint, Copy to..., Fill
   empty..., Set pivot (Decision 8). Wall face and top as the part choice.
4. Each of these one undo step, its field focused on Undo where it has one.

**Tests:** each gesture as a part edit (options placed and removed, spans, misfits marked, slots filled, fill and
copy with mirror and turn choices, a quarter turn refused per cell, chances split on add and remove, tints per set);
each gesture one step that Undo reverses exactly.

**Checks:**
- Re-create Grass from nothing under a new name: its line differs from Grass's only in `id` and `n`.
- Build a wall from nothing (face options, top as a 16-slot set, Fill empty with mirrors), publish, and lay it with
  Admin Mode's wall command after pointing a terrain at it.
- Add a tinted variant set to a linked part: the Items tab's icon for an item using it shows it without restarting.
- Undo a Fill empty in one step.
- Quit with unsaved sprite edits and be asked; Play with unpublished ones and be asked.

**Built (2026-12-12), awaiting checks.** As planned, with these differences:
- A click on a marked cell on the sheet selects it (Decision 14, which came later) instead of removing it. Shift+click
  places a cell there anyway, and the cell actions under each part's picker hold Remove.
- The toolbar's span is view state per sprite, never saved.
- The decorations live where the inspector already shows each part:
  - Kind is a list above Linking.
  - Each set's tint is a colour field on its heading, which tints every piece in the set.
  - The selected cell's actions sit under its picker: Turn right/left, Mirror L-R/T-B and Remove, plus Copy to... and
    Fill empty... (dialogs) for a linked part.
  - Set pivot is a button on Sprite Details' footprint row. While it is pressed in, a click on a piece in the
    placement preview sets that part's pivot. It is refused without Pixels per tile.
- An empty slot can be selected, so the sheet fills it.
- Every gesture is a `SpritePartEdits` function from the sprite to the sprite it makes, or a refusal.
  `SpritesTab.ApplyEdit` writes the result through the codec as one undo step.

### Phase 3 -- Picking a sprite; retiring the tool

1. Select... on the sprite field, and the Sprites tab's pick mode (Decision 11).
2. ~~Delete `Cadence/Tools/SpriteManifestBuilder` and its solution entry. Stop naming it in CLAUDE.md, the epic,
   SpriteFormat's and `SpritePlacementMath`'s comments, `SpriteFormat.csproj`'s and `Content.csproj`'s notes.~~ Done in
   Phase 1b; the epic keeps its history.
3. Bookkeeping (below).

**Checks:**
- From an item, Select..., make a new sprite in the Sprites tab, Select it: the item names it, the icon shows it, one
  Undo takes the name back off the item (the new sprite stays, a step of its own).
- The same from an action and a terrain.
- Build and run the solution, the game and the Workshop with the WinForms project gone.

## Order against other plans

- After `PLAN-terrain-as-content.md` (built), so terrain's sprite field gets Select with the others.
- Before "Blueprints as content" and "Workshop: edit map areas", which inherit sprite `Reference` fields and replace
  the code users of `BuiltInSpriteIds` with records.
- Before "Workshop: edit map areas": its palettes pick terrain whose looks are sprites, and its previews already follow
  held edits.
- Independent of "Blueprints as content". Until then, blueprints' sprites are code-held users (Decision 9).

## Not built by this plan

- **Mods' sprites.** A mod's `Definitions/Sprites.jsonl` as a layer needs the mod's own sheets folder and sheet paths
  relative to it. The table is ready for it.
- **The editing machinery engine-side,** which would give another game on Cadence a ready-made Sprites tab.
- **Selecting several records** in a browser, for Delete, Copy and Paste on every tab: TODO.md's "Multi-select in
  lists and the Workshop".
- **Pickers for blueprints' and map areas' sprites.** They stay named through `BuiltInSpriteIds` until "Blueprints
  as content" and "Workshop: edit map areas" make them `Reference` fields (Decision 3).
- **Animation entries, grid margin and offset** (memory: "Sprite builder deferred features").
- **Unused-sprite warnings.** Code-held users make "nothing names it" only as good as their declarations; left until
  blueprints are content.

## Bookkeeping

- TODO.md: "Workshop: edit sprites and retire SpriteManifestBuilder" deleted; a short entry for mods' sprites.
- IMPLEMENTATION-NOTES:
  - "The Workshop Sprites tab (read-only)" becomes "The Sprites tab": the table, drafts (the answer to "Decide first"),
    the record as the model, gestures as steps, pick mode;
  - "Workshop content editing": the Sprites tab is the fifth user, and the first table outside the game build
    (`PublishCheck`, presentation types);
  - "Tall sprites, wall faces and tops, and the sprite manifest": the manifest is `Sprites.jsonl`.
- CLAUDE.md:
  - SpriteFormat references Engine, and its codec is the format; "Cadence/Tools/SpriteManifestBuilder" goes from the
    engine-root list and the Sprites tab sentence;
  - Presentation's paragraph: `UiEngineBootstrapper` loads the Sprites table; a sprite is resolved by Guid
    (`BuiltInSpriteIds`, `PresentationSpriteIds`); a loot box names a sprite per rarity, not `"{base}-{Rarity}"`;
  - "Game only names sprites (`SpriteName` on definitions)" becomes `SpriteId`, and the UIEngine sentence "a sprite by
    name, else a glyph" becomes by Guid;
  - "Content": master includes `Sprites.jsonl`;
  - the Workshop paragraph: the Sprites tab edits, with Select from a sprite field.

**Then (same day).**
- Kind became a property row like Linking (`ContentInspectorChoice`).
- Each filled tile got a close button that removes it.
- The turn and mirror buttons were dropped, since the cell's Turn and Flip fields are the same edit; with them went
  Remove.
- The picked cell's heading lost Move and Delete; reordering waits on TODO "Drag-and-drop reorder" (Medium).

**Phase 3 built (2026-12-13), awaiting checks.**
- **Select... on the row, not the icon.** Select... sits on the sprite reference row itself, after New..., rather than
  beside the appearance icon. A row's action is now a list (`FieldEditorDescription.Actions`).
- **Generic pick mode.** It is built for any table: an editing tab leads with Select and Cancel while a pick waits on
  it. Only sprite references offer Select... for now.
- **Opening with no sprite.** A field naming no sprite opens the Sprites tab as it was left.
- **Bookkeeping done:**
  - TODO's entry is gone, with a "Mods' sprites" entry in its place.
  - The notes' "The Workshop Sprites tab" is now "The Sprites tab".
