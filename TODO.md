### Stances and Toggles
Stances: a set of toggle actions that boost one specialty while weakening another. 
Add a visual element to toggle actions/items to indicate when they're toggled on. Compare a rotating inner-fade glow to industry standard.
Stance 1 = Power Stance = Lower charge up times for delay actions in exchange for longer global cooldowns.
Stance 2 = Mage Stance = Improved magic effects at the cost of melee. 
Stances wait on a reversible `StatModifierGrant`: a toggle may only hold what it can take back when it is switched off (`ToggleContentValidation`), and a permanent stat modifier can't be yet.

# Long-Term TODOs

Non-urgent architectural items worth revisiting later. Organized by layer (Engine, Game, Presentation,
Global), each split High/Medium/Low priority. Landed work lives in `IMPLEMENTATION-NOTES.md`, not here
-- cross-referenced by name where a still-open item depends on it.

## Engine

### High Priority

#### Loading icons (2026-12-22)

A loading icon wherever the player or the Workshop's user waits, first in the Workshop: a tab that takes too long to
open shows one in its place until it is ready.

- **What Windows does.** Its guidance gives no single number for when an icon appears. It says people notice anything
  over 1 second, work of 2 seconds or more needs progress feedback, and usually quick work starts with a busy pointer
  and changes to a progress bar once it passes 5 seconds
  ([progress bars](https://learn.microsoft.com/en-us/windows/win32/uxguide/progress-bars),
  [progress controls](https://learn.microsoft.com/windows/apps/design/controls/progress-controls)).
- **Proposed from that:** nothing under 1 second, so quick tabs never flash; a spinning icon in the tab from 1 second;
  a progress bar, or text saying what is loading, past 5 seconds where the amount of work is known.
- **What it needs first:** a tab opens inside one frame today, so nothing can be drawn while it does. Its slow work
  (reading tables, building rows and previews) has to move to a worker or be spread over frames, with the tab showing the
  icon meanwhile and closing or switching away still working.
- **The control** is UIEngine's (the "progress bar and busy indicator" under missing controls below), so the game can use
  it too.

#### Workshop: search and filter fast in large lists (2026-12-22)

Searching or filtering a long list is slow. The Sprites tab, with about 1,800 records, is the example to measure and
fix against; the Sheets tab is about as long.

- **Likely cause, to confirm by measuring first:** `RecordBrowserTab.RebuildRows` closes every row element and makes one
  for each record listed, on each applied search, filter change or other rebuild, whether or not the row is in view.
- **Rows only for what is in view:** the list keeps the matching records and makes, or reuses, just the rows its height
  shows plus a few, as `ListView` draws its own rows. Scrolling, Up/Down/Page/Home/End, the pinned selected record,
  section headings and the row symbols and tooltips work as they do now.
- **Matching:** keep each record's searchable text and filter values until that record changes, and narrow the previous
  result when a letter is added.
- **The filter's own menu and chips** read the searched records too; check what opening the menu costs.
- Checks: typing, clearing a search and toggling a filter in the Sprites tab cause no visible hitch, with the time
  before and after written down; a selected record, scrolling and keys behave the same in every browser tab.

#### UIEngine controls: what standard toolkits have that ours don't

Compared against WPF, WinForms, Qt and HTML form controls (2026-11-17). Landed from that comparison: text
box undo/redo, paging, maximum length and mask; Enter on buttons and a dialog default button; an
indeterminate toggle; dropdown Up/Down while closed and Home/End in the list; number-field spinner and
keys; tooltips on keyboard focus (IMPLEMENTATION-NOTES "Keyboard and editing basics for UIEngine
controls"); type-ahead in open lists, closed dropdown fields and list views (IMPLEMENTATION-NOTES "Type-ahead").
Still open:
- **TextBox**: IME composition (a candidate window for languages typed through one) and spell-check.
- **Button**: access keys (Alt+letter, the letter underlined).
- **ListView**: resizing a column by dragging its header edge, and reordering columns. Multi-select is "Multi-select in
  lists and the Workshop" (below).
- **ListEditor**: drag to reorder, and keys (Ctrl+Up/Down to move the focused row, Delete to remove it).
- **SplitPane**: moving the splitter from the keyboard, collapsing a pane with a double-click on it, and remembering its size.
- **Folder**: opening and closing from the keyboard (Enter/Space on a focused icon), and an open/close animation.
- **ModalDialog**: keeping Tab inside the dialog while it is open (check whether focus can leave it), and focusing its first control when it opens.
- **Tooltip**: a setting for how long it stays shown.
- **MultiChoiceField**: Up/Down while closed have no meaning for several choices -- decide whether Down should still open it (it does today).
- **Missing controls**: radio buttons (a ToggleList with one choice), a slider, a progress bar and busy indicator (FractionBarElement half covers progress), a tree view, a tab strip as a control of its own, a date and time picker, a status bar, and a toolbar overflow menu.
- **Across every control**: an accessibility layer (screen readers -- nothing exists), focus reachable everywhere by keyboard (a window can be finished without the mouse: WCAG 2.1.1), scaling with high-DPI and a user font-size setting (sizes are pixel constants: `RowHeight`, `WindowChrome`), and per-state styles in a theme (colours are static palette fields).

#### Multi-select in lists and the Workshop

**Planned:** `PLAN-multi-select.md` (confirmed 2026-12-13). Follow-ups: "ListEditor: select several rows",
"MultiChoiceField: range and toggle gestures in its list" (Engine, Medium) and "Inventory, loot and shop grids: select
several cells" (Presentation, Medium).

Lists select one item at a time. Select several with the standard gestures, in UIEngine (no IDE or game concept, as
`ListFilter` is), then use it in the Workshop's browsers.
- **The gestures**, as Windows Explorer and the WPF/WinForms list controls do them: Ctrl+click toggles one item, keeping
  the rest; Shift+click selects the range from the anchor (the last item clicked without Shift) to the clicked one,
  replacing the selection; Ctrl+Shift+click adds that range; Ctrl+A selects everything listed; Shift+Up/Down/Page
  Up/Page Down/Home/End extend from the anchor through `ListKeyNavigation`; Ctrl+Up/Down move focus without changing the
  selection and Ctrl+Space toggles the focused item; Escape, or a plain click, goes back to one item. Decide whether a
  drag over empty space selects a rectangle (Explorer) or nothing (most lists).
- **One selection model** (`ListSelection`, UIEngine): the selected items, the anchor and the focused item, and one
  `SelectionChanged` event. `ListView` uses it first; then every control that lists things a user picks several of:
  the Workshop browsers' record lists (`RecordBrowserTab`), `ListEditor`, `MultiChoiceField`'s list, and the game's
  grids where it helps (several inventory cells to drop or sell). A control opts in; single-select stays the default.
- **A list that hides a selected item** (a filter, a search) keeps it selected and says how many are hidden ("3
  selected, 1 hidden"), as the browser pins a hidden selected record today; a command acts on every selected item,
  listed or not, and says so.
- **The Workshop:** select several records in a browser, then
  - **Delete** (Delete key, the command bar, the right-click menu): one undo step for all of them, refused as a whole
    when any one is refused, naming which (`ContentWorkspace.DeleteRefusal` per record);
  - **Copy** (Ctrl+C) and **Paste** (Ctrl+V): the records as text, one JSON line each, pasted as new records with new
    Guids and " copy" names, one step; a pasted line that doesn't decode is pasted as a draft with its problem, as an
    edited record is. Paste into another tab is refused unless the line is that table's;
  - Disable, Enable and Publish on all of them, each one step, as later uses of the same selection;
  - the inspector and preview show the record the selection was last extended to (the focused one), and the title
    says how many are selected.
- "Workshop bulk editing" (Medium) builds on this: setting one field on every selected record. The retired
  SpriteManifestBuilder deleted several entries at once (`PLAN-workshop-edit-sprites.md` Decision 12); this is
  that, for every tab.
- Checks: Shift+click then Ctrl+click in the Items browser and see exactly the expected rows; delete five drafts in one
  step and undo it; copy three actions, paste them, and find three new drafts that publish; a refused delete names the
  record that refused it; the same gestures behave the same in a `ListView` outside the Workshop.

#### Class exceptions: runtime class grants

NPC classes come from spawn rules and fit two fixed class slots. The player's don't: a first class on
floor 3 and a derivative subclass on floor 6, with exceptions --
- *Four Seasons* (Ice/Fire/Earth/Wind Mage): the floor-6 choice may be another element instead of a
  derivative, a third element on floor 9, the fourth automatically on floor 12. Combination spells
  depend on the **set** of classes held at the time, not the order.
- *Former Child Actress*: no permanent subclass on floor 6; a temporary subclass every floor. At the
  end of the floor a seeded roll keeps some of its effects permanently and removes the rest.
- *Oak Fell* (and similar): granted by an achievement, alongside or instead of a lootbox, in addition
  to existing classes.

`ClassSlotsComponent` (2 x `ushort`, permanent) and the sparse `ClassMembershipComponent` Multi pool
(class id, lifetime -- permanent or expires at the end of floor N -- source kind, acquisition order),
read only through `ClassQueries`, are in place and unit-tested. `EntityFactory.Apply(entity, classBlueprint,
grantedBy)` is the runtime grant path: it builds the class blueprint onto a live entity, fills a
slot or adds a membership (`ClassEffects.Grant`) and skips a class already held; the class's actions
then resolve through `EntityActions` and its name follows the entity's (`EntityNaming`). Admin Mode's
"Apply >" menu drives it for testing. Nothing in gameplay calls it yet. Class
content is either **derived** from current membership (shared, never stored per entity; removing a
membership removes it) or an **explicit** per-instance grant carrying a class-grant `ActionSource` and
a lifetime.

What is left, once something grants a class at runtime: the class-grant `ActionSource` kind, the
advancement-rule hook on class definitions, and a combination-rule registry mapping a required class
**set** to derived grants, evaluated on membership change. Former Child Actress's floor end: roll each
effect, turn survivors into explicit permanent grants whose source names the residue, remove the
membership. Dependencies, out of scope here: a floor-end event (see EndOfLevelStairs),
class-selection UI, the advancement rules themselves, the residue roll. Ends with an in-game test and
a `phase-performance-testing` A/B.

#### Workshop: edit map areas

The Map tab is read-only (child 6 of the epic, landed; IMPLEMENTATION-NOTES "Map areas, fixed placements and the Workshop Map tab"): areas, palettes and fixed
placements are authored as text files until this lands. This is the edit half, on the Items tab's machinery
(IMPLEMENTATION-NOTES "Workshop content editing": the workspace, its log, Save/Publish and drafts, disabling; an area is
a document of its own, a file per area, so it needs its own `ContentTableFiles` equivalent), writing the same files -- one area per file,
rows one per line -- so a hand-written area and a saved one look the same.
- **Painting** (Tiled, LDtk): a symbol palette panel built from the area's resolved legend (palettes, then its own),
  with each symbol drawn as the cell it makes; brush, rectangle, line and flood fill; an eyedropper; erase to
  transparent (space). Paint one layer at a time, with the others shown faded or hidden.
- **Legend editing:** add or change a symbol's terrain, structure and spawns (`DropdownField` over terrain keys and
  blueprints, chance, weighted `OneOf`); promote a symbol to a shared palette; a symbol still in use can't be removed.
- **Entity placements and markers:** place, select, drag and delete; an inspector for the placement's fields
  (placement id, blueprint, size, layer, chance, unique and fallback); footprints drawn and refused when they leave the
  area or overlap a blocking one; markers likewise.
- **Area properties:** name, tags, description; resize with an anchor (which edge grows or shrinks). Rules,
  transforms and uniqueness join when "Area pools" and area rules exist.
- **Selection tools:** select a rectangle, copy, cut, paste (as a floating stamp), turn and mirror the selection.
- **Fixed placements:** place a fixed area on the neighborhood preview by dragging it. Pools (members, weights,
  chance, placement rule, eligibility) and nested areas are edited here once "Area pools" and "Nested areas" (Game,
  Medium) land.
- **Feedback while editing:** validation on every edit into the Error List (an undefined symbol, a footprint over a
  wall), Reroll for `Chance`/`OneOf`, and the neighborhood preview rebuilt on save.
- Checks: draw a new room from nothing, place it next to the starting area, and find it in the game; a hand-written area opened
  and saved unchanged is byte-identical; an area left with an undefined symbol saves to Drafts with its row and column
  in the Error List; undo a flood fill in one step.

#### Aura look: an FFXIV-style indicator for every aura, separate from its light (after the isometric conversion)

Do this once the isometric view overhaul is complete. Today an aura that gives no light shows a glow that stops hard at
the last tile it reaches (`SpriteUber.fx`'s `GlowAt` lights nothing whose own tile has no glow, so it shades smoothly inside
the area and is cut off square at its edge), while an aura that emits light (`AuraDefinition.EmitsLight`: lava, torches,
the lantern) draws no glow at all -- its light is its look -- so where its effect applies is only as clear as its light,
and a brighter light nearby can wash it out (lava under a torch; see the colour weighting in `LightField.LightAt`). Make
every aura that does something read clearly as an area with an effect, lit or not, and let light be lighting.
- **Light extends past the aura's bounds and fades smoothly**, rather than stopping at the last tile the aura reaches:
  light is lighting, not the mark of the effect's area. Light stays an aura property (`EmitsLight`); what changes is its
  reach and falloff, decided apart from the aura's size (a light radius or falloff of its own on the definition).
- **Windowed inverse-square falloff for light**: `(1 - (d/r)^2)^2 / (1 + k*d^2)`, as Unreal and Frostbite do -- inverse
  square near the source, exactly zero at the light radius `r` (content's number), so there is no endless tail to cut off
  and sight never sweeps further for faint light. A light-only falloff, not a new `AuraFalloff` member: aura effects keep
  theirs. Raise `LightField.FullLightPower` (8 today, e.g. to 256) with it: in eighths, true inverse square rounds a
  torch to dark within about three tiles. The sums already have room (`int` power, `long` colour). The curve costs the
  same per tile as linear (or a lookup per power and radius); the cost is the reach, about 2r^2 tiles per source for its
  sight sweep and its sums, which the Cost bullet below measures.
- **Primary: an FFXIV-style overlay as the aura's indicator.** FFXIV marks a lasting ground effect (a healer's Asylum or
  Sacred Soil, a boss's puddle) as a decal on the ground drawn under characters and scenery. Here: an out-to-in gradient
  -- strongest at its boundary, fading toward its centre -- so its edge is sharp and exactly where the effect stops, in a
  more saturated version of the aura's colour (the light's colour for a light aura), so it stays readable inside its own
  light and beside white light. Research first, from footage of the game, its colour, softness, blending, the rim's width
  and any motion, and how it stays readable without hiding the ground or competing with combat telegraphs -- then build
  the closest fit to this map's tiles and per-tile glow texture. Write down what was taken from it and what was left out,
  in IMPLEMENTATION-NOTES.
- **Secondary: a soft bleed plus a highlight line.** If the FFXIV look doesn't fit, or reads worse in game: let the glow
  bleed a little past the affected tiles, and draw a thin highlight line along the boundary of the tiles the aura actually
  reaches, so the player can still see exactly where its effect applies.
- **Only auras that do something get the look.** A light aura with no effects (Torch's Light, the lantern, Crawler's
  Light) is drawn as its light alone, so the indicator only ever means "something here affects you".
- **Floor only, behind everything** (both options). The indicator draws on floor surfaces only -- never on walls' faces or
  tops, never on entities -- and sits under every entity and wall, which draw over it. The ground image
  (`MapTileLayerCache`) holds floors and walls' faces together and is lit per pixel as one quad, so the face pixels must be
  told apart: render the faces into an image of their own (or a mask of the floor's pixels) so only the floor gets it.
  Entities stay lit along their ground row (`SpriteGlow.AlongGroundRow`) by the reach as it is now, unless the experiment
  shows they should change too.
- **Not distracting.** Low alpha; any line a constant width in screen pixels at every zoom (the outline already sizes
  itself this way from texture-coordinate derivatives). Motion only if the reference calls for it and it stays quiet.
- **Where the edge comes from.** The glow texture is one texel per tile, already blended across auras (`AuraGlowBlend`),
  so an edge taken from its coverage marks where glow starts and stops, not where one aura meets another. Decide whether
  that is enough, or whether it needs per-aura coverage (a coverage bit per aura in the field, or a second per-tile texture
  for edges) -- and keep `AuraView` as the only thing Presentation reads.
- **Cost.** Every lit floor pixel pays for this, so measure GPU frame time windowed at a busy zoom before and after (the
  headless benchmark draws nothing); read the neighbouring texels once, not per effect. A longer light reach costs on the
  CPU too: `LightField` adds each source over every tile of its reach, and sight sweeps as far as anything is lit, so
  benchmark moving lights (the crawler's own, a carried lantern) at the new reach. Pairs with "Sprite effect: overlap the
  glow's two texture reads" (Medium), which changes the same reads.
- Ends with an in-game check -- lava fields beside a torch, Holy Ground, a shrine, Toxic Aura, a lantern, alone and
  overlapping, at the farthest and closest zooms -- and the decision recorded in IMPLEMENTATION-NOTES: which option won,
  and how far light reaches past an aura.

#### UiInputController.Update: one key and hotkey routing path

`UiInputController.Update` hands the keyboard out through seven separate steps in a fixed order, each with its own
rules for who sees a key, whether menu mode gates it and whether anyone else still sees it afterwards:
- `RouteNavigationKeysToOpenDropdown` (Up/Down/Enter to an open dropdown) -- the only step whose consumption suppresses
  others, and only two of them: its bool is checked by hand before `RouteHotkeysToFocusedElement` and
  `RouteKeyPressesToFocusedElement`, but an input handler still sees the same Enter.
- `RouteHotkeysToFocusedElement` (`Element.OnHotkeysAction`, held and modifier-aware) is gated by
  `IsReachableDuringMenuMode`; `RouteKeyPressesToFocusedElement` (`Element.OnKeyPressAction`, discrete presses to the
  same focused element) is not, so a view focused from before a menu window opened still gets its key presses.
- `HandleFocusCycling` (Tab) and `HandleEscape` (per-layer broadcast/close, the dropdown's dismissal special-cased at
  its top) are hard-coded steps rather than handlers.
- `RouteKeysToInputHandlers` runs every `IUiInputHandler.HandleKeys` unconditionally whatever the focused element did
  with the key; each handler avoids double-firing on its own through `isTextBoxFocused` (`KeyPressInputHandler`'s
  `firesWhileTyping`), which knows a TextBox and nothing else that takes keys (a `ListView`, a `DropdownField`).
- Two element hooks for keys (`OnHotkeysAction`, `OnKeyPressAction`) overlap: which one an element uses decides whether
  menu mode reaches it, not just held-versus-pressed.

Clean-up: one ordered route per key press -- open dropdown/popup, focused element (menu-mode scoped once, for both
hooks), focus cycling, Escape, then hotkeys/input handlers -- where a step that takes a key marks it taken and later
steps don't see it, replacing the hand-checked bool and the `isTextBoxFocused` workaround with "the focused element
took it". Decide whether held-key repeat (`OnHotkeysAction`) and discrete presses stay two hooks or become one with a
repeat flag. Keep `KeyPressInputHandler`'s exact-modifier rule (F5 vs Ctrl+F5) and the hover invalidation on a keyboard
change. Tests drive the real `Update` with synthetic `KeyboardState`s (dropdown open over a TextBox, menu mode with a
stale focused view, a hotkey letter while a ListView has focus, Escape with a context menu open over a menu window),
then an in-game and in-Workshop check of every hotkey and the TextBox/DropdownField/ListView keys.

#### UIEngine: 9-slice sprites for windows, buttons and frames

A 9-slice sprite is cut into a 3x3 by four borders: the corners draw at their own size, the edges stretch (or repeat)
along their length, and the centre fills the rest. One small image then frames a window, button, tooltip, bar or slot
at any size without stretching its corners. UI chrome today is flat rectangles in palette colours (`WindowPalette`,
`GameWindowPalette`, `FontChrome`), so drawn UI art has nowhere to go.
- **Format** (SpriteFormat): a sprite entry gains optional borders -- left, top, right and bottom, in pixels of its
  cell -- and, for the edges and the centre, whether each stretches or repeats. A field added with a default, so no
  file changes. `SpriteManifestValidation` refuses borders that don't fit inside the cell (left + right below its
  width, top + bottom below its height). Decide whether a 9-slice sprite may turn or flip its cell (probably refused).
- **Drawing** (UIEngine): a `NineSliceRenderer` beside `SpriteRenderer`, drawing nine quads through the one sprite
  effect batch, in local coordinates, with the cell's tint. Corners and edges keep whole pixels at the UI's scale, so
  a border stays crisp. A target smaller than its borders shrinks the corners in proportion (or layout never offers
  less: decide, and check how `Layout` states a minimum size).
- **Use**: a skin names a sprite per chrome part -- window frame and title bar, `Button` per pressable state (normal,
  hover, pressed, disabled), tooltip, dropdown, `FractionBarElement` frame, inventory and hotbar slots -- falling back
  to today's palette rectangle where none is named, so nothing changes until art exists. Fits the "per-state styles
  in a theme" line of "UIEngine controls" above.
- **Workshop**: the Sprites tab edits the borders as four guide lines dragged on the cell (Sprite Details preview) and
  shows the result at a few sizes beside it.
- **Tests**: the nine rectangles for a target size, repeat counts for a tiled edge, a target smaller than the borders.

### Medium Priority

#### Workshop: sheets and sprites in folders, loaded when first opened (2026-12-22)

The Sheets and Sprites tabs list everything at once. Group both into folders that open and close, and load nothing of a
folder until it is opened the first time.

- **Loading:** a folder's rows, records and textures wait for its first opening, and stay loaded after that.
  Textures already load the first time each is drawn (`SpriteSheetService.GetTexture`); the rows and records don't wait.
- **Decide when scheduled:** whether a folder is the sheet's own folder under `Content/Spritesheets` or a name kept on
  the record; which folder a sprite drawn from several sheets belongs to; whether folders nest.
- **What must still reach a closed folder:** search and filters, the Error List, Used By, "Select..." pick mode, going
  to a record from another tab, and the checks Save and Publish run. Each needs the records but not the textures.
- Works with "Workshop: search and filter fast in large lists" (High), whose rows only for what is in view help an
  opened folder too.
- Checks: opening the tab loads no closed folder's textures; a search finds a sprite in a closed folder and opens it;
  a problem in a closed folder shows in the Error List.

#### Mods' sprites

A mod's `Definitions/Sprites.jsonl` and `Sheets.jsonl` are read as layers, as its other tables are: the game's manifest
(`SpriteManifest.Load(ContentLayers)`) and the Workshop's tables (mod records read-only) both hold them. Still open:
- A mod's sheets name their PNGs under the game's own `Content/Spritesheets`, so a mod can't ship art yet. Give each
  layer its own sheets folder, a sheet's path relative to its layer's, with `SpriteSheetService` resolving a sheet's
  file through the layer that holds it.
- `PLAN-workshop-edit-sprites.md`, "Not built by this plan".

#### Drag-and-drop reorder: sprite cells first, then any list

Reorder by dragging instead of Move up and Move down buttons.

**First use: the Sprites tab's cell picker** (`SpriteCellPicker`).
- An option's order is its index in the part's cells. Today that order changes by nothing, since the picked cell's
  heading in the inspector lost its ^ v X buttons on 2026-12-12; its tile's X removes it.
- Drag a tile onto another to move it there:
  - in an options part, a move;
  - in a linked part, a swap of two slots, within a set or across sets. The tint goes with the piece, or takes the
    target set's: decide which.
- The move is one undo step, through `SpritePartEdits` as every other gesture is.

**Then every list.**
- A press that starts a drag on a row or tile picks it up through `IContentDragSource`. Dropping it between two others
  (an insertion mark while held) or on another is resolved through `IContentDropHandler`, so it shares the drop rules,
  ghost and refusal cursor that inventory drags use.
- Decide whether the inspector's list elements (`ContentInspector.BuildElement`, still with ^ v X) and `ListEditor`
  (see "UIEngine controls" above: drag to reorder, Ctrl+Up/Down) take it too. If they do, keep the keys for anyone
  not using a pointer.

#### Workshop: plan editing mods, layer by layer

Plan (no code yet) how the Workshop edits mod content, not only master's. Today a record only a mod has is shown
read-only, and a master record a mod replaces opens as master's, editable, labelled "[replaced by <mod>]"
(`ContentRecordDocument.ReplacedInGameBy`) -- one document per Guid, always the version the Workshop writes. The plan
settles:
- **Where a mod's edits go.** The game reads the installed copy (`%LocalAppData%\DungeonCrawlerWorld\Mods\<mod>\Definitions`);
  a mod in this repo has its source in `DungeonCrawlerWorld/Mods/<project>/Definitions`, which `-p:DeployToGame=true`
  copies over the installed one; a third-party mod may have no source at all. Edits must land in the source the mod is
  built from, never a copy a deploy overwrites.
- **Drafts and publish per layer.** One Drafts folder sits above every mod today, so a draft of a mod's record competes
  with master's draft of the same Guid. Each editable layer likely needs drafts of its own, and Publish a target of its
  own.
- **What a publish is tried against.** Master's trial is the built-ins over master; a mod's is the mod's own validation
  (`ModValidation`: the built-ins plus that mod), and a mod that fails it is dropped whole -- so one record's publish
  can knock out the whole mod. Decide whether that refuses the record, as a master trial does.
- **The resolved result as its own file.** Consider writing what the layers resolve to -- master, then each mod, then
  the drafts on top -- as a separate generated file per table, read-only, so what the game will load can be read,
  diffed and searched without running it. Decide whether anything reads it (the Workshop's own session, the game) or it
  is for people only, and when it is regenerated.
- **A record the mod disables.** A mod's `"off"` line leaves no winning line and, without a replacement, no redirect, so
  the Workshop can't say a mod disables a master record today; it opens as master's with no note. The layers need to
  say so.
- **A UI to view every layer's version of a record.** For the selected record, each layer that has a line for its Guid
  -- master, each mod in load order, the save if one is open, drafts -- side by side or as a list, with which one wins,
  what each changes from the one beneath it (a field diff), disabled and removal lines shown as such, and opening the
  one to edit. Decide where it lives (a panel beside the inspector, a bottom-panel tab like Used By and Uses) and how
  the layer being edited is chosen.

#### Workshop tag selection: a popup with checkboxes

Today a tag set in the Workshop inspector is a multi-choice dropdown and a single tag a searchable list. Replace both
with one popup made for picking tags:
- Standard checkbox controls, one per tag, laid out as the tag tree (children under their parent).
- Smart selection: a tag whose child is already chosen can't be chosen (the child already is it), and choosing a parent
  of a chosen tag is refused with the reason, never silently replacing the child.
- A search box filtering by name, keeping each match's ancestors visible.
- Each tag's declared description as its tooltip (`GameplayTagRegistry` holds them).
- Look for other places that pick several things from a long list (sprite names, references, flags enums, the Debug
  tab's launch options) and, if any would use it, make it a generic UIEngine control rather than a tag picker.
- **Update the browser filters to use it** (`Cadence/UIEngine/UI/Filtering`, IMPLEMENTATION-NOTES "Workshop browser filters", which left tags out until this popup
  exists): add a Tags group to every tab whose records have tags, picked through this popup from the filter menu
  rather than as rows in it, each chosen tag a chip like any other filter and kept per user with them. Parent-aware
  (`GameplayTagSet.Has`): choosing `Damage` lists everything with any `Damage.*` tag. Decide whether several chosen
  tags mean any of them or all of them (likely all, as the Show only choices do), and whether the search box stops
  matching tag display names once tags can be filtered directly.

#### Workshop testing selection: start the game with chosen items and actions

Any item or action in the Workshop can be marked as part of the testing selection (a checkbox on its browser row, and
a "Testing selection" choice in the browser filter menu's Show only group, `ContentRecordFilters.ShowOnly`, to see them together). Starting the game from the Workshop (Play, Build and Play) gives the
player every selected item -- in its inventory, one stack each -- and every selected action -- granted and bound to a
free hotbar slot where there is one -- so a change can be tried at once without Admin Mode or finding the thing.
- The selection is per user, kept with the Debug tab's launch options (`%LOCALAPPDATA%/Cadence/Workshop`), never in
  content, and survives restarting the Workshop.
- It travels to the game the way the other launch options do (a command-line argument the game reads, like
  `--master-content=`), naming Guids; the game grants them through the same commands Admin Mode uses
  (`InventoryCommands`, `ActionGrantEffects`), after the player spawns. An id the game doesn't know is reported once
  and skipped.
- Shown on the Debug tab's Launch page beside the other options, with a count and a Clear button, and in the launched
  command line.
- Unsaved edits: the game reads master as saved, so a selected record with unsaved changes is launched as saved;
  say so in the status line when that happens.

#### Workshop bulk editing: a table view, multi-select edits and queries

The editing tabs edit one record at a time (`PLAN-workshop-edit-items.md` "Not built by this plan": multi-select
editing, copy and paste of fields or entries, search across field values). Balancing is comparing and changing one
value across many records, which is what spreadsheets and grid editors are used for. Add, on the workspace's documents
and log so every edit is an ordinary one -- checked, previewed, undone, saved and published as today:
- **A table view** of a tab's records beside the browser and inspector: one row per record, columns from the schema's
  fields (scalar fields by default; a nested path such as an effect entry's amount chosen as a column), sortable,
  each cell edited by the same `UIEngine.UI.Fields` row control the inspector uses. Problems mark the cell their path
  names. Which columns are shown is per user, never in content.
- **Multi-select:** select several records (browser or table) and set a field on all of them as one undo step; a field
  the selected records disagree on shows as mixed. Decide how a polymorphic slot or a list is handled when the
  selected records differ in shape (likely: only paths every selected record has are editable).
- **Copy and paste** of a field, an object or a list entry (an effect entry) between records, checked against the
  target's schema at the path it lands on; a paste that doesn't fit is refused with the reason.
- **Queries** are "Workshop filters: field-value queries" and "Workshop filters: saved filter sets" (below); the
  table shows whatever the browser's filters leave.
- Decide whether a table copies out as tab-separated text for a spreadsheet, and whether pasting one back is an edit.
Checks: raise every potion's heal by 20% in one step and undo it; paste an effect entry from one item into another;
a query finds exactly the items the shipped content says it should.

#### Workshop: tags on sprites, sheets, map areas, auras and terrain; filter every tab by tag

Actions and items carry gameplay tags, but sprites, sheets, map areas, auras and terrain have none to find them by.
As those tables grow (a sheet per tileset, a sprite per creature and wall), finding one by name stops working.
- Give each of those records a tag set. Decide per table whether it is a gameplay tag in a domain (`GameplayTagDomain`,
  as auras and terrain could use: `Area`, a terrain kind) or an authoring-only label the game never reads (sprites and
  sheets are presentation content, so likely a domain of their own that no rule checks). An authoring label must stay
  out of anything the game loads by, as a sprite's spans do.
- Filter any Workshop tab's browser by tag, through the browser filters (`Cadence/UIEngine/UI/Filtering`). Parent-aware,
  and picked through "Workshop tag selection: a popup with checkboxes" once it lands. That item already plans the Tags
  group for tabs whose records have tags; this one gives the remaining tabs records with tags.
- The search box keeps matching a record's tags by name, as the Items tab's does.

Checks: tag a sheet and a sprite, filter each tab to that tag, and the tags survive Publish and a restart; a mod's
record can add tags of its own.

#### Workshop filters: saved filter sets

Builds on the browser filters (`Cadence/UIEngine/UI/Filtering`, IMPLEMENTATION-NOTES "Workshop browser filters"). A browser's filters are remembered per tab, but only the set that is on
now: going from "drafts with errors" to "ExampleMod's potions" and back is re-checking each choice. Let a set be
named and brought back in one pick.
- **Save:** "Save filters as..." at the end of the filter menu names the checked choices as they are (and the search
  text -- decide; Unreal's custom filter is a saved search string). Saving under a name already used asks before
  replacing it.
- **Use:** saved sets are listed under their own heading in the filter menu; picking one replaces what is checked
  (never adds to it), as one step. Decide how the chips show it: likely the set's own choices as ordinary chips, so
  what is applied is always visible and each can still be removed, with the set's name shown only while the checked
  choices are exactly its own.
- **Manage:** rename and delete from the menu; a set naming a choice the tab no longer offers (a mod that is gone)
  says so and applies the rest.
- Per user, per game and per tab, in the file the filters are already kept in (`BrowserFilterStore`), never in
  content. Decide whether a set can be offered on every tab that has its choices (a "Needs attention" set of Draft +
  Has errors).
- The naming, listing and applying are UIEngine's with the rest of the filter controls (`Cadence/UIEngine/UI/Filtering`),
  so a game's inventory could offer saved sets too; where they are stored stays the host's.
Checks: save two sets and switch between them in one pick each; they are there after restarting the Workshop; a set
whose mod was removed applies what is left and says what it dropped.

#### Workshop filters: field-value queries

Builds on the browser filters (`Cadence/UIEngine/UI/Filtering`), which filter by a fixed list of choices. Filter a tab by what its records
hold: a field path, a comparison and a value -- "fire damage above 10 and no cooldown" -- combined with each other,
with the fixed choices and with the search text. This is the query half of "Workshop bulk editing" (above); the
table view there shows whatever these leave.
- **Fields come from the schema** (`ContentSchema`, as the inspector's rows do): a path picked from the record type's
  fields, nested and polymorphic ones included; comparisons by the field's kind (number: above, below, between;
  text: contains; reference, enum, tag: is, is not; any: is set, is default). Decide what a path through a list
  means (likely: any element matches) and through a polymorphic slot (only records holding that type).
- **Read from the record's JSON as it is now**, unsaved edits included, a missing key reading as its default --
  `ContentRecordDiff`'s rules -- so a query agrees with what the inspector shows. Evaluated when the query or a
  record changes, never per frame.
- **One state, however it is entered.** Decide between a builder (rows of path, comparison, value, in a popup from
  the filter menu) and typed text (`damage.fire > 10`), or both. If typed, the text is the query and its chip is
  that text -- never a second state beside it -- with suggestions as it is typed and a mistyped query refused with
  where it went wrong, not silently matching nothing. The filters plan chose not to type its fixed choices
  (Decision 2); revisit that here so there is one rule for both.
- **The search box, if queries are typed:** it is one line about 220 px wide today. Decide whether it becomes a
  multi-line `TextBox` that grows and shrinks with its text (the list below taking what is left, as it does for the
  chip row), or whether a query is typed in a popup of its own and shown as a chip.
- A query is a filter like any other: a chip, counted on the filter button, cleared by Clear, kept per user and tab,
  and saved in a set by "Workshop filters: saved filter sets".
- Engine side in `Cadence/UIEngine/UI/Filtering` as a choice whose predicate is built from a query; what a path
  means (the content schema) is the Workshop's.
Checks: a query finds exactly the items the shipped content says it should; it combines with Draft and with the
search text; an edit that makes a record match adds it to the list at once; a mistyped query says what is wrong.

#### Content inheritance: records derived from a parent

Plan (no code yet) records that name a parent record and hold only what they change, so a family (a sword and its
tiers, a potion and its sizes) shares one base and a change to the base reaches every child. Today Duplicate copies a
record and the copy never hears of the original again. The plan settles:
- **Where a child is resolved.** In the layer merge (`ContentLayers`), so the codec and the game only ever see whole
  records, or in the codecs. Likely the merge: a child's line is its parent's winning JSON with the child's keys over
  it, then decoded as any record. Decide what a later layer overriding the parent (a mod, a save) does to its
  children -- likely they follow, as everything that names a Guid follows a replacement.
- **Merge rules per value kind.** An object merges key by key; a list replaces whole, or is addressed by entry (needs a
  stable key per entry, which effect lists don't have); a polymorphic slot whose `$` changes replaces whole.
- **Abstract records:** a parent that is only a template, never loaded or listed in game catalogs.
- **Refusals,** as `rep` refuses them: a parent cycle, a parent in another table, a published child of a draft-only
  parent, depth past a limit. Disabling a parent with children asks, as disabling any record with dependents does
  (Used By lists children).
- **The Workshop:** an inherited value shown greyed with the parent named, like a default, with "reset to parent"
  where "reset to default" is today; Duplicate gains "Derive"; the inspector can show where each value comes from.
- **Master's file format:** a child's line holds only its own keys, so a change to the parent is one line in git.
- Code-held ids (`BuiltIn*Ids`) and the reference walk need no change if children are whole records by the time
  anything reads them; confirm.

#### Workshop: three-way merge when master changed under an edit

Plan (design first, no code yet). Today a publish that finds a record's master line changed on disk since it was opened
(git, another editor) refuses it, keeps it in Drafts and offers Reload Master, which takes the line on disk as the
baseline and keeps the edits (`PLAN-workshop-draft-to-master-compare.md` Decision 9; `ContentSaver.RefuseMovedMaster`,
`ContentEditingTable.ReloadMaster`). Reload doesn't merge: the record still holds the old values of whatever the
outside change touched, so publishing after it undoes that change -- shown in Changes, but easy to miss. Reload stays
manual until this lands, never automatic.

The Workshop already holds all three versions: the line it opened (the base), the record as edited (ours) and the line
on disk (theirs), and `ContentRecordDiff` compares any two. A field only one side changed takes that side; only a field
both changed differently is a conflict. A clean merge would publish with nothing lost and nothing asked.

Merge UIs are often more confusing than the conflict they resolve, so the design is the work:
- **Research first,** as the compare plan did: how other tools present a three-way conflict (git merge tools, Unity
  Smart Merge, Plastic SCM, Perforce's resolve, xEdit's patches, CMS editors with concurrent edits) and what their users
  report -- which presentations people misread, which make them pick the wrong side, which they skip.
- **Prefer what the Workshop already shows** -- the inspector's markers, Changes, the Compare Previews window -- over a
  new three-pane screen. A conflict should read as "you set X, master now says Y", with the base only when it explains
  the choice.
- **What merges by itself, and whether to say so:** a field only theirs changed coming into the record silently is
  still a change the designer didn't make; decide whether it is listed once ("taken from master: ...") or marked like
  any change.
- **Lists:** effect entries have no stable key, so a list both sides changed may only merge whole; decide where the
  line is drawn (the same pairing rule as the diff: same type, in order).
- **Record-level cases:** master deleted it while it was edited, it was disabled on one side, a new record of ours whose
  Guid appears in theirs, a line on disk that doesn't parse (always refused, never merged).
- **Undo and drafts:** a merge is one undo step; a refused merge keeps today's Drafts behaviour.
- Applies to deletions too (master changed a record ours deleted), and later to mod layers ("Workshop: plan editing
  mods, layer by layer").
Checks: a teammate's change to one field and ours to another publish together with both kept; both changing one field
is refused naming it, with both values; a list entry added on each side merges or conflicts as the design decides.

#### Workshop field compare: a mod's record against its mod's line

The compare against master is built (`PLAN-workshop-draft-to-master-compare.md`, complete 2026-11-15; IMPLEMENTATION-NOTES
"Workshop compare with master"): markers and revert in the inspector, Changes, To Publish, Compare Previews. What is
left waits on "Workshop: plan editing mods, layer by layer": once a mod's records are editable, a record a mod owns or
replaces compares against that mod's line, its origin -- the layer it was opened from and is published to, read from
the document (`ContentRecordLocation.Layer`), never assumed to be master. Today `ContentRecordDocument.DifferencesFromMaster`
and the tab's "Master" baseline name are master's; `ContentRecordDiff` and `ContentComparison` already name no layer.
The moved-baseline check at publish applies to a mod's line the same way.
Checks: on a record ExampleMod replaces, edits compare against ExampleMod's line, not master's, in the inspector,
Changes and Compare Previews (its first column named for the mod).

#### Selectable read-only text

Read-only limits editing, never copying: read-only text can be selected and copied like any text box's. First user:
the Workshop inspector's read-only rows (the Id, a value of the wrong kind), which are labels today
(`FieldRow.CreateValueLabel`) and can't be selected at all.
- **Only the input half is left.** `TextWindow`'s `TextLayout` already maps points to characters and gives the
  rectangles of a range, for formatted text too. `TextBox`'s selection input (double/triple-click, click-drag, Ctrl+A,
  Ctrl+C) needs no caret or typing. Move it and copying up onto `TextWindow` (opt-in, so a plain label never takes a
  press), leaving `TextBox` to add the caret and editing.
- Selectable read-only text still draws as a label (no box, no caret), takes focus for Ctrl+C, and is never a Tab stop.
- Not `Window.TitleText`: it isn't built on `TextWindow`, and rebuilding it to copy short static labels costs more than
  it gives.

#### Workshop Error List: columns, severity and filters

Model it on Visual Studio's Error List:
- Resizable columns (drag a header edge), the widths kept per user with the other Workshop settings.
- A severity column with an icon, so a warning and an error read apart at a glance.
- Filter toggles for errors and warnings, each showing its count ("2 Errors", "5 Warnings"), and a search box -- the browsers' own filter controls (`ListFilterButton`/`ListFilterChips` over a `ListFilter<WorkshopProblem>`, `Cadence/UIEngine/UI/Filtering`) rather than new ones.
- Pairs with "IDE Error List: error codes" (Low), which adds the Code column and a filter by code.

#### Investigate and benchmark contiguous Multi pool storage with a large stat modifier count

A Multi pool chains an entity's components through linked dense indices (`GetFirstDenseIndex`/`GetNextDenseIndex`), so
reading them walks the chain wherever it lies in the dense array. Every `StatModifierMath` read (`GetEffectiveValue`,
`GetEffectiveValues`, `GetSums`) walks the entity's whole chain -- every modifier on every stat -- to sum one or two
targets, on every damage, heal, duration, regen tick and cost through `EffectModifiers.Scale`. Today's counts are a few
per entity. Expected counts are at least a dozen per stat, possibly two or three dozen, from equipment, spells and status
effects together, so one read could walk hundreds of entries.
- **Benchmark first:** a test world whose creatures hold a realistic large set -- equipment (permanent, many stats each),
  spells and buffs (timed, refreshed), status effects (stacking, expiring), conditional modifiers (`ConditionTag`) --
  at 12, 24 and 36 per stat over the stats in use. Measure the read paths above, plus adds, removes and expiry
  (`StatModifierExpirySystem`) under churn, with the `phase-performance-testing` skill and an A/B against today's chain.
- **Contiguous per-entity buffers** (the Multi pool option): an entity's components stored together, so a read is a
  linear scan. Estimate before measuring: about the same at 3 or fewer per entity, 2-4x faster reads at 8 or more when
  the chain is scattered. Adds that grow a buffer and removes that compact it cost more than relinking, and spare
  capacity per entity costs memory. Check the effect on every other Multi pool (aura sources and exposures, active toggles,
  applied blueprints, relationship sources), which mostly hold few entries.
- **Alternatives in Game, possibly better than either:** group the chain by `StatModifierTarget` so a read walks only its
  own stat; or cache each entity's additive and multiplicative sums per target (`StatModifierSums`), kept current by the
  pool's `ComponentChanged`/`ComponentRemoving`, which the pool already observes -- a read becomes a lookup, and only
  `ConditionTag` modifiers still need a walk.
- **Outcome:** whichever wins at the expected counts, with the benchmark kept as a regression check.

**Unity reference:** DOTS `DynamicBuffer<T>` stores an entity's elements inline in its chunk up to `InternalBufferCapacity`,
then moves them to one heap block -- contiguous either way.
**Unreal reference:** the Gameplay Ability System keeps active effects in a per-component container and aggregates each
attribute through an `FAggregator` cached per attribute, re-evaluated when one of its modifiers changes, rather than
summing every effect at each read.

#### Main Menu and Mod menu: mods loaded per session, never locked

The game starts into a Main Menu instead of loading everything at startup; a Mod menu views, adds, deletes, enables and
disables the mods in `%LocalAppData%\DungeonCrawlerWorld\Mods\`, and starting a game from the menu loads everything that
loads at startup today, with the enabled mods. The recommendation, and how other games do it, is in
PLAN-data-driven-actions-and-items.md, "Later: mods chosen in a Mod menu, loaded per session":
- Load each mod DLL from its bytes (`LoadFromStream`), so the player's files are never locked.
- Snapshot each mod's tables into a hash-keyed cache on disk when the session starts: by-id loading reads offsets into
  them later, and holding them in memory would cost twice their size.
- Read assets once and release them, never copied. Mod sprites and lazily loaded textures are what an asset pack waits on.
- Cache each mod's validation by its hash, master's and the game's version (every start trial-builds every mod today):
  a matching start skips the trial, and the session skips per-record checks for validated layers -- safe only because
  it reads the hash-checked table cache. Saves are always checked, file and decode checks are never skipped, and there
  is one decoder, never a second unchecked one.
- Let mods require other mods, and check the whole enabled set once before the session.
- Widen aura ids (256 a session).
- Keep enabled state and load order in a mod-list file.
- Unload the mods' collectible load contexts when the session ends, with a test that they are collected.

Supersedes "Reload mods without restarting" below once it lands.

#### Complete the Engine and UIEngine hooks, used or not

The engine roots are meant to serve another game (see CLAUDE.md "Folders"), but their hooks were added only
as Game or Presentation needed them, so a gap shows up only when this game first needs it, and is then
patched at the call site instead of in the engine. Audit both libraries for missing hooks and add them
even where nothing in Game or Presentation uses them yet. That covers events, overridable members,
`EngineHooks` channels and handler interfaces. Each should follow its library's existing shape: an event
raised where the state changes, a default-bodied interface member caught by `InputHookImplementationTests`,
or a listener-null-checked channel.

Gaps already known (from PLAN-wrapcontent-sizing.md, 2026-11-01):
- **`Element`** raises `Resized`, `ContentResized`, `Moved`, `DisplayModeChanged`, `FocusChanged`,
  `Opened` and `Closed`, but has no `VisibilityChanged`, `ChildAdded`/`ChildRemoved`, `ScrollOffsetChanged`
  or `MaxScrollOffsetChanged`. Code that cares watches by polling or by hooking the call site instead.
- **`UiRenderService.ScreenSize`** has no change event. A host has to remember to call
  `UiLayerStack.MeasureAndArrangeRoots` after resizing its back buffer (the Workshop does; GameShell's
  window can't be resized yet).
- **The chrome setters** (`ContentPadding`, `CanUserScrollVertical`/`Horizontal`, `ScrollbarVisibility`,
  `SetMinimumSize`/`SetMaximumSize`) neither re-lay out nor announce a change. Every caller lays out by
  hand afterwards.

Engine (ECS, modules, settings, diagnostics) gets the same audit: list what each manager, registry and
service exposes, compare it with what a second game would expect, and add what is missing.

#### FrameEventBuffer double-buffering + event system cleanup

`FrameEventBuffer<T>` (`Engine/ECS/Systems/`) throws on a second same-cycle `Record` (a safety net, not
a fix). Real fix: double-buffer (swap, not clear) like Bevy's `Events<T>` -- trades same-cycle
visibility for 1-frame latency (check this is OK for `MovementSystem`'s `TerrainContactSystem`/
`AuraSystem` consumers). Do alongside reviewing `EventBus`'s `IBufferedEvent`/
`SubscribeOnce`/`DispatchBuffered` (`Engine/Events/`) for consistency -- a different mechanism (deferred
re-entrant handler vs. high-frequency batching), never compared side by side.

**Bevy reference:** Bevy 0.17 split the two mechanisms by name. Buffered, double-buffered events are
now *Messages* (`MessageWriter<T>`/`MessageReader<T>`): each reader keeps its own cursor, a message
lives for two frame updates so a reader running earlier in the next frame still sees it, and nothing
is ever dropped for a reader that runs every frame. Immediate, handler-style events are *Events*,
delivered to observers when triggered (see "Component lifecycle hooks and observers", above). That
split is a reasonable target for `FrameEventBuffer` vs `EventBus` here. It stands on its own: a general
queue for structural changes was decided against (`PLAN-multithreading.md`, decision 3).

#### Console variables and console commands

Settings come only from the command line (`CommandLineSettingsSource`, the one `ISettingsSource`), are
read once at startup, and can't be changed while the game runs. Admin/debug tools are the command sets in
`Game.Admin.AdminTools`, offered only through the map's context menu (`AdminContextMenuOptions`). Add:
- **Console variables:** a `SettingDefinition` that opts in can be read and changed at runtime, with a
  change notification for the code that caches it. Every change records who set it, so a lower-priority
  source never overwrites a higher one (a config file never overwrites something typed at the console).
- **Console commands:** named commands with arguments and help text, registered by modules the way
  settings are (`SettingsDeclarations`), so a mod can add its own. Admin Mode's tools ("Spawn here",
  "Apply", "Teleport here", "Regenerate") become commands, with the context menu one way to call them.
- **A console window:** a text box with history and completion that runs commands and sets variables,
  available only in Admin Mode (F12).
- **Command-line parity:** `--exec="cmd; cmd"` runs commands at startup, so a benchmark or bug
  reproduction can set up its scenario without new flags.

**Unreal Engine reference:** `IConsoleManager` owns every console variable (`TAutoConsoleVariable<T>`,
declared next to the code that reads it, with help text) and command (`FAutoConsoleCommand`,
`UFUNCTION(Exec)` on a `UCheatManager`). Each variable tracks the priority of whoever last set it
(`ECVF_SetByConstructor` < `SetByScalability` < `SetByGameSetting` < `SetByProjectSetting` <
`SetByDeviceProfile` < `SetByCommandline` < `SetByCode` < `SetByConsole`), and a lower-priority write is
ignored. Variables can be set from `.ini` sections (`[ConsoleVariables]`, `[SystemSettings]`), the command
line (`-ExecCmds=`) or the `~` console. `ECVF_Cheat` variables and the whole Cheat Manager are compiled
out of shipping builds; the equivalent here is gating on Admin Mode. `FConsoleVariableDelegate` is the
change callback.

**Bevy reference:** Bevy has no console in core (`bevy-console` is third-party), but its one-shot
systems are a good shape for commands: `world.register_system(spawn_here)` returns a `SystemId`, and
`commands.run_system_with(id, input)` runs it on demand with the same access to the world as any
system. A console command would be a registered one-shot system plus parsed arguments, so commands
and systems share one way of reaching pools.

#### Component lifecycle hooks and observers

Code that must react when a component is added or removed on any entity has two routes today: pool
`ComponentChanged`/`ComponentRemoving` events (Packed and Multi pools only, subscribed by timer wheels,
stripe sets and relationships) and `EntityManager.EntityDestroying` (every entity, whatever it holds).
State kept outside the pools about an entity (map footprint, aura sources, UI selections, tier
membership) has to remember to let go at `EntityDestroying`, and CLAUDE.md carries that as a rule
because it's easy to miss. Links between entities already have their own mechanism (relationships,
CLAUDE.md); a `Relationship` observes its link pool's events today and would move onto hooks.
- **Hooks per component type:** on add, on insert (add or replace), on replace (before the old value
  goes), on remove, and on destroy, registered with the pool. Cleanup lives next to the component:
  the map footprint clears in `TransformComponent`'s remove hook, whoever removes it and however the
  entity is destroyed. The `EntityDestroying` handlers in `GameBootstrapper` and `ShellBootstrapper`
  move into hooks.
- **Observers:** handlers subscribed to lifecycle events of a type (every entity) or of one entity
  (this corpse's contents change, update the open loot window). Presentation subscribes to
  observers rather than Game pushing to it.
- **Order and cost:** hooks run synchronously during the write, so they must be cheap and not make
  structural changes directly (there is no command queue to defer them to: `PLAN-multithreading.md`,
  decision 3). A pool with no hooks pays
  one null check.
- **Components that can only be replaced, not edited in place:** a component marked this way can only
  change through a whole-value write, so its insert/replace hooks see every change. Candidates:
  `ProcessingTierComponent`, occupancy markers, spawn record.
- **Required components:** a component can declare others that must exist alongside it (with default
  values); adding it adds them. This catches pairs that must always come together, which blueprints
  and the skeleton list handle by convention today.

**Bevy reference:** component hooks (`#[component(on_add = ..., on_insert = ..., on_replace = ...,
on_remove = ..., on_despawn = ...)]` or `register_component_hooks`) run synchronously for every
entity with the component, and receive a `DeferredWorld` that can read and queue commands but not make
structural changes directly. Observers (`app.add_observer(|event: On<Add, Burning>| ...)`, or
`commands.entity(e).observe(...)` for one entity) are the subscribable version of the same lifecycle
events, and also handle custom events, with optional propagation up a relationship (a click bubbling
from a child to its parent). `#[component(immutable)]` (0.16) makes a component replace-only, so hooks
see every change. `#[require(B)]` (0.15) inserts `B` with its default whenever `A` is added.

#### Named schedules, system sets and run conditions

System order is the module order (`RunsAfter`/`RunsBefore`) plus registration order within a module,
with a frame-start lane (`SystemManager.RegisterAtFrameStart(system, order)`, the game's orders in
`GameFrameStartOrder`: `NeighborhoodStreaming` then `SpawnMoves`) for the systems that must lead the frame. `BuiltInModulesTests` pins the resulting order. Whether a system runs at all is decided
inside it (pause is a `GameLoop` skip of the whole ECS; tier gates are in `TieredSystemRunner`). Two
things are hard to express: ordering a single system against another module's system, and "this
system doesn't run in this state" (menus, game over, a frozen map).
- **Named phases** in a fixed order (for example: frame start, input, streaming, decisions, actions,
  movement, resolution, cleanup). A system declares its phase, and a mod adds systems into a phase
  without caring about module order. The frame-start lane becomes the frame-start phase.
- **System sets:** a named group of systems (every damage-over-time system, every NPC decision system)
  that other systems or sets order against, so a mod's DoT runs with the built-in DoTs without naming
  each one.
- **Per-system ordering:** `before`/`after` against systems and sets, on top of module order,
  checked for cycles the same way `RunsAfter`/`RunsBefore` already are.
- **Run conditions:** a declared predicate on a system or set ("in state Playing", "session not
  paused", "any events of type X this frame") evaluated by `SystemManager` before running it. A
  condition on a set is checked once for the whole set.
- Module order stays for what it's for (registering components and configuring); phases and sets
  decide system order.

**Bevy reference:** the main schedule runs `First`, `PreUpdate`, `StateTransition`, `FixedUpdate` (as
many times as the fixed clock needs), `Update`, `PostUpdate`, `Last`, and games add their own schedules.
Systems join sets (`.in_set(DamageSet)`), sets are ordered with `configure_sets(...).chain()`, and any
system or set can be ordered `.before()`/`.after()` another. `.run_if(condition)` takes a system that
returns `bool` (`in_state(GameState::Playing)`, `on_message::<T>`, `resource_changed::<R>`); conditions
on a set are evaluated once per frame for the set. Plugins add systems into the app's schedules
without knowing about each other, which is the property wanted for mods here.

#### Workshop Debug tab: launch options

**Planned:** `PLAN-workshop-debug-tab-launch-options.md` (2026-10-24, decisions settled 2026-10-25).

The Debug Options tab was folded into the Debug tab (`PLAN-workshop-diagnostics-tab.md`, epic child 8, 2026-10-24),
which builds its Launch section with the diagnostics feature checkboxes only. Every other debug setting is still a
command-line flag typed by hand: `--seed=N`, `--map-size=N`, `--benchmark-frames=START-END`, `--headless`, and
`--setting=Module.Setting=Value` for module settings. Add them to the Launch section:
- A number field for the seed (plus "random") and the map size, a start and end frame for the benchmark range, a
  headless checkbox (disabled unless a range is set, the way `Program.cs` refuses it), and a row per declared module
  setting, typed by its `SettingKey<T>` (bool as a checkbox, numbers as number fields, enums as dropdowns) from
  `SettingsCatalog`.
- Already in place from the plan: the tab at the strip's right edge beside Play, Play and Build and Play passing the
  Launch section's arguments, the full command line shown, per-user persistence never in content.
- Generic in Cadence's Workshop: the engine-level flags (seed, benchmark range, headless, settings) are Engine's, so
  the section is shell-owned. A game adds rows for its own flags (`--map-size`) through a hook, as it adds tabs.
- A headless benchmark started here runs with no window; its report arrives over the diagnostics link and opens in the
  Reports section when it completes.

#### Workshop Debug tab: save a live capture

The Debug tab's Live section (`PLAN-workshop-diagnostics-tab.md`) keeps 10 minutes of a connected game's frames,
gauges and reports in memory, and loses them on the next Play. Unreal Insights records a live session as it streams and
reopens it later as a `.utrace` file.
- **Save capture:** write the session -- the hello (seed, features, gauge descriptors), the frame history, every
  periodic report and the startup report -- to `Log/diagnostics/capture-*.json` (or a compact binary beside it, decided
  by size), with the seed and frame range in its name.
- **Reopen:** captures appear in the Reports browser and open in the Live views, frozen, with the frame graph scrollable
  across the whole capture.
- **Record to file as it streams** (optional, a checkbox in the Launch section), so a crash or a long session isn't lost.
- Captures can be compared like benchmark runs (per-gauge and per-cost changes between two captures).

#### Common game elements in Engine: actions, auras, items and the activator base

Actions, auras, items and `IActionActivator` live in Game, but nearly every game this engine would host has them, they
are among the hottest paths at the entity counts it runs (activation, aura fields and ticks, inventory and stack
transfers, effect application), and the IDE's builders already treat them as content types any game would edit.
Investigate moving the shared core into Engine as optimized common elements, while each game keeps its specifics.
- **Research industry practice first, before any plan:** Unreal's Gameplay Ability System (`UGameplayAbility`,
  `UGameplayEffect`, attribute sets and gameplay cues are an engine plugin; each game subclasses abilities and authors
  effects as data), Unity's lack of any built-in equivalent and what popular packages provide, Godot's resource-based
  items and abilities, Bevy's ecosystem crates, and data-driven roguelike engines (Cataclysm DDA, Caves of Qud) --
  where each draws the line between engine and game, and what they optimize (pooled effect instances, tag queries,
  attribute aggregation, network prediction).
- **Candidates for Engine:** `ActivatableDefinition` and its catalogs, `ActionDefinition`/`ItemDefinition`/
  `AuraDefinition` cores, the `IActionActivator` base, the targeting spec and shape resolver (already partly Engine:
  `TargetShape`, `TargetShapeResolver`), the effect vocabulary's base (`Effect`, `IEffectEntry`, `EffectContext`),
  and their **content codecs** (Workshop's builders would then be engine tools any game gets).
- **Stays in Game:** each specific activator (Direct, Spell, Potion, Scroll, Wand, ToggleItem), each specific effect
  entry, stat modifiers, body parts, and every rule that names a game concept.
- **What to weigh:** Engine knowing no game (the layering rule CLAUDE.md enforces with architecture tests); how much of
  today's types names Game concepts (body parts, stat modifier targets, status effect types) and would need an
  extension point instead; the cost of indirection on hot paths versus the optimization a shared home allows; and
  whether mods and the IDE gain from a stable engine-level contract.
- The outcome may be "move these few, leave the rest"; the point is a decision backed by how shipped engines do it.

#### Sprite effect: overlap the glow's two texture reads

`SpriteUber.fx`'s `GlowAt` reads the glow texel of the tile under the read point, branches on its alpha, and only then
reads the filtered glow -- so a lit pixel waits out two texture fetches one after the other, while an unlit tile skips the
second read entirely. Every pixel of the map's ground image is lit (`SpriteGlow.AtPixel`), and most of it is usually unlit
tiles, so which costs less depends on how much of the screen auras reach.
- **The alternative:** issue both reads unconditionally and zero the filtered one by `step` on the own tile's alpha (or
  `[flatten]` the branch), so the two fetches are in flight together and no lit pixel serializes them.
- **Measure first:** windowed (the headless benchmark draws nothing), at a busy zoom, with few auras on screen and with
  the screen mostly lit (Holy Ground, lava), on the branch and the flattened version; GPU frame time, not CPU. Keep
  whichever wins on the common case, and only if the difference shows.
- Already in place, so measure against it: the fill is part of the ground image (`MapTileLayerCache`'s background colour), the glow's read point and texel transform are the vertex
  shader's, and one `GlowAt` serves both glow modes.

#### UIEngine: pointer enter/leave events instead of polled hover

`UiInputController.RefreshHoveredInteraction` sets `Element.IsPointerOver` on the hovered element and its ancestors, and
every consumer (tooltips, hover highlights, the hotbar) reads it in its own update -- Dear ImGui's model. Most
retained-mode toolkits send events instead: the DOM's `pointerenter`/`pointerleave`, WPF's `MouseEnter`/`MouseLeave`,
Unity's `IPointerEnterHandler`/`IPointerExitHandler`, Godot's `mouse_entered`/`mouse_exited`, bevy_picking's
`Pointer<Over>`/`Pointer<Out>`. `PLAN-unified-pointer-picking.md` Phase 2 chose the flag alone because every consumer
already updates. Investigate the pros and cons of adding events.
- **For:** an element that does nothing until hovered needs no per-update check; hover-start work (a tooltip's delay
  timer, a highlight, a sound) has one place to begin and end; a leave is never missed when an element stops reading
  the flag mid-hover (closed, pooled, hidden).
- **Against:** a second path beside the flag that must agree with it; event subscriptions on pooled elements
  (`ElementPoolService` already clears events on close); ordering questions (leave before enter, ancestors, what a
  re-test under a still cursor fires); and the hover timers that must tick live (the hotbar's) still poll.
- **Decide with:** a count of today's `IsPointerOver` readers and what each does per update, and whether any of them
  would get simpler or cheaper. The outcome may be "keep polling".

#### ListEditor: select several rows

Follows `PLAN-multi-select.md` (Decision 11): `ListEditor` opts in to `ListSelection<TItem>` (`SelectionMode.Multiple`)
so the inspector's lists (effect entries, a sprite's cells) can act on several rows at once.
- Remove (its X and the Delete key) takes every selected row as one change; Move up and Move down (and Ctrl+Up/Down,
  "UIEngine controls" above) move the selected rows together, keeping their order and stopping as a block at either end.
- Decide what a row is selected by: a click on the row's own content would reach its fields first, so likely a
  selection handle at the row's start, or a click on its empty space.
- Decide whether the Workshop's inspector copies and pastes selected entries between records -- the "copy and paste of a
  list entry" half of "Workshop bulk editing" -- through the same table-excerpt clipboard text Copy and Paste use.
- Checks: select three effect entries and remove them in one undo step; move two non-adjacent rows up together.

#### MultiChoiceField: range and toggle gestures in its list

Follows `PLAN-multi-select.md` (Decision 11). `MultiChoiceField`'s open list already picks several choices (a checkbox
each); give it the list gestures through `ListSelection<TItem>`:
- Shift+click checks or unchecks the range from the last choice clicked to this one, to the clicked choice's new state;
  Ctrl+A checks every choice listed (a second Ctrl+A unchecks them all); Space toggles the highlighted choice, and
  Shift+Up/Down extend the highlight, checking as they go.
- Keep `ChoicesChanged` raised once per gesture, never per choice.
- Decide whether type-ahead in the open list still only highlights (`PLAN-dropdown-type-ahead.md`) -- likely yes.
- Checks: Shift+click checks five tags in one gesture, and one `ChoicesChanged` fires; Ctrl+A twice clears them.

### Low Priority

#### Workshop Map tab: cursor light (2026-12-22)

A button on the Map tab that makes the cursor a light source while it is over the Area or Placement preview, so a
developer can try where a light should go without Build and Play for each spot.

- Pressed, the tile under the cursor gives light with Lighting on, stopped by walls as any light is. Off the preview, or
  with the button off, it is gone.
- **Which light:** a light-emitting aura from the content (`AuraDefinition.EmitsLight`; the wall torch's by default), so
  what is shown is what placing one gives. Decide whether pressing the button turns Lighting on.
- **Dragging a light source onto the map** shows its light at the tile under it in the same way. This part waits for
  dragging placements onto an area ("Workshop: edit map areas", High: entity placements and markers).
- It is a source moved in the preview build's `AuraField` as the cursor changes tile, which `AreaLightingSight` already
  notices; measure it on the neighborhood preview, which lights its whole 1024x1024 map.
- Checks: the light follows the cursor from tile to tile, stops at walls, matches a torch placed on the same tile, and
  leaves nothing behind when the cursor or the button does.

#### Workshop: automatic sheet slicing -- by grid, and from exported metadata

Two optional ways to make a sheet's sprites without placing each cell by hand.
- **By grid, no metadata** (Godot's "create tiles in non-transparent texture regions"): the sheet pane shades the grid
  cells that hold no opaque pixel, and a command makes one Options sprite per non-empty cell of the sheet or of a
  dragged range, named from the sheet and position, as one undo step (`ContentEditingTable.CreateNew(jsons, ...)`).
  The pixels are read once per texture (`Texture2D.GetData`), kept with it and dropped by
  `SpriteSheetService.ForgetTextures`. Not alpha-island detection (Unity's Automatic): islands merge sprites that
  touch, split a sprite with detached parts, and trim away the grid alignment that pivots and placement rely on.
- **From metadata**: import the JSON that TexturePacker and Aseprite export beside a PNG -- each frame's name,
  rectangle and pivot, and Aseprite's slices. A frame on the sheet's grid becomes a cell with its span, its name the
  sprite's name, its pivot the entry's. A frame off the grid needs something a grid can't express -- several grids
  per file, or a per-cell pixel rectangle (today one PNG is one sheet): decide that first. Import is a command that
  makes drafts, never a live link to the file.
- Both skip a sprite whose name is taken and say on the status line what they skipped.

#### Sprite packing: atlases built at load, if diagnostics show they pay

Packing the cells sprites use into a few large textures cuts texture switches, each of which ends a batch. For the map it
hardly matters: submitting its whole batch, every switch included, took 0.025 ms/frame with one PNG per sprite (Release,
walking, 2026-12-22). The inventory, the shop and the Workshop's Sprites tab haven't been measured.
1. **Diagnostics first.** Count texture switches and batch flushes per frame in `SpriteEffectBatch` as gauges (group
   "Rendering"), and measure them against draw time with the `phase-performance-testing` skill: the map at Team zoom
   with a crowd, the inventory and shop full of items, the Workshop's Sprites tab. Go on only if switches are a
   measurable share of the frame.
2. **Pack at load** (UIEngine, no content or file change): MaxRects over the cells the manifest uses, not whole sheets;
   2 px padding with edge pixels repeated outward; pages no larger than 4096 px (FNA HiDef); a map from (sheet, source
   rectangle) to (page, rectangle) built with `SpriteManifestResolver` and again on `ReplaceSprites`, carried on
   `SpriteView`. Decide whether the Workshop, which edits sheets, packs at all.
3. **Measure again** on the same scenarios, before and after (an A/B through the skill).

#### Linked sets: 47-tile blob (8-neighbour) linking, upgraded from 16-tile sets

A `Cardinal` set (16 slots, north/east/south/west) can't draw an inner corner: a piece joined north and east draws
the same whether or not the north-east tile joins too, so a concave corner shows no notch. A blob set joins all
eight neighbours -- a diagonal counting only when both sides beside it join -- which leaves 47 distinct pieces.
- **Format** (SpriteFormat): `SpriteLinking.Blob`, 47 slots per variant set in the standard blob order, with the
  8-bit mask to slot table and its layout in `SpriteLinkLayout`. `MapTerrainCells` reads the diagonals for a Blob part
  (off the map counts as joined, as today). Decide which parts may use it: walls' tops today, and floors if they come
  to link (terrain transitions are where inner corners show most).
- **Upgrade, nothing lost.** Every blob slot has one 4-neighbour equivalent: its mask with the diagonals dropped.
  - Changing a part from Cardinal to Blob is one `SpritePartEdits` step (Kind/Linking, as `ChangeKind` is) that puts
    each of the 16 pieces in its equivalent blob slot and leaves the other 31 empty.
  - An empty blob slot draws its 4-neighbour equivalent's piece, as an empty face slot draws the standalone piece
    today. An upgraded set draws exactly as before, and gains inner corners one slot at a time as they are drawn.
  - The cell picker marks a slot drawing a fallback, so what is left to draw is visible; Fill empty... and Copy to...
    handle blob sets.
  - Back from Blob to Cardinal keeps the 16 equivalent slots and asks first when it would drop drawn inner corners.
- **Compare first** with a corner-based set (a "dual grid": pieces drawn offset half a tile, chosen by their four
  corners), which draws inner corners with 16 pieces.
- **Tests**: every one of the 256 masks maps to its slot; an upgraded set draws the same piece for every mask as
  before; a drawn inner corner is used where its diagonal is open.

#### Workshop Test Preview

The Workshop always shows plain catalog values: a definition's own numbers, with no user (`PLAN-workshop-edit-actions.md`
Decision 9). A Test Preview mode lets the editor pick two premade entities, a caster and a target. The previews of an
action or item then show the values that result: ability-score bonuses, Outgoing and Incoming modifiers, spell
Intelligence scaling, immunities and what would be refused. It reads through `ActivationPreviews` as the game's details
do, beside the plain view, never in its place. Depends on an **Entity Editor**, which makes entities with set ability
scores, skills, items, actions and equipment and saves them as premade test entities. That editor is not yet a TODO
entry of its own.

#### Workshop live inspector

The Workshop's Debug tab showing a running game's entities and editing their components, over the diagnostics link
(`DiagnosticsLink`, `DiagnosticsLinkListener`). The last phase of `PLAN-generated-component-property-access.md`
(Phase 5, "only when wanted"); everything it reads and writes through is built (IMPLEMENTATION-NOTES "Component
property tables").
- **The link:** table descriptions (`ComponentPropertyTable`) and values as link messages, read in the game through
  the same tables and meanings Admin Mode's inspection uses (`GameViews.ComponentInspection`). The game applies the
  Workshop's requests between frames through `ComponentPropertyEdits`, as Admin Mode does: the link's receiver in the
  game stops discarding what the Workshop sends.
- **The view:** a Debug tab page listing entities by neighborhood and tier, filtered by component; the selected
  entity's components shown and edited with the same field rows (`ComponentPropertyFields` over `FieldRow`) and Edit
  mode rules as the in-game inspector.
- **Decide when scheduled:** its checks, and whether it also settles "Remote inspection of a running game"
  (Global), whose endpoint would answer the same requests for a script or a test.

#### Partial module replacement

A mod that replaces a built-in module by `Id` currently replaces all of it and must register every
component the built-in did (the replacement contract, see CLAUDE.md's Modding section). Let a mod
replace only the systems, only the components, or both. Whatever it doesn't replace comes from the
original module. For example, a mod could swap `SimpleHealthRegenSystem` for its own regen rule and
keep `HealthModule`'s pools and every other system. Open questions: how finely systems can be
replaced (per system or the whole set), how a replaced system keeps its place in the run order, and
how a component replacement with a different merge action is checked against what depends on it.

**Bevy reference:** a `PluginGroup` (`DefaultPlugins`) is built by a `PluginGroupBuilder` that can
replace one plugin (`.set(WindowPlugin { ... })`), remove one (`.disable::<LogPlugin>()`) or insert
one before or after another (`add_before`/`add_after`). That's replacement at the plugin level only,
the same granularity as today. Finer replacement in Bevy comes from system sets: a plugin puts its
systems in a named set, and another plugin can order against, or add a run condition to, that set
(see "Named schedules, system sets and run conditions", above). A set that a run condition turns off
while a replacement system runs in the same slot is one way to replace a single system.

#### Mod surface: hard to misuse

After the build pipeline plan (`PLAN-engine-build-pipeline.md`), go over everything a mod author
touches -- `IModule`/`IModule<TContext>`, the registration and declaration objects, `ModuleFactory`,
`GameModuleContext` -- and remove the ways to get it wrong that compile and fail silently. Known so far:
- `IModule`'s phases have default bodies, so a phase with a mistyped signature (`Configure(GameModuleContext
  context, int extra)`) compiles as an unrelated method and never runs -- the same drift
  `InputHookImplementationTests` catches for input hooks. `ModuleLoader` could check a mod's public
  methods named like a phase against the real signatures and report a mismatch as a `ModuleFailure`.
- `Id` defaults to `Guid.Empty`: a mod that forgets it can never replace a module, can't be named in
  another's `Requires`, and fails only when it declares a setting. Require it from mods (the loader
  reports a mod module with no Id), keeping the default only where nothing names the module.
- `GameModuleContext` hands every module the raw `ComponentManager` and `EntityManager`, so a mod can
  write any pool, spawn without the `EntityFactory` or destroy entities mid-iteration. Decide what a mod
  should reach directly and what only through Game's services, as Presentation does through views and
  commands.
- Failure text: every `ModuleFailure` a mod can cause should name the mod, the phase and the fix.

#### Reload mods without restarting

`ModuleLoader` already loads each mod DLL into its own collectible `AssemblyLoadContext`, so unloading
is possible, but nothing uses it: a changed mod means restarting the game. Let Admin Mode reload one
mod: end the session (or return to a start menu once one exists), unload the mod's context, reload the
DLL, and rebuild the session through `GameBootstrapper.Build`. Rebuilding the session avoids carrying
live entities across a changed component layout; reloading inside a running session is out of scope.
The collectible context only unloads if nothing still references the mod's types: event subscriptions,
static caches, registered blueprints and `SettingsCatalog` entries all have to go when the session
does. `WeakReference` on the context is how to test that it actually unloads.

**Unreal Engine reference:** Unreal plugins are modules with an explicit lifecycle
(`IModuleInterface::StartupModule` / `ShutdownModule`) that must undo everything they registered.
Live Coding patches changed functions into the running process, but it can't change class layouts
(new members need a restart), and the older Hot Reload, which swapped whole DLLs, was deprecated
because leftover references to old types corrupted state. That's the case for reloading at a session
boundary rather than in place. A `Shutdown`/unregister hook on `IModule`, mirroring Unreal's
`ShutdownModule`, would make "a mod releases what it registered" explicit.

**Bevy reference:** Bevy doesn't reload code either; plugins are compiled into the app, and
`bevy_dynamic_plugin` (loading plugins from dynamic libraries) was deprecated and removed. Its hot
reloading is for assets (see "Data tables for content", Game) and, experimentally (0.17's `hotpatching`
feature, built on Dioxus's `subsecond`), for changed system function bodies -- not for new components
or changed layouts. Both point the same way as Unreal: reload data
freely, reload code only at a boundary.

#### Content-only mods -- overriding files by path

Mods are DLLs only: `ModuleLoader` looks for `*.dll` and constructs `IModule` types. Replacing a
sprite, a sound or (once "Data tables for content", Game, exists) a table row means writing and
compiling a C# project, which excludes most would-be modders, and there's no way to ship art alone.
- **A mod folder can hold content:** files under a mod's `Content/` override the game's file at the
  same relative path (`Spritesheets/Wall_Tiles.png`, `SpriteManifest.json`, a loot table), in mod load
  order, the last mod winning. A mod may contain content, code or both.
- **Merging for structured files:** a whole-file override is right for images and sounds; for
  manifests and tables, a mod should add or replace entries by key rather than replace the file, so
  two mods adding sprites don't erase each other (the same rule as the Data tables item).
- **One lookup:** every content read goes through a single path resolver that knows the mod stack, so
  `SpriteSheetService`, fonts, audio and tables don't each learn about mods.
- **Reported like code mods:** a content file that fails to load is a `ModuleFailure`-style entry with
  the mod's name, and the game falls back to the base file.
- Pairs with "Reload mods without restarting" (above): content can reload in place, since it has no
  type identity to leak.
- **Sprite manifests merge in one place:** Presentation loads the manifest into one
  `SpriteManifestResolver` (`SpriteSheetService.Sprites`, built by `PresentationBootstrapper`); a mod's
  `SpriteManifest.json` entries merge there by name, checked by `SpriteManifestValidation` like the base
  file, and the startup missing-sprite check (`MissingSpriteCheck`) then sees the merged set.

**Godot reference:** resource packs. `ProjectSettings.load_resource_pack("mod.pck", replace_files =
true)` mounts a `.pck` or `.zip` into the virtual `res://` file system, and its files replace the
game's at the same paths for every later load. That's the standard way Godot games take mods, and it
works for any file type because everything loads through `ResourceLoader` by path. Its weakness is the
one noted above: two packs that both replace the same file conflict wholesale, so games with many mods
add their own merge layer for data files.

#### Equipment (Engine)

Slot/equip-unequip mechanics -- move an `InventoryItemStackComponent` stack into a slot, no new storage
primitive. Companion to the Game/Presentation equipment items below.

#### Pop-out windows: a UI window in an OS window of its own

Let a window of the IDE (first: the Workshop's Compare Previews; later the Debug tab's live views, a second inspector)
leave the main window for an OS window of its own, so it can be dragged to another monitor. Investigated 2026-11-15, no
code yet. Drawing is possible: SDL opens the second window and FNA can present into it (the `GraphicsDevice.Present`
overload taking a window handle). Everything above drawing assumes one window, and that is the work:
- **Input:** `UiInputController` reads one mouse and keyboard state and one screen space. A second window needs its own
  pointer position, hover, hit-test, focus and text input, routed by which OS window has focus (SDL events carry a
  window id).
- **Layers and screen size:** `UiLayerStack` and `UiRenderService.ScreenSize` are one screen. Decide whether a pop-out
  gets a stack of its own (likely: its own layers, render pass and size) or a slice of the main one.
- **Shared popups:** tooltips, the right-click menu and dropdowns must open in the window that asked for them.
- **Drawing:** the batch and render-state stack per window, a back buffer sized per window, and DPI per monitor.
- **Lifetime:** closing the OS window closes the UI window (and the reverse), the main window closing closes every
  pop-out, and a pop-out's position and monitor are kept per user (beside the Debug tab's launch options), never in content.
- **What pops out:** an action on the window (a title button, or dragging it past the main window's edge), and back in.
Checks: Compare Previews moved to a second monitor keeps following the selection and edits; hover, clicks, scrolling
and tooltips work in it; closing either window behaves; it opens where it was last left.

#### IDE bottom panel: an Output tab

The IDE's bottom panel (`PLAN-ide-shell-and-actions-items-tab.md`) has an Error List and a Dependents tab. Visual Studio
puts the console output of a build and of a running program in an Output tab beside them. Here that would be the trial
build's output (module load failures, settings failures, `Console.Error` lines that name no record), and the console
of a game started with Play, which runs as its own process, captured through its standard output and error.
- One more tab on the panel's list view (or a plain scrolling text view), with one source selector per producer (Trial
  build, Play) and a Clear button.
- Lines that name a record (a table and Guid) are clickable, as they are in the Error List.
- Pairs with "Debug/event logging with levels" (Global, Low): once logging has levels and sinks, an IDE sink feeds this
  tab and filters it by level.

#### IDE Error List: error codes

The IDE's Error List shows severity, description, table, record, field and layer. Visual Studio adds a **Code** column
(`CS0103`, `IDE0042`), which lets you search, filter and sort by kind of problem, and look one up by code.
- A stable code per kind of diagnostic: undeclared tag, toggle rule broken, targeting mode not allowed, record doesn't
  decode, reference to a draft, reference to a disabled record with no replacement, trial-build failure. Each check
  declares its own code beside its message, the way a refusal declares its `ActivationBlocker`, and a check added by a
  mod declares its own with a prefix of its own.
- The column, a filter by code, and a short description per code (shown in the row's tooltip).
- Codes are never reused or renumbered once assigned, so a search or a note that names one stays true.

#### Workshop Bugs tab

A Workshop tab where whoever is using it keeps a list of bugs found while developing or playing, so they reach the
developer and are tracked in one place.
- A bug is an editable title and description, shown as an editable card; the cards scroll, a search box filters them by
  title and description, and each card can be deleted.
- Saved to a JSON file of its own (not content: no layer, codec or Error List entry), written as cards change.
- Built on the editing tabs' controls (the multi-line text box, the search box), not a widget set of its own.

#### Copy With Formatting

Copying formatted text can either keep the formatting or leave it out. Offer both:
- **Copy** (Ctrl+C) stays the default and copies without formatting: plain text, as today. It's just called "Copy",
  never "Copy Without Formatting". Cut leaves the formatting out too.
- **Copy With Formatting** is a second context menu option, and also copies the formatting. Show it only where the
  control can hold formatted text. Enable it under Copy's rules (a selection, not masked), but only if the selection
  has formatting. Both options share one copy path and differ only in what they put on the clipboard.
- **Decide what goes on the clipboard:** our own markup as text (simple, but other programs would show the tags), or
  plain text plus a formatted version (HTML for other programs, our own format for ours), so each program pastes the
  best version it can read. The second needs SDL's clipboard data API (`SDL_SetClipboardData`), not
  `SDL_SetClipboardText`; check that FNA.NET's SDL3 wrapper exposes it. Colours saved by name need a real colour for
  other programs.
- **Decide what Paste does with formatting.** It pastes plain text today. Keeping the formatting could need its own
  option, and must never read tags in ordinary clipboard text.
- **Decide on a hotkey** for Copy With Formatting, or leave it in the menu only.
- `FormattedText.Slice` keeps the selection's styles. Also applies to "Selectable read-only text" (Engine, Medium) once
  that exists.

Checks: Copy and Ctrl+C on formatted text give plain text in Notepad, with no tags. Copy With Formatting keeps the
formatting in whatever the clipboard decision covers. On unformatted text, Copy With Formatting is disabled.

#### Workshop: offer only valid choices

The inspector offers every option a field's type allows, then reports the invalid ones as errors once chosen: an
`AuraSourceGrant` or `TerrainChange` in an aura's effects (an aura's tick places neither, `AuraContentValidation`),
`Both` targeting modes for Melee or Dodge (`TargetingContentValidation`), a shape beside Self on a toggle action
(`ToggleContentValidation`), a non-spell action for a scroll (`ScrollContentValidation`), a tag outside its field's
domain. Stop offering them: a dropdown, a polymorphic member list or a reference picker lists only what the record can
hold where it is.
- The validity comes from the same rule the check uses, asked before a choice instead of after (as
  `AuraContentValidation.PlacementOfEntryType` already answers for an entry type), never a copy of it kept in the
  inspector.
- An option offered nowhere stays reachable through the record's JSON, so **the errors stay**, as the safety net for
  hand-edited lines, mods and drafts written before a rule changed.
- Decide whether a value already held that a rule now refuses is shown greyed in the list or only as its error.
- **Fields that only matter for another field's value**, everywhere in the content: stop showing a field the record
  never reads. The first case is body-part targeting (`BodyPartTargeting`): Part type and Fallback are read only when
  Kind is Type, yet always shown, Part type reading Head (the enum's first value, since `BodyPartType` has no "none").
  Replace Kind and Part type with one choice -- Unspecified, Ground contact, Random, Head, Torso, Arm, ... -- with
  Fallback shown only for a part type. That changes the content format (a codec version step, existing lines read
  as before). Look for the same shape in every schema (a kind field and fields only one kind reads) and fold each
  the same way, or show the dependent fields only when they apply.

## Game

### High Priority

#### Movement off the action lock again: walking and casting together

A step sets the shared action lock today (`MovementSystem` through `ActionLockGate.Lock`), so a walk (part 3's
click-to-move, `PlayerWalk`) and an action wait on each other: casting while walking is hard to time, since every step
pushes the next cast back. Give movement its own cooldown again, so an entity can act while it walks.
- **Walking speed stays gated:** a step sets a movement cooldown of its own (a plain `uint` "can step again at" frame,
  compared at the reader), its length a variable speed from the walker's agility -- Dexterity, since the game has no
  Agility score -- on a curve of its own, separate from the action lock's. The diagonal x1.41 and the Legs/Feet
  penalties (`BodyPartEffectsSystem`) move onto it.
- **Dodge uses the movement cooldown**, not one of its own and never the action lock: the player can auto-path or
  dodge-move constantly, and dodge-moving costs only the constant input it needs. Its length follows everything a
  step's does -- Dexterity, the diagonal, and leg and foot damage (the Legs/Feet penalties) -- so a crawler with
  wounded legs dodges as slowly as it walks, never faster.
- **A step's slide lasts exactly the movement cooldown** (asked 2026-12-22), after every modifier: Dexterity, the
  diagonal, leg and foot damage, buffs and debuffs. The slide then reaches its tile just as the next step may start, so
  a walk looks like one steady movement at any speed. Today `MapEntityMotion` slides over the frames until the next step
  but no longer than `MaximumSlideFrames` (15, 0.25 s), so a slow walker glides, then stands still until its next step.
  - `EntityStepView.FramesUntilNextStep` reads the movement cooldown instead of the action lock, and the 0.25 s cap goes
    (or stays only for a creature so slow it would be drawn far from its tile).
  - The next step must start on the very frame the slide ends: a frame's wait between them shows as a stutter.
  - A cooldown changed mid-step (a leg wounded, a slow) changes the slide's remaining time with it, never its position.
- **Decide:** what a Delayed windup does to walking (part 3 holds a walk still during a windup, as today); what
  Stagger and Paralysis set (both cooldowns, today's rule); how the input buffer holds a move and an action at once;
  NPCs on the same rules.
- Overlaps "Walking and action animations" (Presentation, High), whose first part is this rule: build them as one, the
  animation's duration being the movement cooldown.

#### Isometric characters: art for the player and every creature (2026-12-22)

Was Phase 5b of `PLAN-isometric-stone-crypt.md`; moved here because no suitable pack has been found. **Waits for the user
to find and add a pack of isometric characters.** Until then the Player and Goblin records draw Pixel Crawler's art, the
only sprites still using it.

- **Player and Goblin** get cells from the new pack on their existing records, so every creature's art follows; then the
  Pixel Crawler sheets, their records and its folder go.
- **To settle when the pack arrives:** which picture stands for each creature, which way a still character faces (the
  pack may hold several directions), its size against the walls (Phase 6's table), and its licence.
- Walking animation and facing the way a creature moves stay out ("Walking and action animations").
- **Checked when** the player, goblins and larger creatures stand on their tiles at Phase 6's heights and look at home
  beside the walls, and nothing in the Sprites tab uses Pixel Crawler any more.

#### Default attack: a bindable action, race-driven for the player

A left click on a hostile creature walks up to it and stops (`PLAN-pathfinding-and-click-to-move.md` Decision 10):
nothing is attacked without an armed action. A default attack is the action a plain left click on a hostile uses, as
Diablo's primary skill: walk into its range, then use it, again while the button is held.
- **Bindable:** the player chooses which action it is, as any hotbar binding (the Actions window, drag onto a
  default-attack slot), and it shows where hotbar bindings show.
- **Race-driven default:** a race names the player's default attack (a Human's punch, a race with claws its claw), so a
  new crawler has one before choosing; a race override of that action follows `EntityActions`' resolution.
- **Equipment** replaces it while a weapon is held and puts the racial default back when it is unequipped
  ("Equipment (Game)").
- **Decide:** its slot (a new `HotkeySlot`, or the existing DefaultAttack slot, which holds Dodge today); what a held
  button does between uses (wait for the lock, or walk to follow a target that moves out of range); whether a windup
  attack as default is allowed; whether NPCs get the same field for their own behaviors.
- Walking into range is part 3's armed-click rule (`TargetResolution.IsAimAllowed` goals), so a ranged default attack
  never walks into melee.

#### Wands cast their spell, as scrolls do

A wand is its own copy of a spell today: `WandActivator` carries its own targeting, and the record its own `fx`, so the
Wand of Fireball (`Items.jsonl`) and the Fireball spell (`Actions.jsonl`) differ in damage, Burning stacking, range,
area, projectile hits and timing, and editing one in the Workshop never changes the other. Make a wand name its spell
by Guid the way a scroll does (IMPLEMENTATION-NOTES "Scrolls cast their spell"; `ScrollActivator`,
`ScrollContentValidation`): its targeting, effects and tags are the spell's, while its charges, timing and activation
effects stay the wand's own, and a wand record holds no `fx`. The spell must be a non-toggle `SpellActivator` action.
Decided:
- **Timing is the wand's own.** A wand never takes its spell's timing or cooldown (Immediate today, against
  Fireball's 180-frame windup).
- **Fixed power, never Intelligence.** A wand casts its spell at a fixed power, never scaled by its user's
  Intelligence. `SpellScalingEffects.Applies` decides by the implied `Spell` tag today, so a wand carrying its spell's
  tags would scale: the rule must leave wands out by their activator, not by a tag. Once spells have levels, a wand
  holds its spell at a set level (as a scroll will).
- **Delete the test wand** in `PlayerKit` (its targeting override has no place once targeting is the spell's) **and
  the wand grant in `TemporaryNpcLootGrant`** (its `with` on `WandActivator`'s charges).
- **The Workshop.** The wand's spell field offers Select... and New... (a new record starting as a spell, as a scroll's
  does: `ContentInspectorNewOffer.FieldsOf`), and a spell's change re-evaluates every wand and scroll on it.
- **Migrate the built-in wands**: each names a matching spell, or a new spell added for it.

Hold actions and items alike.

#### Actions and items that ignore self targeting

In Target mode, hovering any tile of the player's footprint marks the player for every action and item
(`ActionTargetingController.TrySelectActivationTarget`, through `TargetingView.MarkingPriorityAt`), so an attack hovered
over yourself marks you. That is right for Heal, potions and the Lantern, but not for something meant only for others.
Let a definition say it ignores its user as a target: a field on `TargetingSpec` (content, in its codec and schema, so
the Workshop shows it), read by the one marking rule in Game (`TargetResolution`), never by Presentation alone. While
it is set, the player's footprint marks nothing in Target mode and resolves as Ground, as an empty tile does; NPC aiming
(`TargetResolution.IsAimable`) and the nearest-target pick (which already never picks the player) follow the same rule.
Decide which built-ins set it (attacks, Magic Missile, Fireball) and hold the rule for actions and items alike.

#### Damage mitigation (armor)

Armor reduces the damage an entity takes by a share that grows with armor, never reaches 100%, and never makes a weak
attack useless. Most major games use this shape (WoW, League of Legends, Genshin Impact). Reference: Candlesan's YouTube
videos on damage formulas. Research more before implementation.

**The formula:**

`PercentageOfDamageMitigated = armor / (armor + (K + J * attackerLevel))`

- **K** sets how mitigation scales in this game. A smaller K means less armor makes a large difference in damage taken.
- **J** is the level multiplier: how much the level difference matters. Multiplying by the attacker's level means
  stronger foes hit harder and weaker foes hit softer, just by levelling up.
- **The total never reaches 100%.** The denominator always exceeds armor.
- **Each point of armor is worth the same.** Effective health is `health * (1 + armor / (K + J * attackerLevel))`, which
  grows linearly with armor. That is why the shape is popular: no diminishing returns per point, and no cap to hit.

**Values.** Player and enemy levels don't exist yet and will be added later, so estimate for now: K = 50, J = 5. Then
100 armor against a level 10 attacker mitigates 50%, 300 armor mitigates 75%, and 100 armor against a level 50 attacker
mitigates 25%. The real values depend on equipment scaling and balance preferences, set against the 1-300 ability score
system.

**Open questions:**
- **Where it applies.** Presumably at `HealthDamage`, with Incoming modifiers, so DoTs share it. Health costs
  (`HealthDrain`) are never reduced by damage reduction and stay that way.
- **Damage with no attacker.** Terrain and auras have no source entity and so no level. Use K alone, or an area level.
- **How it relates to damage types** (IMPLEMENTATION-NOTES "Damage types and immunities"). It replaces the interim
  Incoming rule there: each resistance is its own factor, so resistances multiply and only an immunity reaches 0.
  Decide whether armor mitigates physical damage only (the other types keeping their resistances), or each type
  has its own armor value on this formula. Immunity stays a hard gate before it either way.
- **How it relates to "Defensive buff spell -- damage reduction + healing over time".** Whether that buff grants armor
  or a flat Incoming modifier.

#### Buffs and debuffs from the same source don't stack

A second buff or debuff from the same source refreshes the first instead of adding beside it. This rewards using
different effects together and stops an item being used again and again for a bigger bonus.

**The problem today.** A `StatModifierGrant` stacks by default (`StatModifierStacking.Add`). Drinking Draught of
Insulation twice holds two -50% Fire Damage modifiers. Every potion's modifier stacks with itself the same way, which
is the exploit.

**The rule:**
- **What counts as the source.** "Source" is what granted the effect: the action, the item, the aura, or the terrain. It
  is not the entity that used it. Two Draughts of Insulation are the same source. A Draught of Insulation and a fire
  resistance spell are different sources, so they stack.
- **What a second grant does.** It refreshes the first's duration and keeps one modifier. It never holds two.
- **Status effects already work this way.** Poison and Burning refresh up to a set maximum of stacks per type.

**Work:**
- **Make refreshing the only behaviour.** `RefreshFromSameSource` (Holy Ground's blessing) and `RefreshFromAnySource`
  (an aura's tick, whose credited source changes) already refresh.
  - Remove `Add`, or make it something no built-in uses.
  - Key "same source" on the granting definition's Guid. Today it is keyed on `context.Source`, an `ActionSource` that
    names an entity, so two different potions drunk by one player count as the same source.
- **Decide the edge cases:**
  - Two different items with the same effect: they stack, because the source differs.
  - A stronger grant from the same source arriving while a weaker one runs: keep the stronger, or take the newer.
  - Immunities and activation disables (`StatusEffectImmunityGrant`, `ActivationDisableGrant`) follow the same rule.
- **Check the content.** Read every master record with a `StatModifierGrant` and confirm none relies on stacking with
  itself.
- **Item Details.** It shows no "Stackable" line, because nothing stacks with itself. If an exception is ever allowed,
  it gets a line then.

#### Resolve highest performance costs

Find and fix what costs the most per frame. Headless Release, seed 1, frames 600-3600, map 3072 (2026-10-29,
fingerprint `816159193C649584`, after the combat scan, aura lookup and movement fixes -- IMPLEMENTATION-NOTES
"Performance pass (2026-10-29)"): `EcsContext.Update` 1.15 ms/frame, of which `TestCombatBehaviorSystem` (now `NpcDecisionSystem`) 0.40,
`AuraSystem` 0.26, `MovementSystem` 0.14 and `BurningSystem` 0.07 (a quiet machine; a busy one reads ~10% higher on
every row). Since Ghosts became immune to Burning and Poison the world differs (fingerprint `EA01C26D6323B7D0`):
`BurningSystem` ~0.02, `AuraSystem` ~10% higher; save a fresh baseline before comparing. Run-to-run spread is ~1-5%, so a change must beat that to count. How to profile per method here (the
sampler's bias, the probes): that section.
- **AuraSystem, further:** `PLAN-aura-scaling.md` is done (IMPLEMENTATION-NOTES "Aura scaling", 2026-11-27): strongest
  wins, pulses for moving sources, one tick per target; the stress benchmark is
  `-ExtraArguments "--setting=AurasModule.StressAuraCreaturePercent=100"`. Left: pulse scans on workers (~3.9 ms a frame
  at 100% stress, ~0 without) once `PLAN-multithreading.md`'s fork-join exists -- workers scan, the main thread writes
  the records in order.
- **NpcDecisionSystem, further:** 0.44 ms/frame in Release (2026-11-12; the stand-in it replaced read 0.31 on the same
  machine), ~560 decisions a frame through the arbiter, EngageMelee the dearest behavior (~1 µs a decision in Debug);
  `PLAN-npc-behavior-composition.md` has the A/B. Its occupant scans now read the map's per-column occupancy masks
  (IMPLEMENTATION-NOTES "Occupied-cell scans": 0.538 -> 0.496 ms/frame, 2026-11-24), so a separate bit-per-cell map
  would only repeat them. What remains is the arbiter's own work per decision; profile it before choosing a change.
- **MovementSystem, further:** ~257 steps a frame, each still ~650 ns of scattered reads (the destination re-check,
  blocking state, transform, lock, map indexes). The remaining lever is that `NpcDecisionSystem` decides a step
  and `MovementSystem` takes it in the same frame with hundreds of entities between, so each entity's data is fetched
  from memory twice. Deciding and stepping in one pass would halve that, but changes the order entities act in (and so
  every seeded world). Decided against in the NPC behavior plan: deciding and stepping stay two systems.
- **BurningSystem, further:** with Ghosts immune, what is left is real burns (~540 ns a simple-health tick,
  ~400 ns a body part through `BodyPartBurningSystem`) and burns ticking on corpses (~40 k ticks in the range,
  ~0.007 ms/frame). Poison costs the same per tick on the same target, except a body-part creature (~870 ns: it goes
  through the general complex-health path rather than straight to one part).
- **First-use JIT stalls:** the worst frame (727, 6.5-16 ms) is the JIT compiling the first aura source removal's code
  path (7.6 of `DeathSystem`'s 7.8 ms); smaller ones at frames 736, 1228 and 1802. GameShell sets
  `TieredCompilation=false`, so every method is fully optimised on first call (~0.5 ms each). Tiered compilation on
  through the environment cut frame 727 to 3.0 ms but moved the run's worst frame elsewhere (9.4 ms) with the same
  average. Try compiling the gameplay assemblies ahead of time (ReadyToRun) or preparing the hot paths during loading,
  and A/B both the average and the worst frame.
- **GC pauses:** since the timer wheels reuse their slot lists (2026-11-27, IMPLEMENTATION-NOTES "Aura scaling"), a
  frame allocates ~3 KB on average without stress (it was ~27 KB, and ~64 KB before that) and the range 600-3600 has no
  gen-0 collection; what is left is the startup frames (970: ~0.5 MB) and, under stress, effects.
- **Measure each fix** with a `phase-performance-testing` A/B, Release, against a baseline saved just before it.

#### Intern an action source once per entity and cause

`ActionSource.FromEntity` resolves the entity's name and interns (name, crawler number, cause) in `EntityIdentities`
-- a lock and a dictionary lookup -- on every action or item use (`EffectContext.FromEntity`), as it did for the
identity alone before causes were recorded. Intern once per (entity, action or item) instead, on first use, if it
ever shows in a profile; a renamed entity or a newly drawn crawler number must still get a fresh identity.

#### Lingering areas -- effects that stay on their tiles

Every targeting shape hits once, at the moment it lands (PLAN-targeting-model.md). Most comparable games leave areas
behind that keep working for a while: DCSS clouds, Baldur's Gate 3 surfaces, ToME's lasting walls of fire, Divinity's
burning ground. Add a lingering area: a shape that stays on its tiles for a duration and affects whoever is in it.
- **Test implementation: Wall of Fire.** Its wall (PLAN-targeting-model.md, Phase 2: `Wall`, range 10, length 9) stays
  for **X seconds**, X scaled by the caster's Intelligence, burning whoever stands in or enters it. When the wall ends,
  its tiles keep a **burning ground** effect for **2X seconds**: lighter, Burning stacks only. So one cast leaves two
  lingering areas, one after the other, each with its own effects and duration.
- **What a lingering area is.** Decide between an entity per area (as an aura anchor is: the area's tiles, its source,
  its effects and a deadline on a timer wheel) and a temporary layer on the tiles themselves (a terrain overlay with an
  expiry). The anchor model already has ownership, destruction with a neighborhood's unload and the per-chunk index
  (`AuraSourceIndex`); the terrain model already has stepping on, standing in and repeats (`TerrainContactSystem`).
  Whichever it is, entering and standing in it reuse terrain contact's rules (apply on entering, then every repeat
  while there), never a second set.
- **Duration from Intelligence.** X comes from the caster's Intelligence at the cast, through the duration stat
  modifiers every duration already goes through (`EffectModifiers`) -- see "Scroll and spell durations scaling with
  Intelligence". Decide the curve, and whether the 2X follow-up is fixed at the cast or read when the wall ends.
- **Rules to decide:** overlapping areas of the same kind (add, refresh, or the stronger wins); credit (the caster's
  snapshot `ActionSource`, as kill credit does today); whether an area blocks movement or sight (Wall of Fire: neither,
  so it is a hazard to cross, not a barrier); what happens when its neighborhood unloads (it ends, as anchors do); NPCs
  avoiding lingering hazards (waits on "Grid pathfinding and navigation").
- **Presentation:** draw the area on its tiles for as long as it lasts (fire on the wall, embers on the burning ground),
  fading as it nears its end, and say what it does and how long it has left on hover.
- **Cost:** many areas at once must stay cheap -- index them by chunk like aura sources, and tick on a timer wheel, never a
  scan.

#### Flood fill -- explosions, gases and liquids that spread through open tiles

A shape today covers its tiles by geometry, and `ShapeLineOfSight` (PLAN-targeting-model.md) can only cut away what a
wall hides. Explosions, gases and liquids instead spread **through open tiles**, around corners and through doorways,
the way they do in Brogue, DCSS and Dwarf Fortress. Add flood fill. It is likely two options, because these spread for
different reasons:
- **Walk a distance (explosions).** Spread breadth-first from the anchor through open tiles, up to N steps, so a blast
  goes round a corner but not through a wall, and a room's doorway lets it out. Every reached tile is hit; its step
  count is its distance (for "Falloff in targeting").
- **Fill by volume (gases and liquids).** A quantity released at the anchor spreads tile to tile -- each step moving
  some of a tile's amount to its open neighbours -- until it either **reaches equilibrium** (liquid pooling in a room,
  every tile holding about the same) or **dissipates** (gas thinning until a tile's amount falls below a set minimum,
  where it is gone). The amount on a tile can scale the effect there. Brogue's gases (concentrations that spread and
  fade) and Dwarf Fortress's liquid depths are the references.
- **Fill speed** for both, in tiles (or spreading steps) per second: an explosion fills its whole reach within a frame or
  two; a liquid creeps over seconds; a gas drifts. With a speed, flood fill is a lingering area that changes shape
  while it lasts ("Lingering areas", above), so build the two together.
- **Rules to decide:** what counts as open (walls block; closed doors; entities never block a gas but might block a
  liquid's flow -- probably not); map layers (does a liquid fall to the layer below?); mixing (water on lava,
  gas on fire); a cap on tiles per fill and per frame, so a flood of a huge open area stays bounded; deterministic
  order (the same spread every run on a seed).
- **Content to test it with:** an explosion that rounds a corner, a poison gas cloud that fills a room and seeps out of
  its door, and a water pour that pools.

#### Falloff in targeting shapes

Every tile a shape covers gets the effect at full strength. Cogmind's explosions weaken toward their edge, and many games
have a strong centre and a weak rim. Auras already have this (`AuraFalloff`, Engine.Tiles: `Linear` or `None` by distance
from the source). Add an optional falloff to targeting.
- **What falls off:** `EffectContext.Magnitude`, which already scales amounts (damage, healing, stacks) and never
  durations, so every effect entry follows with no change.
- **Measured from:** the anchor for shapes that surround it (Circle, Ring, Square, Cross), the shape's origin for
  directional ones (Cone, Line, Wall), the walk distance for flood fill ("Flood fill", above), and per entity hit for a
  projectile with a hit count above 1 (each pierced target weaker than the last).
- **Kinds:** `None` (default, today), `Linear` to a set fraction at the edge, and steps (full in the centre, half beyond
  a radius). Reuse `AuraFalloff` -- generalised and renamed if it no longer only means auras -- rather than a second
  falloff.
- **Presentation:** the preview and telegraph show strength across the shape (a brighter centre), so a player can see
  where it is safest to stand.
- **Content to test it with:** Fireball with a linear falloff, and a piercing bolt that weakens with each target.

#### Fast projectile tile sweep

With travel time (PLAN-targeting-model.md, Phase 5), a projectile moves some tiles a frame and creatures move too. A
projectile and a creature can pass through each other without ever being on the same tile at a moment it checks.
- **The problem:** a projectile on tile 5 flies east at 2 tiles a frame; a goblin on tile 6 walks west, one tile this
  frame. Movement runs first: the goblin is now on tile 5. The projectile checks the tiles it crosses this frame -- 6 and
  7 -- finds both empty, and lands on 7. The two crossed each other, and nothing was hit.
- **The fix:** sweep every tile the projectile crosses this frame against both where each creature is now and where it
  was at the start of the frame (the frame's moves, `FrameEventBuffer`), and treat a creature that crossed the
  projectile's path as met, at the tile where they crossed. Decide which of several met in one frame comes first (the
  nearest to where the projectile started this frame), so the hit count stays exact.
- **Tests:** head-on crossings, a creature stepping sideways into the path, two creatures in one frame with a hit count
  of 1, and a projectile faster than one tile a frame against one slower than a tile a frame.

#### Melee targeting shapes -- Strike, Sweep and Whirlwind

Every melee attack today is an Adjacent ring (`QuickAttackAction`, `PowerAttackAction`): it hits
everyone around the attacker, and an NPC swings the whole ring (`EngageMelee`). Give
melee three shapes, all reaching only the tiles adjacent to the attacker's footprint, so a melee
action can be built to suit what it is:
- **Strike** (single target): one adjacent tile -- a stab or a jab that hits only what it's aimed
  at. Today's nearest equivalent is Dodge's pick (`TargetShape.SingleTarget`, Range 1,
  `DistanceMetric.Chebyshev`).
- **Sweep** (directional arc): the adjacent tiles on one side of the attacker, centred on the aimed
  tile -- a cleave. A new shape: `TargetShape.Cone` uses an angle threshold over a Chebyshev range, so
  either an adjacent-only arc is its own shape or Cone gains an adjacent-only form. Decide the arc's
  width (3 tiles for a 1x1 attacker?) and how it follows a larger footprint's edge.
- **Whirlwind** (circle): the whole adjacent ring, today's `TargetShape.Adjacent` and every current
  melee attack's shape. Stays Ground only.
- **Targeting modes:** Strike and Sweep follow the player's Target/Ground mode like any other aimed
  action. In Target mode they mark the adjacent entity; a Delayed one lands on the marked entity's
  tile, or the adjacent tile toward it if it stepped away (the "clamped to the farthest tile in range
  toward it" rule at Range 1), and Sweep centres its arc there. In Ground mode they hit whoever stands
  on the aimed tiles when they land. This lifts the "melee is Ground only" rule in
  `TargetingContentValidation` (and `TargetingModes.GroundOnly`'s doc comment) for Strike and Sweep;
  Whirlwind and other Adjacent shapes stay Ground only.
- **Content:** decide which shape QuickAttack and PowerAttack get, and whether more melee actions
  should show the other shapes.
- **NPCs** choose between them (aim Strike and Sweep at the adjacent hostile, Whirlwind when several
  are adjacent), so `EngageMelee` stops always swinging the ring.

Replaces the former "AOE vs targeted melee attacks (experimental)" entry, which kept melee Ground only.

#### Paralysis V2 -- body-part-scoped status effects

Paralysis can be applied to an entire entity or to individual body parts. A paralyzed body part
behaves exactly as if that part were disabled (`BodyPartStateComponent.IsDisabled`), so every existing
consequence -- `BodyPartEffectsSystem`'s movement and melee penalties included -- applies with no
paralysis-specific rules.

Burning is the only body-part-scoped effect today, and its per-part path is Burning-specific end to
end (`BodyPartBurningTimerComponent`, `BodyPartBurningSystem`, `BurningApplier`'s part path,
`HealthWindow.BuildBurningPartIds`). Refactor it into a generic body-part-scoped status effect that
any effect plugs into, with Paralysis as the second concrete implementation.

Poison follows as the third, restricted to the `Internal` body part -- or, for an entity
with simple health, the entire entity.

#### Merging body plans when an entity gains a second race

Bug: `EntityBodyParts.Update` seeds a body plan (`CreateState`) only when the entity has no
`BodyPartStateComponent` yet. Once one exists it bounds-checks `partId` against the fixed
`BodyPartStateComponent.MaximumParts` (16), not the entity's current `Count`. If a damaged entity
then gains a race (`EntityFactory.Apply`, e.g. Admin Mode "Apply > Human"; `RaceSlotsComponent`
merges it into the next empty slot), the new race's parts are never seeded: they read as 0 health,
and Damage/Heal writes to them go through without any error. Two 11-part races also give 22 parts,
more than `MaximumParts` allows, so `CreateState` throws for an undamaged hybrid and any damaged
entity's parts past index 16 can't be written at all.

A bounds-check fix alone isn't enough. The real gap is that a second race's body plan is just
concatenated onto the first (`TemplatesOf` returns first then second, and a part's id is its index
in that list). Plan the merge before fixing it:

- **Overlapping plans.** Human + Goblin both have a Head, Torso, Arms, Legs and so on. Decide whether
  a hybrid gets one of each overlapping part (whose template wins -- the first race, like appearance?
  the larger maximum health?) or both. A second Head or a third and fourth Arm has to mean something
  to `BodyPartEffectsSystem`'s movement/melee penalties and to whether an entity dies from a vital
  part.
- **Different plans.** Parts only one race has (wings, a tail) get added. Whatever the final count
  is, it must fit `MaximumParts`, or `MaximumParts` needs revisiting against the component size
  (see "Component size audit").
- **Position.** `VerticalPosition` only means something relative to the same race's other parts.
  Concatenating two races mixes two scales, so `BodyPartSelection.PickTopmost/PickBottommost` (and
  anything else using `BodyPartTargetRule`) can pick the wrong part. The merge has to produce one
  consistent ordering, e.g. positions normalized per race, or merged parts placed relative to the
  part they attach to.
- **Part ids.** Ids are indices stored in `BodyPartBurningTimerComponent` and anything else that
  names a part. Gaining a race on a live entity must not shift an existing part's id, or must remap
  every holder.
- **Live state.** Gaining a race while the entity has a state component must seed the added parts at
  full health and keep existing parts' damage, disabled flags and regen lockouts. Losing a race (if
  that ever becomes possible) needs the reverse.
- The merged plan belongs in `BlueprintRegistry.Resolve` / `ResolvedBlueprint` (cached, spawn record +
  applied list), not re-derived per read in `EntityBodyParts.TemplatesOf`.

Cover it with a test: damage a Goblin, apply Human, then check every part's health, the part count,
the topmost/bottommost picks, and that a burning part keeps its id.

#### Real map generation -- neighborhood templates, replacing TestMapBuilder

Authored pieces come from map areas (areas, palettes and fixed placements as content, stamped into the plan; IMPLEMENTATION-NOTES "Map areas, fixed placements and the Workshop Map tab") and "Area pools" (Medium); the generator asks pools for areas by tag instead of their eligibility, and joins areas through "Area entry points" (Medium).

The sliding window of 1024x1024 neighborhoods is in place: `NeighborhoodStreamer` generates each neighborhood on demand from its own
`NeighborhoodRecord` seed through `TestMapBuilder.GenerateNeighborhood`, which is still a stand-in --
random terrain and flat per-tile population rolls, with the hallway cross, shops and spawn only in
neighborhood (0, 0). Replace it with a generator where each neighborhood is built from a random
combination of four templates:

- **Layout template:** walls, corridors, terrain palette, landmarks.
- **MOB population template:** races and classes, placement rules, and a per-neighborhood population
  budget (replacing the flat 3%/2%/2% rolls that make creature count scale with area).
- **Neighborhood interaction template:** what joins adjacent neighborhoods (aligned corridors,
  faction borders, shared features, raids). Decided per pair of neighbors. Runtime behavior is the
  low-priority "Neighborhood interactions -- Outbound and Inbound" below.
- **Quest line template:** quest hooks placed into the chosen layout and population, possibly
  spanning neighborhoods.

Neighborhood placement is **randomized**: a given kind of neighborhood won't always appear at the
same coordinates, so relationships between neighbors must be generated dynamically rather than read
from a fixed world layout. Population density is defined per population template (dense goblin
warrens, sparse ones elsewhere).

Starting points from the plan's research (section 6): keep a rolling plan one ring outside the loaded
window, and roll each neighborhood's record (template choices plus its own seed) against its
already-assigned neighbors when the window shifts. By the time a neighborhood's tiles are generated,
every edge it shares is decided (the rolling equivalent of CDDA's overmap or Qud's world map).

**Keep generation order-independent** (IMPLEMENTATION-NOTES "Deterministic world generation"): every choice is derived
with `SeedMix` from the session seed and coordinates, never drawn from a sequence. A neighborhood's choices may read its
neighbours' derived values, never which neighbour was decided first: a shared edge is decided from the pair's own seed
(both coordinates, smaller first), and a template is picked from the neighborhood's seed among those compatible with
its four edges. `WorldGenerationIndependenceTests` must keep passing.
Interaction templates should be constraints on a single shared edge, since a record is rolled with
only some of its neighbors known. Generation reads only the record's own seed, never a shared
sequence, so contents don't depend on generation order or thread timing. Spelunky's role-based room
templates are a model for composing authored pieces randomly. The record, per-record seeding and
planning a neighborhood as data on a worker already exist (`NeighborhoodRecords`,
`TestMapBuilder.Plan` producing a `NeighborhoodPlan`, which the streamer applies under its per-frame
budget); the new generator produces the same plan. Subsumes the seed
plumbing in "Random map generation v1" below. Needs its own plan.

**Spawn order decides entity ids, and ids decide what the pools cost.** Packed and Multi pools index
entities through pages of 1024 ids, allocated on first write, so a component only some entities hold
costs a page for every id range one of its holders falls in. `TestMapBuilder` spawns a neighborhood
row by row, which interleaves every kind of entity through the neighborhood's whole id range. Random
Healing Shrines spawned that way touched every page of four pools: 31 MB of pools for 9,000 shrines,
and the aura system 18% slower. Spawning each neighborhood's shrines first, in batches, so their ids
are consecutive, brought that to 7.5 MB and 1.6% (`IMPLEMENTATION-NOTES.md`, "Auras, terrain contact, Healing Shrine, Holy Ground").

The generator should apply the same rule to everything it spawns: order a neighborhood's spawn list
so entities that hold the same components get consecutive ids -- grouped by blueprint, or by what the
blueprint builds (always-built props, then creatures, each race together), rather than by where they
stand. What that has to keep:
- **Placement priority.** Spawn order is also who gets a contested cell: an entity that doesn't fit
  where it was rolled is destroyed. Grouping changes which one loses, so the order of groups is a
  rule of the generator (fixtures and props before creatures, large footprints before small).
- **Spreading over frames.** The streamer applies a plan a batch at a time under its budget. Groups
  need the same batching the shrines got (a few dozen spawns a batch), not one batch per group.
- **Determinism.** The order must come from the plan alone, as now.
- **What it doesn't fix.** Skeletons hold only skeleton components, so this matters for what is built
  at spawn and for what a build adds later: creatures built on promotion keep the ids they were
  spawned with, so their built-only pools page by spawn order too. Measure with the memory report's
  per-pool MB against holder count; a pool far above (holders x component size) is paging.

**Unreal Engine reference:** two Unreal features cover this ground.
- *PCG framework:* generation is a graph of nodes (sample points, filter, pick from weighted lists,
  spawn), seeded per component so the same seed always gives the same result. At runtime, "runtime
  generation" builds cells on a partitioned grid around generation sources (the player) within a radius
  and discards them when they leave -- the same shape as `NeighborhoodStreamer`, and it also runs
  generation off the game thread. The ideas worth taking are hierarchical grid sizes (big features
  decided on a coarse grid, detail on a fine one, like templates first and then tiles) and a seed per
  cell, never a shared sequence. That's already the rule here.
- *Level Instances / Packed Level Actors:* an authored chunk of level (a room, a shop, a goblin camp) is
  saved once and placed many times as a unit. That's the authored-piece half of the Spelunky model:
  layout templates built from authored room chunks, stored as data (see "Data tables for content",
  Game), with the generator choosing and placing them.
- Unreal also ships an experimental Wave Function Collapse plugin, another way to fill a layout template
  from authored tile adjacency rules.

**Bevy reference:** Bevy's scenes (`DynamicScene`, saved as `.scn.ron`) are its prefabs: a set of
entities with their reflected components, spawned into the world as a unit, with entity references
inside the scene remapped to the new ids. An authored room or camp as a scene-like data file (tiles
plus spawn requests by blueprint Guid) is the same idea as Level Instances. Bevy has no procedural
generation framework in core.

**Godot reference:** Godot has no generation framework either, but ships `FastNoiseLite` (Simplex,
Perlin, cellular/Worley, value noise, fractal layering, domain warping), which is the usual building
block for cave shapes, terrain patches (lava pools, moss) and population density maps. Nothing
provides noise here yet; a small seeded noise type in `Engine.Math`, sampled from the neighborhood's
own seed so generation stays order-independent, is enough. Godot's terrain autotiling ("Autotiling
with terrain sets", Presentation) is the other half: the generator decides *what* each cell is, and
autotiling decides which edge or corner art it shows.

#### Simplify non-local combat for performance

A Delayed action's windup/telegraph/badge exist for player-visible tactical value -- an off-screen
entity's own windup buys it nothing (nothing is watching it) but still costs the same
`ActionLockComponent`/`PendingDelayedActionComponent`/`DelayedActionSystem` bookkeeping as an
on-screen one. Confirmed expensive at this game's real population scale: a live diagnostics capture
showed over 10,000 entities map-wide simultaneously mid-windup during ordinary NPC-vs-NPC combat
(`DelayedActionSystem` alone cost ~79ms of a 1000ms/sec budget before it was tiered -- see
`IMPLEMENTATION-NOTES.md`'s "Enemy Attack Indicator + follow-up combat/performance work" for that
fix, already landed; tiering cut the per-frame *visit* cost, this entry is about shrinking the
*population* that ever needs a windup in the first place).

For an entity outside Local processing tier (`ProcessingTierLevel.Local` -- `ActionTargetingController
.AllPendingDelayedActionTargets` already treats this as the visibility boundary for its own
telegraph), resolve its actions immediately instead of queuing a Delayed windup at all: skip
`ActionLockGate.Lock`/`PendingDelayedActionComponent` and call `ActivationEffectResolver.Apply` right
away, the same as an `Immediate` action. Shrinks `DelayedActionSystem`'s/`ActionLockSystem`'s own
per-frame population directly, without touching on-screen combat's telegraph/timing at all. Open
question: check tier at decision time (`EngageMelee`, cheaper --
never queues a windup for an already-non-Local entity) vs. at activation time
(`ActionActivationSystem.TryActivateDelayed`, also covers an entity that starts Local and drifts out
mid-windup). Whether Dodge/Block eligibility should get the same non-Local-entities-skip-it
treatment is a related, separate question worth deciding alongside this.

#### Inventory management rules

Interaction/restriction rules: stacking beyond exact-`ItemDefinition` match, who can pick up what,
item-item interactions. Storage + exact-match merging already exist.

#### Consumable items

Needs the item-instance-divergence design (a consumable's remaining-uses count is per-slot state that
doesn't exist yet) plus an actual "use" action.

#### Consumed resources -- ammunition and anything else that uses something up

Equipment that fires ammunition (bows, crossbows, slings), generalized into one system for anything that
uses up a consumable resource: arrows and bolts, a lantern's oil, a torch's fuel, a spell's components.
- **A consumer lists the resources it accepts, each with its own result:** a bow takes plain, fire and
  poison arrows, and each input applies its own effects. Which accepted input is used when several are
  held is the player's choice (a loaded input), never a guess.
- **Consumption is per activation or on a timer:** an arrow per shot is an activation effect, as a spell's
  mana is (costs as activation effects, IMPLEMENTATION-NOTES); oil burned while a lantern is lit is a
  toggle's periodic effect. Either way the consumer is refused when its input runs out, with its own
  `ActivationBlocker` and text, never a silent no-op.
- **One new resource kind:** an item taken from the holder's inventory, an `IResourceDrain` beside
  `ManaDrain`/`HealthDrain`, so `ActivationCosts` (the hotbar badge) counts it with nothing listing entry
  types.
- **Related:** "Equipment (Game)" (where a loaded input lives), "ItemBindingRule for hotkey-bound
  consumables" (a slot that follows the next stack of an input), "Consumable items" above.

#### Light-weakness damage, Scroll Mastery power-scaling

- Torch Light emits light (`AuraDefinition.EmitsLight`; IMPLEMENTATION-NOTES "Field of view and darkness"), so the
  reveal is done. Light-weakness damage is left: it checks the light level on the victim's tile, but `LightField`
  works light out only over the player's view, so it needs light levels wherever a light-weak creature stands (the
  same widening NPC sight needs, "Field of view and perception" below).
- `ScrollMasteryEffects.MasteryThreshold` (flat 200) should scale with the spell's power. Blocked on Action
  Effects gaining a power-scaling concept. (Mastery teaches the spell the scroll casts; nothing is synthesised.)
- Scroll skills (later) are stat modifiers conditioned on the `Item.Consumable.Scroll` activator tag, read live at
  use like any modifier. Range and area need targeting modifiers first; they join `SpellScalingEffects`, which is
  every spell's Intelligence scaling, a scroll's included (`PLAN-workshop-edit-actions.md` Decision 11).

#### Experience module

XP for kills (`EntityDiedEvent`) and quests (blocked on quest completion existing as a mechanic).
Level-up grants stat boosts/abilities per class. Needs a current/next-threshold Experience component +
HUD bar (candidate for the shared tick-fraction HUD bar item under Presentation). Check whether its
level-up curve can share math with Skills/Spell leveling below rather than three independent copies.
Show XP gained (and Level Up) as floating text above the player -- new `FloatingTextKind` values on the
Floating Text feature (`IMPLEMENTATION-NOTES.md`, "Floating Text"), with the notification carrying the full details.

#### Skills

Static bonuses via `StatModifierComponent` + new effects on top of an action -- the motivating case for
the DamageOverride generalization above. Level 0-15 normally, unlockable to 20, never decreases, up to
hundreds per player. Needs a `MultiComponentPool<SkillComponent>`-shaped store (per-entity/per-skill,
not single-instance). See Spell leveling below for the same shape at smaller scale -- share one leveling
primitive. Consumer: Player selection menu's skill-gated detail (Presentation, below).

#### Complex health for every race, or none -- decide before body parts spread further

Goblin and Human (so the player) grant `BodyPartComponent`; Fairy, Ghost and every non-creature
holder use `SimpleHealthComponent`. That split is the order the races happened to be converted in,
not a decision. Both extremes costed against Human's 11 parts (struct sizes from `Unsafe.SizeOf`,
per-system costs from a headless benchmark -- seed 1, frames 600-3600, `EcsContext.Update` at 1.489
ms/frame, 2026-09-17):

**Memory is the whole argument.** A part costs 48 B (32 B struct + 16 B of `MultiComponentPool` dense
side arrays) against `SimpleHealthComponent`'s 16 B (8 B + 8 B packed) -- **528 B vs 16 B per NPC,
33x** -- and it is paid for the whole loaded window (~660k race NPCs: 9 neighborhoods x ~73k, at 3%
ground / 2% underground / 2% flying of 1024²), not just the simulated part of it:

- All Simple: 660k instances, ~18 MB including `WorldSessionBootstrapper`'s 1.467x reserve.
- Today (~21% complex -- goblins are 49% of the ground roll only): 1.53M parts + 522k simple, ~116 MB.
- All Complex: **7.27M parts, ~520 MB** -- roughly +400 MB over today.

Two multipliers on top of that. Dense growth is linear (`_denseGrowthAmount` = 220k), so filling
7.27M takes ~33 `Array.Resize` passes -- ~5.7 GB copied, ending on a ~350 MB LOH array -- during
initial population, before the startup reserve exists to help. And `BodyPartComponent` holds a
`string Name`, so all ~520 MB is traced by every gen-2 GC, where the reference-free
`SimpleHealthComponent[]` is skipped outright. See "Component size audit" below.

**CPU is the cheap half.** Only Local plus the centre neighborhood simulate
(`SimulatedTierCount = 2`), so the health systems see ~10.8k entity-visits/sec whatever the world
size. Measured per visit: `SimpleHealthRegenSystem` ~135 ns; `ComplexHealthRegenSystem` ~550 ns plus
`BodyPartEffectsSystem` ~400 ns, which has no Simple counterpart -- **~7x per visit**. Extrapolated
to the whole population: all Simple ~0.024 ms/frame, today 0.060, all Complex ~0.17, so +8% of the
simulation budget at the top end. What rides along with it is worth more than the regen systems
themselves: `NpcDecisionContext.HealthFraction` (SelfHeal) and `MapViewQuery.GetHealthBarFraction` (per
visible entity, every Draw) turn `HealthQueries.TryGetTotals` into an 11-node chain walk;
`ComplexHealthRegenSystem.AccrueWhileFrozen` walks every part and sorts lockouts on tier promotion,
which lands on the window shift, already the spikiest frame; and a neighborhood load becomes 807k
`MultiComponentPool.Add` calls instead of 73k, inside `NeighborhoodStreamer`'s per-frame budget.

All of it scales linearly in part count -- 11 is Human's number, 6 parts halves everything above.

If every race should have body parts, these come first, then measure again:

1. Replace `BodyPartComponent.Name` with a `byte` id into a shared part-template table: 32 B -> 24 B,
   and the dense array becomes reference-free so gen-2 stops tracing 10M+ references.
2. Materialize parts lazily -- Simple until first damage, or on entry to a simulated tier -- so
   memory tracks the ~73k simulated instead of the 660k loaded.
3. Cache an entity's summed current/maximum so `HealthQueries.TryGetTotals` stops being a walk.

Not yet verified as an A/B: the figures above extrapolate one mixed-population benchmark rather than
two runs with every race converted each way. Do that A/B before committing to (2), which is the
expensive one to build.

#### Grid pathfinding and navigation

The player paths (PLAN-pathfinding-and-click-to-move.md; IMPLEMENTATION-NOTES "Pathfinding and click-to-move"):
`Engine.Tiles.GridPathSearch` (A*, octile, allocation-free once warm) searches by Game's `PathRules` (the step rule,
fixtures as walls, `"pc"` path costs on terrain and auras), and `PlayerWalk` follows, re-paths and waits on creatures.
NPCs don't path yet. Creatures move by random adjacent steps (the `WanderStep` behavior), and the NPC behavior plan's
Engage/Flee (`PLAN-npc-behavior-composition.md`) step one tile toward or away from a hostile, which gets stuck on the
first wall. Every planned feature that sends a creature somewhere needs this: `SeekTarget` ("Movement System"), NPCs
using shops, mobs looting corpses, corpse-cleanup NPCs, companions following through `EndOfLevelStairs`, NPCs avoiding
stairs, quest NPCs, and the plan's deferred errands.
- **Share the search:** an NPC searches with `GridPathSearch` and `PathRules`, knowing every tile (`IExploredTiles`
  null) until perception exists ("Field of view and perception"), and follows as `PlayerWalk` does: one search per
  step at most, other creatures handled at step time (wait, detour or swap), never baked into the path.
- **Per-agent cost filters:** one search, different rules per agent -- flyers ignore ground terrain, diggers can pass
  walls at a cost on `UnderGround`, a lava-immune creature doesn't avoid lava,
  a cowardly one weights tiles near hostiles (see "MapLayer interaction", Game). Costs stay on the terrain and aura
  definitions, so no per-tile nav data is stored.
- **Flow fields for crowds:** many creatures chasing the player share one Dijkstra map centred on the
  player (Local radius only, recomputed when the player moves a tile), instead of an A* each. Flee uses
  the same map, inverted and rescaled (Brogue's "safety map"), which avoids fleeing into corners.
- **Hierarchical search for long routes:** routes across neighborhoods (a shop 400 tiles away, quest
  NPCs) search an abstract graph of region entrances first (HPA*), computed per neighborhood when it
  loads, as part of the worker's `NeighborhoodPlan`. Only Local and Neighborhood tier creatures ever
  refine it to tiles.
- **Budgeted and cached:** path requests go through a queue with a per-frame node budget, like the
  streamer's unit budget, deterministic so benchmarks and seeds reproduce. A path is followed until it
  is blocked or its target moves more than a set distance, not recomputed every step. A committed path
  fits the plan's commitment deadlines.
- **Tier-aware:** Borough and Beyond don't path at all (frozen). A path is invalidated when its
  neighborhood unloads.
- **Admin Mode:** draw the selected creature's current path and the flow field (see "Debug drawing
  and an AI debugger", Presentation).

**Unreal Engine reference:** Unreal's `UNavigationSystemV1` builds a Recast navmesh and searches it with
Detour. Most of it is 3D geometry work that a tile grid doesn't need, but these ideas carry over:
- *Nav areas and query filters:* `UNavArea` subclasses give regions a travel and entry cost (or make them
  impassable), and a `UNavigationQueryFilter` per agent overrides those costs per query. That is the
  per-agent cost filter above.
- *Nav links:* `ANavLinkProxy` / smart links join places the mesh doesn't (jumps, ladders, doors), with
  custom traversal logic. These are stairs and layer changes (Land, Take Off, Burrow) here.
- *Navigation invokers:* `UNavigationInvokerComponent` builds navmesh only around chosen actors in huge
  worlds. That's the Local/Neighborhood-only rule here.
- *Async queries:* `FindPathAsync` runs pathfinding off the game thread and hands back results later.
  This is the queue above; a worker-thread version is possible if the map can be read safely.
- *Crowd avoidance:* `UCrowdFollowingComponent` (Detour Crowd) and RVO steer agents around each other.
  On a grid this reduces to swap/wait rules at step time.
- *Path following:* `UPathFollowingComponent` owns "walk this path", reports blocked/finished, and
  requests a repath when the goal actor moves past a tolerance. It's worth keeping this a separate
  concern from deciding where to go.
- *Mass AI's ZoneGraph* (lane graphs for thousands of agents) is the analogue of the flow fields and
  hierarchical graph above.

**Godot reference:** `AStarGrid2D` is the closest built-in model of the three engines. Set a `region`
and `cell_size`, call `update()`, mark cells with `set_point_solid` and `set_point_weight_scale`, and
query `get_id_path(from, to)` (with `allow_partial_path` to get as close as possible when the target is
unreachable). `diagonal_mode` chooses between always, never, at least one walkable neighbour, and
only if no obstacles (no corner cutting -- the rule wanted here), and the heuristic is selectable
(Euclidean, Manhattan, octile, Chebyshev). `jumping_enabled` switches on Jump Point Search, but Godot
ignores weight scales while it's on, which is the same trade-off here: JPS only on uniform-cost areas.
`AStar2D` is the general-graph version, which fits the hierarchical graph of neighborhood entrances.
Godot's `NavigationServer2D` also supports navigation layers per tile in a TileSet and
`NavigationAgent2D` with RVO avoidance, covering the same ground as the Unreal notes.

#### Field of view and perception, shared by fog of war and NPCs

**The player's half and light exist** (PLAN-field-of-view-and-darkness.md, IMPLEMENTATION-NOTES "Field of view and
darkness"): the symmetric sight rule over any footprint (`LineOfSight.ComputeVisibleFromFootprint`), the player's sight
(`PlayerSight`, in view and lit), light as an aura property added into a per-tile level (`LightField`, worked out only
over the player's view), and walls stopping every aura. What is left is the creatures' half: the NPC plan's
`NpcDecisionContext` still counts hostiles within a Chebyshev radius regardless of walls and light (NPCs ignore light,
Decision 13), light-weakness damage needs light levels away from the player, and Digger detection needs a non-visual
sense. Build them on what exists:
- **Field of view:** the sight rule the player uses, per creature. Symmetric, so if A sees B, B sees A, and neither the
  player nor an NPC gets an unfair ambush. A sweep costs about 0.1-0.25 ms for 1x1-3x3 in open ground, so per-visit
  NPC sweeps need the budget below.
- **Light:** a tile is seen if it's in view and lit, or within a creature's own darkvision radius. `LightField` would
  need to cover wherever a perceiving creature stands, not only the player's view.
- **Senses as a list:** sight (field of view plus light), hearing (noise events with a radius, raised
  by combat and movement, blocked or reduced by walls), and touch/damage (anything that hit me). A race
  declares which senses it has and their ranges; Diggers have tremorsense instead of sight.
- **Memory:** each perceiving creature keeps its last-known location of what it has perceived, with an
  age. Losing sight doesn't make a hostile vanish; the NPC goes to the last-known location. This is the
  "tracking" state in the plan's DCSS/Brogue research.
- **Factions:** perception reports hostile/neutral/friendly relative to the perceiver, so behavior code
  asks "hostiles I can see" rather than filtering by race.
- **Budget:** only Local creatures get real field-of-view checks. Neighborhood tier falls back to a
  cheap radius, and frozen tiers don't perceive. Computed on the creature's decision visit, not every
  frame, and cached for that visit like the plan's lazy perception.

**Unreal Engine reference:** `UAIPerceptionComponent` on the AI controller, fed by
`UAIPerceptionStimuliSourceComponent` on anything that can be sensed. Senses are separate classes:
`UAISense_Sight` (sight radius, a larger lose-sight radius for hysteresis, peripheral angle, auto-success
range from the last seen location), `UAISense_Hearing` (fed by `ReportNoiseEvent` with loudness and
range), `UAISense_Damage`, `UAISense_Touch` and `UAISense_Team`. Each stimulus has a max age, and the
component remembers the last sensed location after the stimulus is lost. Attitude comes from
`IGenericTeamAgentInterface` / `FGenericTeamId` (Friendly/Neutral/Hostile). Sight is budgeted: the
sense runs a capped number of line traces per tick (`MaxTracesPerTick`) and time-slices the rest, which
is the same idea as the Local-only budget here. Unreal has no built-in fog of war or 2D light map;
Paper2D sprites are lit by ordinary 3D lights. For those two, roguelikes are the reference (Brogue's
light and field of view, "symmetric shadowcasting" by Albert Ford).

**Godot reference:** Godot has the 2D lighting the other two lack (`PointLight2D`, `LightOccluder2D`,
`CanvasModulate`; see "Visual 2D lighting", Presentation), but it is purely visual -- a light's
reach isn't queryable by gameplay. Keep the split: the per-tile light level here is the gameplay
truth (what's lit, what's seen, what burns a light-weak creature), and the visual lighting pass reads
the same light sources to draw it. The two must agree on radius and falloff, so both read one light
source definition. Godot TileSets can carry occluder shapes per tile (occlusion layers); here that is
a "blocks sight" and "blocks light" flag on `TerrainDefinition` (beside `BlocksMovement`), read by both.

#### Stealth -- perception, sneaking, invisibility and sound detection

Symmetric: the player and creatures get the same full feature set. Anything a creature can do to stay
hidden the player can do too, and anything that lets a creature find the player lets the player find it.
Built on the senses in "Field of view and perception" above.
- **Perception:** a per-entity ability to notice what is hidden, rolled against the hider's stealth, with
  the senses' ranges. A hidden entity the player hasn't noticed isn't drawn or targetable; one only heard
  is drawn as a noise marker at the heard location, not as the creature.
- **Sneaking:** a movement mode, slower, that makes less noise and is harder to notice. The same mode for
  NPCs (an ambusher) as for the player.
- **Invisibility:** a status effect that removes its holder from the sight sense only. Hearing and touch
  still find it, so an invisible creature that attacks or walks loudly gives itself away.
- **Sound detection:** movement, combat and actions raise noise events with a loudness; walls reduce or
  block them; anyone in range with hearing perceives the location, not the entity.

### Medium Priority

#### Chests that show whether they are open or empty (2026-12-22)

Every chest draws closed. The art packs hold an open one for each ("Gothic Crypt Chest Open"), unused because nothing
tells Presentation a chest's state.
- Decide what the open picture means: being looted now, opened once, or empty. Only Game knows, so it is a fact read
  through a view, never worked out in the renderer.
- A chest going back into an unloaded neighborhood must keep whatever is decided, as item piles do.
- Loot boxes keep their closed chest and rarity frame.

#### Decorative fixtures (2026-12-22)

The art packs hold crates, barrels, braziers, sarcophagi and more that no blueprint uses. Add blueprints for a few and
place them in the starting area.
- Each says whether it blocks movement and sight; a lit brazier gives light through a light-emitting aura, as a wall
  torch does.
- They are ordinary entities, so nothing in the renderer changes. Larger ones test 2x1 footprints.

#### Forgiving dodge (2026-12-22)

A dodge whose way is blocked is spent in place ("Can't dodge that way"), though the cursor often points nearly at an
open tile beside it. Try the next closest direction first: aiming south with south blocked and the mouse slightly to the
south-east, dodge south-east; with the mouse slightly to the south-west, south-west.
- **Where:** `ActionTargetingController.TryDodgeAtOnce`. `DodgeFootprint.StepDirection` gives one direction for the
  pointer's tile; order the eight by their angle from the player to the pointer instead, and take the first
  `PlayerCommands.CanStepToward` allows. The angle is measured to the pointer itself, not its tile's centre, or
  "slightly to one side" is lost close to the player.
- **Decide:** how far it may turn (45 degrees either side is the forgiving case; 90 slides along a wall, which may not
  be what was meant); and what held movement keys do, since they have no "slightly": both neighbours are equally close,
  so either the cursor breaks the tie or keys stay strict.
- With no allowed direction open it dodges in place and says so, as today.
- "Enhanced dodges" (longer steps) and "NPCs dodge" should use the same rule.

#### Potion lob distance from weight and Strength

Every potion is thrown (`PotionTargetingContentValidation`: Lobbed, from no minimum range, with a range), and every
potion's range is 3 -- a placeholder, set in content and by the Workshop when a Potion activator is chosen
(`ActivatablePlaceholder.ThrownPotionStart`). How far a potion is lobbed should come from what is thrown and who throws
it: a lighter or heavier bottle (the item's weight, "Item weight and carry capacity scaling with Strength") and a
stronger character (Strength), so the range is worked out per throw rather than declared per potion.
- Decide the curve (weight against Strength) and whether it is a stat modifier on `MaximumRange` like spell scaling's
  (`SpellScalingEffects`) or a range computed from the two.
- When it lands, remove the Workshop setting a potion's range (`ThrownPotionStart`'s `"r"`), and the fixed range from
  every potion record and the "has a range" rule, if the range no longer comes from the record.
- The general case, any lobbed action's range growing with Strength and throwing skills, is "Lobbed paths: the arc and
  throwing range" (Low).

#### Auras granted by spells: Intelligence scaling and spell tags

Found reviewing auras against the action and item changes (2026-11-26, `PLAN-aura-scaling.md` "Not built by this plan"):
- **Size:** Intelligence scales a spell's area (`SpellScalingEffects`), but an aura the spell grants
  (`AuraSourceGrant`'s size) doesn't grow with it.
- **Tags:** an aura placed by a spell applies its effects with only the aura's own tags, so Anti-Magic doesn't affect it
  and a Magic-conditioned modifier doesn't apply to it. Decide whether a granted aura's effects carry the granting
  activation's implied tags.

#### Crawling

A slower movement mode: what a creature does by default when its legs are disabled, and what anyone can choose to be
harder to notice.
- **Legs disabled:** today `MovementDisabledComponent` stops every step (`MovementSystem` clears it), and an NPC still
  chooses Flee or Wander and goes nowhere -- left as it is on purpose until this lands. With crawling, disabled legs
  switch the creature to crawling instead of stopping it, so those steps are taken, slowly.
- **By choice:** a mode the player and NPCs can switch into for stealth -- the Sneaking mode of "Stealth -- perception,
  sneaking, invisibility and sound detection" (High), or a slower, quieter step below it. Decide which when both exist.
- **Cost:** a longer movement lock per step (a `MovementLockFrames` modifier, as leg damage already applies), not a new
  timer.
- **To decide:** whether arms matter (crawling with disabled arms too), what it does to melee and Dodge, and how it is
  drawn.

#### Container activator: containers opened from the inventory

A new activator for items that hold an inventory of their own: activating one opens its own inventory window. The player
can have several containers open at once, which opens up inventory management -- moving items between containers
inside the player's inventory, or from a container on the hotbar.
- Loot boxes don't get it (they are opened once, into their contents). Treasure chests do.
- The player can pick up a treasure chest, and it keeps its contents in their inventory. Weight rules gate this later
  ("Item weight and carry capacity scaling with Strength").
- Opening, moving and dropping go through the existing rules: `ContainerAccess` for which window opens, the inventory
  transfer for moving items, `ItemDrops` for putting a container down.

#### Use items in item piles and on corpses without picking them up

A context-menu option on a stack in a loot window (an item pile's, a corpse's, a container's) that uses it where it
lies -- toggles included (turning a lit Toxic Idol in a pile off, or one on) -- with no Take first.
- **Who holds it while used:** the effects' source is the player (an item is used by someone), but the stack stays with
  the pile or corpse. A toggle item's lit state is the unit's (`ToggleItemHolderSync`), so a toggle lit in place is held
  by the pile or corpse -- as a lit unit dropped there is (IMPLEMENTATION-NOTES "UI consistency: one path for every input") -- and its aura radiates
  from there.
- **Same path as everything else that uses an item:** the activation goes through `ItemActivationSystem` (blockers,
  action lock, windup, activation effects charged to the player), only with the stack found on another holder. Decide
  how a request names that holder; today `PendingItemActivationComponent` assumes the stack is the activator's own.
- **Rules:** within reach and loot rights (`ContainerAccess`), like Take; refused for a shop's stock. A consumable
  used in place consumes from the pile. Double-click in a loot window stays Take (UI consistency rule: a double-click is
  the window's whole-stack move), so this is a menu option only, labelled with the same words as the hotbar
  (`ActivationMenuLabels`).
- Hotkey binding: a stack the player doesn't hold can't be bound, as now.

#### Area pools

Map areas (IMPLEMENTATION-NOTES "Map areas, fixed placements and the Workshop Map tab") are placed only at fixed spots. A pool offers areas for generation to pick from: a
pre-made boss room in the middle of an otherwise random neighborhood, or a starting area for a new game.
- **Many to many:** a pool holds many areas, and an area can belong to many pools (the same goblin den in "Goblin
  dens" and "Floor 1 rooms"). A pool lists its members by area Guid with a weight; nothing on the area names its pools.
- **Selection** (DCSS vaults, CDDA weights): filter the members (eligibility -- which neighborhoods or floors, and
  an area already used once per world is out), roll the pool's chance, pick by weight, all from the layout seed so a
  neighborhood picks the same area on every visit.
- **Placement rules:** centre, anywhere that fits (rolled), or an offset; optional 90° turns and mirroring per area
  (CDDA `rotation`), turning rows, placements, markers and footprints together.
- **Area uniqueness:** once per world, once per floor (DCSS `uniq_`/`luniq_`).
- **The pool of starting areas replaces the 32x32 starting area** of the plan's fixed placement.
- Stamped as instances (the plan's "Area instances"), so a pool pick and a fixed placement go through one stamp.
- In the Workshop: pools in the Map tab's browser with each member's odds and thumbnail; the neighborhood preview shows
  which member a seed picks. Editing pools is part of "Workshop: edit map areas" (Engine, High).
- Real map generation ("Real map generation -- neighborhood templates", High) asks pools for areas by tag instead of
  their eligibility.

#### Nested areas

An area may contain other areas: a symbol or an explicit placement that stamps another area, or an area picked from a
pool, into the parent's box (DCSS subvaults, CDDA nested chunks). An alchemy training guild includes an "Alchemy
station" pool, and each station in it is a small area combining floor, a table, a cauldron, storage and protective
effects.
- The child's box is the symbol's bounding box or the placement's position; the child must fit, and its transparent
  cells keep the parent's.
- Seeds: the child instance's seed comes from the parent instance's seed and the placement id, so a nested pick is
  fixed per place like everything else in an area.
- Nesting depth is capped and cycles are refused at load (an area that contains itself through a pool).
- The Map tab previews the parent with its children stamped; the edit tab places a child area like an entity.
- Needs "Area pools" for nested picks; a fixed nested area doesn't.

#### Area entry points

Markers that say where an area connects to its surroundings or to another area (DCSS `@`, CDDA `joins`): a door
position, a corridor mouth, a stair.
- An entry point is an `AreaMarker` kind with a side and a width (and later a connection type: corridor, door,
  stairs).
- A pool's placement rule can require that an area's entry points line up with the generated corridors, or turn the
  area until they do.
- Real map generation joins areas through them: a corridor from each entry point to the neighborhood's network.
- "Areas that follow the player" uses them for both ends of a door: the door entity outside, the arrival point inside,
  and the way back out to the door that was used.

#### Areas that follow the player

The first time the player enters a Training Guild building, its interior is picked at random from a pool; every
Training Guild building entered after that leads to that same guild. To the player the door teleports them to one
place; mechanically every entrance reuses one area instance's map data, so an item left in the guild is there when
they come in through a door elsewhere.
- **Already in place** (IMPLEMENTATION-NOTES "Map areas, fixed placements and the Workshop Map tab", "Instances and stamping"): every stamp is an instance with its own
  key and seed, separate from the definition and from world position.
- **The binding:** a key ("Training Guild") to the instance picked the first time; per session, then saved.
- **Where an instance lives:** its own map, as floors are separate maps, or a reserved pocket region of the world map.
  Decide against processing tiers (the player must be Local inside it) and streaming.
- **Doors:** a door entity carries the binding key; entering moves the player to the instance's arrival entry point and
  remembers the door used, so leaving returns there ("Area entry points").
- **Persistence:** what is inside -- dropped items, a killed resident -- survives leaving and returning. Today's
  streamer destroys a neighborhood's entities on unload and regenerates its population, so this needs instance
  contents saved and restored ("Save and load Beyond neighborhoods", Global). Item piles are the exception already: their
  neighborhood's record keeps them (`ItemPileKeeping`), the model for keeping anything else.
- Needs "Area pools" (the random first pick) and "Area entry points".

#### Bouncing actions -- chain lightning

An action that hits one target, then jumps to the next nearest target from there, a set number of times (chain lightning).
Nothing like it exists: every activation resolves one shape once (`TargetResolution.Resolve`) and applies to what it
covers.
- **What it is.** Decide whether bouncing is part of the path (`PathTracer`, which already bounces off walls) or its own effect entry that
  applies its nested effects to a target, then finds and hits the next -- the second keeps the shape system unchanged and
  lets any effect bounce.
- **Rules to decide:** jump count and range per jump (a rounded radius, as every range is), whether it can return to a
  target already hit, how targets are chosen (nearest, random from a seeded roll, hostiles only), whether each jump falls
  off in damage (`Magnitude` per jump), whether a jump needs line of sight, and how it is credited.
- **Presentation:** the preview can show only the first target; the telegraph and floating text need to show the chain as
  it happens (each jump a short beam). Probably waits on "Gameplay Cues".
- **First content:** a Chain Lightning spell for the player, and an NPC that casts it.

#### Push and pull effects with a direction

Into the Breach is built on pushes; most tactics games have knockback, pulls and shoves. Nothing here moves another
entity, and no effect knows which way it was going. Add push and pull effect entries, and give every hit a direction to
read.
- **A direction on every hit.** The resolver already knows a shape's direction (caster toward the aimed tile) and anchor
  (PLAN-targeting-model.md); hand each hit its own direction in `EffectContext`: away from the anchor (a blast pushes
  outward), toward the caster (a pull), along the path (a beam shoves down its line), or across it (a wall's shove). The
  entry says which it uses.
- **Entries:** `Push(distance, direction kind)` and `Pull(distance)`, moving the entity tile by tile through the same
  rules as walking (`MovementCandidates`, the diagonal rule included), never `World.MoveEntity` directly.
- **Blocked moves:** what happens when the next tile is a wall or another entity is "Entity displacement with damage"
  (Low): stop there, take collision damage, or both (Into the Breach's bump damage). Decide it here, since this is what
  needs it.
- **Rules to decide:** large entities (move the whole footprint or not at all), immunity to being moved (bosses,
  anchored entities), order when one action pushes several entities into each other, interaction with a windup (a push
  cancels it, as Stagger does?) and Dodge.
- **Needed by:** "Moving a boss into its own attacks" (BOSS-MECHANICS.md).
- **Content to test it with:** a pushing blast (Circle, away from the centre), a pull (toward the caster), and a shoving
  beam.

#### Several aims in one action

Baldur's Gate 3's Magic Missile and Scorching Ray: one cast, several aims -- each dart or ray at a target of the
player's choosing, the same target allowed more than once. Every activation here has one aim (`TargetSelection`). Add
actions that take several aims, using Baldur's Gate 3 as the benchmark for how choosing them feels.
- **Target limit.** The action declares how many aims it takes (Magic Missile: 3), and whether one target may take more
  than one (BG3: yes for darts).
- **Manual.** The player picks each aim in turn while armed -- a click or a re-press per aim -- and the preview shows
  every aim chosen so far, numbered, with what is left. Right-click or Escape cancels as it does today; a way to undo the
  last aim (BG3 lets you remove one) is worth having.
- **Early activation.** The player can fire before reaching the limit (a key or a confirm on the last aim), with the aims
  chosen so far; whether the unused aims are lost or reduce the cost is the action's to say.
- **Automatic.** The action picks its own aims up to the limit: nearest targets first, spread across distinct targets
  before repeating, or rolled from a seeded random (the same choices "Bouncing actions" makes; share them). NPCs always
  use the automatic form.
- **Resolution.** The activation carries a list of aims instead of one; each resolves through `TargetResolution` with
  the same spec, so every path, shape and wall rule works per aim. Costs are paid once; a Delayed windup fixes every aim
  at confirm and resolves them together, or one after another (Scorching Ray's rays), which the action declares.
- **Content to test it with:** Magic Missile with 3 darts (manual), and an automatic multi-target spell for an NPC.

#### Anchored effects: a maximum distance from the caster

Version 2 of "an anchored effect is cancelled when it is too far from its caster" (aura stage 3).
Version 1 cancels it only when the neighborhood holding it, or its caster, unloads. Version 2 gives
each cast an explicit maximum distance, from the action and the caster's modifiers (a new
`StatModifierTarget`), checked as the caster moves; past it the anchor ends, and a toggle holding it
switches off, the same as version 1's cancellation. Decide whether the check runs on the caster's
moves (cheap, exact) or on the anchor's own timer.

#### Spell customization at the time of casting

A spell's numbers chosen as it is cast: Magic Missile picks a strength, with a mana cost that scales
with it; a light spell picks a radius. Only spells for now. Wands and potions get theirs when they are
made (crafting), not when used. Needs: a per-spell declaration of what can be chosen and its range,
how the choice scales the cost, a casting UI (likely a step after arming, or a modifier key with the
mouse wheel), and the choice carried on the activation request and the windup like the target
selection is. A light's radius is its aura size (`AuraSourceGrant.Size`); see also
"Spell leveling".

#### Body part disablement that lasts -- injury states, and thresholds instead of 0 HP

A body part is disabled only while its `CurrentHealth` is exactly 0 (`BodyPartStateComponent.IsDisabled`,
set in `EntityBodyParts` when a part hits 0 and cleared the instant any heal or regen tick raises it).
Passive regen (`ComplexHealthRegenSystem`) starts again as soon as the regen lockout ends, so a destroyed
arm or leg is usable again a few frames later. `BodyPartEffectsSystem` also only re-scores an entity once
a second (`StripeCount` = frames per second), so the `MeleeDisabledComponent`/`MovementDisabledComponent`
hard blocks often never appear at all, and the disabled-action work (IMPLEMENTATION-NOTES.md "Disabled actions") has almost
nothing to show. Destroying a limb should matter.

Re-plan it from the state model up:
- **Split "disabled" into injury states**, each with its own rule for healing, e.g.:
  - *Impaired* -- below a threshold, heals normally.
  - *Disabled* -- at 0, passive regen paused for a while (longer than the current lockout).
  - *Broken/Crippled* -- passive regen can't lift it out of the state; an active heal or a specific item
    (splint, bandage, healing potion tier) is needed.
  - *Severed/Destroyed* -- nothing heals it; needs regeneration magic or a resurrection-tier effect.
  How a part enters each state (overkill damage beyond 0, damage type -- crushing breaks, slashing
  severs, a crit, a status effect like Paralysis V2 above) is part of the design. Health owns the states;
  other features read them through Health's API (Poison/Burning are the model, CLAUDE.md "Modding").
- **Stop actions at thresholds, not only at 0 HP.** An action's requirement is a percentage or a state
  per body part type, so a badly damaged arm can refuse Power Attack before it refuses Quick Attack. This
  folds into "Melee actions should declare which body parts perform them" (Low Priority) and the
  disabled-action reasons (`ActivationBlocker`), whose melee text becomes body-plan specific then.
- **Score on change, not on a timer.** The hard-block markers (and the penalties) should update when a
  part's state changes, not once a second, so a block and its tooltip appear the frame the arm breaks.
- Keep regen and heal paths going through one state check (`ComplexHealthHeal`, `ComplexHealthRegenSystem`,
  `BodyPartSelection` already skip lockouts together), so a spell, a potion and a regen tick agree on
  what can be healed. "Player-selected healing priority" (Low Priority) must skip parts that can't be healed.
- Presentation: the Health window shows each part's state, and the HUD/tooltips name it.

Open questions: how many states, and whether they're a ladder (each worse than the last) or independent
flags; whether Simple-health entities get any of it; how a state interacts with Maximum Health changes
(`MaximumHealthShift`).

#### Limb requirements -- what an action needs from arms, hands, legs and feet, for any number of them

Today `BodyPartEffectsSystem` decides limb effects with two blanket rules, and its modifiers carry the wrong
name. Replace all three with one declared, count-aware model. Reopens the confirmed limb decisions
(memory "Body part gameplay effects landed": multiplicative compounding, block only when every part is
disabled, a Wing suppresses the leg rule) -- they were made for two-armed, two-legged humanoids with no
equipment, and this entry supersedes them once settled.

**What is wrong today**
- **The label.** `SyncModifier` grants both penalties from `ActionSource.Admin`, so a tooltip reads
  "Admin (melee): -100%" and "Admin" beside real admin bonuses. Each penalty needs its own source that
  names it ("Injured arms (melee)", "Injured legs"), through `ActionSourceNaming` -- a new `ActionSource`
  kind (body part effects, or the part itself once a requirement names the acting part) rather than a
  name special-cased in Presentation.
- **The arm rule.** `SyncArmPenalty` multiplies every Arm's and Hand's health fraction into one melee
  OutgoingDamage multiplier: one destroyed hand is a 0% multiplier (-100%), so a goblin with a broken
  left hand and a whole right arm can hit for nothing, while `MeleeDisabledComponent` -- the hard block --
  needs every Arm and Hand at 0. The penalty and the block disagree, and neither knows which hand acts.
- **The leg rule.** `SyncLegPenalty` multiplies `2 - fraction` per Leg and Foot into MovementLockFrames
  (each part up to x2, so four injured parts compound to x16 on a humanoid, and a spider's eight legs to
  x256 long before any is gone), and `MovementDisabledComponent` needs every Leg and Foot at 0. More legs
  makes a creature *more* fragile, the opposite of what more legs should mean. Any working Wing cancels
  all of it, though nothing yet says the creature is flying.
- Arms and hands, legs and feet are separate parts with no link between them (`BodyPartTemplate` has no
  parent), so "a hand at the end of a destroyed arm" can't be asked.

**Model: capacities, not part counts** (the research below agrees on this)
- **Limbs are chains.** A body plan template names each part's parent (Hand → Arm, Foot → Leg, a claw
  → a tentacle), so a *limb* is a root part and what hangs off it. A limb's working fraction is the
  product along the chain, or the weakest link -- to decide (the weakest link reads more plainly: a
  severed hand means a useless grasp whatever the arm's health).
- **Each limb provides capacities.** A part template declares what it gives: `Grasp` (hands, claws that
  hold, a prehensile tail), `Manipulate` (fine work: fingers -- scrolls, wands, lock picks, potions),
  `Strike` (anything that can hit: fists, claws, tail, horns, head), `Stance` (support: legs, feet,
  tentacles, a slime's base), `Flight` (wings, which also need a state: flying -- the Flying layer --
  before they replace stance). A limb's capacity is the declared amount scaled by its working fraction.
- **An entity's capacity is pooled across limbs, best first.** Sort the limbs by working fraction and
  take what an action needs from the best ones; spares are used only when the best are hurt. So a
  four-armed creature with one broken arm still wields a two-handed weapon at full strength, and a spider
  missing two legs of eight still walks normally.
- **An action declares what it needs** (on `ActivatableDefinition` or its activator, decoded content):
  per capacity, a `Required` count, an optional `Improved` count, and how the count's quality maps to
  effect. The kinds the user listed, as declarations:
  - *No limbs* (most spells, shouts, auras, breath): needs nothing; limbs never penalise it. Somatic
    spells (gestures) can opt in with `Manipulate 1`.
  - *One-handed* (dagger, Quick Attack, a thrown potion, reading a scroll, a wand): `Grasp 1`. Uses the
    single best grasping limb; others are irrelevant. Penalty = that limb's fraction, never the product
    of all of them.
  - *Two-handed required* (great weapon, bow, Power Attack if it becomes a two-handed swing): `Grasp 2`.
    Uses the two best; blocked when fewer than two limbs can grasp at all. Penalty from the worse of the
    two (or their average -- to decide).
  - *One-handed, better with two* (bastard sword, a staff, a heavy lift): `Grasp 1, Improved 2` -- works
    with one, gains a bonus (damage, accuracy, a faster lock) when a second working limb is free. The
    bonus scales with the second limb's fraction; a creature with more limbs gains nothing past
    `Improved`.
  - *Dual / off-hand* (an off-hand punch, dual wielding once Equipment exists): `Grasp 1` naming a
    *different* limb from the main action's, so the two can't use one hand.
  - *Limbs in parallel* (a multi-armed flurry, a spider's leg sweep): `Strike N, scales with count` --
    hits once per working limb up to N, each at its limb's fraction.
  - *Feet / stance* (Kick, Dodge, Charge, Jump, Stomp): `Stance N`, where N is a fraction of the body
    plan's stance limbs, not a fixed count ("half my legs"), so a quadruped kicks with one leg while
    three hold it up, and a biped kicking needs the other one sound. Kick also uses the kicking leg's
    `Strike`.
  - *Movement itself* is a stance requirement on every step: speed (MovementLockFrames) follows the
    entity's stance capacity as a fraction of its plan's (`working stance / total stance`, best first),
    with a floor where it can't stand (below half its stance limbs: it crawls -- slow, no Dodge -- and
    at none it can't move). Flying replaces stance with flight while airborne, not merely because a wing
    exists.
- **Damaged vs disabled.** Damaged scales (by the limb's fraction, through the action's declared
  curve -- linear, or flat above a threshold); disabled removes the limb from the pool entirely. With
  "Body part disablement that lasts" (above), a requirement can name a state ("needs a grasp not
  Broken") or a threshold ("Power Attack refuses below 50%"), so a hurt arm refuses the heavy swing
  before the light one.
- **Blocking is per action, from its declaration.** An action whose requirement can't be met at all is
  blocked with its own `ActivationBlocker` (and text naming the part: "Right hand is broken", "Needs two
  hands"), replacing `MeleeDisabledComponent` and `ActivationQueries.GetBlocker`'s hard-wired
  "`Delivery.Melee` + every Arm/Hand disabled" rule. `MovementDisabledComponent` becomes "stance capacity
  below the crawl floor and not flying".
- **Penalties are per action, not per entity.** A blanket melee OutgoingDamage modifier can't express
  "one hand matters for this, two for that". The scaling is computed at activation from the acting
  limbs (like `EffectModifiers.Scale`) and shown in the breakdown as its own row ("Injured right hand:
  -40%"). Movement stays a modifier, since every step uses it.
- **Equipment** (when it lands) binds to specific limbs: a weapon held in the right hand makes that hand
  the acting limb for its attacks and occupies it, so `Grasp` pooling counts only free limbs. Until then,
  pooling chooses.
- **Simple-health entities** have no parts: they meet every requirement at full strength. A body plan
  with no grasping limb (a slime, a wolf) can't use `Grasp` actions at all -- content must give it
  `Strike`-based attacks (bite) instead, checked by a content validation like `TargetingContentValidation`.

**Research leads**
- RimWorld capacities: Manipulation and Moving are computed from parts (each hand/arm contributes, a lost
  part's share drops, with a minimum floor), and the pawn's abilities read the capacity, not the parts --
  the model above.
- Dwarf Fortress: parts carry `GRASP` and `STANCE` tokens; a creature falls over when it loses too many
  stance parts and can still crawl; two-handed weapons need two grasp parts free; multi-limbed creatures
  just have more grasp/stance parts. Source of the count-based rule.
- Cataclysm: DDA limb scores: each limb type contributes named scores (manipulator, block, balance,
  footing, movement speed) scaled by its health and encumbrance, summed per character; actions read the
  scores they need. Source of "scores per capacity, scaled by health".
- D&D-style "two-handed / versatile / light" weapon properties: the vocabulary for `Grasp 2`,
  `Grasp 1, Improved 2` and dual wielding.

**Open questions**
- Weakest link or product along a limb chain; worse-of or average for a two-limb requirement.
- Whether `Improved` is a bonus on top of the normal amount or the normal amount with a penalty for one
  limb (content reads the first more plainly).
- How Strike pools for creatures whose head or tail attacks (does a destroyed head stop a bite before
  death, or is the head vital and moot).
- Where the declaration lives: on the activator, the definition, or a new `IEffectEntry`-like
  requirement list with codecs (the Workshop inspector would then edit it for free).

Folds in "Melee actions should declare which body parts perform them" (Low Priority, delete it when
this lands) and the "Stop actions at thresholds" part of "Body part disablement that lasts" above;
"Severed limbs" (Low Priority) is the disabled state this pools around.

#### Component size audit

Measured with `Unsafe.SizeOf`. Every loaded entity pays for these, and a neighborhood streams in about
73k creatures at a time, so bytes per instance are memory, cache misses and streaming cost at once.
Most of the original list landed with the deferred-build work (2026-09-23): `RaceComponent`/
`ClassComponent` became two-`ushort` slot components, `BodyPartComponent` became race templates plus a
per-entity state component, `ActionInstanceComponent` became per-definition grants, and
`InventoryItemStackComponent` went 56 -> 24 B (interned item id, counter stack id, counter acquisition
sequence) with `MovementComponent` 40 -> 32 B.

Where the bytes are (memory report of 2026-10-25, 662,885 entities, 184 MB of pools):

- **`InventoryItemStackComponent` is 74.6 MB of it, and the struct is the smaller part.** 583k stacks
  x 24 B is 14 MB. A Multi pool slot also carries 16 B of bookkeeping (entity id, version, next,
  previous), and stacks are built-only, so `WorldSessionBootstrapper` reserves 3.3x the startup count
  for the three built neighborhoods a walk settles at: about 1.75M slots x 40 B, plus the chain pages.
  The count is NPCs carrying items, which stays: NPCs will use what they hold once behaviors land, so
  loot is never rolled at death. `TemporaryNpcLootGrant`'s ~8 stacks per NPC is placeholder density;
  real loot tables decide the real size.
- **Strings are not a component cost.** `DisplayTextComponent`, `SpriteComponent` and
  `GlyphComponent` are per-instance overrides with no instances in a normal session; names and
  descriptions are held once per definition, and `EntityIdentities` interns source names. String
  literals live on the frozen heap, which no GC scans, so moving them to localization files is for
  translation, never memory.
- **The other reference-holding pools are tiny** (`ShopComponent`, `ActionInstanceComponent`,
  `UnclaimedAchievementLootboxComponent`: under ten instances each). `PendingWindupComponent` is 72 B
  with no references and ~1.4k instances; its `ActivatableReference` carries a `Guid` action id where a
  catalog index would do, not worth doing at that count.

Overrides. Today an `Override` is rare and shared: only wands carry one, and every NPC rolling the
same charges shares one `GetOrCreateDerived` definition. Overrides are expected to become rare and
**unique** -- one sword with more damage, another with a better crit rate, a third with a fire element
-- with identical ones the exception (the same healing item crafted many times with the same
heal-over-time buff). That changes the weighing:

- **Move the reference to a side table keyed by stack instance id.** The struct goes 24 -> 16 B for
  every stack (about 14 MB at the reserved capacity), and the pool array holds no references, so a
  full GC doesn't walk 1.75M slots and a fresh override (a gen-0 object) written into it doesn't
  dirty a card in a large-object array. The table needs a real owner that removes an entry with its
  stack, including an entity destroyed with stacks still in it (`ComponentRemoving` on the stack
  pool, as `ToggleItemHolderSync` observes it) -- never a static dictionary.
- **Then the cost is the override objects, wherever the reference lives.** Each one is a whole
  `ItemDefinition` copied with `with`: its own object, plus any list it rebuilt, kept and scanned by
  every gen-2 GC for as long as the item exists. With unique overrides that is one graph per unique
  item. Two ways to shrink it, measure before choosing:
  - Hold the variation as a delta -- shared modifier definitions plus rolled values (+damage, +crit,
    an added fire effect) -- and resolve the effective definition where it is read, cached per stack.
  - Intern equal overrides, so the same crafted item made many times shares one definition across
    inventories, not only within the stack it merged into. Needs a structural hash beside
    `InventoryActions.AreEquivalentOverrides`. Every record holding an effect list (`Effect`,
    `ChainedEffect`, `AuraDefinition`, `TogglePeriodicEffects`) already compares and hashes by content.

Other levers on the stack pool: the Multi pool's 16 B of bookkeeping per slot (an engine change, every
Multi pool gains), and the built-only reserve factor once real loot density is known. Measure pool
memory before and after (the diagnostics memory report lists each pool) and fix the largest total first.

#### Quest NPC simulation tickets

No quest system exists yet beyond the TEMPORARY quest composer demo and the "quest line template"
in "Real map generation" above. Note this before quests land:
Borough is frozen, so a quest NPC that walks out of the middle neighborhood freezes mid-quest. A
courier stops, a fleeing target stands still, a rival party never arrives.

Minecraft's precedent is **chunk tickets**: a ticket holds an area at a chosen load level
regardless of the player's position (portals, spawn chunks, chunk loaders). A quest variant has to
satisfy two constraints: it must not reintroduce the cost frozen Borough removed, and **the NPC
must never walk through a frozen chunk**. An NPC moving through frozen territory can't be
attacked, can't fight, can't be blocked by anything that would move, and nothing around it reacts,
so a live NPC in a frozen world is wrong in every direction.

First, most quest NPCs don't need a ticket. An escort or companion stays near the player, so it is
already Local. Tickets only matter for NPCs acting **independently** of the player.

Three shapes, from cheapest:

1. **Entity-only ticket** (simulate just the NPC): rejected. This is exactly the "walks through a
   frozen chunk" case.
2. **Abstract transit** (recommended default): when an independent quest NPC's route enters frozen
   territory, remove it from the map and move it along the route on the neighborhood-record layer
   ("arrives at X at frame F"). It reappears when its position is simulated again: at F if the
   destination is active by then, otherwise frozen at the destination and caught up on its next
   promotion. It never occupies frozen tiles in transit, and it costs one record timer. Its
   reappearance goes through the smeared transition queue. If its route leaves the loaded window
   entirely, abstract transit is the only option.
3. **Area ticket** (only when the quest needs the NPC to be interceptable live): a small moving
   bubble of radius r around the NPC runs at Neighborhood speed, reusing Local's machinery: O(boundary)
   per step, promotion with catch-up on entry, freezing on exit, all smeared. At r = 32 that's
   ~4,200 tiles, about 0.4% of a neighborhood. Keep r larger than the NPC's own engagement range plus
   a buffer, so it never tries to act across its bubble edge (the same seam rule as the
   Neighborhood/Borough border). **Cap concurrent area tickets** (e.g. 2-4) and give each one an
   expiry. When the cap is hit, extra tickets fall back to abstract transit rather than degrading
   the frame.

Open: the ticket cap and radius (measure the per-bubble cost), whether an area ticket may extend
into the dropped ring when the window shifts (probably not: fall back to transit), and how ticket
cost shows up in the diagnostics engine so it's visible when budgets are tuned.

#### Spell leveling

Same rules as Skills (level 0-15/20, XP with use, never decreases) -- land after Skills so both share
one leveling primitive. A spell's level would modify its `Effect` magnitude/duration (bigger
heal, cheaper Magic Missile) -- exact "what changes" design still open.
A scroll then holds its spell **at a set level** -- a poor scroll a level-1 Heal, a fine one a level-15 Heal --
as a field on `ScrollActivator` with a default of 1, so no existing file changes. Scrolls have no level of their
own; a scroll casts its spell as the spell is (`PLAN-workshop-edit-actions.md` Decisions 1-3).

#### Mobs looting corpses by preference

NPCs loot every corpse they stand on or beside, taking everything that fits (`NpcLooting`, see
IMPLEMENTATION-NOTES.md "Corpse loot rights and mob looting"). Give them preferences -- by combat style or
item rarity, once either concept exists -- and let them walk to a corpse rather than only loot one they
happen to pass.

#### NPCs use shops

Goblins/Fairies/Ghosts buying and selling at a `Shop`/`PotionShop`/`GeneralShop` autonomously via
`ShopActions.TryBuyFromShop`/`TrySellToShop` (the player-only version already shipped). Needs actual economic decision-making (what to sell for spare Gold, what to buy when low
on supplies) -- a behavior granted like the others in `PLAN-npc-behavior-composition.md` (Engine.Decisions),
which is where that decision lives now that composition exists.

#### Destroyed items

A "destroyed" item state: displays as "destroyed", modified description, can still be picked up, but
can't be used. Update `ContainerDestructionSystem` (and any future container types) to mark a destroyed container's inventory items destroyed instead of
deleting them outright, once this lands.
An item with `ItemDefinition.CanTrade` false (a loot box) can never be destroyed or dropped.

#### Item activator behaviour on the activators, not in ItemActivationSystem

Investigate. The sequence every use runs is shared (`Activations`, `ActivationEffectResolver`), but
`ItemActivationSystem` still switches on `item.Activator`'s concrete type for what a kind spends
(`TrySpend`: a unit, a wand charge via `PeelWandCharge`) and what it does (`ApplyItem`: `PotionTargetRule`
for the cooldown and its abuse Poison, the scroll's Intelligence scaling and mastery). A new activator
kind -- a mod's included -- means editing the system. Look at whether each activator (or a per-kind
handler registered by activator type, as `WindupResolvers` and `IToggleOwner` are) can own those two
steps and its `IActivationTargetRule`, leaving the system the request queue and its `ItemUse`. Decide where the per-kind
state a handler needs (pools, catalogs, `EffectServices`, the clock) comes from, since activators are
immutable content records today.

#### Spatial queries for NPC decisions, and a per-NPC blackboard

The NPC plan's behaviors (`PLAN-npc-behavior-composition.md`) decide *whether* to engage, flee or wander
through dual utility, but not *where*: Flee picks "away", Wander picks a random adjacent tile, and
nothing can ask for "a tile out of melee reach but within spell range", "a tile behind an ally", "the
nearest shop that buys potions" or "a corpse I have rights to loot". Add a small query facility:
- **A query is data:** a generator (tiles in a radius, tiles on a ring, entities of a kind nearby, a
  path's tiles) plus a list of tests that filter or score each candidate (distance to X, can see X, path
  length, danger from the flow field, occupied, terrain cost), plus a pick rule (best, weighted random
  among the top N%). Behaviors and grants name a query rather than writing the search.
- **Evaluated in the decision visit** with a candidate cap, on the same cached perception, so it costs
  what the plan already budgets.
- **Claimable spots:** things NPCs use (a shop counter, a corpse being looted, a bed, a Dread Idol's
  worship spots) advertise slots that an NPC claims before walking over and releases after. Two
  goblins don't both walk to loot the same corpse, and "NPCs use shops" queues rather than piling up.
  Also the natural home for the plan's deferred errands.
- **Blackboard:** the cached perception and commitment state in `NpcDecisionContext` is a per-decision
  blackboard today. Anything that must outlive a decision (the current target's `EntityKey`, the
  last-known location from perception, a claimed slot) needs a small per-NPC component rather than
  per-creature objects (the plan's GC point about Caves of Qud's goal stacks).
- **NPC ranged attacks at any hostile:** the first NPC ranged attack (a Fairy's Magic Missile, aura
  stage 3) is cast only at the player, because the player is one distance check away; finding the
  nearest hostile within a spell's range needs an "entities of a kind nearby" query. The same query
  should pick the NPC's targeting mode (Target or Ground) on purpose -- Ground to catch something
  walking into a choke point, Target to chase -- instead of the stage-3 coin flip.

**Unreal Engine reference:**
- *EQS (Environment Query System):* `UEnvQuery` assets made of a generator (`EnvQueryGenerator_SimpleGrid`,
  `_OnCircle`, `_ActorsOfClass`, `_PathingGrid`) and tests (`Distance`, `Trace`, `Pathfinding`, `Dot`,
  `GameplayTags`) that each filter, score or both, with contexts (the querier, its target) to measure
  from. Run modes: single best, random among the best 5% or 25%, or all matching. Queries run
  time-sliced over several frames. Behavior trees and StateTree call them as a task.
- *Smart Objects:* `USmartObjectComponent` defines slots on an object; an AI finds one with
  `USmartObjectSubsystem::FindSmartObjects` (filtered by tags), claims it, uses it (the slot supplies the
  behavior to run) and releases it. This is exactly the claimable-spot idea above, and it's designed to
  work with Mass for large crowds.
- *Blackboard:* `UBlackboardComponent` is a typed key/value store per AI; behavior tree decorators
  watch keys and abort a running branch when one changes (observer aborts). The plan's utility
  arbitration replaces the tree, but "re-decide immediately when my target key changes" is a useful
  interrupt rule to keep in mind.
- Unreal has no built-in utility AI. The utility arbitration the plan already chose stays; EQS and
  Smart Objects are complements, not replacements.

#### Gameplay Cues -- presentation feedback raised by gameplay

"User feedback for actions is missing entirely" (Low, below) and every effect that should be seen or
heard need gameplay to announce *that something happened* without Game knowing how Presentation will
show it. Floating text (`IMPLEMENTATION-NOTES.md`, "Floating Text") already works this way for damage
taken, but through its own event. Generalize it:
- A cue is a `GameplayTag` (`Cue.*`, IMPLEMENTATION-NOTES "Gameplay tags") plus a small payload: where (entity or
  tile), who caused it, a magnitude, and whether it's a one-shot or a start/stop pair (a Burning loop
  starts when the status is added and stops when it's removed).
- Game raises cues from the chokepoints that already exist (`HealthDamage`, status effect grant and
  expiry, action windup start, activation, cancel, Dodge success, Immune). One cue event type instead of
  one event per feature.
- Presentation maps cue tags to handlers: floating text, a sprite flash, a particle effect (see
  "Particles", Presentation), a sound (see "Audio", Presentation). A tag with no handler does nothing,
  and a parent tag's handler serves children without their own (`Cue.Damage` for any damage type until
  `Cue.Damage.Fire` gets its own).
- Culled like floating text: only Local, only in the viewport, so off-screen fights raise cheaply or
  not at all.
- Mods add cue tags and Presentation handlers for their own effects.

**Unreal Engine reference:** GAS Gameplay Cues. A cue is identified by a `GameplayCue.*` tag and fired
from a gameplay effect or ability (`ExecuteGameplayCue` for one-shots, `AddGameplayCue`/`RemoveGameplayCue`
for looping ones) with `FGameplayCueParameters` (location, instigator, effect causer, magnitude).
`UGameplayCueManager` maps tags to handlers: `UGameplayCueNotify_Static` (stateless, for one-shots)
and `AGameplayCueNotify_Actor` (spawned and kept alive for a looping cue, receiving
OnActive/WhileActive/Removed). A tag with no exact handler falls back to its nearest parent's. Cues are
cosmetic by contract -- gameplay never waits on or reads them -- which is the same boundary as
Game → Presentation here.

**Bevy reference:** Bevy has no cue system; the idiomatic version is an entity-targeted event
triggered from gameplay and handled by observers in the rendering and audio plugins (see "Component
lifecycle hooks and observers", Engine). A looping cue maps onto a marker component whose add and
remove hooks start and stop the effect, which keeps start/stop pairs from getting out of step.

**Godot reference:** the handlers Godot games typically hang off such events are cheap and effective:
a white flash on the hit sprite (a `CanvasItem` shader parameter or `modulate` tweened back -- see
"Sprite shaders and tinting", Presentation), a short screen shake (`Camera2D.offset` jittered and
decayed by a tween), and hit-stop (a few frames of reduced `Engine.time_scale` -- here, a presentation
freeze, never a simulation one). `TileMapCamera` has a sliding tile scale and a sub-tile drag offset but no smoothing to shake with;
adding a decaying offset is the smallest piece.

#### Immunities' codec out of Core

The step `PLAN-terrain-as-content.md` (Decision 10) took for auras, for immunities: `ImmunityDefinition`'s codec and
`Immunities.jsonl`'s header move from `CoreModule` to a module of their own. Immunity has none yet, and it would own the
codec, the catalog's fill and `ImmunityContentValidation`. `ImmunityCatalog` stays on `GameModuleContext`, so readers
don't change.

#### Blueprints as content

After `PLAN-npc-behavior-composition.md` and `PLAN-workshop-edit-items.md`. Needs a plan of its own. A blueprint's
facets are declarative (`Includes`, `Race`, `Class`, `Appearance`, `Actions`, `Auras`, `UsesActions`/`UsesItems`,
`Behaviors` once the NPC plan lands), but its `Build` step is code, and that is the question to settle: a record names
a registered step by Guid, or what the steps do becomes declarative entries.
- Removes the last of `ICodeHeldReferences`, and with it the "code" marker, Cascade's refusal and the catalog index's
  part in the Workshop's reference question (edit Items' Decisions 12 and 13).
- Gives `BehaviorGrant`/`BehaviorModifier` and the consideration family their codecs and a Creatures tab (the NPC
  plan's deferred follow-up).
- Weigh against "Data tables for content", which says blueprints stay C#, and "Organize blueprints".

#### Data tables for content

Content that is really a table is written as C# today: loot box contents (`RandomSingleStackContents`),
shop stock, prices, per-race baseline scores, achievement criteria. Several planned items are tables or
curves: "Lootbox drop tables", "Preferred stock for items added to shops", "CVS (Cosmic Value Shop)
general store", "Achievement content backlog", Dexterity → standard action lock
(`StandardActionLockFrames`), Intelligence → durations, falloff shapes. Add a data table
facility:
- A table is a list of rows of one struct type, keyed by name or Guid, loaded from JSON in `Content/`
  the way `SpriteManifest.json` is. Rows reference other content by Guid (items, blueprints, tags).
- Curves: a list of (x, y) keys with an interpolation mode, sampled by a stat (Dexterity 1..300 →
  0.5 s..1 s). This replaces hand-written formula constants and makes scaling tunable without a
  rebuild.
- Mods add rows, or add a table that overrides rows of a built-in one by key, in load order -- the same
  replace-by-Id rule `ModuleSet.Combine` and `BlueprintRegistry` already use.
- Validated at load, as part of each mod's dry run: a row referencing a missing Guid fails the load.
- Blueprints stay C# (their `Build` steps are code); this is for rows of numbers and references.

**Unreal Engine reference:** `UDataTable` (rows of one `FTableRowBase`-derived struct, keyed by
`FName`, imported from CSV or JSON), `UCurveTable` and `UCurveFloat` (keyed curves with per-key
interpolation, sampled with `Eval`). `UCompositeDataTable` stacks several tables, and a later table's
row replaces an earlier one's with the same key -- exactly the mod-override rule above.
`UPrimaryDataAsset` plus the Asset Manager give content stable ids (`FPrimaryAssetId`) and let it be
found and loaded by type. Designers edit these without touching code, which is the goal here for loot,
shops and scaling.

**Bevy reference:** the asset server adds what Unreal's tables need the editor for: hot reloading
while the game runs. `asset_server.load("loot/alchemist.ron")` returns a `Handle<T>` at once and loads
in the background through an `AssetLoader` for that file type; with the `file_watcher` feature, editing
the file reloads it and raises `AssetEvent::Modified`, and systems holding the handle see the new
data next frame. For here: tables load through one loader per table type, a file watcher in Debug
reloads a changed table between frames, and anything that caches derived data from a table listens
for the reload. Tuning a drop table or a scaling curve then needs no restart.

**Godot reference:** custom `Resource` classes (saved as `.tres`) are Godot's data definitions, and
their default is the rule this project already follows for GC reasons: loading the same resource path
twice returns the *same* object, shared by everything that uses it, and a per-instance copy is an
explicit opt-in (`resource_local_to_scene`, `duplicate()`). Tables should load the same way -- one
immutable instance per definition, referenced, never copied per creature. `ResourceLoader.load_threaded_request`
loads in the background and is polled for completion, which fits loading a neighborhood's tables on
the streamer's worker.

#### Game flow -- start menu, session states, floor transitions

The game goes straight into a world session at launch, and several planned items need defined states
around it: a start menu ("Show module load failures on the start menu", Presentation), a game over
state ("Game over screen on player 0 HP", Presentation), the level collapse timer, floor changes
through `EndOfLevelStairs`, and the long-range teleport's "pause and reload the map". Today's pause
modalities (see Pause modality, `IMPLEMENTATION-NOTES.md`) cover pausing within a session only.
- **States:** start menu, loading, playing, paused, floor transition, game over. Each defines what
  updates (simulation, UI, streaming) and what input does. `GameLoop.Update` asks the current state
  instead of checking flags.
- **Session vs. run:** a run spans floors; a world session is one floor. State that lives across floors
  (the player's entity and inventory, crawler number, achievements, meta-progression) belongs to a
  run-level object that outlives any `EcsContext`, not to a session. The multi-floor seam
  (`FloorBuilder.CreateMap`'s `floorNumber`) and "Save and load Beyond neighborhoods" (Global) both
  need this split.
- **Transitions:** tearing down a session and building the next one is one operation with a loading
  state in between, also used by "Reload mods without restarting" (Engine) and a future "load game".
- **Requires** "NeighborhoodStreamer and neighborhood records built with the session" (Game): a floor
  transition or a load builds a session through a path other than `WorldSessionBootstrapper`'s.

**Unreal Engine reference:** Unreal's gameplay framework separates these roles:
- `UGameInstance` lives for the whole process and survives map changes -- the run-level object.
  `UGameInstanceSubsystem`s hang run-level services off it.
- `AGameModeBase` holds the rules of the current map; `AGameMode` adds a match state machine
  (`WaitingToStart`, `InProgress`, `WaitingPostMatch`, `LeavingMap`). `AGameStateBase` holds the state
  everyone can see (time left, the level collapse timer).
- `APlayerController` (input and UI for a player) is separate from the `APawn` it controls, so the
  player's body can die, be replaced or be possessed while the controller and its UI stay.
  `APlayerState` holds per-player data that survives the pawn.
- Map changes are `OpenLevel` (a hard load) or seamless travel through a transition map; either way,
  anything not on the Game Instance is destroyed. That's the rule the session/run split above enforces.
- `UWorldSubsystem` is per-map, the equivalent of per-session services.

**Bevy reference:** States. `init_state::<GameState>()` adds an enum state; systems in `OnEnter(S)` /
`OnExit(S)` / `OnTransition { exited, entered }` schedules run once on each change; `.run_if(in_state(S))`
limits ordinary systems to a state; `NextState<S>` requests a change, applied at a fixed point in the
frame (`StateTransition`). `SubStates` exist only while a parent state is active (Paused only inside
Playing), and `ComputedStates` are derived from others. `DespawnOnExit(S)` (formerly `StateScoped`) on
an entity despawns it when the state is left, which is a tidy rule for UI and per-state entities (the
game-over screen, a floor's contents on a floor transition). Bevy has no run-level object like
`UGameInstance`; resources simply persist across states unless removed. Pairs with "Named schedules,
system sets and run conditions" (Engine), where "in state X" is a run condition.

#### NeighborhoodStreamer and neighborhood records built with the session

`WorldSessionBootstrapper` (the exe) creates `NeighborhoodRecords`, hands it to `FloorBuilder.PopulateFloor`,
then builds `NeighborhoodStreamer`, registers it at `GameFrameStartOrder.NeighborhoodStreaming` and
registers its gauges. Any second way to build a session -- loading a save, entering the next floor --
would have to repeat all of it or silently lose streaming, and the records (what decides every
neighborhood's layout and population per visit) are exe-held state a save or a floor transition has to
reassemble by hand.

**Required by** "Game flow -- start menu, session states, floor transitions" (Game), "EndOfLevelStairs"
(Game) and "Save and load Beyond neighborhoods" (Global): whichever of them lands first does this as part
of it.

Direction:
- `GameBuildPass.Run` builds the streamer (never `BuildModules`: trial, staging and Workshop builds have
  none, and the streamer subscribes to `WindowShifted` in its constructor), registers it first in the
  frame so `BuiltInSystems_RunInThePinnedOrder` pins it, and registers its gauges beside the game's
  others. `AdminTools` takes it from `GameSessionInternals`.
- The records and seed arrive as session input (new game: fresh records from the session's
  `MathUtility`; load: the saved records and each random sequence's position; next floor: that floor's
  records), and the session exposes them so population and the streamer share one instance -- or the
  session takes population over too. Never set them as properties after the build.
- Budget and start delay become build inputs or module settings, so `NeighborhoodStreamerTests`,
  `AuraEvictionWalkTests` and `TestAdminTools` use the session's streamer instead of building a second
  one on the same resolver (two would both answer every window shift).
- `ProcessingTierResolver.PromotionsHeld` stays the streamer's to write.

#### Composite buildings

No entity may be bigger than Huge (3x3): the map draws everything within a reach box of 2 rows above and
2 columns either side of an entity's anchor tile, and the row walk overscans by exactly that much
(IMPLEMENTATION-NOTES.md "Tall sprites, wall faces and tops, and the sprite manifest"). A large
building -- a castle, a gatehouse, a guild hall -- is therefore built from pieces, each within the
limit: walls and wall tops (structure cells, joined by a link group), doors and windows (entities), roof
and awning pieces (overhang pieces like wall tops). Never solve the next large building with one big
sprite and a raised overscan.

What makes those pieces one building -- its name and owner, "this is the potion shop", clicking any of its
doors opens its trade, destroying it destroys its parts -- is a parent entity owning them:
- **The link:** a `BuildingPartLink` (piece -> building) relationship, registered `Acyclic` with
  `TargetDestroyedPolicy.DestroySources`, so destroying the building destroys its pieces (before its own
  `EntityDestroying` handlers run). `RootOf` finds a piece's building, `CopyDescendantEntityIds` lists a
  building's pieces; links to skeletons are allowed and a relationship changes no tiers.
- **Interaction resolves to the root:** wherever an entity is chosen for interaction -- the context menu,
  opening a shop or trade, inspection -- a piece answers as its building.
- **A blueprint parts facet:** a building blueprint lists its parts with offsets, spawned parent first in
  one `EntityFactory` call, within one neighborhood's plan so the building unloads and regenerates whole,
  and like-with-like for pool paging.
- **The parent** is an ordinary non-blocking, invisible entity at the building's origin tile (the aura
  anchor precedent), so tiers, streaming and inspection treat it like anything else.

Until then a shop or small building is a single entity up to Huge, like the 2x2 `shop-stand` shops.

### Low Priority

#### Game Start: entering the dungeon

A new game opens on the player already standing in the starting area with every window up. Instead:
- **The player enters the dungeon by a staircase**, as an in-game animation -- the crawler coming down it onto the floor
  -- with no UI and no overlays drawn (no windows, HUD, hotbar, targeting, floating text).
- **A system notification welcomes them to the dungeon** once they are down.
- **Then the player gains control**, and the UI and overlays flicker into existence, as if the system were switching on
  around them.
- Input other than skipping does nothing until control is handed over; open whether the intro can be skipped, and
  whether the world simulates during it (creatures moving below the stairs) or waits.
- A state of its own in "Game flow -- start menu, session states, floor transitions" (Game, Medium): what updates and
  what input does while it lasts. The staircase can share its look with "EndOfLevelStairs" (Presentation), and the
  flicker should keep to the glow rule's limit on flashing (no more than three flashes a second, WCAG).

#### Advanced Scrolls

Let a scroll hold effects of its own beside its spell, and hold several spells, cast either all at once or one after
another. Today a scroll holds exactly one spell and nothing else: its effects, targeting and timing are the spell's,
and a scroll record holding `fx` fails (`PLAN-workshop-edit-actions.md` Decision 1, which this relaxes). This is a step
toward a calligraphy playstyle built on scrolls, temporary runes and other writing-based actions and items. Open
questions: whose targeting a multi-spell scroll aims with (one aim for all, or one per spell); how "in sequence" is
timed against windups and the action lock; and whether a scroll's own effects take the spell's Intelligence scaling.

#### Doors that open and close

A door is an entity in a doorway that the player and creatures open and close. Closed, it blocks movement,
sight and light (field of view, Fog of War), and gases and liquids ("Flood fill"); open, it blocks none of
them. Opening and closing are actions. Pathfinding treats a closed door as passable at the cost of opening
it, for any creature able to (a nav link in "Grid pathfinding and navigation"). Locked doors and keys come
later. **Requires rooms:** no room concept exists yet, so doors wait on rooms being created
("Real map generation", areas with entry points -- "Area entry points").

#### Lobbed paths: the arc and throwing range

`Lobbed` (PLAN-targeting-model.md) resolves like a `Projectile` that hits no entity on the way, with the same wall rule
-- walls reach the ceiling, so a lob never passes one. What makes it its own path comes later, and it should be the
usual choice for anything thrown:
- **The arc.** Draw a lobbed shot as an arc from the caster to the landing tile (and, with travel time, a shadow or
  landing telegraph on the ground), so a thrown potion or grenade reads as thrown, not fired.
- **Throwing range from the thrower.** A lobbed action's maximum range grows with Strength and with throwing skills
  ("Skills", High), through a stat modifier on range like scroll scaling's -- `MaximumRange` only, never
  `MinimumRange`. Decide the curve and whether it depends on what is thrown (an item's weight, "Item weight"). Potions
  come first: "Potion lob distance from weight and Strength" (Medium).

#### Terrain contact as a range-0 aura -- revisit if contact needs to come from entities

Terrain contact (`TerrainContactSystem`) and auras (`AuraSystem`) now hold the same `Effect` lists,
apply them with no source entity, keep a per-entity exposure on a timer wheel with the same
refused-once-per-stay bit, and read their definition fresh at every application. A strength-1 aura
already reaches only its own cell. What still separates them:

| | Terrain contact | Aura |
|---|---|---|
| First application | At once on stepping on, and again on every step between such cells | Never on entry; only a tick, the first staggered within a second |
| Repeat | Per contact (`RepeatEveryFrames`), or none | One second for every aura |
| Strength | None; effects apply at their own amounts | Scales amounts; overlapping sources add |
| Body part | Hands the ground-contact part to entries that ask | Hands over nothing |
| Reaches | Whoever stands on the cell | Everything in range but the source's own entity |
| Found by | Reading the terrain under each mover (an array read) | The aura grid (a coverage bit, then a hash lookup per aura) |

The first row is the real difference: an entity crossing an aura between ticks is untouched, by
design, while lava hits on every step.

**Revisit when any of these is wanted:**
- **An entity that carries a contact effect** -- a creature that burns whatever touches it, a trap
  that is an entity rather than terrain. That is an entity-sourced, range-0, apply-on-entry effect,
  which contact can't express (it is terrain's) and an aura can't either (it never applies on entry).
- **An aura that applies on entry**, or one with its own tick interval, or one that never repeats.
- **An aura that hands a body part to its effects**, the way a contact hands over the ground part.
- **A contact whose strength should add** where sources overlap or fall off with distance.

Unifying means an `AuraDefinition` gaining three options -- apply on entry as well as on the tick,
an interval of its own including "never", and a body part for its effects -- with a terrain's
contact becoming a second, strength-1 aura on its cells.

**Costs to weigh then:**
- Every contact cell goes into the aura grid: lava is about 1% of ground cells, a lot of single-cell
  entries in a structure built for overlapping falloff.
- Contact detection goes from one array read per mover to a coverage-bit test and a hash lookup per
  aura.
- "On every step" has to be added to a system whose one rule is that only a tick applies.

If none of the conditions comes up, the cheaper improvement is sharing more of the exposure code
between the two systems and leaving detection as it is.

#### Generalize the aura field's pieces when Explosions and Traps land

Explosions and traps both need things the aura stack already has, but only for auras today. When
either is designed, explore which pieces should become general rather than building a parallel set:
- **Reach and falloff** -- `ManhattanDiamond` and `AuraFalloff` (Engine.Math) already give a shape and
  a value per distance. An explosion is a one-shot reach with falloff; it likely wants these directly,
  not the persistent per-cell totals.
- **Per-cell totals** -- `AuraGrid`/`AuraTotals` hold a lasting field keyed by aura id. Decide whether
  anything else (a lingering blast zone, a trap's trigger area, a danger map for NPCs) wants a lasting
  per-cell field, and if so whether it is keyed by something other than a `byte` aura id.
- **Spatial index of entity sources** -- `AuraSourceIndex` (32x32 chunk buckets, fixed attribution,
  strongest-contributor lookup) is a general "which entity sources reach this cell" structure.
  Entity traps need "which trap is on or near this cell" on every move; see whether this index, or
  `Map`'s non-blocking occupant index, serves that.
- **Attribution** -- an explosion's or trap's damage needs kill credit to whoever set it, the same
  rule as an anchor's placer (`AuraSystem.AttributionOf`).
- **Apply on entry** -- a trap is an entity-sourced, range-0, apply-on-entry effect: the first bullet of
  "Terrain contact as a range-0 aura" above. Settle that entry's question at the same time.

Keep what stays aura-specific (exposures, the once-a-second tick, glow) in Auras; move only what a
second consumer actually uses.

#### An ability that turns a direct-target spell into a limited-duration aura

An ability (or item, or class feature) that takes a spell normally cast at a target and makes the
caster radiate it instead for a while: Magic Missile becomes a damaging aura, Heal a healing one.

The pieces exist. An aura definition lives with whatever radiates it and is only a name, a glow
colour and a list of `Effect` -- the same lists an action holds -- and `AuraCatalog.Register` takes a
definition at any time, so one can be made at runtime from an action's own effects and granted with
a timed `AuraSourceGrant`. To settle when designing it:
- **Which spells qualify, and what the aura costs** (mana per tick or up front, cooldown).
- **Scaling:** an aura applies once a second with no source entity, so no crit, no ability bonus and
  no Outgoing modifiers, and its strength scales amounts. Decide whether the converted aura keeps the
  caster's stats (which needs a source entity on an aura's effects; today they are only credited to
  the strongest contributor, `AuraField.Attribute`) and what strength and reach it gets.
- **Identity:** each converted spell needs a stable Guid (derived from the action's and the
  ability's), so two casters' auras of the same spell add up as one aura and the catalog doesn't
  grow per cast. The catalog holds at most 256 definitions in a session.
- **Who it affects:** an aura reaches everything in range but its own sources, allies included.

#### Player-selected healing priority

Complex-health healing always goes to the lowest body part: HP regen (`ComplexHealthRegenSystem`) and
`LowestPercentage` heals both pick through `BodyPartSelection.PickLowestPercentage`, which skips
regen-locked and full parts and breaks ties by body-plan order, with no preference for Vital parts. The
player can't steer it, so a regen tick can go to a scratched foot while the torso is one hit from death.

Let the player choose a healing priority in the Health window. It decides which part every regen tick
and every single-part heal not aimed at a specific part goes to. Heals that split evenly across every
part (`BodyPartTargetMode.All`) and heals aimed at a part bypass it.
- **Vital First (default):** heal Vital parts (lowest % first) until every Vital part is full, then fall
  back to Lowest First for the rest. The same as Custom with the Vital parts selected automatically.
- **Lowest First:** the part with the lowest %. Ties go to a Vital part, then to the first in body-plan
  order.
- **Custom:** the player selects one or more parts. Heal those by Lowest First until they're all full,
  then everything else by Lowest First.

Direction:
- **Game owns the rule.** One selection method in `BodyPartSelection` takes the entity's priority and
  replaces `PickLowestPercentage` at every single-part heal and regen call site, so a spell and a regen
  tick can't disagree. Parts that are regen-locked out (Burning's lockout) or full are skipped at every
  step, as today, so a locked prioritized part falls through to the next.
- **Stored per entity:** a small Packed component holding the mode and, for Custom, the selected part ids
  (a bitmask over the body plan -- part ids are stable for the entity's lifetime). An entity without one
  uses Vital First. The player sets it through a command (`HealthCommands` or `PlayerCommands`), and the
  Health window reads it through `HealthView`.
- **Health window:** a mode selector, and an icon on every body-part row whose part is prioritized for
  healing -- the Vital parts under Vital First, the selected parts under Custom, none under Lowest
  First. Under Custom, clicking a part's icon area toggles it.
- **NPCs use Vital First too.** Every Complex-health entity without the component gets it, so NPC regen
  and heals change from today's Lowest First with no Vital preference. NPCs never hold the component
  unless something sets it.
- **An aimed heal keeps its target.** A single-part heal that names a part (`SingleTarget` with a
  `BodyPartTargetRule`) goes where it's aimed; the priority only decides where an unaimed heal goes.
- Custom with nothing selected behaves as Lowest First.

#### Organize blueprints, and replace testing composites with long-term ones

`Game/Blueprints` grew by feature rather than by design, and several of its blueprints exist only to
exercise a mechanic on the test map.

**Organization.**
- The infrastructure (`BlueprintDefinition`, `BlueprintRegistry`, `ResolvedBlueprint`, the appearance
  types, `BlueprintContext`, `BlueprintsModule`) sits in the folder root beside content (`PlayerKit`)
  and build helpers (`DisplayNameCache`, `StartingCurrencyGrant`). Separate infrastructure from content.
- Content folders mix kinds. `Composites/` holds real blueprints (`Player`, `GoblinEngineer`) next to
  test-map fixtures. `Parts/` holds a real trait (`Boss`), occupancy parts (`Tiny`, `Phasing`) and a
  temporary one (`LongDescriptionPart`). `NPCs/Generic/` holds only the test dummy, and
  `NPCs/TemporaryNpcLootGrant` is a helper, not a blueprint. `Objects/` mixes whole entities (shops,
  chest) with pieces never spawned alone (`Shop`, the stock parts, `ShopStock`).
- `TestDummyBlueprint` is the only blueprint named with a `Blueprint` suffix.
- Decide the layout once -- for example by what a definition is (race, class, creature, object,
  trait, piece) or by content area -- and apply it everywhere, `BlueprintsModule.BuiltIns` included.

**Testing composites to replace.** Each exists to show a mechanic on the test map, not as content:
- `TinyGoblin`, `PhasingFairy`, `StationaryFairyEngineer`, `GoblinFairy`, `GoblinEngineerTank`: the
  occupancy, stationary, multi-race and multi-class fixtures `TestMapBuilder.BuildFixtureEntities`
  places in the starting neighborhood.
- `LongDescriptionGoblin` / `LongDescriptionPart` (marked TEMPORARY): a description long enough to test
  word wrap.
- `GoblinForeman` and `Boss`: added to prove composites of composites.
- The test dummy (TEMPORARY in `FloorBuilder`), `TemporaryNpcLootGrant`, and the temporary grants in
  `PlayerKit` (test wand, test potions, permanent test modifiers).

For each, either design the long-term version it stands in for (real hybrid races, real bosses and
elites, real small creatures, real starting kits), or delete it once nothing needs it. Keep a fixture
only where a unit test needs it, and move that one into the test project rather than shipping it in
`BlueprintsModule`. Coordinate with "Real map generation -- neighborhood templates, replacing
TestMapBuilder", which removes the fixtures' placement, and with the Admin Mode "Spawn here >" /
"Apply >" menus, which list every registered blueprint and replace most of the fixtures' reason to be
on the map.

#### Neighborhood interactions -- Outbound and Inbound

Only the middle neighborhood is simulated; the 8 around it (Borough)
are loaded but frozen, nothing may target across the simulated/frozen boundary, and an entity
promoted out of Borough catches up its active timers. So an interaction between two neighborhoods
(the canonical case: goblins raiding fairies) can never be simulated live on both sides at once.
It runs in one of two modes, named by direction relative to the **active** neighborhood:

**Outbound -- initiated by the active neighborhood, resolved abstractly.** Example: the active
goblin neighborhood raids the frozen fairy neighborhood.

1. The goblins' interaction template (or later, faction AI) launches a raid party of real goblin
   entities. They path to a crossing point on the shared edge and walk across it.
2. Each raider freezes on arrival, per the normal Borough rule. Because nothing targets across the
   boundary, there's no half-live skirmish at the border first. The party is recorded on the
   neighborhood-record layer: members, target neighborhood, crossing point, departure frame, and
   return frame (departure + the template's raid duration).
3. At the return frame the raid is **resolved abstractly** from the party's strength against the
   defenders: damage per raider, which raiders died, loot taken. The fairy side takes the matching
   losses on concrete frozen entities (casualties chosen nearest the crossing point become corpses;
   loot is removed from their inventories and containers). Writing to frozen entities is fine, and
   it is smeared across frames like any other bulk change.
4. Survivors are moved back across the border at the crossing point with their damage and loot
   applied (a promotion, so catch-up runs). Dead raiders stay on the far side as corpses.

- **Calibrate so an abstract raid is never better than the same raid fought live.** X4: Foundations'
  out-of-sector combat outperformed in-sector combat, and players learned to look away to win (see
  the plan, section 2). Use the real damage formulas at a pessimistic hit rate, and tune against
  headless Inbound battles of the same composition.
- **The target becomes active mid-raid** (the window shifts): cancel the pending abstract
  result. Raiders thaw where they stand, with catch-up, and the raid continues live as ordinary
  combat.
- **The player's Local bubble reaches the frozen raiders** (standing near the border): same as
  above for the raiders and defenders inside Local. The raid goes live there.
- **The origin freezes while raiders are away:** resolve when the origin next becomes active,
  with the result as of the return frame. It's closed form, so waiting costs nothing.
- **The target is unloaded (Beyond) mid-raid:** resolve immediately and return the survivors
  early.

**Inbound -- initiated by a frozen neighborhood, fully simulated.** Example: a frozen goblin
neighborhood raids the active fairy neighborhood.

1. The frozen neighborhood's record carries its own schedule. That is a timer on the record, not on
   any entity: a handful of records, so it's cheap to keep ticking while every entity is frozen.
2. When it fires, real goblins are chosen from the frozen neighborhood, so population stays
   consistent. They are promoted (catch-up) and placed at crossing points **on the active side of
   the border**, a few per frame so they arrive in waves rather than in one frame.
3. They go through full simulation: combat, looting, everything the active neighborhood normally
   runs.
4. On a template-defined retreat condition (loot carried, casualties taken, or elapsed time) they path
   back across the border and freeze on arrival, per the normal Borough rule.

- **Pursuit stops at the border.** Nothing can target across it, so fleeing raiders are safe once
  they cross. Behavior should not chase into frozen territory, since a pursuer that follows just
  freezes.
- **Stranded raiders** that can't get back (blocked, or cut off by the player) stay in the active
  neighborhood as ordinary hostiles and become its members after a timeout.
- **The origin becomes active mid-raid:** nothing special, both sides are simply live.
- **The target freezes mid-raid** (the player leaves): raiders freeze where they stand, like
  everything else, and resume when it's next active.
- **The origin is unloaded mid-raid:** raiders re-home to the neighborhood they're standing in.
  Deletion follows current position, so they are not deleted with their origin.

Shared notes:

- **Crossing points** come from the layout templates' edge constraints (corridors that line up), so
  the interaction template and layout agree on where a border can be crossed.
- **Cost:** an Outbound raid costs nothing while away (frozen members plus one record timer). An
  Inbound raid adds its raiders to the already-budgeted active neighborhood. Only the placement and
  return steps need smearing.
- **Raid state lives on the neighborhood record,** so it's serialized with the record when Beyond
  neighborhoods start being saved.
- Depends on frozen Borough and catch-up (plan phase 6) and on real map generation above.

#### Borough end-of-day summaries

The four processing tiers each get a distinct job: Local is fully simulated, Neighborhood is
simulated slowly, Borough is **updated by periodic mathematical results**, and Beyond is frozen.
Borough entities are never visited by systems. Instead, at the end of each in-game day, every
Borough neighborhood gets an estimated outcome for what happened there, applied to its frozen
entities and records. Examples: the result of a raid between two Borough neighborhoods, or how many
crawlers died during a boss fight.

- **Estimate from the neighborhood, not by replaying entities:** aggregate strength, population and
  scheduled events on the neighborhood record, resolved in closed form. Apply the results to
  concrete entities (casualties become corpses, loot moves) through `NeighborhoodMembershipIndex`,
  smeared across frames like any other bulk change.
- **Run after a time buffer.** Borough <-> Beyond tier changes drain last after a window shift, so
  each summary waits long enough for every entity's tier to have settled before it reads them.
- **Share the calibration rule of the Outbound raid above:** an estimate is never better than the
  same event fought live.
- **Neighborhoods that change tier mid-day:** decide whether a neighborhood promoted to Neighborhood
  before the day ends gets a partial-day estimate, and whether one demoted to Beyond keeps its
  pending one.
- Depends on "In-game day/time tracking". The Outbound raid's abstract resolution above is one case
  of this; the "Unsimulated-tier time" item decides what Beyond does.

#### Enhanced dodges: steps longer than one tile

A dodge is anything holding a `DodgeActivation` (`Game.Modules.Actions.Dodges.IsDodge`, read by Presentation through
the armed action's effective definition -- never Dodge's Guid), so an enhanced dodge is content: its own action, or
an override of Dodge on a race or a learned grant. Its step is its targeting's `MaximumRange`, but only a one-tile
step is built (`Dodges.StepTiles`; `DodgeFootprint` steps the footprint one tile; `Dodges.ProblemsOf` refuses a
longer one). Build the longer step: the step tiles out to the range (every tile the whole footprint could reach in a
straight line without crossing a wall or an occupant), WASD confirming the farthest along each direction, and the
move itself (several tiles in one frame, or a dash through MovementSystem). Also: a longer or stronger immunity
window per dodge (the window is `DodgeEffects.ComputeWindowFrames`, Dexterity only; `DodgeActivation` gains its own
window fields with defaults). Then drop the range check. Replaces "AdvancedDodge buff".

#### Action upgrades: a learned action supersedes another

The player learns an enhanced Dodge (or any better version of an action) and it takes the old one's place: the hotbar
slot bound to the old action uses the new, and the Actions window lists only the new. Today an entity simply holds
both. The seam for an NPC that starts with an enhanced version is a grant under the old action's Guid with an override
(`ActionGrant`, as a race's `Derived` grants are); a learned upgrade that is its own record wants a content-side
answer -- a "supersedes" Guid on the action, read by `EntityActions` when it lists and resolves an entity's actions
(as it now resolves a disabled action to its replacement), so the old Guid in a hotbar slot finds the upgrade.

#### NPCs dodge

No NPC behavior uses a dodge. Add one (`Game.Modules.NpcBehavior`) that finds the entity's dodge by what it does
(`Dodges.IsDodge` over `EntityActions`), not by Dodge's Guid -- so an NPC holding an enhanced dodge uses it -- and fires
it against a telegraphed `Trait.Dodgeable` windup aimed at it (`TargetingView.IsWindupDodgeable`), stepping out of
the telegraph where a step exists. Its consideration is the windup's time left against the NPC's action lock.

#### Repair destroyed items

Item-type-specific Repair skills to restore a destroyed item -- blocked on Destroyed items (above) and
the not-yet-existing Skills system (this file's own Skills entry).

#### Item damage and repair

A new per-stack condition/durability concept, distinct from Destroyed items above (a damaged item
stays usable, just worth less and eventually repairable, rather than a binary destroyed/not state).
`ItemDefinition.GoldValue`/`ShopActions.ComputeBuyPrice`/`ComputeSellPrice` would
need a per-stack damage modifier applied on top of the flat catalog value -- necessarily per-stack,
not per-`ItemDefinition`, same split Item weight below already follows for a different field. Repair
likely wants to be the same Repair skill the entry above already wants, generalized to cover
"damaged" as well as "destroyed" rather than two independent mechanics.
An item with `ItemDefinition.CanTrade` false (a loot box) never takes damage.

#### Trapped containers

Containers can be trapped. Needs a trap-effect concept triggered on
interaction/loot.

#### Trap detection and disarming skills

Skills-system consumer (blocked on Skills, same as Repair destroyed items above) for detecting/
disarming Trapped containers.

#### Show runner race

Randomly selected; affects UI appearance and biases quest/enemy selection.

#### Teleport countdown with a window anchor

**Depends on a teleport visual effect** (a charge-up or dissolve the countdown plays over), which
doesn't exist yet; no countdown without something to watch during it.

A teleport into a Borough neighborhood lands the player in a frozen neighborhood that takes ~9.5 s to
thaw (skeleton builds at `ProcessingTierSystem.DefaultTransitionsPerFrame`, 256 per frame, held until
the evicted neighborhoods' built creatures are destroyed), while loading the new ring and the thaw cost
frame rate. Hide both with a countdown before the move, during which the window already sits on the
destination:

1. **Countdown start:** anchor the window on the destination neighborhood
   (`ProcessingTierResolver.ShiftWindowTo`). The streamer evicts and loads, and the destination
   thaws, while the player is still at the origin. The origin's Local circle stays live because Local
   follows the player, not the window.
2. **Window anchor:** while anchored, `ProcessingTierSystem` must not recompute the centre from the
   player's position (`NextWindowCenter`), or the player's next step during the countdown shifts it
   straight back. Released when the teleport completes or is cancelled; a cancel shifts the window
   back to the player's neighborhood.
3. **Countdown end:** teleport through the shared teleport path. Only the Local square walks remain
   (~10 ms measured in Release).

Open: countdown length (the simulation settles ~568 frames, 9.5 s, after a shift; the
countdown could instead end on `ProcessingTierResolver.Transitions.HasPendingSimulatedChanges` going
false, with a minimum), whether the player can act or move during it, what cancels it (damage, stagger, moving), and whether
it scales with distance. Teleports outside the loaded window are "Long-range teleports" below.

#### Long-range teleports -- pause and reload the map

World streaming relies on the one-neighborhood buffer between the player and Beyond to load
and save neighborhoods asynchronously, since walking 1024+ tiles takes far longer than a load. A
late-game teleport can land outside the loaded 3x3 window, where the buffer gives no protection.
Handle it as a special case: pause the game, unload (later: save) the current window, generate or
load the 3x3 around the destination, then resume. It reuses the window's load/unload path rather
than adding a second one.

#### Floors: an 18-floor run with steep difficulty by depth

A run is 18 floors. Difficulty rises dramatically from one floor to the next, and the player is
expected to die long before the 18th: "how far did you get" is the realistic benchmark, not "how fast did
you win". Whatever scales with depth (which creatures a floor's population draws from, their strength,
loot and loot box rarity, the collapse timer) reads the floor number, which generation already has
(`FloorBuilder.CreateMap`'s `floorNumber`, the neighborhood records). The run's result is the deepest floor
reached, shown on the game over screen ("Game over screen on player 0 HP", Presentation).

- **Collapse timer:** each floor has a timer that collapses it when it runs out, longer the deeper the
  floor -- see "Level collapse timer" below.
- **Stairs are a trade-off:** the player must find and enter a staircase ("EndOfLevelStairs", next) before
  the floor collapses. Entering too soon gives up time that could have been spent levelling up and
  preparing for the next floor; waiting too long risks the collapse.
- **The AI grows less sane with depth:** the AI (the system running the crawl, not NPC behavior) makes
  more extreme changes to the game the deeper the floor. What those changes are is left to future AI
  features.

#### EndOfLevelStairs (Game)

A one-way teleport from one floor to the next -- never back up, and never between MapLayers
(UnderGround, Ground and Flying are all the same floor). Floors are entirely separate maps: nothing on
one interacts with another except the entities carried through. When the player takes them, the carried
entities are unplaced (`TransformComponent.UnplacedOn`), everything else is destroyed through the normal
`EntityDestroying` cleanup, and the next floor's map is built and the carried entities placed onto it.
First real consumer of `FloorEnteredEvent`. Open: modules capture `IMapQuery` at `Configure`, so either
`World` swaps its `Map` in place or modules are reconfigured per floor; and which MapLayer the stairs sit
on (likely Ground, so flyers land and diggers surface to use them). See the matching Presentation item
for visuals. **Requires** "NeighborhoodStreamer and neighborhood records built with the session" (Game):
the next floor needs its own records and a streamer without the exe building them.

#### NPCs avoid EndOfLevelStairs, and are destroyed entering one

NPCs can never use EndOfLevelStairs. NPC movement avoids a staircase tile, but an NPC that ends up on one
anyway -- lured, or pushed there by forced movement (see Entity displacement with damage) -- is instantly
destroyed rather than blocked. Getting a monster onto the stairs is a known crawler tactic from the source
material, so avoidance is a movement preference that forced movement overrides, never a hard block.
Check it where movement resolves (every placement or move onto the tile, at any processing tier), not in
each NPC behavior. Companions and followers are the exception -- see the next item. Open: whether a
multi-tile footprint overlapping the stairs counts as entering; whether destruction leaves a corpse, loot,
or kill credit.

#### Parties

No party concept exists. Two goblins fighting the player split loot credit individually ("Corpse loot
rights", IMPLEMENTATION-NOTES), hostility is "a different race" (`IsAttackable`), and nothing groups the
player with companions. The shape, decided with entity relationships (IMPLEMENTATION-NOTES "Entity
relationships"):
- **A party is an entity** (an intermediate entity, RimWorld's `Lord` pattern), holding the party's own
  state: name, leader, shared-loot rule, formation. It sits off the map
  (`TransformComponent.UnplacedOn`, as the trade-offer entities do) and is never drawn.
- **`PartyMemberLink`** (member → party, a relationship with `UnlinkSources`): disbanding frees the
  members, and a member's death or unload unlinks it. An entity is in at most one party. The party ends
  once it has no members, on a later frame rather than inside the unlink (as an emptied aura anchor
  does).
- **Leader:** a key on the party's own component, or a one-to-one `PartyLeaderLink` if something needs
  "which party do I lead" quickly.
- **Consumers:** `DamageLedger.TryGetTopContributor` groups contributions by the contributor's party at
  death (party pooling); `IsAttackable` treats party members as friendly until factions exist ("Factions",
  under perception); EndOfLevelStairs carries the player's party (Companions and followers, below); the
  party inventory UI (Presentation); friend-or-foe targeting -- which entities in a shape or on a path an action
  affects (everyone, hostiles only, allies only, everyone but the caster), and whether an ally soaks a projectile's hit
  count (PLAN-targeting-model.md, "Waiting on other work").
- Open: whether a party's members share its tier (today they're near the player, so Local anyway); what
  happens to a member left behind in a neighborhood that unloads (`UnlinkReason` doesn't tell an unload
  from a death); whether NPC packs (goblin pack courage, raids) are parties too.

#### Companions and followers travel through EndOfLevelStairs

A standalone feature, larger than the stairs themselves. Unlike every other NPC, companions and followers
can use EndOfLevelStairs. No companion/follower concept exists yet; companions are the player's party
(Parties, above). Needs:
- Temporary NPC storage: an NPC that takes the stairs before or after the player is held off-map with its
  exact state and restored on the next floor. See Entity storage -- suspend an entity from processing
  without per-system checks (Global).
- Timers: how long a stored NPC waits and what happens when that runs out, as `FrameDeadline`s -- and
  against which clock while no floor holds it.
- Unlock conditions: what makes an NPC eligible to follow through the stairs at all.

#### Past player characters reappear as NPCs in later sessions

Each time the player takes EndOfLevelStairs, snapshot the player character as they leave the floor (one
version per floor reached), and keep those snapshots across sessions. In later sessions, playing as a new
character, a past character's version for the current floor replaces a random NPC, so the player can
encounter their own past characters.
- **A survivor moves on.** If that past character survives the floor in the new session, the next floor
  uses its next floor's version.
- **No version for a floor** (the original session never got that far): the past character is noted as
  killed in a spectacular fashion in the nightly summary instead of appearing.
- Depends on EndOfLevelStairs (above), "Save and load Beyond neighborhoods" (Global) for snapshotting an
  entity's full component set, and "Data storage" (Global) for keeping snapshots between sessions. No
  nightly summary exists yet -- likely tied to "In-game day/time tracking" and the Crawler TV show.
- Open: how the replaced NPC is picked (eligible blueprints, tier, neighborhood); whether a past character
  fights, talks or trades; how many snapshots are kept per save.

#### MapLayer interaction (overview)

UnderGround, Ground and Flying are three layers of one floor (floors themselves are separate maps -- see
EndOfLevelStairs (Game)). Today the layers are sealed from each other: nothing changes an entity's Z, and
movement, target shapes, auras and the Local tier all stay on one layer. Wanted: flyers and diggers
(shorthand for UnderGround entities) are privileged -- they reach Ground more easily than Ground reaches
them -- but for playability they mostly come to Ground to interact, with specific exceptions (dropping
items from the air, earthquakes). The player changes layer only through rare dedicated abilities (a
flying race, a burrow spell). How flyers appear to a Ground player is still undecided.

Connected items, in dependency order:
1. Local processing tier across every MapLayer
2. MapLayer reach rules for actions
3. Layer-change actions -- Land, Take Off, Surface, Burrow
4. Auras and terrain effects per MapLayer
5. Corpses across MapLayers
6. Digger detection (Game), then Digger detection (Presentation)

#### Local processing tier across every MapLayer

Part of MapLayer interaction (overview); comes first, since every cross-layer attack depends on it.
`ProcessingTierResolver.ComputeTier` grants Local only on the player's own MapLayer, so a flyer directly
overhead or a digger directly below runs at Neighborhood tier while attacking the player. Local should
cover every layer of the floor. `ProcessingTierSystem.RetierSquare` retiers only the player's Z, and a
player layer change retiers the old and new layers separately -- both change, and the layer-change retier
mostly goes away. At current spawn rates (Ground 3%, UnderGround 2%, Flying 2%) the Local population
roughly doubles, so benchmark before and after (phase-performance-testing skill).

#### MapLayer reach rules for actions

Part of MapLayer interaction (overview). Every action declares the exact MapLayers it can affect from each
caster layer -- not relative "above/below", which would let a digger's ranged attack reach Ground the same
way a Ground ranged attack reaches Flying. Starting proposal:

| Caster / Target | Flying | Ground | UnderGround |
|---|---|---|---|
| Flying | all | tagged only (drop from air, some ranged) | none |
| Ground | ranged only | all | tagged only (bombs) |
| UnderGround | none | tagged only (earthquake) | all |

Touch points: `TargetShapeResolver` (Engine) builds every shape on the origin's Z;
`ActionTargetingController` builds hovered/clicked tiles on the player's Z; `NpcDecisionSystem`
must only pick targets it can reach. An action refused for reach gets clear feedback (disabled cursor),
never a silent no-op. An undetected digger is never a valid target (see Digger detection (Game)).
Related: every effect amount already runs Outgoing and Incoming stat modifiers (`EffectModifiers`).

#### Layer-change actions -- Land, Take Off, Surface, Burrow

Part of MapLayer interaction (overview). Land/Take Off (Flying <-> Ground) and Surface/Burrow
(UnderGround <-> Ground) as ordinary actions with an action lock, so the transition is a window where
Ground entities can hit back. Movement never changes Z (`MovementCandidates` keeps it), so these are the
only path. Refused with feedback when any tile of the destination footprint can't be occupied -- reuse
`MovementCandidates.CanOccupyCell` against the destination Z (Blocking occupant, structure,
movement-blocking terrain). `World.MoveEntity` takes a full `Vector3Int`; verify a Z-only move keeps the
occupant index, the per-column occupied-layer mask and `NeighborhoodMembershipIndex` (keyed by Z) in
sync. NPCs get them by race (Fairy and Ghost populate Flying and UnderGround today); the player only
through rare dedicated abilities (a flying race, a burrow spell).

#### Auras and terrain effects per MapLayer

Part of MapLayer interaction (overview). `AuraField` spreads every aura on its centre's Z
only, and terrain auras (`TerrainAuraSources`) skip Flying, which has no floor. Decide per effect which
layers it reaches, with the same exact-layers rule as MapLayer reach rules for actions: a Ground fire
aura probably doesn't burn a flyer overhead, while an earthquake is exactly an UnderGround effect reaching
Ground.

#### Corpses across MapLayers

Part of MapLayer interaction (overview).
- A flyer's corpse falls to Ground. `DeathSystem` converts a dead entity to NonBlocking where it stands, so
  the fall is a Z move after that; a NonBlocking corpse can share a tile with a Ground Blocking occupant.
  Open: a wall or lava below, a multi-tile footprint partly over a wall, and whether the fall damages what
  it lands on (see Entity displacement with damage).
- A digger's corpse stays UnderGround, lootable only while the looter is UnderGround. Bug today:
  `MapWindow.IsAdjacentToPlayer` (Loot and Shop) uses `GridDistance.ChebyshevDistance`, which ignores Z,
  so a Ground player standing over an UnderGround corpse can loot it. Needs a same-layer check for every
  corpse and shop, not just diggers.

#### Digger detection (Game)

Part of MapLayer interaction (overview). Diggers are hidden from the player until detected, through
future skills and actions (none exist yet -- see Skills), at two levels: low (something is there) and
high (what it is). Hidden means hidden everywhere, not just undrawn: inspection and selection, tooltips,
targeting (never a valid target), and the per-column occupied-layer mask behind
`MapRenderer.DrawLayerBadges`, which today would give a digger away with a `v` badge. Needs a per-digger
detection level against the player, and when it lapses (a deadline, per the `FrameDeadline`
convention). Open: player-only or NPCs too; whether surfacing reveals a digger. See Digger detection
(Presentation).

#### Random map generation v1

`FloorBuilder.CreateMap`/`PopulateFloor` populate a fixed `TestMapBuilder` layout today.
`MathUtility`'s ctor already takes an optional seeded `Random` -- just needs to actually reach it from a
real session (`GameLoop.Initialize` currently constructs an unseeded one). Player-facing needs: a seed
input at floor-start, and a HUD/menu readout of the active seed (Minecraft precedent -- share a seed to
reproduce a layout).

#### Equipment (Game)

Slot/stat rules. Companion to the Engine/Presentation equipment items. Once Complex health exists more
broadly, some slot *counts* (not just which slots exist) should scale with an entity's active,
non-disabled body parts of the matching type (a ring per finger, shrinking if a hand is lost) -- Simple
entities keep a fixed layout.
- **Weapons and the default attack** ("Default attack: a bindable action, race-driven for the player", High):
  - Equipping a weapon while the race's default attack is bound replaces that binding with the weapon's default
    attack. A default attack the player chose themselves is left alone.
  - Unequipping a weapon replaces its actions wherever they are bound (decide with what: an empty slot, or what was
    bound there before the weapon), and puts the racial default back in place of its default attack, if that was
    bound.

#### Melee actions should declare which body parts perform them

Follow-up to Equipment + Limb-specific penalties (`IMPLEMENTATION-NOTES.md`). `BodyPartEffectsSystem`
currently scores a generic penalty off every Arm/Hand (correct only because nothing equips to one
specific limb yet). Once Equipment exists, `IActionActivator`/`Effect` should let a melee action
declare which `BodyPartType`(s) perform it (a two-handed weapon needing both Hands; an offhand punch
caring about one arm) -- `BodyPartEffectsSystem` would then key its penalty off the acting part(s), not
a blanket aggregate.

The same declaration replaces `ActivationQueries.GetBlocker`'s hard-wired "`Delivery.Melee` + every
Arm/Hand disabled" rule (IMPLEMENTATION-NOTES.md "Disabled actions"): an action is blocked when the parts
it needs are, and `ActivationBlockerText`'s melee reason ("No usable arms or hands") becomes body-plan
specific, naming the entity's own parts ("Right hand is broken").

#### Severed limbs

A body part can be marked detachable on its body plan. Specific attack types (slashing weapons first) sever
a detachable part when they are the source of the damage that takes it to 0 HP. A severed part is
permanently disabled on its entity -- it keeps its component, so later restoration magic can bring it
back -- and drops as an item onto the ground on the entity's own tile, through the one drop rule
(`ItemDrops`). Once Equipment and weapons exist, a severed limb can be wielded as a low-damage blunt
improvised weapon.

Ties into "Body part disablement that lasts" (Medium Priority), whose *Severed/Destroyed* injury state and
"slashing severs" entry rule this is, and IMPLEMENTATION-NOTES "Damage types and immunities" for what counts as slashing (`Damage.Physical.Slashing`).

#### Enchantment

Next consumer of `InventoryActions.AddDivergentItem` (already built generic for this): builds a
modified `ItemDefinition` `Override`, same split-into-new-stack primitive as Wand charge depletion. No
design yet for recipe/UI/materials/where performed.
- **Provenance tracking** (why/how a stack diverged): nothing records this today. Once Enchantment is
  real, an `Override`/sidecar field should carry an origin string for tooltips.
- **Acquisition provenance** (separate concept -- where a stack came from: loot, corpse, shop, craft):
  same open question (field vs. sparse component); should record the source's *name*, not id (ids
  recycle; corpses are the one exception, never destroyed).

#### Item identification and recipes

Unidentified items: a potion, scroll or wand shows a shared unknown appearance and name until identified.
Which appearance each kind gets is shuffled per run, derived from the session seed (derive, don't draw).
- **Learned by usage:** using an unknown item identifies its kind for the player from then on.
- **Recipes** are learned by skills ("Skills"), at crafting tables, and by experimentation (combining
  things and finding out). No crafting exists yet; recipes come with it, and Enchantment's open
  "recipe/UI/materials/where performed" question is the same design.
- **Open:** whether knowledge carries across floors (the run-level object in "Game flow") -- almost
  certainly yes.
- **Scroll crafting** (crafting and scroll skills, and knowing the spell): a crafted scroll is a persistent item
  record (`ContentStore.Items.CreatePersistent`) naming a spell -- and, once spells have levels, its level. Its Guid
  is derived from the canonical line, so the same scroll crafted twice is one record. The spell must be a record in
  some layer: a crafted spell is (`ContentStore.Actions`), a tome's inline `SpellGrant` spell is not until saved.

#### ItemBindingRule for hotkey-bound consumables

Item hotkeys bind to one exact `StackInstanceId` -- once depleted, the slot just goes empty. A future
`ItemBindingRule` would bind to an item id + a preference rule (lowest/highest charges first, plain
batch first), re-resolved each time the current stack runs out.

#### Stats -- consumers

Infra landed (`IMPLEMENTATION-NOTES.md`). Remaining:
- Split hidden ability scores (Luck/Wisdom) into composites of other hidden scores -- needs more hidden
  scores to exist first.
- Wire the concrete "modifies" behaviors: Strength->melee damage (retire hardcoded `PunchDamage`
  consts), Constitution->`MaximumHealth` x10 (regen/potion-cooldown already landed),
  Intelligence->mana (once Mana lands), Charisma->shop/charm, Luck->loot/AI.
- Non-player races get their own baseline scores instead of flat 5. A race's Dexterity range is now
  what sets its speed (`StandardActionLockFrames`: 30 frames at Dex 1 down to 15 at 300): every race
  runs at about 30 frames until this lands. Anything outside the Dex curve -- a race slower than
  Dex 1 allows -- is a `StatModifierTarget.ActionLockFrames` modifier, as Engineer's is.
- Level-up modifies Core scores (Hidden excluded). See the matching Presentation stats item.
- Once luck affects item drops, item drops and other improvements that are gained via luck should be indicated as being "lucky" in some way.

#### Every crawler gets the updated inventory system

Only the player has an unlimited inventory (`InventoryCapacity`: the player or `UnlimitedStackCountComponent`);
every other crawler (`SpawnFlags.Crawler`) is on the old system, capped at `MaxNonPlayerStackCount` like any NPC. In
lore crawlers all have the updated system, so give it to every crawler -- which also makes the Hotkey Expansion
Potion add hotkey slots to them rather than stack capacity (PLAN-details-simplification, Phase 6).
- Decide the marker: `UnlimitedStackCountComponent` on crawlers at build, or a crawler rule in `InventoryCapacity`.
- **Test it doesn't cost performance**: NPC looting (`LootNearby`) with no cap lets a crawler's stacks grow without
  bound -- benchmark a long seeded run (`phase-performance-testing`) for the inventory stack pool's size, loot
  decisions' cost and gen-1 GC, against a baseline. If it grows, a soft cap or NPC loot preferences ("Mobs looting
  corpses by preference") come first.

#### Item weight and carry capacity scaling with Strength

No item has weight; storage is unlimited. Add a carry-capacity limit off `AbilityScoreComponent.Total`
(Strength), gate pickup on it. Depends on the Item weight (Presentation, below) item for the weight
field itself.

#### Scroll and spell durations scaling with Intelligence

Duration-based effects (buffs, DoTs) should scale with caster Intelligence, same shape as
Constitution->potion-cooldown. Needs an `Effect` duration field as a real concept first.

#### Level collapse timer

Global per-floor countdown pressure mechanic (not a `CountdownTicker` variant -- those are
per-entity/per-effect). Needs a HUD countdown element below the mana bar. Each floor's timer is longer
the deeper the floor. When it reaches 0 the floor collapses and the run is over: a game over, the same
end state as the player's death ("Game flow -- start menu, session states, floor transitions"). The only
way out is entering a staircase before then ("EndOfLevelStairs"). See "Floors: an 18-floor run with steep
difficulty by depth".

#### Petrification status effect

Beyond Paralysis: forces `ForceBlockingComponent`-blocking regardless of normal blocking state. Real
map-occupancy problem -- `Map` tracks one Blocking occupant per tile; no resolution policy yet for
turning an already-occupied-adjacent or currently-non-blocking entity into forced-blocking. Needs a
design pass through `World`/`Map` placement, not a drop-in `ParalysisEffects.Apply` extension.

#### Radiation Sickness and Radioactive status effects

Two status effects: one that slowly kills, and one that spreads it.

**Radiation Sickness** -- stacking.
- A slow tick: every 10 seconds it deals internal damage scaled by its stacks, then loses one stack.
- While it holds, healing on the entity is halved (an IncomingHealing stat modifier held for as long as the
  effect is, taken back when the last stack goes).
- Tuned so a few stacks go unnoticed and many are a slow, inevitable death.

**Radioactive** -- not stacking; it has a strength instead.
- Emits a Radiation aura, `Linear` falloff, whose size and the Radiation Sickness it grants scale with the strength.
- Loses half its strength every 10 minutes, or never, when set permanent.
- **Contamination:** melee attacking, picking up, equipping, or setting a Radioactive object on something gives that
  entity Radioactive at half the object's strength.
- Walls can be Radioactive too, and it spreads through connected walls, halving with each segment.

**Removal:** neither is removed by the ordinary status effect cures (spells, potions, scrolls); each needs a
dedicated spell.

Open questions:
- **Internal damage** is not a damage type yet (`GameTags.DamageTypes`): a new `Damage.Internal`, or Toxic, and
  what resists or is immune to it.
- **Strength, not stacks:** a status effect today is held as stacks (`IStatusEffectApplier.ApplyStacks`). Radioactive
  needs a strength that halves on a timer and a permanent flag; decide whether that is its own component or a
  general "strength" shape for status effects.
- **An aura whose power follows its holder's strength:** today an aura source's power is fixed when it is added and
  never changed in place, so each halving must remove and re-add the source (or the source reads the strength).
- **Contamination hooks:** which events it reads -- a melee hit, a pickup, an equip ("Equipment"), an item placed on
  an entity or a tile -- and whether items carry Radioactive on the unit (as a toggle item's lit state does) so it
  travels with the stack.
- **Walls hold no status effects:** walls are flyweight `TerrainCell`s, not entities, so a radioactive wall needs
  per-cell state (a sparse per-neighborhood store, like `AuraTotals`) plus an aura source per cell or per connected
  run, and the spread is a flood fill along linked walls (`TerrainDefinition.LinkGroup`), stopping when the halved
  strength rounds to nothing.
- **"Standard" cures:** `StatusEffectRemoval` removes one named type today, so nothing removes by category yet. When a
  general cleanse exists (by tag), Radiation Sickness and Radioactive are left out of it; the dedicated spells name
  them directly.

#### User feedback for actions is missing entirely

Casting, cancelling, AOE/melee landing, status effects applied -- no player-visible feedback beyond the
state change itself. The mechanism is "Gameplay Cues -- presentation feedback raised by gameplay"
(Medium, above): Game raises a tagged cue at each of these points, and Presentation chooses what to
show (flash, floating text, particles, sound). What's still undesigned is the feedback itself, per
event. Floating text already covers damage taken.

#### Corpse decay/destruction and destructible terrain

`DeathSystem` never calls `EntityManager.DestroyEntity` (corpse stays fully populated, non-Blocking, for
future looting). `DestroyEntity` is reserved for a real decay-timer or "loot then destroy" step, or
future destructible terrain (skips `DeadComponent` entirely, just calls `DestroyEntity` on trigger).

#### Defensive buff spell -- damage reduction + healing over time

Self-targeted, combining a timed `StatModifierGrant(IncomingDamage, ...)` (fully supported today) with
a periodic self-heal built like Burning/Poison's DoT (`TimerBasedStatusEffectApplier<T>`, healing instead of
damaging). The regen tick can now carry `IncomingHealing`/`OutgoingHealing` through the chain the same
way DirectHeal does (`HealthHeal.ComputeAmount`).

#### Aura follow-ups

Left over from the healing aura work (`IMPLEMENTATION-NOTES.md`, "Auras, terrain contact, Healing
Shrine, Holy Ground").

- **Worst frame about 2 ms higher with random shrines** in the steady headless benchmark (6.5-8.8 ms
  against 4.6-6.0 ms), not GC frames. Cause not found. Looked at again 2026-10-02 (Release, headless,
  gauges): 7.1-10.2 ms. Of the ten slowest frames, seven are gen-0/gen-1 collections (2-6 ms
  pause each); the rest, including the slowest, moved no gauge. Ruled out: the streamer and tier
  transitions (no activity in the range) and the aura source-move scans (the worst frame is the same
  with the changed-sides scan). Which system's row those frames land in is not recorded per frame.
- **`DeathSystem` up about 50%** (0.0037 to 0.0057 ms/frame) in the final A/B; 0.0071 on 2026-10-02.
  Ruled out: the removal scan a dying source pays (per-source reach and the changed-sides scan left it
  at 0.0069) and the death count (corpses at the end of the range are 6% up on the pre-aura build,
  7,693 against 7,252). Not looked at: what `OnEntityDied` does per death since the aura work.

#### BodyPartType categorization -- lifting/pickup still open

Movement/melee consumption landed (`IMPLEMENTATION-NOTES.md`). Still open: `InventoryActions` pickup
gating on a disabled Arm/Hand, and carry capacity/lifting (blocked on Strength/carry-capacity infra
above). `BodyPartType.Wing` exists but isn't granted to any race yet.

#### Per-body-part vs whole-entity status effects

`StatusEffectStack`/`StatusEffectApplierRegistry` apply every effect entity-wide today -- correct
for Poison (systemic), wrong for Burning on a Complex entity (a burning leg reads better, and ties to
targeted-damage above: lava burning legs should apply Burning to the legs specifically). Needs a
part-scoped vs. entity-scoped declaration on `StatusEffectGrant`/`IStatusEffectApplier`, and a new
store keyed by (entityId, bodyPartId) for the part-scoped case. Feeds the HealthWindow item
(Presentation).

#### Movement System

`SeekTarget` movement mode. Needs "Grid pathfinding and navigation" (High): seeking a target that
isn't in a straight line needs a path, plus a path-following step that repaths when blocked or when
the target moves (Unreal separates these as `UPathFollowingComponent` and the navigation query).

#### Loot boxes can only be opened in safe rooms

Refuse loot box opening (Activate/double-click, see IMPLEMENTATION-NOTES.md "Loot boxes") unless the player is standing
in a Safe Room, with clear feedback (disabled "Activate" with a reason) rather than a silent no-op.
Blocked on first creating Safe Rooms and zones -- no zone concept exists yet.

#### Lootbox drop tables

Every loot box currently drops a single stack of 1-10 of one item picked uniformly from the whole item
catalog, regardless of type or rarity (the placeholder `RandomSingleStackContents`, see IMPLEMENTATION-NOTES.md "Loot boxes").
Replace it with real drop tables: type decides which items can appear (Alchemist -> potions, Weapon ->
weapons, ...), rarity decides their value (e.g. a Gold value budget per rarity), and a box can be either
set contents (specific rewards) or a random pull from its table. Needs higher-value items to exist
before rarities above Gold mean anything -- today every item is worth 1-20 Gold.

Author the tables as data ("Data tables for content", Medium): one row per entry (item Guid, weight,
stack range, rarity), a table per box type, and mods adding rows or overriding a table by key. Unreal
projects typically do drop tables as a `UDataTable` of weighted rows, with a `UCompositeDataTable` to
layer expansion or mod rows over the base table.

**Research before building:**
- **A drop hierarchy.** Roll rarity, then type, then the individual item, each as its own sub-table in that order,
  rather than one flat weighted list.
- **Drops shaped by who, where and what.** What drops can be modified by:
  - **The player.** Push towards items they can use with their build.
  - **The area.** A goblin area might drop more explosive crafting materials and more common items.
  - **The AI's behavior at the time.**

#### Advanced boss loot box awards

A boss currently grants at most one box, and only when the player lands the killing blow
(`BossLootboxAwarder`, see IMPLEMENTATION-NOTES.md "Loot boxes"). Award boxes per contribution instead -- different
boxes for landing the killing blow, dealing the most damage, starting the fight, etc. -- so one fight
can grant the player several. Per-source damage is already tracked (`DamageLedger`; read it in
`DeathSystem.OnEntityDied`, before the ledger is cleared); "started the fight" would need the ledger's
first hit, which it keeps. Also decide how an active quest's own award for killing a
specific boss (a `LootboxReward` with a content override, e.g. an item thematic to that boss and quest)
combines with the boss's own box -- replaces it or adds to it.

#### NPC component

No direct "is this an NPC" marker -- inferred indirectly today (exclude `PlayerEntityId`, or a specific
race check). Raised by `TemporaryNpcLootGrant`, which targets Goblin/Fairy/Ghost individually.

Core actions (`ActionDefinition.Core`: Dodge, Quick Attack, Power Attack) belong to every crawler **and every NPC**.
Today `EntityActions` gives them only to an entity whose spawn record carries `SpawnFlags.Crawler`, which
`EntityFactory` withholds once the session's crawler numbers run out (and clears at `BuildComplete` from one spawned
before they did) -- so such a crawler has no Core actions at all. With the NPC marker: a crawler spawned after the
numbers run out is spawned as an NPC instead, and `EntityActions` (`CopyActionIds`, `TryGetGrant`'s Core fallback)
grants Core actions to crawlers and NPCs alike. `GetActionSetVersion` must then change with whatever decides it.

#### In-game day/time tracking

`DeadComponent.DiedAtFrame` only shows a raw frame tick in the corpse summary. A real calendar/clock
would make that (and anything else wanting a timestamp) human-readable. Also unlocks the Crawler TV show
item below (time-gated interactions).

#### Restock shops on the day/night swap

Follow-up to In-game day/time tracking above, which this is blocked on -- no real "day/night" concept
exists yet to swap on. Once one does, reroll a shop's stock (`ShopStock.GrantRandomStock`) on the transition, and reset its own Gold back toward its starting amount so a
shop the player has drained doesn't stay unable to buy anything forever. Today a shop's stock is
rolled once at spawn and never refreshes.

#### Preferred stock for items added to shops

`ShopStockPreferenceComponent`/`EnsurePreferredStockLevel` is
only ever assigned by `ShopStock.GrantRandomStock` at spawn-time stocking. A player selling a shop an
item type it has never stocked before -- via ordinary drag-sell today, or the trade window once it
lands -- silently falls back to `ShopStockPricing.DefaultPreferredStockLevel` (20) regardless of what
the item actually is, rather than a hand-tuned value the way spawn-stocked items get. Give a sold-in
item type a sensible preferred level the first time it lands in a shop that's never carried it (a flat
default scaled off the sold quantity, an item-tag-based table, or similar) instead of always silently
defaulting to 20.

#### CVS (Cosmic Value Shop) general store

A "General Store" shop blueprint themed as a CVS ("Cosmic Value Shop") parody -- larger than average
buy/sell margins vs. a normal `GeneralShop`. First use grants an achievement whose reward is a "CVS
Receipt" item, its description text unusually long and generated from the actual items/currency
traded that session (the joke being real CVS receipts). Also enrolls the player in a newsletter
delivered via floor mail each floor -- needs floor mail as a delivery channel (no mail system exists
yet).

Also add a CVS Rewards currency, worth 10% of a Gold in trades (`ShopActions` pricing math would need
a real conversion-rate concept, not just another flat `CurrencyType` enum value). Blocked on making
`CurrencyRowContent` support more than its current hardcoded Gold/Credits pair -- it needs to become a
dynamic/expandable list before a third currency can show up in it at all.

#### Crawler TV show

Interacting with a television object at specific times of day plays an in-universe "show" -- flavor
content, no mechanical effect. Blocked on In-game day/time tracking above (needs a real clock to gate
on). See the matching Global item for the joke in-show advertisement.

#### Achievement content backlog

15 achievements ship today to prove the pipeline; rest is a deliberate incremental backlog (many
low-value early, tapering to fewer/higher-value by midgame). TODO: give each achievement a pool of
descriptions instead of one fixed string.

Design-target examples (implement once the underlying system lands): start with a cat, find a Borough
Boss, punch a slime, kill an armed enemy bare-handed, kill 20+ non-combatants in one attack, reach level
2, wear magical gear, spell level 3, first corpse loot, store 10 tons of weight.

Implemented-but-not-yet-unlockable, waiting on dependencies: `LonerAchievement`/
`UnarmedCombatAchievement`/`EmptyPocketsAchievement` unlock unconditionally today (no
companion/equipment/start-kit-selection systems exist to gate them properly yet -- revisit each once
its dependency lands). `BigMusclesAchievement`/`UnbreakableAchievement`/`ShanghaiKidAchievement`/
`RevengeOfTheNerdsAchievement`/`KillerQueenAchievement`/`MinMaxerAchievement` react to
`AbilityScoreBaseValueChangedEvent`, which nothing publishes yet (no level-up/permanent-boost system) --
all six also currently reward a placeholder "upgrade choice" with no upgrade-choice system to back it.

#### Boundary-aware ProcessingTierSystem recompute

`ProcessingTierSystem` recomputes every movement-capable entity's tier once per its own stripe turn
regardless of whether anything changed. Targeted alternative: a coarse spatial grid (cf. `AuraGrid`) so
a player move only re-tiers entities in the thin band straddling the Local-radius ring. Real structural
addition (new spatial index, insert/remove/move bookkeeping, a genuine correctness surface around
boundary-band width) -- only worth it once profiling actually confirms this as a bottleneck (one past
pass was inconclusive, coincided with unrelated Paralysis load).

#### Entity displacement with damage

`World.MoveEntity`/`PlaceEntityOnMap` no-op when a Blocking destination is occupied -- too blunt for
knockback/forced-push. No such effect exists yet; once one does, needs its own resolution (collision
damage in lieu of moving, or redirect to nearest free cell).

#### Dungeon Anarchist's Cookbook

Rare floor-3 item, many forms (one per specialization) with recipes/hints for that build, encouraging a
different playstyle next run. Depends on floor-specific guaranteed drops (no per-floor loot table yet)
and a way to pick which specialization a run's copy targets. Each form's pages should support
player-added multiline notes (a real second `TextBox.Multiline` consumer, see Text input in
`IMPLEMENTATION-NOTES.md`).

**Meta-progression across runs** (two directions, neither designed): (1) tiny permanent Ability
Score/Skill boosts derived from a just-ended run's build -- Skills should carry over far more rarely
than Ability Scores (a skill is already a bigger power swing). (2) A shared New Game Action Pool each
run banks one action into, offered as a starting choice on a fresh run. Both need a new persistent,
save-file-level meta-progression store distinct from anything in a single `EcsContext`.

#### Reactive environmental effects

Tiles that visibly react to what happens on and next to them:
- **Huge entities' first step** -- puddles splash, and floors are replaced with cracked variants the
  first time a Huge entity steps on them.
- **Plant growth** -- moss, vines, flowers and the like, overlaid on the ground, terrain or walls, and
  destroyed by attacks on that tile (or next to it, for walls).
- **Cracked walls** -- strong AOE attacks crack the walls next to them.
- **Scorch marks** -- Fire attacks leave scorch marks on the ground and walls.
- **Puddles** -- Ice and Water attacks leave water puddles.

Investigate other tile-based games for more environmental effect options. Utilize shaders where
appropriate (see "Sprite shaders and tinting", Presentation).

To settle when designing it:
- **Where the state lives.** Terrain and structures are `TerrainCell` flyweights per cell, so a
  cracked floor or wall can be a variant terrain swapped in. An overlay (plants, scorch, puddles) is
  either a second per-cell store beside terrain/structures or per-cell decal bits; it must not be an
  entity per tile. Any terrain change goes through the existing announced path (`TerrainChangedEvent`),
  never a second silent one.
- **What triggers it.** Attacks resolve tiles through `TargetResolution`; damage types/tags
  (`Damage.Fire`, Ice, Water -- see IMPLEMENTATION-NOTES "Damage types and immunities") decide which mark is left. Huge-entity steps read
  the frame's moves.
- **Gameplay or cosmetic.** Whether a puddle or crack does anything (a terrain contact, slows
  movement, conducts lightning) or is purely visual, and whether marks fade over time.
- **Streaming and persistence.** Whether marks survive a neighborhood unload/reload, and their cost
  per cell across a 3x3 window.
- Overlaps with "Gameplay Cues -- presentation feedback raised by gameplay" (Medium) for the splash
  itself.

#### The system AI goes primal: glitches

As the run goes deeper the system AI goes primal: in lore, it grows aware of itself and its surroundings and starts
testing its limits. In play, the game "glitches", and later affects the game in more dramatic ways. This item builds
the first glitches, all presentation-only: none changes what the simulation does or what an action resolves to.
- **By floor.** No glitch on floor 1. They start on floor 2 and grow more frequent with each floor after, from one
  rule (a frequency per floor, `PrimalGlitches`, read from the floor number "Floors: an 18-floor run" gives every
  system). Each glitch's chance and look are tunable data, not constants scattered through the views.
- **Seeded, derived, on presentation time.** A glitch is chosen from its own random stream (a key of its own, so it
  never shifts a gameplay roll) and runs on presentation time, so it pauses with menus and never touches the
  simulation's frame. Determinism tests and benchmarks never see one.
- **Text:** a shown word is briefly misspelled -- a few characters swapped, flipped or replaced -- for 0.25 s, then
  reads correctly again. Applied where text is laid out (`TextLayout`), so it reaches every window, tooltip and
  floating text without each view knowing; never inside a text box being typed in, never in saved, searched or copied
  text (those read `FormattedText.Text`), and never twice in a row on one line.
- **Sprites:** an entity, item or terrain sprite briefly draws as its glyph and then its sprite again (the glyph path
  every sprite already has as its fallback, `SpriteOrGlyphRenderer`). Short enough to read as a flicker, long enough
  to be seen; the map's cached terrain image is not rebuilt for it (draw the glyph over the cached cell instead).
- **Palette:** the game's colours drift slowly -- over minutes, not frames -- away from their palette and back, through
  the master palette the game's palettes read (`GameWindowPalette`, `GameTextColors`, the map's), so every colour
  drifts together and contrast between text and its background is kept (a drift that would break WCAG contrast is
  clamped). The Workshop never drifts.
- **Accessibility:** a setting turns glitches off, or keeps text and palette glitches off while leaving the rest, for
  players they would trouble; the text flips are short and rare enough to stay under three flashes a second (the
  glow rule's WCAG limit).
- Later glitches (more dramatic, affecting the game) are their own items.
- **Requires** floors ("Floors: an 18-floor run with steep difficulty by depth", "Game flow -- start menu, session
  states, floor transitions"); until floors exist, a debug launch option sets the floor the glitches read.
- Checks: floor 1 shows none over a long session; floor 2 shows a few, floor 6 clearly more; a misspelled word
  corrects itself in a quarter second and never in a text box; a sprite flips to its glyph and back; the palette is
  visibly different after some minutes and text stays readable; the setting turns each off.

## Presentation

### High Priority

#### Cursor text over the map: Inspect, Force Move, Open, Loot, Trade

Words at the cursor (`CursorTextContent`) saying what a left click on the map will do, while it hovers the map:
- **Ctrl held:** "Inspect" (Ctrl+click is the inspector's select, `PLAN-pathfinding-and-click-to-move.md` Decision 11).
- **Shift held:** "Force Move".
- **Over a container the player can open:** "Open"; "Loot" over a corpse; "Trade" over a shop. Whether it opens, and
  which window, is Game's (`ContainerAccess`, `EntityInteractionView.WindowKind`), read only for what the player can
  see (`MapViewState.Sight`).
- Built when what it shows changes, never per frame (a `KeyedCache` keyed on the modifier and the hovered occupant),
  and gone the moment the cursor leaves the map or the key is released.
- Decide which wins when several apply (Ctrl over a chest: "Inspect", since Ctrl's click inspects), and whether an
  armed action's own cursor text (`DropCursorText`, the targeting switch) hides these.

#### Remove stack merging and divergent item stacking

A failed experiment: merging every stack of an item into one Merged Stack cell, badged "+" when one of them diverges,
and expanding a badged cell into its stacks on click. Remove it and show one cell per stack everywhere, as loot and
shop windows already do.
- Presentation: `InventoryGridContent.GroupDivergedStacks` and its grouping, the expanded group and its border
  (`SetGroupBorderEdges`), the "+" badge and `MergedStackBadgeVisible` (`InventoryItemStackCell`), and every rule
  written for a Merged Stack -- its context menu, hotbar binding (`DragPayload.CanBindToHotbar`), drag and drop, the
  disabled cell when every stack in it is blocked, a lit stack never joining one.
- Game: the divergent stacking behind it (`InventoryItemStackComponent.IsDivergent`, `InventoryActions.AddDivergentItem`)
  -- keep what per-unit state (a wand's charges, a lit toggle, a cooldown) still needs to keep two stacks apart.
- CLAUDE.md and IMPLEMENTATION-NOTES name Merged Stacks in several places; take them out with it.

#### Vertically centred text centres on its body, not its descenders

Text centred in a box sits too high: the Workshop's tab buttons (Auras, Map, Sprites, Controls) show more space below
the words than above them. `LabelRenderer` centres a line against the font's `LineHeight`
(`GetCenteredPosition`, `GetLeftAlignedPosition`, `GetRightAlignedPosition`: `(footprint height - LineHeight) / 2`),
and `LineHeight` includes the descender (the tails of g, p, y). Most text has few descenders, so the visible body of
the line sits above the box's middle.

Fix:
- Centre on the middle of the text's body instead: the span between the baseline and the cap height, or between the
  baseline and the x-height. Choose by look, on a mix of capitals and lower case.
- A descender may then reach below the centred body. It still stays inside the box for any box at least `LineHeight`
  tall.
- The font gives the metrics once per font, not per string, like `LineHeight` today. `FontStashTextMeasurer` already
  keeps ink centres for glyphs.
- One rule in `LabelRenderer` covers `Label`, buttons, tabs, menu rows and every other caller.
- Check `TextWindow.DrawContent`, the one direct `DrawString`, against the same rule.
- Single glyphs (icons, markers) already centre on their own ink (`SpriteOrGlyphRenderer`) and are not changed.

Check by eye: tab buttons, dropdown and context-menu rows, Item Details lines and the hotbar's key labels. The space
above and below the letters should look even.

#### Footprint borders for the selected target and the player

Asked 2026-11-13. A large entity's bounds are hard to read: a 3x3 player's sprite doesn't show where its footprint ends,
and the selection's ground mark (`MapGroundMark`, an ellipse `MapGroundRing` draws under what stands there) says where an
entity is, not how much of the map it takes up. Draw a border around the whole footprint -- one rectangle around the
square the entity occupies, never a border per tile -- for:
- **the selected target** (the inspected or marked entity, what `MapGameOverlay` names as the selection's ground mark
  today), and
- **the player**, always, so growing or shrinking shows at once.
How:
- The footprint is the entity's position and size as the map draws it (`MapDrawOrder`'s footprint, the same rectangle
  targeting resolves against), so the border can never disagree with what a shape or a Dodge treats as the entity.
- Drawn where the ground mark is drawn -- after the terrain image, before the walls' tops and the row walk -- so what
  stands in front covers it as it covers the ring; or in the tile overlay (`MapOverlayTexels`) if an edge-only outline
  fits its per-tile washes and rings. Decide between the two on how it looks with a 1x1 entity, where the border must not
  crowd the tile.
- Colour and thickness from `CombatTargetPalette` (or the game's palette): the player's distinct from a selected
  target's, and a selected hostile's distinct from a friendly's if the selection colours already differ. Decide whether
  the ellipse stays (it reads as "standing here") or the border replaces it for a selection.
- Tests: the border's rectangle for 1x1, 2x2 and 3x3 at positions around the map edge equals the footprint; the player's
  border follows a size change the same frame.
- In-game check: select a goblin and see a border around its one tile; make the player 3x3 and see the border around all
  nine tiles, moving with them; select a Huge creature and see its whole footprint outlined.

#### QuickCast mode

A hotbar mode, chosen by the Activation Style setting ("Options menu", Global), where an action is aimed while its key
is held and lands when the key is let go:
- **Holding** a hotbar slot's key arms its action.
- **Releasing** the key while the cursor is over a valid target activates it there.
- **Cancelling**: right-click, Escape, or releasing the key over an invalid target cancels the arm.
- **Switching**: pressing another hotbar slot's key while the first is still held cancels the first action's arm and
  arms the new one.
- **Targeting mode while aiming**: holding T switches to the other targeting mode (Target or Ground) for as long
  as it is held; releasing it switches back to the player's set default. Today T flips the mode and leaves it
  (`TargetingModeSwitch`), and Switch targeting mode on the menu sidebar does the same; the default becomes the mode
  those set, and T only ever overrides it while held.

#### Replace the text outline with SDF glyphs and an outline shader

Epic child 7, after 7.3 (`PLAN-shader-follow-ups.md` Decision 8 left it out). Every outlined string in the UI -- map glyphs, hotbar and HUD numbers, floating text, the targeting overlay,
windows -- draws through the sprite effect in two quads a glyph (an outline layer, then the fill -- IMPLEMENTATION-NOTES
"The sprite effect"; the nine-copy outline went in 7.2), from FontStashSharp's bitmap atlas. What is left is scaling:
glyphs from a signed distance
field atlas, and a pixel shader that turns distance into fill and outline (fill colour, outline colour and thickness,
alpha as parameters). A distance field also stays sharp when scaled, so one atlas size could serve every font size
`FontService` now keeps a font per pixel size for.
- **Where the atlas comes from.** `FNA.NET.FontStashSharp` 2.0.0 has no SDF mode (upstream added one in 1.5.8,
  after the fork branched; no fork version has it). The fork already rasterizes through FreeType, which renders SDF
  glyphs itself (`FT_RENDER_MODE_SDF`, FreeType 2.11+) -- a rasterizer setting or patch there, or an atlas of our
  own built from FreeType's SDF bitmaps. Upstream's SDF mode and its `SDFTextBatch.DrawStrokeString` (thickness,
  smoothness) are the reference.
- **The shader.** Effects are compiled and loaded (`fxc` to `fx_2_0`, `SpriteEffectService`); an SDF mode is a new
  style on `SpriteUber.fx`, or a game effect from content.
- **Batching and order.** All text already shares the UI's one batch with sprites (`SpriteEffectBatch`, 7.2). The atlas
  wants linear sampling where every pass here uses `SamplerState.PointClamp`.
- **The look.** The outline is a hard 1 px pixel-art edge today. The shader's edge needn't match it pixel for pixel
  (`PLAN-shader-follow-ups.md` Decision 9): it must read at least as clearly at every font size drawn, with its
  thickness and softness chosen by eye at the smallest sizes (the 12 px hotbar numbers) -- a slightly thicker,
  anti-aliased or size-scaled outline is fine. Keep the outline under the fill across a whole string (neighbouring
  glyphs' outlines never cover a fill), which is a legibility rule, not a look.
- Decide whether plain, unoutlined text moves to the same path.

Try it on the map glyphs first and compare with the two-quad outline for look and frame cost (benchmark at a busy zoom)
before moving every caller. Separately, `FNA.NET.FontStashSharp` 2.1.1 (Feb 2026) needs FNA.NET >= 2.2.1.2602; take
it with the next FNA.NET upgrade.

#### Investigate breaking UiInputController into smaller pieces

`UIEngine/Input/UiInputController.cs` is ~1750 lines and 127 members. The UIEngine split moved its game half out
(`IUiInputHandler`, `IContentDragSource`, `IContentDropHandler`), but the framework half is still one class doing
every job at once:
- hit-testing across layers and menu mode (`TryHitTestInteraction`, `TryHitTestWhere`), and the cached hovered
  element (`RefreshHoveredInteraction`);
- keyboard focus: focus, Tab cycling, focus redirect on close or minimize, the ancestor chain it watches;
- keyboard routing: hotkeys to the focused element, key presses, text input (`TextInputEXT`), Escape and its
  per-layer behaviour, hold-to-close-all;
- clicks: press/release, raise to front, the active window, pending single clicks versus double clicks;
- window move and resize drags, with their bounds-clamping math (`ComputeResize`, `ClampResizeToBounds`);
- scrollbars: thumb drag, track paging with repeat, the mouse wheel and its horizontal rules;
- the TextBox selection drag;
- right-drag versus right-click tap;
- the content-drag gesture (capture, tap threshold, ghost delay, drop dispatch);
- the cursor (resize, move, refusal, I-beam) and the hover highlights on buttons and scrollbars;
- dispatch to the input and drop handlers, and `PointerState` publishing.
Investigate which of these are separable without passing the whole controller around -- e.g. a focus manager, a
click/double-click tracker, a window drag/resize interaction, a scrollbar interaction, the content-drag gesture, the
cursor selector, and pure static math (resize/clamp) -- each owning its own state, with the controller left as the
per-frame orchestrator that orders them. Watch the ordering rules that live in `Update` today (key routing before
mouse; press consumption before hit-testing; content-drag capture before handlers' `OnPress`; cursor before
`OnPointerUpdate`), the cross-talk between pieces (closing an element cancels its pending click and redirects focus;
a scrollbar press must not click; a real content drag suppresses the origin's click), and the tests that drive the
controller end to end (`UiInputControllerTests`, `ScrollbarInputTests`, `TextBoxTests` and others go through
`Update(keyboard, mouse)`), which should keep passing unchanged as the proof nothing moved. The outcome may be
"split these N, leave the rest"; the point is a controller small enough that a new input feature has one obvious
home -- the engine IDE (epic child 5) will add its own.

#### Item Details for the targeting model

Item Details and Action Details show every targeting setting on the target schematic (PLAN-target-schematic.md: path,
hit count, path end, walls, line of sight, minimum range). What remains:
- **Action tooltips** still say nothing of them.
- **Comparison** (`ItemComparisonStatExtraction`): range, area size, cone width and a ring's inner radius compare.
  Advanced mode's callouts (path, hit count, walls, minimum range) don't, so two items differing only in those read
  the same.

#### Targeting indicator improvements

The targeting highlight (`MapGameOverlay`, `ActionTargetingController.HoveredFootprint`) and the windup telegraph wash
every tile an activation reaches, the path's tiles and the shape's alike (`TargetingView.Resolve`/`TryResolveWindup`
add `ResolvedTargets.PathTiles`), so the player sees what is hit but not why those tiles were chosen. Show it:
- **Straight lines** for the path and the shape's geometry: the line from the caster through the aim to where the path
  stops, a Cone's edges, a Wall across the aim, a Circle's or Ring's outline -- so the selection reads as the geometry
  that produced it rather than a set of washed tiles.
- **Path and shape told apart:** the path's tiles in their own look, the shape's area in another, the end tile (where the
  shape is laid out) marked.
- **Why a path stopped** (`PathTrace.StopReason`): an indicator where it was blocked by a wall, stopped on the entity that
  reached its hit count, ran out of range, or met the map's edge -- and a clear "blocked" state when the whole path is
  blocked before it gets anywhere (an aim out of sight, a wall at the caster's feet).
- **Bounces:** the reflected legs drawn as lines, with the bounce point marked.
- **Lobs:** an arc from the caster to the landing tile instead of a straight line, and the landing tile marked, so a
  lobbed shot reads as passing over whoever is in the way.
- **Line of sight:** tiles left out of the highlight or a shape because of walls shown as shadowed rather than simply
  unlit, so the player sees the wall is the reason.
- The same indicators for the windup telegraph of NPC activations, so the player can read an enemy's shot before it
  lands. Shares its drawing with "Target Mode Clarity" and the travel-time projectile sprites (PLAN-targeting-model.md,
  Phase 5).

#### Player setting for the target search distance

Target mode with no target under the cursor marks the nearest target within
`MapViewState.TargetSearchDistanceTiles` (default 2, Manhattan) of the cursor, or of the player with the
cursor off the map. It is a session field today; make it a player setting (saved, with a control in an
options window) once there is somewhere for player settings to live.

#### Non-targetable tiles in Ground mode

A hotbar re-press in Ground mode lands on the hovered tile (`ActionTargetingController.TrySelectActivationTarget`),
and a click confirms on whatever tile was clicked, as long as it is in `TargetableTiles` -- which is only
range today, so a wall is a valid Ground target. A tile that can't be targeted (e.g. a wall) should fall
back to the nearest targetable ground tile instead, for the re-press and the click alike. Investigate
which other tiles should not be targetable, for example: off-map and unloaded cells, structures other
than walls, tiles with no line of sight from the caster (behind a wall), tiles a Dodge step or a placed
anchor can't occupy, and the cursor off the map or past the range (where a re-press does nothing today
-- the same nearest-tile fallback may suit it). Decide whether "targetable" is Game's
(`TargetResolution`) so NPCs and the preview share it.

#### Target Mode Clarity

The player's targeting mode (`MapViewState.TargetingMode`) shows only as cursor text for a moment after T
switches it (`TargetingModeSwitch`), and the map highlights look the same in both modes. Make the mode readable at a
glance:
- **A mode icon next to the cursor**, beside the arrow rather than replacing it: a circular crosshair for Target, a
  square for Ground. Drawn at the cursor from `PointerState` (as `CursorTextContent` is), over the map. Decide when it
  shows -- always over the map, or only while an action or item is armed -- and what a Ground-only activation (melee,
  Dodge: `TargetingModes.GroundOnly`) shows, since its mode can't change (the effective mode
  `ActionTargetingController` resolves, not the player's setting).
- **Hover and click highlights follow the mode.** Target: the entity is highlighted -- a more transparent colour on
  hover, a less transparent one when selected. Ground: the same rule for the tile -- more transparent on hover, less
  on selection. Today the hover footprint (`MapGameOverlay.AddTargetingHighlights`, `HoveredFootprint`) is a tile
  wash whatever the mode, and the selection is a ground ellipse (`MapGroundMark`, drawn by `MapRenderer` under the
  occupants) under the selected tile's Blocking occupant or the followed entity.
  Target's highlight marks the entity Target mode would mark (`TargetingView.Select(...).HasMarkedEntity`: Blocking,
  else Tiny, else Phasing), across its whole footprint for a large entity, and nothing when the tile has no entity
  (it resolves as Ground). Decide whether the entity highlight is a footprint wash, a ground mark like the selection's,
  or the sprite itself (see "Highlighted-tile visual redesign", Low) -- a tall sprite overhangs its tile.
- Supersedes the Low item "Change the cursor to a targeting mode indicator while armed" (removed).

#### Marked targets

Let the player mark entities as targets, so auto-targeting remembers who they are fighting instead of picking
whatever is nearest. Marks are numbered; the first is the Primary Target.
- **Mark Target command**, default key **T** (free today, beside Q/E/R; remappable with the other bindings once
  "Input actions and mapping contexts" lands). Pressing it arms Mark Target like an aimed action; it is confirmed by
  pressing T again while hovering an entity, clicking an entity, or pressing a number key while hovering one. It
  marks only an entity (Target mode's choice on the tile: `TargetingView.Select(...).HasMarkedEntity`), never an
  empty tile, and with nothing under the cursor it stays armed. Escape or right-click cancels, as for any armed
  activation.
- **Numbering.** Marks are numbered in the order they are placed (the lowest free number), or by the number key
  pressed to confirm. Confirming with a number already in use moves that number to the new entity and unmarks the
  entity that held it. While Mark Target is armed, the number keys assign mark numbers instead of activating the
  hotbar row they are bound to (1-5 today). Decide how many marks (1-9 suggested).
- **Unmarking.** Confirming Mark Target on an entity that is already marked removes its mark.
- **Primary Target** is mark 1, or the lowest-numbered mark that is left once mark 1 is removed. Decide whether the
  others renumber when a mark is removed, or keep their numbers with a gap.
- **Rotation keys**, default **Tab** (forwards) and **Shift+Tab** (backwards): make the next or previous mark in
  numeric order the Primary Target, wrapping around. With 0 or 1 marks they do nothing. Tab cycles window focus today
  (`UiInputController.HandleFocusCycling`, unconditional); decide which wins -- e.g. focus cycling only while a
  window holds keyboard focus, marks otherwise -- or fall back to **]** / **[**.
- **Auto-targeting order** (`ActionTargetingController.TrySelectActivationTarget`, Target mode): the entity under the
  cursor still wins, as the player's explicit choice; then the Primary Target, if it is in range (and the activation
  can target it); then today's nearest target within `TargetSearchDistanceTiles` of the cursor, or of the player with
  the cursor off the map; otherwise stay armed. Self, Adjacent and Ground-only activations ignore marks.
- **Marking by use.** An activation that marks an entity (other than the player) while there are no marks marks it
  as the Primary Target. That is the "remember the last target" behaviour, and it never overrides a mark the player
  placed. Decide whether helpful activations (a heal on an ally) mark, with the friend/foe filter below.
- **Lifetime.** Marks are Presentation state (`MapViewState`), held as `EntityKey`s, never ids. A destroyed entity's
  mark is removed in `EntityDestroying`, as `ShellBootstrapper` already clears the inspected entity; decide whether a
  dead one (a corpse) keeps its mark. An entity out of range keeps its mark, and is skipped by auto-targeting.
- **Display.** A numbered badge on each marked entity, the Primary drawn distinctly (`MapGameOverlay` or a map badge,
  see "Target Mode Clarity" for highlights); the mark number on the hover tooltip.
- **Friend/foe.** Auto-targeting has no hostile/friendly filter yet: it arrives with the party feature's friend/foe
  tags, and then the Primary Target is used only by activations that can affect it (harmful on a foe, helpful on a
  friend).
- Related: Mark Target can be a menu command (`MenuCommandCatalog`, Presentation), listed in the Actions window's Menu tab and bindable to any hotbar slot.

#### Global hard minimum/maximum element sizes, and horizontally scrolling title text

`UiInputController.ComputeResize`/`ClampResizeToBounds` clamp a drag-resize to `element.MinimumSize`/
`MaximumSize` alone (`ElementLayoutOptions.MinimumSize`/`MaximumSize`, both optional per element) --
`Element.cs`'s own Build defaults an unset `MinimumSize` to `Vector2(0, 0)`, so any element without an
explicit minimum can be dragged all the way down to zero (or effectively zero) width/height. That's the
root cause class behind the TextWindow/StringUtility crash just fixed (a HealthWindow resized to a
degenerate size fed a negative wrap width into word-wrap) -- that fix only patched the one downstream
symptom, not the underlying gap. Add an engine-wide hard minimum and maximum (e.g. a constant pair on
`UiInputController` or a `WindowService`-level config) that every resize clamps against unconditionally,
regardless of whether the element sets its own `MinimumSize`/`MaximumSize`. A per-element optional
min/max should only ever narrow that global range, never escape it -- needs validation (or clamping) at
whichever point an element's own min/max gets set, so a caller can't accidentally configure one outside
the global bounds.

Title-style text that runs too long should grow its window up to that maximum and then scroll
horizontally within its line, rather than word-wrapping into the space below. Two live cases:
- **Corpse summary lines** (`SecondaryInventoryWindow.BuildSummary`): a long "Slain by: ..." line
  word-wraps and overlaps the "Died at tick" line under it, since each line is a fixed
  `SummaryLineHeight` tall.
- **Item Details name** (`ItemDetailsWindow`'s name row): a long item name word-wraps and overlaps the
  rows below it. The window should widen as needed, up to its maximum size, and only then make the name
  scroll.

Solve it once, as a single-line text mode on `TextWindow` (or a title element) that measures its text,
asks its host to grow within the global/per-element maximum, and scrolls horizontally past it -- not a
per-window fix for each case.

Related traps:
- **Unset maximum (fixed by PLAN-wrapcontent-sizing.md Phase 1, 2026-11-01).** `Element.Build` used to
  default an unset `MaximumSize` to the parent's `ContentSize`, else to `Layout.Size`, so a parentless
  window was silently capped at the size it was built with. That is how the player health bar's hover
  popup (`PlayerHealthBarContent`) stayed a 2 px strip. An unset maximum now means the screen, which is
  only a fallback; the global hard maximum above should replace or narrow it. The `SetMaximumSize`
  patches written for the old fallback (`PlayerHealthBarContent`, `TradeWindow`, `AbilityScoreWindow`)
  are gone (Phase 4), so none of those windows has a cap of its own yet; give each a real one here if it
  needs one. See IMPLEMENTATION-NOTES "Element sizing: caps, constraints and the parent's reaction".
- **A Fixed element with no `Size` is 0×0 until something sizes it**, with no warning. Only Fixed mode
  reads `Size`; WrapContent, Fill and Minimized ignore it. Building one without `Size` is legitimate when
  it is sized before it is shown (the shared `Dropdown`, sized by `SetBounds` on every `Show`), so this
  can't be a build error. Audit every Fixed element created without `Layout.Size` and check that each is
  sized before it is shown. Give each one a starting size, or make it WrapContent if it should fit its
  content (as the quest composer now does).

#### Inventory management -- grid cell reorder still open

Read-only view, tabs, drag-onto-hotbar, and click-to-inspect all landed (`IMPLEMENTATION-NOTES.md`).
Still open: dragging one grid cell onto another to reorder -- blocked on Standard widget set below.

#### Stack Controls and Partial Stacks

Supersedes the former "Manual stack splitting and merging" entry -- broader scope. Today every
stack-moving interaction (mouse drag, context menu Give/Take/Sell/Buy, the trade window's Add/Remove)
is all-or-nothing: the whole stack moves or none of it. Needs a single, consistent control scheme --
across both mouse actions (drag gestures, modifier keys) and context-menu options -- covering all
three: move the whole stack, move half (rounded down), and move a player-chosen exact amount (a
quantity-prompt UI, still not built). Whatever scheme is chosen must work identically in *any* item
grid (player inventory, corpse/chest loot, shop, trade window), not be special-cased per window.
Splitting also needs a real primitive: peeling part of a stack off into a new, separate stack instead
of only being able to move a stack as a whole. And the reverse -- combining two stacks of the same
item (respecting divergence: only stacks with equivalent Override/IsDivergent state can merge, per
`InventoryActions.AreEquivalentOverrides`) into one, which today only happens automatically as a
side effect of `AddItem`/`AddItemWithOverride`'s own capacity-driven merging, never player-initiated.
Investigate how other games solve this (Minecraft's right-click-half/right-click-drag-spread and
shift-click quick-transfer; WoW's vendor shift-click quantity popup; Path of Exile's shift-click-drag
quantity slider) before settling on this game's own scheme -- see the industry-standard interface
investigation in this session's transcript for a starting comparison. Blocked on grid drag-to-reorder
(above) and a quantity-prompt UI (needs Context menu / mouse button coverage's remaining scope).
The scheme also covers drags onto the map (`PLAN-unified-pointer-picking.md` Phase 5): into a container on
a tile and onto the ground both move the whole stack in v1; v2 gives them the same half / exact-amount
controls as a drag between grids.
Investigate merging the item drop rules (`Game.Modules.ItemPiles`: `ItemDrop`'s kinds -- one unit, whole
stack, every stack of an item, currency -- moved by `ItemDrops.Move` through `InventoryActions.TryGiveOneUnit`/
`TryLootStack`/`LootAllStacksOfItem`) into the new split logic, so a drop is just a split whose destination
is a tile (a container there, or a new pile) and "Drop" / "Drop All" become the split scheme's whole /
one / exact-amount choices rather than a separate set of quantities. `TryGiveOneUnit` is already a
one-unit split into another inventory and is the likely starting point for the split primitive.

#### Equipped-item comparison

Blocked on Equipment existing (Game + Presentation). See Item Details Comparison in
`IMPLEMENTATION-NOTES.md` for the landed non-equipped half.

#### Advanced sort control -- context-menu of sort options

Today's sort control is a blind click-to-cycle button. Replace with an icon expanding into a context
menu listing every option -- depends on Context menu / mouse button coverage's remaining scope (or some
generalized "popup a list of choices" primitive). Should also cover sorting by a stat (e.g. wand
charges) once per-slot divergence gives items stats worth sorting by -- the option list may need to be
built dynamically per tab, not a fixed list.
back when empty and unfocused. Pure presentation change.

#### Inventory tab reordering + custom-tag trailing tab

Per-category tabs landed (one per `Item.*` tag, IMPLEMENTATION-NOTES "Inventory tabs"). Still open:
user-reordering the default sort, and a trailing "+" tab for custom user-created tags -- a user tag
would be a player-owned grouping, not a `GameplayTag`, since those are declared by modules at startup.

#### Item weight (definition-only) and race weight ranges

- Weight lives on `ItemDefinition` only (never per-stack) -- same split as Name/Description/Tags. A
  stack's total weight = `definition.Weight * stack.Quantity`, computed on demand.
- Units: pounds. Potions/scrolls default 0.1 lbs today (placeholder for that item class).
- Race weight ranges (separate concept from carry capacity): Goblin 40-70 lbs, Fairy 20-40 lbs (rough
  guesses, no lore anchor). Player and Ghost still need ranges -- Player depends on
  character-customization decisions out of scope here; Ghost's "weightless/ethereal" may be the real
  answer, worth deciding deliberately.

#### Game over screen on player 0 HP

`HealthDamage.Apply`/`DeathSystem`/`DeadComponent` exempt the player from death today since there's no
end-state UI. Build this before lifting that exemption. Game over is one state of "Game flow -- start
menu, session states, floor transitions" (Game, Medium): the simulation stops, the map stays drawn
behind the screen, and "new run" goes through the same session teardown and rebuild as a floor change.

#### "Bind To..." on an inventory item

An inventory item's right-click menu offers "Bind To >", a submenu of hotbar slots, binding the item to the chosen
slot -- the same binding a drag onto the hotbar makes (`HotbarBindingDropHandler`), so the option calls that path.
Submenus beside their menu are built (IMPLEMENTATION-NOTES "Context menu": `DropdownOption.Opening`).

#### Player stats v1

Persisted view of the player's active stats -- fixed set.

#### Standard widget set

No checkbox, radio button, dropdown, slider, list box, or tree view (`Toggle` covers checkbox --
`IMPLEMENTATION-NOTES.md`; the radio button group is specified under "Options menu" (Global), its first user). Tabs exist (`TabbedContent`). Inventory/spell hotbar and equipment/stats
windows still want list/grid controls beyond what exists.

#### Tile count and size closer to Dungeon Settlers

Inspired by Dungeon Settlers. Match its on-screen tile size and how many tiles are visible at once
more closely. Today the game draws at a fixed 36px (`GameMapView.TileScale`; the zoom levels were removed by
PLAN-map-projection.md, the camera keeping a sliding scale), and the visible tile count isn't set directly --
the projection derives it from the map window's content size divided by tile size (+2 for partial
edge tiles, `ThreeQuarterProjection`). So "tile count" is a function of tile size and the map window's layout in
`ShellBootstrapper`, and both may need to change. Start by measuring Dungeon Settlers' visible
columns x rows and tile pixel size at a common resolution, then decide whether to match size, count,
or both. Things that scale with tile size and need a visual check afterward: sprite legibility (pairs
with AI-generated sprites and each manifest entry's `PixelsPerTile`), map fonts/badges, `HudMetrics`, and
per-frame cost -- larger tiles means fewer visible tiles and a cheaper `DrawOccupants`; smaller means
the reverse.

#### Walking and action animations

Inspired by Dungeon Settlers. Supersedes the former Medium "Lerp movement animation between tiles"
entry. Three parts:
- **Movement on its own cooldown**: today a step sets the shared `ActionLockComponent`
  (`MovementSystem` through `ActionLockGate.Lock`, ×√2 on a diagonal), so an entity either moves or
  acts. Give movement a separate cooldown -- a plain `uint` "can step again at" frame compared at the
  reader, the "nothing happens, it just stops gating" timer shape -- so an entity can attack, cast or
  use an item while walking, which speeds up the pace of play. Movement stops reading and writing the
  action lock; actions stop being gated by a step. Decided rules:
  - **Delayed windups**: a windup starts once the current step's walk animation has finished, and
    blocks walking until it completes or is cancelled.
  - **Dodge**: sets its own cooldown (as long as the action lock today; decide whether it follows the
    movement cooldown instead) and the movement cooldown, never the action lock (it is FreeCast).
  - **Stagger**: sets both the movement cooldown and the action lock, so the entity can neither move
    nor act.
  - **Movement speed**: one value sets both the walk animation's duration and the movement cooldown,
    so the two always match; the slide between tiles already drawn takes the same value ("Movement off
    the action lock again", Game, High). It scales off Dexterity on a curve of its own -- like the action lock's
    (Dex 1 → 30 / 300 → 15 frames) but separate so it can be tuned separately -- and doesn't read
    `ActionLockFrames`. The diagonal ×√2 and the Legs/Feet penalties in `BodyPartEffectsSystem` move
    onto it.
  - **NPCs** follow the same rules (their utility AI picks a move and an action independently).
  Still open: how the input buffer holds one move and one action at the same time. Melee and
  Target-mode resolution must hold up against a target that is mid-step more often than today.
- **Walking**: a step is already drawn as a slide (`MapEntityMotion`), drawn at the depth it has reached. What is left is
  a walk-cycle frame sequence where a sprite has one. Purely visual -- grid position/occupancy still change
  instantly.
- **Actions**: a short per-action animation (windup during a Delayed action's charge, a strike on
  activation). Could drive off `IMapViewQuery.GetChargeFraction`, which the charge fill already
  reads.

Needs a frame-sequence concept `SpriteComponent`/`SpriteManifest` don't have yet (one cell per
entity today, chosen once at build). Scope to Local tier -- nothing off-screen should pay for
animation state. Pairs with the AI-generated sprite item (Medium, below), which would be the natural
point to author walk/action frames. The frame sequence and the position lerp are "Animation
primitives -- flipbooks, tweens and curves" (Medium, below).

**Unreal Engine reference:** Paper2D's `UPaperFlipbook` is a list of sprite keyframes, each held for a
number of frames, played at a frames-per-second rate by a `UPaperFlipbookComponent` that can loop, play
once or be scrubbed to a position -- the "drive the windup off the charge fraction" idea is scrubbing
(`SetPlaybackPositionInFrames`). A character switches flipbooks by state (idle, walk, attack); Paper2D
leaves that switch to game code, and PaperZD (a popular plugin) adds an animation state machine for
2D. Paper2D's own flipbook-per-direction convention (one flipbook each for up/down/left/right) is the
usual answer for facing.

**Bevy reference:** the walking lerp is where Bevy's fixed timestep matters. Simulation runs in
`FixedUpdate` at a set rate while rendering runs every display frame, and `Time<Fixed>::overstep_fraction()`
says how far the renderer is between two simulation steps; drawing a moving sprite at
`lerp(previous, current, overstep)` makes movement smooth on a 144 Hz display while the simulation
stays at 60. Here the simulation and rendering share FNA's fixed step, so this only matters if the
two are ever separated -- but keeping "previous position" and "current position" as the inputs to the
walking lerp keeps that door open. Sprite-sheet animation in Bevy is a `TextureAtlas` index advanced by
game code (an example, not a built-in); `bevy_animation`'s curves and animation graphs target 3D.

#### Autotiling with terrain sets

**In isometric (2026-12-22):** the game's floors now meet on hard diamond edges. The choice deferred from
`PLAN-isometric-stone-crypt.md` (Decision 12) is a **dual grid**: floors drawn half a tile offset, each drawn tile's four
corners read from the four world tiles around that point, as a new linking (`SpriteLinking.Corners`, 16 slots). It draws
inner corners with 16 pieces instead of 47, but changes what a floor picture means, how the terrain image reads tiles, and
the Workshop's previews. Compare it with the sets below before building either.

Walls already join: a top by a 4-bit neighbour mask (16 pieces, N/E/S/W), a face by a 2-bit one (left
end, right end, middle, standalone), computed when the map's cached image is rebuilt rather than
stored (`StructureLinks`; IMPLEMENTATION-NOTES.md "Tall sprites, wall faces and tops, and the sprite
manifest"). Floors are still one sprite per `TerrainCell` regardless of what's next to it: a lava pool is a grid of identical squares, and where floor meets water there's no edge. Real
map generation ("Real map generation -- neighborhood templates", Game) will make this much more
visible, since generated shapes are irregular.
- **Terrain sets:** a terrain type (water, lava, moss, dirt) declares a set of variants keyed by which
  neighbours share its terrain. Sides only (16 variants, as wall tops do), or corners and sides (the
  47-variant "blob" set, needed for concave corners to look right).
- **Transitions between terrains:** several terrains in one set (floor, dirt, water), with variants
  for where two of them meet, so a water edge is drawn from the water side onto the floor.
- **Chosen when the cell changes, not every frame:** the variant is computed when a neighborhood
  loads (on the worker, in the plan) and recomputed for a cell and its 8 neighbours when a cell
  changes (destructible terrain), then stored in `TerrainCell.Variant` the way random variants are
  today -- or computed at cache rebuild as walls are, which needs no fix-up on a change and costs a
  few reads per cell per rebuild. Drawing stays a lookup, and `MapTileLayerCache` invalidates as it does now.
- **Across neighborhood edges:** a cell on the border needs its neighbour's terrain. Either plan the
  border row with the adjacent record's decided edge (the rolling plan already decides shared
  edges), or re-tile border cells when the neighbour loads.
- **Per-cell data on the flyweight:** movement cost, blocks sight, blocks light, flammable -- as
  fields on the terrain definition rather than code checks by type, read by pathfinding and
  perception. `TerrainDefinition` already carries `BlocksMovement`, `Contact` and `Aura`;
  this is making it the rule for every per-terrain property.
- **Tile animation:** a terrain can declare frames with durations (lava, water, torches on walls),
  advanced by presentation time with a per-cell random start so a pool doesn't pulse in unison.
  Needs `MapTileLayerCache` to redraw animated cells, or to draw them in a separate pass.
- `DevTools/SpriteManifestBuilder` already edits 16-slot linked sets and link groups; terrain sets
  need corner slots and multi-terrain transitions on top of that.

**Godot reference:** a Godot `TileSet` has *terrain sets*, each in one of three modes -- match corners
and sides, match corners, or match sides -- containing one or more terrains. Each tile is painted with
*peering bits* saying which terrain it expects at each side and corner, and `set_cells_terrain_connect`
/ `set_cells_terrain_path` pick, for every changed cell and its neighbours, the tile whose bits match.
Several terrains in one set give transitions. TileSets also have *custom data layers* (typed per-tile
fields read with `TileData.get_custom_data`), *physics, navigation and occlusion layers* per tile, and
*animated tiles* (frame columns, per-frame durations, and a random-start mode so neighbours don't
animate in sync). RimWorld's linked atlas, cited in the plan, is the sides-only case of the same idea.

#### Input actions and mapping contexts

Keys are hardcoded where they're handled: around 50 `Keys.*` checks across `UiInputController`,
`PlayerMovementController`, `ActionTargetingController`, `MapWindow` (hotkeys), `HotkeySlotLayout` and
`TextBox`. What a key means in which situation (typing in a text box, a context menu open, targeting,
normal play) is decided by the order of those checks. Several items need one input layer: "Keybindings
page on the options menu", "Targeted key-press routing instead of a full-keyboard scan", "Diagonal
movement input timing", and the input buffer (`PlayerCommands`), which is built by hand for movement
and activations.
- **Input actions:** named, typed actions (`Move` as a 2D vector, `Hotkey3`, `Dodge`, `ToggleInventory`,
  `Cancel`, `ToggleAdminMode`) that code binds to. Code never names a key.
- **Mapping contexts:** sets of key → action bindings with a priority, pushed and popped as the
  situation changes (Gameplay, Targeting, Menu, TextEntry, Admin). A higher-priority context that
  maps a key consumes it, so a focused text box swallows `I` without every window checking focus. The
  focused element or controller pushes its context instead of scanning the keyboard.
- **Triggers:** when an action fires -- pressed, released, held for N frames, tapped (released within
  N frames), double-tapped, a chord (Shift+click) -- declared on the binding, not reimplemented per
  handler. Today's re-press-activates rule becomes a trigger.
- **Buffering:** `PlayerCommands`'s newest-wins 0.25 s window becomes a property of an action,
  applying to any action that opts in, not just movement and activations.
- **Rebinding:** bindings are data (defaults in `Content/`, user overrides persisted through "Data
  storage" and "Layered config files", Global). The keybindings page edits the user's layer, and
  conflicts are reported per context (the same key in Gameplay and Targeting is fine; twice in
  Gameplay isn't).
- **Mouse and later gamepad** go through the same actions, so a gamepad needs bindings, not new code.

**Unreal Engine reference:** Enhanced Input. `UInputAction` assets have a value type (bool, 1D, 2D,
3D axis). `UInputMappingContext` assets map keys to actions, and are added to or removed from the local
player (`UEnhancedInputLocalPlayerSubsystem::AddMappingContext`) with a priority; a higher-priority
mapping of the same key consumes it by default. Each mapping has *modifiers*, which transform the raw
value (`Negate`, `Swizzle` -- how WASD becomes one 2D `Move` vector -- dead zones, scaling), and
*triggers*, which decide when it fires (`Pressed`, `Released`, `Hold`, `HoldAndRelease`, `Tap`, `Pulse`,
`ChordedAction`, `Combo` with per-step time windows). Handlers bind to trigger events (`Started`,
`Ongoing`, `Triggered`, `Completed`, `Canceled`). Rebinding is `UEnhancedInputUserSettings` with
player-mappable key profiles (UE 5.1+), saved per user, each mapping named so a rebind survives changes
to the default contexts. Unreal has no built-in input buffer; Souls-like Unreal games add one on top of
the `Triggered` events, which is where `PlayerCommands` would sit.

**Bevy reference:** core Bevy input is key-level only (`ButtonInput<KeyCode>` with `pressed` /
`just_pressed` / `just_released`), like FNA's today. The action layer is the third-party
`leafwing-input-manager`: an `Actionlike` enum of actions, an `InputMap` binding keys, chords and
virtual D-pads (four keys → one 2D value) to them, and an `ActionState` component queried for
`just_pressed(Action::Dodge)` and hold durations. Several `InputMap`s can be active on different
entities, and clashes between a chord and its parts (Shift+S vs S) are resolved by a clash strategy.
It's closer in size to what's needed here than Enhanced Input, and a smaller model to copy.

**Godot reference:** Godot's contribution is event routing rather than binding. Every input event goes
through a fixed chain -- `_input` → GUI (`Control._gui_input`, topmost control first) →
`_shortcut_input` → `_unhandled_key_input` → `_unhandled_input` -- and any handler calling
`set_input_as_handled()` stops it. Windows get first refusal, and gameplay reads only what no
window consumed. That's a simpler way to get what mapping-context priority gives, and it matches how
`UiInputController` already hands events to UI before gameplay; the missing piece is making "consumed"
explicit instead of implied by check order. Actions are named in `InputMap` and queried with
`Input.is_action_just_pressed`, and `Input.get_vector(left, right, up, down, deadzone)` combines four
actions into the 2D `Move` value. `Input.parse_input_event(InputEventAction)` injects a synthetic action
as if a key were pressed, a ready shape for "Replay by recording input" and "In-world scenario tests"
(Global).

### Medium Priority

#### Inventory, loot and shop grids: select several cells

Follows `PLAN-multi-select.md` (Decision 11): the grids opt in to `ListSelection<TItem>` so the player can act on
several cells at once. A game rule first, then the list feature:
- **Decide the rules in Game, not Presentation**: what dropping, selling, buying, looting or moving several stacks
  means, each through its one path -- the drop rule (`ItemDrops`, one pile or one container for all of them, refused
  as a whole or per stack?), a `ShopDeal` holding several stacks (one deal, valued and announced once), the inventory
  transfer for loot. A menu option and a drag of the selection go through the same call, as every gesture does.
- **Gestures**: the list gestures, in the grid's reading order (row by row) -- Ctrl+click toggles a cell, Shift+click
  the range, Ctrl+A every listed cell of the tab. A drag that starts on a selected cell picks up the selection (the
  ghost showing a count); one on another cell picks up only it.
- **Clarity** (core design principles: no ambiguity): a Merged Stack cell is one cell; a cell the current filter or tab
  hides stays selected and is counted ("4 selected, 1 hidden"), as the Workshop does; selection ends when the window
  closes.
- Decide whether Item Details shows the focused cell only (likely) and whether Compare is offered with several selected
  (likely not).
- Checks: select three potions and drop them on the ground in one gesture, one pile; sell four items to a shop as one
  deal and one `ShopDealCompletedEvent`; a drag of a selection onto a refused target refuses all of it with one cursor.

#### Damage type icons before their keyword

Follows the damage types (IMPLEMENTATION-NOTES "Damage types and immunities"). Give every damage type a small sprite, with a glyph
for when the manifest has none, and draw it just before the type's keyword wherever the type is named: effect lines
in Item Details and Action Details (simple, advanced, hover, comparison), hotbar and sidebar summaries, the Health
window's resistances and immunities, and tooltips.
- **Where the icon is chosen:** one table, beside `EffectKeywords.DamageTypeColorOf`, keyed by the `Damage.*` tag. A
  sub-type falls back to its parent's icon (Slashing to Physical), and a mod's type with no entry shows none. Sprite
  names are content, never code-only.
- **How it is drawn:** inline in the `FormattedText` line, so it wraps, is cut with "..." and is measured with the
  text. Decide whether that is an inline sprite run in `FormattedText`/`TextLayout` (UIEngine: an image run sized to
  the line height, which `.Text` ignores so search, sort and copy are unchanged) or a glyph from the font. The inline
  run is the general answer and would serve status effects and immunities next.
- **Immunity icons:** an immunity's icon is its first damage type's, else its status's.
- Physical's icon matters most, because its keyword has no colour.

Checks: every damage line shows its type's icon before the keyword, in both modes; a cut line keeps the icon; search
and copy of a line give the same text as before.

#### Target schematic: what's left

The target schematic (PLAN-target-schematic.md, complete 2026-11-27) replaced the shape grid. These pieces of the
earlier idea weren't part of it:
- **A hover popup, possibly:** a small schematic in Item Details that opens a larger one on hover.
- **An animation, possibly:** the activation travelling along its path, then landing. The player starts it, and it can
  be replayed.
- **The map:** decide whether the map's targeting highlight and telegraph share the schematic's look ("Targeting
  indicator improvements").
- **A larger caster:** the caster's station is one size whatever its footprint.

#### Shop cells greyed by the shop deal rule

An inventory cell in shop mode is greyed out, and refuses Give/Take/drag, by `InventoryItemStackCell.ShopTradeEligible`,
which `InventoryGridContent.UpdateShopEligibilityState` computes every frame from tags and the payer's Gold alone. The
rule that actually decides a direct buy or sale is `ShopDeals` (sell cap and room too), which "Buy All"/"Sell All"
already read (`ShopCommands.GetPurchaseRefusal`/`GetSaleRefusal`) -- so a cell can look buyable while the shop is at its
cap. Make the greyed look the deal rule's answer without evaluating a deal per cell per frame (it allocates): cache per
cell on the inputs that change it (stack, both sides' Gold, the shop's stock of the item), or have `ShopDeals` take a
span of stack ids. Keep the trade columns' own meaning: an item that can't be bought outright can still be staged
(`CanStageInTrade`, tags only).

#### An item pile holding one item looks like that item

An item pile (`ItemPile`, drawn as a `FloorObject`) whose contents are a single item -- one stack, or several stacks of
the same item, and no currency -- takes that item's name and its sprite or glyph, so to the player the item is simply
lying on the ground: a dropped Toxic Idol (lit in Ground mode) reads as the idol, not
"Item Pile".
- **Where it's decided:** names and looks are read through the spawn record (`MapViewQuery`, `EntityNaming`), with
  per-instance overrides (`DisplayTextComponent`/`GlyphComponent`/`SpriteComponent`) only for something like a destroyed
  container. Prefer a view rule ("a pile with one item shows that item", read from its contents) over writing override
  components on every inventory change -- so it can't fall out of step when a stack is taken or added.
- **Everywhere a name shows:** the map, the right-click menu header, Inspection, the loot window's title and icon
  (`EntityIconElement`), drop cursor text and the map's container wash.
- **Back to a pile:** a second item, any currency, or a quantity the sprite should show (a stack count badge?) -- decide
  whether a stack of 5 potions shows as a potion with a count.
- A lit toggle item lying there could draw its lit marker (`ToggleActiveMarker`) too.

#### Drag a throwable item onto the map: drop when adjacent, throw when farther

Dragging an item from the inventory onto the map always drops it today (`MapDropHandler` through `ItemDrops`, the one
drop rule). A throwable item gets two bands of drop targets instead:
- **Adjacent** (the tiles `ItemDrops.Targeting` reaches now): drop, exactly as today.
- **Farther, up to the item's maximum throw range**: throw it there -- the same activation its Throw action makes, aimed
  at that tile, so a drag and the hotbar land the same way (one rule, several ways in).
- Beyond the throw range the drag is refused with the refusal cursor and a cursor message, never clamped.
- The drag shows which band the cursor is in (drop vs throw wording in the cursor text, the throw's target preview
  through `TargetingView` while in the throw band).
- Decide what makes an item throwable (no tag says so yet: an item whose activation is a `Lobbed` or `Projectile` path,
  or a declared `Item.Throwable` tag) and where its throw range comes from ("Lobbed paths: the arc and throwing range",
  Game).

#### Target path indicators, the line-of-sight stop, and piercing

The targeting preview and windup telegraph wash the tiles a path crosses and the shape it lands (`MapGameOverlay`,
`TargetingView`), but don't say how it travels, where sight stops it, or who it will hit. Research how other games show
this (tactics games' throw arcs and shot lines, XCOM's hit markers, Divinity's arcs and blocked-path markers, Into the
Breach's projectile and artillery previews), then design:
- **Path shape per kind**: an arc for a `Lobbed` throw, a straight line ending in an arrowhead for a `Projectile`, a down
  arrow for a drop onto a tile.
- **Line of sight**: a slashed-out eye where `LineOfSight` stops the path, the rest of the would-be path dimmed or not
  drawn.
- **Piercing**: a projectile that passes through `ProjectileHitCount` entities shows where it stops.
- **"Will be hit" markers** over each entity the resolved targets reach (path hits and the landing shape), read from
  `ResolvedTargets` so what is marked is what lands.
- All of it comes from the one `TargetResolution.Resolve`; nothing re-traces a path in Presentation.

#### Separate the drawing of backgrounds, borders, content and titles across UI elements

`Element.Draw` already draws configured steps: border (`_border`), glow, header (`DrawHeader`), content
background (`ContentBackgroundColor`, which a control overrides rather than painting its own, as `TextBox`
does for disabled), content, children, overlay glow, scrollbars. Window's and Folder's titles go through
`DrawHeader`. What remains is moving the elements that still draw their own chrome onto those steps,
leaving overrides only for what is truly the element's own content:
- **The order.** Settle one: today the border and glow come before the header and background, and the
  overlay glow before the scrollbars, where the intent is background, border, header, content,
  scrollbars, overlays.
- **More than one glow.** `Element` holds one glow and one overlay glow; the cells below stack an
  exterior and an interior fade, and several at once (armed, selected, compare, accepting a drag). The
  base needs a list of glow layers (colour, mode, strength) before they can move.
- **UIEngine overrides:** `TextBox.Draw` paints its focus border after `base.Draw` (a focus border
  state on `Element`); `Window.DrawHeader` and `Folder.DrawHeader` each fill their own header
  background (a header colour on `ElementHeaderState`); `Button.DrawContent` draws its hover overlay and
  focus marker; `ListView.DrawContent` draws its column header bar and row backgrounds; `Tooltip` draws
  per-row glows in its content.
- **Presentation cells:** `InventoryItemStackCell.DrawBaseAndIcon` (shared by `ShopItemStackCell` and
  `TradeItemStackCell`) draws the grid-square base, the hover/selected overlay, the compare glows and
  `ToggleActiveMarker`, and `DrawGroupBorder` its group perimeter; `HotbarContent.DrawSlot` (drawn by
  `HotbarSlotElement`) draws the slot fill, the inner vignette, the border and the armed, selected and
  accepting-drag glows; `EmptyTradeSlotCell` draws its own glow.
- **Workshop:** `SpriteSheetView` and `SpritePlacementPreview` fill a hard-coded background instead of
  their content colour.
- Content, not chrome, and staying as it is: `Toggle`'s checkbox, `ColorField`'s swatch, `SplitPane`'s
  splitter, `DropdownField`'s arrow.

#### Element behaviors as composed features

`Element` (`Cadence/UIEngine/UI/Element.cs`, ~2200 lines) holds every behavior any element might want, and
grows with each one: the glow pulse just added two `GlowAnimation`s, two `GlowPulseClock`s, restart methods
and strength queries to every element, glowing or not. Move each behavior into a self-contained feature
that an element gets by composition, so `Element` keeps only what every element needs (hierarchy,
geometry, measure/arrange, the draw and input pipeline) and doesn't become a "do everything" class.
- **Candidates:** every `/*========Name========*/` section in `Element.cs` -- Hierarchy, Focus, Header,
  Footer, Border, Content, Viewport, User Controls, Scroll, Scrollbars -- plus the unheaded glow and
  overlay glow (with their animation and pulse clocks), transparency and the display mode. Each needs
  judging on its own: Hierarchy and Content are probably the core and stay; Glow, Border, Header, Footer,
  Scrollbars and Focus look like the first features.
- **A feature owns** its state, its options (today's `ElementChromeOptions`/`ElementLayoutOptions`
  pieces), its pooling reset (each one resets itself, replacing `Build`'s hand-kept list of fields to
  clear -- the stale-glow and stale-focus bugs that list exists for), and the hooks it uses: a draw step
  at a named place in `Element.Draw`'s order (ties to "Separate the drawing of backgrounds, borders,
  content and titles" above, which settles that order), update, input (hit-testing a scrollbar or a
  drag handle), and measure (a header or footer adds size).
- **Glow first:** it is the newest and the best-contained, and "More than one glow" above wants it anyway
  -- one glow feature holding a list of layers (colour, mode, animation, pulse clock) serves the border
  glow, the overlay glow and the cells' stacked glows.
- **Cost:** no allocation per frame, and an element without a feature pays nothing for it (no virtual
  call, no empty list walk per frame for features it doesn't have). Features are pooled with their
  element. Benchmark the UI draw before and after.
- **Access:** callers ask for a feature by type (`element.Glow.Set(...)`, or `GetFeature<GlowFeature>()`
  for optional ones); decide which are always present and which are attached by options.

**Unreal reference:** `UActorComponent` -- an actor is a container of components, each with its own
tick and lifetime. UMG widgets don't compose this way; their chrome is a fixed set of slots and styles.
**Godot reference:** behavior is child nodes; a `Control`'s theme overrides and `StyleBox`es are
separate resources the control draws through, not code in `Control` itself.

#### Clean up item and action tooltips

Items and actions are described in several places, each assembled its own way:
- The hotbar's hover summary (`HotbarContent.TryGetSlotSummary`): name, "Active" for a toggle that is on,
  `Summary`, the cost lines (`CostText`) and the blocker.
- The inventory's hover tooltip (`ItemHoverSummary`): "Active", `Summary`, "Target: <shape>", a wand's
  charges, the cost lines.
- Item Details (`ItemDetailsWindow`): simple and advanced modes, values as used, and aura sections (IMPLEMENTATION-NOTES
  "Item Details: simple and advanced modes, values as used"). Actions have no in-game equivalent; the Workshop's Action
  Details shares its sections.
Bring the two hover summaries in line with Item Details: the same order and wording for the same facts (their effect
text already comes from `EffectFormatting` and `CostText`; the inventory's still shows "Target: <shape>" and charges,
which Item Details now puts in the targeting preview and Resources), and a decision on what belongs in a hover summary
versus Item Details. Costs now appear on the hotbar badge and in text: decide whether the hover summary repeats them.

#### Telegraph whether an incoming attack is aimed at the ground or at you

An enemy's windup is drawn on the tiles it will hit, red or yellow by whether it can be dodged
(`CombatTargetPalette`, the `Trait.Dodgeable` tag). It doesn't say how it was aimed, which decides
what avoids it:
- **Ground** (`TargetingMode.Ground`): it lands on the tiles aimed at, so stepping off them avoids it.
- **Target**: it follows you to the end of the windup (`TargetResolution`), so stepping away does
  nothing; only a Dodge, where allowed, does.
Show the difference, for example a solid fill for a Target-mode windup and a hatched or outlined one
for Ground, or a marker on the entity a Target-mode windup is following. Both kinds are in play
already: Fairies roll the mode for each Magic Missile (TEMPORARY content).
- **Gated behind a Skill** eventually ("Skills", Game): without it the player sees only the tiles, as
  today; with it, the mode too. Build the display first, behind a plain check that reads the
  player, so the Skill only replaces that check.
- The windup's selection already carries the mode (`PendingWindupComponent.Selection`), so this is a
  view method (`TargetingView`) and a draw change in `MapGameOverlay` (the telegraphs), nothing new in the simulation.

#### Camera dead zone

While following the player, the map view eases after every step once its pause is over (`TileMapCameraFollow`), so a
player moving back and forth within a few tiles still sees the whole map shift each time. Investigate a dead zone: a rectangle around the
view's centre the player can move inside without the camera moving, the camera scrolling only enough to
keep them inside it once they step past its edge.
- **Size.** In tiles or as a fraction of the visible columns/rows, and whether it changes with
  the tile scale (a 3-tile zone at 36 px is a different feel from one zoomed out). Possibly a
  player setting.
- **Cost.** Every scroll change changes the cached terrain and glow images' key (`MapImageKey`), so each
  recentre re-renders both; fewer recentres should mean fewer re-renders --
  measure it.
- **Interactions.** Map-edge clamping, leaving Admin Mode homing the camera after a right-drag pan (snap to
  centre, or only far enough to bring the player inside the zone), zoom changes, teleports and window shifts
  (snap to centre), and check for anything that assumes the player is at the view's centre.
- The follow already pauses and then eases (`TileMapCameraFollow`; IMPLEMENTATION-NOTES "Steps slide and the camera
  follows"): a dead zone would be part of it, not beside it.

#### Colour item labels by rarity

The labels over item piles while Left Alt is held (`MapItemLabels`) are all one colour. Once items beyond loot boxes have
a rarity, colour each label by its best item's (`RarityChrome.ColorOf`).

#### Player status window

A window for the player's own status that sits alongside the Health window (its own HUD button and
hotkey, the same shape as Health/Inventory/Ability Scores), for things about the player that aren't
health, inventory or ability scores. First consumer: "Boss and crawler kill icons" (Low Priority, this
section).

#### Death recap screen

When the player dies, a screen that shows how well the run went, before or as part of "Game over screen
on player 0 HP" (High Priority, this section).

- **How deep they got, drawn.** A simple geometric picture of the run's floors (e.g. 8 stacked floors)
  with a red line zigzagging downward floor by floor, ending in a splat or X on the floor where they
  died. Reads the floor count from "Floors: an 18-floor run" (Game, Low) once it exists.
- **The stats**: name, race, class, level reached, most valuable item (by shop value), most used action
  or spell (not counting Dodge), toughest enemy defeated, number of bosses killed and number of players
  (crawlers) killed.
- **Game owns the tallies.** Uses, kills and the toughest kill are counted by the game as the run goes
  (`ActivationUsedEvent` for uses, `DeadComponent.KilledBy` for kills -- the same reads as "Boss and
  crawler kill icons", Low), and the screen reads them through a view; Presentation never counts.
  "Toughest" needs a rule (level, maximum health, a boss flag) decided when it's built.
- **Screenshot button** that saves the screen as an image, so the player can share it as proof of
  progress.
- **Saved to a file**: each run's recap is written to the player's folders when the run ends, so a
  main menu screen ("Main Menu and Mod menu", Engine, Medium; "Game flow", Game, Medium) can list past
  runs and show each one's recap again.

#### Shift+click to move a whole stack when looting and shopping

Shift+click a stack to move all of it in one click, with no drag:
- **Looting**: take the whole stack from a corpse or container into the player's inventory.
- **Shopping, buying**: buy the whole stack from the shop's inventory.
- **Shopping, selling**: sell the whole stack from the player's inventory to the shop.

Applies to currency and items alike. Dragging a stack already moves all of it, so this is a click
shortcut for the same transfers: route it through the same calls the drag-drop resolvers make
(`ShopActions.TryBuyFromShop`/`TrySellToShop`, `ShopActions.TryGiveCurrencyToShop` for currency
given to a shop, the loot transfer for corpses and containers), so rules like shop eligibility,
pricing, inventory capacity and the Angel Investor trigger can't diverge from dragging.

- **Trade window**: shift+click adds the whole stack to the trade offer, the same as dragging it in.
- **Not enough money**: transfer as many units as the buyer can afford, and leave the rest.
- **Not enough inventory room**: transfer as many units as fit, until the inventory is full.

Partial transfers need a way to move part of a stack: `TryBuyFromShop`/`TrySellToShop` move one
exact stack today, all or nothing. The affordable quantity comes from `ShopStockPricing`'s bulk
bracket pricing, where each unit's price depends on the shop's stock, so find it by pricing
quantities against it rather than dividing by a unit price. Room is counted in stacks
(`InventoryCapacity.HasRoomForNewStack`), so as much as fits means topping up existing stacks of
the item to their max stack size, then filling free slots.

#### Draw neighborhood borders and the Local radius in Admin Mode

The map gives no sign of where one 1024x1024 neighborhood ends and the next begins, or where the
player's Local bubble ends, so the tier a creature is running at -- and whether a crossing did what it
should -- can only be inferred from behaviour. Under Admin Mode (F12, `GlobalState.IsAdminModeOn`),
draw both over the map, **in two different colours**:

- **Neighborhood borders:** a line on each 1024-tile boundary the viewport crosses, ideally with the
  neighborhood's coordinate (`Neighborhoods.CellOf`) labelled somewhere unobtrusive.
- **The Local radius:** the square of Chebyshev radius `ProcessingTierResolver.LocalRadiusTiles` (80)
  around the player, on the player's own layer. Local overrides the neighborhood tier, so where the
  bubble reaches into another neighborhood *this* line, not the neighborhood border, is the actual
  simulated/frozen seam -- the place a simulated creature stops attacking a frozen one. Found testing
  phase 6b: goblins and fairies fighting 75 tiles away in the neighborhood across the border looked
  wrong until the distance was worked out by hand. Consider a fainter second square at the exit radius
  (`LocalExitRadiusTiles`, 96), since a creature already Local only leaves past that.

Worth extending to the tier itself once the lines exist -- tinting or outlining the player's own
neighborhood against the frozen ring would make a crossing, and phase 6's smeared thaw, directly
visible while testing rather than something to infer.

Draw both through the debug drawing service in "Debug drawing and an AI debugger" (Medium, below)
rather than as `MapGameOverlay` special cases, so later overlays (paths, flow fields, perception ranges) use
the same mechanism.

#### AI-generated sprites with a hovered state

Inspired by Dungeon Settlers. Generate a consistent sprite set with AI tools, replacing today's
mixed assets and glyph fallbacks (Fairy/Ghost/Lava have no sprite -- see `SpriteManifest`). Every
sprite also needs a "hovered" look: a white border around its silhouette. Better generated at draw
time from the sprite's alpha (draw it offset in white on each side, then the sprite on top) than
authored as a second cell per sprite. That keeps the manifest at one cell per sprite and works for
anything added later. Same family of problem as mask-based recoloring (Low, below) -- one base
sprite, many runtime variants. If walk/action frames get authored at the same time (see Walking and
action animations, High), plan the sheet layout for them up front.

#### Party inventory UI -- compare Dungeon Settlers and Elden Ring

Research item. Look at Dungeon Settlers' party inventory UI and Elden Ring's inventory/equipment
screens, and note what's worth adopting for the Inventory window and the Equipment menu (Low,
below). Check it against the still-open Stack Controls and Partial Stacks (High, above), which
already calls for a similar industry comparison. A party's members come from Parties (Game).

#### Diagonal movement input timing

`PlayerMovementController.HandleInput` only treats a move as diagonal if both keys are down in the
exact same poll -- a few-frame gap between W and D lands as cardinal. Needs a short input-buffering
window before committing to a cardinal move. Part of "Input actions and mapping contexts" (High,
above): movement becomes one 2D-vector action built from the four keys, and a trigger holds a lone
cardinal for a few frames to see if the second key arrives.

#### Minimap + Fog of War at Neighborhood/Borough scale

Collapsed minimap (bottom-right); expanding it is the game's zoom-out (the camera's Neighborhood and Borough zoom
levels were removed by PLAN-map-projection.md, so nothing else zooms out). Its scales should match
the processing-tier regions (a 1024x1024 neighborhood, and the 3072x3072 3x3 window as Borough --
today's 1000x1000/2000x2000 predate them) -- static structures + boss/landmark
sprites only, no moving entities, snapping to preset regions instead of following the player.
Fog of war is its own item below.

**Godot reference:** a Godot minimap is a `SubViewport` sharing the main world (`world_2d`) with its
own zoomed-out camera, shown through a `ViewportTexture`; everything the main view knows how to draw
appears in it for free. Here, the equivalent is rendering into a `RenderTarget2D`, which
`MapTileLayerCache` already does for terrain. Since the minimap shows static content only, it can be
a low-resolution render target per neighborhood, drawn once when the neighborhood loads (one pixel per
tile, colour from the terrain definition) and patched when a cell changes, then composed and cropped
per frame. That is far cheaper than re-rendering a 1024² area, and the same textures serve the
expanded map at Neighborhood/Borough scale.

#### Fog of War

The player sees only what is in view and lit, remembers explored tiles in grey, and nothing unseen can be read
(PLAN-field-of-view-and-darkness.md; IMPLEMENTATION-NOTES "Field of view and darkness"). What is left:
- **Explored is kept for the session only** (`PlayerSight`, per neighborhood). Saving it waits for world saves.
- **Remembered tiles show current terrain**, not a last-seen snapshot. A snapshot (a wall destroyed out of sight still
  looks standing) is the RTS behaviour; revisit if hiding changes matters for play.
- **The minimap and zoom-out** ("Minimap + Fog of War at Neighborhood/Borough scale" above) read explored only.
- **The activity log** still names an attacker the player can't see.

#### Wall-mounted items

Something placed on a wall itself: a torch or banner hung on a wall face, taken down, hung back, facing a side. Today a
wall torch is a fixture standing on the floor tile in front of the wall (`WallTorch`, PLAN-field-of-view-and-darkness.md
Decision 8), so its light spreads from the room it faces and never the one behind; a mounted item needs the same: its
light and effects start from the side it faces. Needs a place for entities on a structure (a wall holds no occupants),
the face it hangs on, and drawing on that face, which differs in isometric (part 4 of the isometric overhaul).

#### Comprehensive control-selection feature

`UiInputController.SetFocus`'s `NextFocusableDescendant` redirect (focusing a window with a `TextBox`
child jumps into the TextBox) was piggybacked on by both the quest composer and the Inventory search
box, causing two confirmed bugs (a resize/move drag on the Inventory window spuriously refocused its
search box) -- fixed narrowly (`HandleMousePress` only resolves focus for a plain click, never
Move/Resize), which also quietly removed the quest composer's "drag title bar to focus" convenience.
Needs a real, explicit design: click-to-focus scoped strictly to a direct hit; or a window-declared
"default control" focused on `Initialize`; or keep the redirect but gate it explicitly and give
Move/Resize an opt-in.

#### Inventory grid item badge clarity

`InventoryItemStackCell` has accumulated several badges (quantity-or-charges number, Merged-Stack "+",
expanded-group border) with no deliberate pass on how they read together. Confirmed real ambiguity: the
bottom-right number silently means "how many I have" vs. "uses left" with zero visual distinction
(`HotbarContent` has the identical ambiguity, same fix should cover both). No redesign specified --
needs a deliberate look once there's room to design against.

#### Animation primitives -- flipbooks, tweens and curves

Nothing on screen animates except the charge fill, the glows and floating text, each timed by its own
code. Planned items that need shared primitives: "Walking and action animations" (High), "Window
open/close/minimize animation" (Low), taller sprites, and HUD transitions. Glow pulses already exist as a
small piece of "Curves" (`GlowAnimation`, timed by a `GlowPulseClock`); fold them in rather than duplicate them.
- **Flipbooks:** a sprite manifest entry can be a sequence of cells with per-cell durations and a loop
  mode (loop, once, ping-pong), played by time or scrubbed to a fraction (a Delayed action's windup
  driven by `IMapViewQuery.GetChargeFraction`). Per-entity playback state only in Local and the
  viewport.
- **Tweens:** animate a value (position, size, alpha, color) from A to B over a duration with an easing
  function, with completion callbacks. Used for tile-to-tile movement, window open/close and toasts.
  Driven by presentation time, not simulation frames, so a paused game can still animate its UI.
- **Curves:** a small keyed-curve type (shared with "Data tables for content", Game) for anything tuned
  by hand: a hit flash, a bounce, glow pulses.

**Unreal Engine reference:** `UPaperFlipbook` for sprite sequences (see "Walking and action
animations"). `UTimelineComponent` plays float/vector/color/event tracks over time, each track a
`UCurveFloat`-style asset, with play, reverse, set-position and finished events. UMG widgets have
their own keyframed widget animations (`UWidgetAnimation`) for UI transitions. Easing is a set of
helper functions (`FMath::InterpEaseInOut`, `InterpTo` for framerate-independent smoothing, and the
`EEasingFunc` set used by `Ease`). Those correspond to the three primitives above; Unreal keeps them
separate by domain (sprites, gameplay objects, UI), but one tween and curve type serves all of them here.

**Godot reference:** `AnimationPlayer` keyframes *any* property of any node, plus *method-call tracks*
that call a function at a given frame. A strike animation calls "spawn hit particles" on frame 3,
so timing lives with the animation rather than being duplicated in code. Worth copying as flipbook
events: a frame can name a presentation event, raised when playback crosses it. `Tween`
(`create_tween().tween_property(node, "position", target, 0.2).set_trans(TRANS_QUAD).set_ease(EASE_OUT)`,
with `chain`, `parallel` and `tween_callback`) is the code-driven version and the model for the tween
API above. `AnimationTree` state machines switch animations by state (idle, walk, windup, strike),
which the walking/action item will need once a sprite has more than one sequence.

#### Audio

No audio exists. FNA includes FAudio (`SoundEffect`, `SoundEffectInstance` with volume, pitch and pan),
so the playback layer is there; what's missing is everything around it:
- **Sound definitions as data:** a named sound is one or more files, picked randomly with pitch and
  volume variation so repeated hits don't sound identical, referenced from cue handlers (see "Gameplay
  Cues", Game) and UI events.
- **Positional sound:** volume and pan from the source tile's distance and direction relative to the
  camera centre, with a max audible distance. Nothing outside Local plays.
- **Concurrency limits:** at most N instances of a sound (or of a group like "hits") at once, dropping
  the quietest or oldest -- otherwise a 20-goblin fight is 20 overlapping hit sounds.
- **Volume categories:** master, music, effects, UI, ambient -- each a slider on the Options menu,
  persisted with the other settings. Ducking (lowering music during a boss roar) is a later nicety.
- **Music:** looping tracks with crossfades, chosen by context (exploring, combat, shop, boss).
- Headless benchmark runs never load or play audio.

**Unreal Engine reference:** `USoundCue` and MetaSounds combine and randomize sounds (random node,
modulator for pitch/volume variation). `USoundAttenuation` defines distance falloff shape and spatial
panning. `USoundConcurrency` sets max instances per sound or group and a resolution rule (stop oldest,
stop quietest, stop farthest, prevent new). `USoundClass` and `USoundMix` give volume categories and
ducking (a mix pushed while a boss roars), and are what an options menu's sliders adjust. Audio is
triggered from Gameplay Cue notifies in GAS projects, the same route suggested above.

**Godot reference:** the same concepts at a size worth copying directly. A *bus layout* (Master,
Music, SFX, UI, Ambient) where each bus has a volume, mute, an effect chain (`AudioEffectLowPassFilter`,
`Reverb`, `Compressor`) and a send to another bus -- the volume categories above, plus "muffle
everything but UI while paused or in a menu" as one low-pass effect toggled on a bus.
`AudioStreamRandomizer` holds variants with random pitch and volume offsets (the "sound definition"
bullet), and `AudioStreamPlayer2D` has `max_distance`, an attenuation curve and `max_polyphony`
(per-sound concurrency). FNA's FAudio has submix voices with effect chains, so buses map onto it
directly.

#### Particles

No particle effects exist. Planned consumers: "Blood pool under dead entities" (a splash on the killing
blow), spell and aura effects, burning and lava, Torch, level-up, loot box opening, and cue handlers
("Gameplay Cues", Game).
- A pooled CPU particle system in Presentation: an emitter definition (spawn rate or burst, lifetime,
  velocity, gravity, color and size over lifetime, sprite or flipbook), instances attached to an entity
  or a tile.
- A global particle budget with viewport and Local culling, like floating text: an emitter off screen
  doesn't simulate, and new emitters beyond the budget are dropped.
- Drawn in the map's draw order (under or over occupants per emitter).
- Emitter definitions are data, so mods add effects without code.

**Unreal Engine reference:** Niagara. Systems are made of emitters, each a stack of modules (spawn,
update, render) with CPU or GPU simulation. The parts that apply here are scalability and pooling:
`UNiagaraEffectType` sets per-type budgets (max instances, cull distance, what to do when over budget),
significance handlers decide which instances to cull, and `UNiagaraComponentPool` reuses finished
components (`ENCPoolMethod::AutoRelease`) instead of allocating new ones -- the same GC concern as
everywhere else here.

#### Debug drawing and an AI debugger

Admin Mode shows inspection data in windows, but nothing can be drawn on the map for debugging, and
there's no way to see *why* a creature did something after the fact. Coming work needs both: "Draw
neighborhood borders and the Local radius in Admin Mode", pathfinding (paths, flow fields),
perception (sight cones, last-known locations), NPC behavior (utility scores per behavior, commitment
deadlines), and spatial queries (candidate tiles and scores).
- **Debug draw service:** any code in any layer can request a line, tile outline, filled tile, text
  label or circle at world coordinates, for one frame or a duration, in a category. An overlay beside `MapGameOverlay` draws
  the queue over the map in Admin Mode, and a category can be toggled. Requests from Game go through an
  Engine-level interface, so Game doesn't reference Presentation. Compiled or gated out of release
  builds.
- **AI debugger:** with a creature selected in Admin Mode, show its current decision (each behavior's
  utility and the winner), its perception (what it sees and remembers), its path and its claimed spots,
  both on the map and in the inspection window.
- **Decision recorder:** keep the last N seconds of a selected creature's (or every Local creature's)
  decisions and debug shapes, so after something odd happens the timeline can be scrubbed back to see
  what it was thinking. Saved to `Log/` with the seed and frame, so it can be attached to a bug report.

**Unreal Engine reference:**
- *Debug drawing:* `DrawDebugLine`, `DrawDebugBox`, `DrawDebugSphere`, `DrawDebugString`, each with a
  duration and a persistent flag, stripped from shipping builds.
- *Gameplay Debugger:* toggled with the apostrophe key. It shows categories (AI, Behavior Tree, EQS,
  Perception, Navmesh, Abilities) for the actor under the crosshair, drawn in the world and as text,
  each category toggled with the number keys. Projects add categories (`FGameplayDebuggerCategory`).
- *Visual Logger:* `UE_VLOG` (text) and `UE_VLOG_LOCATION` / `UE_VLOG_SEGMENT` / `UE_VLOG_BOX` (shapes)
  record per-object entries each frame into a timeline. The Visual Logger window scrubs the timeline
  and redraws the shapes in the world at that moment, and recordings save to `.vlog` files. This is the
  decision recorder above, and the most useful tool for tuning utility AI.

**Bevy reference:** `Gizmos` is an immediate-mode debug-drawing system parameter (`gizmos.line_2d`,
`rect_2d`, `circle_2d`, text via a separate label) callable from any system, redrawn each frame, with
retained gizmos (`GizmoAsset`, 0.16) for shapes that don't change. Drawing is grouped by
`GizmoConfigGroup` types, each with its own enabled flag, line width and depth settings, toggled at
runtime through `GizmoConfigStore` -- the per-category toggle above. For inspection, the third-party
`bevy-inspector-egui` shows every entity and its reflected components live and lets them be edited,
which is roughly Admin Mode's inspection window generalized to any component; see "Remote inspection
of a running game" (Global) for the out-of-process version.

#### Visual 2D lighting

The map is drawn in its light: one texel per tile read by the sprite effect, walls casting the same shadows gameplay
does, cached images lit as they are drawn, cues never darkened (IMPLEMENTATION-NOTES "Field of view and darkness"). What
is left:
- **Ambient per floor or neighborhood:** the ambient level is one module setting (`SightModule.AmbientLight`) for the
  whole game; a lit floor, or day and night, would set it per place and time.
- **Smoother light:** light is per tile, filtered only between fully seen tiles. A light render target (each light's
  gradient drawn into a texture with shadows cut out) would be smooth, at more GPU cost, if the blocky look isn't
  wanted.
- **Normal maps** for per-pixel shading of sprites by nearby lights.

**Godot reference:** `PointLight2D` (a texture-shaped light with energy, colour, range and optional
shadows), `DirectionalLight2D`, `LightOccluder2D` with an `OccluderPolygon2D` (TileSets can carry
occluders per tile), and `CanvasModulate` for the ambient colour. Lights are additive or subtractive
blend modes over the canvas, and sprites can take normal maps (`CanvasTexture`) for per-pixel shading.
It is purely visual; gameplay can't ask a light what it lights, which is why the gameplay light level
(`LightField`) stays the source of truth.

#### Sprite shaders and tinting

The pipeline exists (epic child 7, IMPLEMENTATION-NOTES "The sprite effect"): the map draws through UIEngine's
`SpriteEffectBatch` and one effect, `SpriteUber.fx`, with each draw's `SpriteDrawStyle` in its vertex; it desaturates
corpses, lights what stands in an aura's glow and outlines map text. The modes other items want are still to come, each
added to the same effect when its feature arrives: palette swap ("Investigate mask-based recoloring for shared sprites",
Low -- a lookup texture maps greyscale mask values to colours), a flash ("Gameplay Cues", Game -- mix toward a colour by an
amount), a sprite outline ("Highlighted-tile visual redesign", Low -- sample neighbouring texels, as the text outline
does), dissolve or fade on death (threshold against a noise texture), and petrification or poison (desaturate or tint).
- **Room in the vertex:** the style's four fields are used (mode, glow, ground row, outline layer). A mode is a new
  `SpriteDrawMode` value where it excludes the others; a setting that combines with them (a flash amount, a palette row)
  needs a second vertex attribute and a new `SpriteEffectVertex.Version`.
- **Outside the map:** since 7.2 windows draw through the same batch and effect, so a mode works in any window as it does
  on the map (a style on the draw).

**Godot reference:** every `CanvasItem` can take a `ShaderMaterial` with a `canvas_item` shader
(`fragment() { COLOR = texture(TEXTURE, UV) * ...; }`), and `modulate`/`self_modulate` feed a colour
through to it. Palette swaps, flashes and outlines are the standard examples. Godot batches items
that share a material, so games that want many per-sprite variations use the same trick as above --
parameters through `modulate` or vertex colour into one shared material -- to keep batching.

#### Rounded sprite lighting: shade the glow as if a sprite were curved

Unblocked: epic child 7 (landed 2026-10-22) brought the gradient glow, read along each sprite's ground row. A sprite in
a glow is tinted by the same linear gradient as the floor under it, so it reads flat. Shade the glow on a sprite as if it
were a vertical cylinder instead: bright and slowly falling off on the side facing the light, about linear in the middle,
falling off quickly on the far side -- a rounded look, the cheap form of the normal-mapped 2D lighting in Godot
(`CanvasTexture` normal maps) and Unity's 2D lights.
- **The curve:** with `u` the pixel's position across the sprite (0 to 1), the surface faces `normal.x = 2u - 1`,
  `normal.z = sqrt(1 - normal.x^2)`, and the glow is scaled by `max(0, dot(normal, lightDirection))`. Scale the curve so
  its mean across the sprite equals the plain linear glow there, so a sprite is shaped, not brighter than its floor.
- **The light's direction from the glow itself:** read the glow at the footprint's left and right edges along its ground
  row; their difference gives the light's side and how far it leans. Equal on both sides (standing in the middle of lava)
  is an even glow. Left and right only: the glow is read along the ground row, and top-to-bottom shading in a three-quarter
  top-down view reads as front lighting, not roundness.
- **It shapes only the glow.** The glow is a tint over the sprite, not darkness, so only sprites in light look rounded and
  the far side never goes darker than the sprite's own colour. A darker far side needs an ambient light level -- "Visual 2D
  lighting" (Presentation, Medium) -- and would use the same curve.
- **Pixel art:** compute the shade per sprite texel, not per screen pixel (one shade per art pixel), and try quantizing it
  into 2-4 bands (cel shading); compare both against the smooth curve in game at every zoom.
- **Steps, each tried in game before the next:**
  1. A cylinder the width of the drawn sprite: the sprite's horizontal extent rides in the vertex -- `SpriteEffectVertex`
     has no spare style field left (mode, glow, ground row, outline layer), so it gains a second attribute and a new
     `Version`.
  2. If thin sprites in wide cells look wrong (most of the curve lands on empty pixels): each row's leftmost and rightmost
     opaque texel, precomputed per sprite at load or by the Sprites tab, as the cylinder's width per row.
  3. If that still reads poorly: normal maps -- a second image per sprite with each pixel's surface direction, drawn or
     generated from the sprite's shape (Laigter, SpriteIlluminator, or a generator in the Sprites tab) -- at the cost of an
     art step and twice the sprite-sheet memory.
- **Cost:** two extra glow reads per sprite pixel from the same few-KB texture plus about 10 arithmetic operations --
  expected to be a few hundredths of a millisecond at 1080p; normal maps add one texture read per pixel. The two edge
  reads are the same for the whole sprite, so they move to the vertex shader: `tex2Dlod` in `vs_3_0` works on SDL3 GPU /
  Vulkan, D3D11 and OpenGL (the plan's Phase 0). The effect is `vs_3_0`/`ps_3_0` already, so no instruction limit is in the
  way. The sprite's left and right edges ride in that new vertex attribute. Benchmark windowed at a
  busy zoom against the plan's Phase 3.

#### Rich text

Builds on formatted text (IMPLEMENTATION-NOTES "Formatted text": bold, italic, underline, strikethrough and colour within
one text, in every control). What is left is user-entered formatting, the content mistake work, inline icons, links and
per-run effects.

**User-entered formatting:**
- **Opt-in for each text input:** a boolean on the control (`AllowsUserFormatting`, off by default) says whether the
  user can add formatting. When it's off, there is no button and the formatting hotkeys do nothing. Either way, the box
  still shows and keeps formatting it was given. Masked, numeric, read-only and disabled inputs never offer it.
- **A small format button** appears when the user types into an input that allows formatting. Clicking it opens the
  advanced formatting options; clicking it again closes them. Decide when the button goes away (likely when the input
  loses focus, but not when focus moves to its own formatting options), and where it sits so it never covers the text.
- **The formatting options work like Microsoft Teams**, whose Format button opens a row of buttons above the message.
  Each type has its own button: bold, italic, underline, strikethrough and colour (which opens a choice of colours).
  - **With text selected,** a button changes the selected text. The selection stays, so another type can be added.
  - **With nothing selected,** it applies to whatever is typed next, until it's turned off. Text already there doesn't
    change. Decide whether moving the caret clears this choice (usual in editors).
  - Each button shows as on when its formatting applies to the selection or to what is typed next. Decide how a partly
    formatted selection looks and acts (usually: shown as off, the first press formats all of it, the next clears it).
  - Using the buttons never takes focus from the input or loses its caret or selection. Each has a tooltip with its
    name and hotkey, and can be used from the keyboard.
- **Standard hotkeys:** Ctrl+B for bold, Ctrl+I for italic and Ctrl+U for underline, whether or not the options are
  open. Choose one for strikethrough (Ctrl+Shift+X is a candidate; check it against Teams and against Cut, which is
  Ctrl+X and doesn't check Shift today). A button and its hotkey run the same code. A focused text box keeps its keys,
  so Ctrl+I must never open the inventory.
- **Formatting is part of undo.** Each change to selected text is one undo step and changes none of the characters. An
  edit to the formatting tells listeners that the value changed, even when its text is the same.
- **Typed or pasted tags stay ordinary text.** Only the buttons and hotkeys add formatting. Code that wants it reads the
  box's `FormattedText`, and `.Text` is still plain. Saving it needs a writer that turns `FormattedText` into markup and
  escapes typed `[`, so reading it back gives the same text and formatting.
- **Decide:** which colours users can pick (named colours, so a colour-blind palette still works, or any colour),
  whether an input can allow only some types, and a "clear formatting" button. Pairs with "Copy With Formatting"
  (Engine, Low) for pasting formatting, and "Chat and speech" (Low), a likely first user.
- **Checks, in the Control Gallery:** with the setting off, there is no button and Ctrl+B does nothing. With it on,
  typing shows the button, and each type works from its button, and from its hotkey if it has one, on a selection and on
  text typed next. Clicking a button keeps the selection. Undo removes one formatting change at a time. Typing
  `[b]hi[/b]` shows exactly that. The options work near each edge of the screen and in single- and multi-line inputs.

**Content markup mistakes:** a markup mistake fails its record, like any other content mistake. Reading a file reports
only a record's first one, at its line and column; the Workshop lists them all. Explore this further: clearer errors for authors and modders (such as suggesting the nearest colour name), showing each
mistake where it is in the Workshop's description field, whether any kind of mistake should only be a warning, and how
the rule should cover new tags as they are added (icons, links and effects).

**Icons, links and effects.** Wanted by the chat log and speech ("Chat and speech", Low), item tooltips and details,
notifications and achievements, and "Ability score buffs name where they come from":
- **Inline icons** (an item, a status effect, a currency coin, a key glyph for "press F"), each laid out as one
  unbreakable character sized to the line height.
- **Links**: hover for a tooltip, click to open an item or entity.
- Later: per-run effects (shake, wave, a rainbow for legendary items) for flavour text, and a typewriter reveal.
- Content in a tooltip stays read-only (IMPLEMENTATION-NOTES "Tooltips are only to be read"), so a link in one can't be
  used there.

**Godot reference:** `RichTextLabel` with BBCode: `[img]` for inline textures and `[url=...]` with a `meta_clicked`
signal for links. Custom tags come from `RichTextEffect` subclasses (`_process_custom_fx` moves or recolours each
character per frame), and `visible_characters` gives a typewriter reveal.

#### Investigate one rule set for what can be dragged and where it can drop

The "can't drag this" and "can't drop that here" rules are spread across five places, each deciding part of it:
- `DragPayload.CanBindToHotbar`: a Merged Stack or currency never binds to a hotbar slot.
- `InventoryItemStackCell`: `CanBindToHotbar` (a single stack whose item passes `ItemHotkeyBindingQueries.CanBind`)
  and `CanTrade` (`ItemDefinition.CanTrade` -- false for a loot box); `TryBeginContentDrag` refuses a cell that
  can do neither (a loot box) and a display-only cell (`IsDragSource` false: a loot box reward).
- `HotbarBindingDropHandler`: also refuses an item from another entity's inventory, and shows the refusal cursor.
- `InventoryTransferDropHandler.AllowsDragStart`: refuses a cell that can't be staged while a shop is open
  (`CanStageInTrade`), and a shop's own currency unless that shop is open.
- The `IDragDropResolver`s and `ShopActions.CanTrade`: what a drop onto a shop or trade column actually does.
Investigate whether these should become one statement of what a payload *is* allowed to do -- e.g. the payload
carrying the item's own capabilities (can bind, can trade, can leave its owner) computed once at pickup, and every
gate (start, refusal cursor, drop) asking the payload rather than re-deriving from the cell, the item definition or
the handler's own type tests. Weigh it against keeping each rule beside the feature that owns it (the handler split
from the UIEngine work, `IContentDropHandler`). The outcome may be "no change"; the point is that a new restriction
(an equipped item, a quest item, a bound-to-owner item) has one obvious place to go.

### Low Priority

#### Mouse button hotbars

Optional hotbar slots on the mouse's middle and extra buttons (4, 5, and more where the mouse has them), never left or
right, which drive moving, menus and confirming (`PLAN-pathfinding-and-click-to-move.md` Decision 11).
- **They use up existing slots**, never add to them: assigning a mouse button takes a slot from the hotbar's count
  (`HotkeySlotLayout`), so the number of things bound stays the same however the player plays.
- **They behave as their keys do**, through the same press path (`HotbarKeyInputHandler`): arm and confirm, a
  re-press confirming, a dodge going at once toward the cursor (Decision 12).
- **Decide:** whether the setting is per slot or a whole row moved to the mouse; how the slot shows its mouse button
  (an icon in place of the key letter); what a mouse with no extra buttons shows.

#### Highlight the tile the map's context menu is open for

Inventory cells and hotbar slots are highlighted while their right-click menu is open (IMPLEMENTATION-NOTES "Context
menu", "The target a menu is open for"). The map's tile menu could follow: the tile it was opened on marked with a
ground ring (`MapGroundMark`) until the menu closes. A tile isn't an element, so it needs the menu's target widened
beyond `Element` (or the map remembering the tile and asking `IsOpenFor(mapWindow)`).

#### Map glyphs overflow their tiles when zoomed out

`MapRenderer` and `MapGameOverlay` draw glyphs and badges with fixed font sizes (`GameFontChrome.MapMediumFontSize`
24, `MapLargeFontSize`, `MapHugeFontSize`, `MapTinyFontSize`, `MapBadgeFontSize`) tuned for the game's
36 px tiles (`GameMapView.TileScale`), so at a smaller tile scale -- the Workshop Map tab's sliding scale today; the
game's zoom levels (Neighborhood 18 px, Borough 9 px) were removed by PLAN-map-projection.md -- a glyph is larger than
its tile and spills into its neighbours. Most of the spill is covered by later draws; what shows is a white mark in the row south of every wall
at 9 px -- the bottom of Stone floor's `][` glyph under the wall, poking out below the wall's face into the
previous column (the terrain image is drawn column by column, top to bottom). Layer badges and entity glyphs
overflow the same way.
- Scale the map fonts with the tile size (`TileMapCamera.CurrentTileSize` against the 36 px base), with a minimum size
  so a glyph never vanishes, and pick them again when the tile scale changes. Fixes every overflow; glyphs get smaller
  zoomed out.
- Separately or as well: skip drawing the floor of a tile with a structure on it, which is hidden anyway.

#### Boss and crawler kill icons

Show an icon for each boss and each crawler an entity has killed, in two places: the Inspection window
(for whichever entity is inspected) and the player's status window. Needs a per-entity record of kills
by kind (boss/crawler), fed from `EntityDiedEvent` the same way `BossLootboxAwarder` reads a slain
boss's blueprint. Blocked on "Player status window" (Medium Priority, this section).

#### Compare input hit-testing against a unified picking pipeline

Pointer handling is split: `UiInputController` hit-tests windows and elements, the map resolves tiles
and entities in `MapWindow`/`ActionTargetingController`, and drag-drop resolves through
`IDragDropResolver`s. Live testing has turned up hit-test, popup and tap-versus-drag bugs repeatedly,
each fixed in the shared layer. Worth a design review, not a rewrite: would one pipeline -- every
pointer position resolved once per frame to a stack of hits (topmost UI element, then map entity, then
tile), with standard pointer events (over, out, down, up, click, drag start, drag, drop) sent to the
hit and bubbling up the element tree until handled -- remove whole classes of those bugs? Compare
against how `UiLayerStack`, the tap threshold and the drag-drop resolvers work today before deciding.

**Bevy reference:** `bevy_picking` (0.15). *Backends* (sprites, UI nodes, meshes, or custom) each report
what's under each pointer with a depth; a single pass sorts the hits and decides which entities are
hovered, respecting `Pickable { should_block_lower, is_hoverable }`. It then emits `Pointer<Over>`,
`Pointer<Out>`, `Pointer<Press>`, `Pointer<Click>`, `Pointer<DragStart>`, `Pointer<Drag>`,
`Pointer<DragDrop>` and friends as entity-targeted events that bubble up `ChildOf` to parents through
observers, where a handler can stop propagation. Map entities and UI elements go through the same
events, so a drag from the inventory onto a map tile is one drag, not two systems handing off.

#### Blood pool under dead entities

A blood pool drawn under a corpse on every tile of its footprint (`TransformComponent.Size`, same
per-tile loop `MapGameOverlay.DrawFollowedEntityHighlight` uses), colored per entity. Nothing carries a blood color
today -- add one per race blueprint (a field or small component, e.g. red for Human/Goblin), and
decide what a Ghost leaves (none, or ectoplasm). Draw it under the corpse in the occupant pass
(`MapRenderer.DrawOccupants`, before the corpse sprite), not after. Pairs with the red X
`MapRenderer.DrawCorpseMarker` draws over a corpse (both make a corpse read as dead) and Corpse decay/destruction (Game) -- the pool should go when the
corpse does.

#### "Open many" button for stacked achievement notifications

`NotificationCenter`'s per-category unread count (`_unreadByCategory`) only opens one notification at a
time (`OpenNextNotification`). Add a button that instead opens as many non-overlapping achievement
windows at once as will fit on screen (cascade/tile placement, cf. `WindowCascadePlacement`), so a
backlog of unread achievements doesn't have to be worked through one popup at a time.

#### Highlighted-tile visual redesign -- pick one of two directions

`DrawMaskedTileHighlight` draws every highlighted tile as one uniform translucent wash today (an
earlier opaque-border version was deliberately replaced so the sprite stays visible). Two competing
follow-up directions, worth deciding between rather than landing both: (1) add back a thin 100%-opacity
border ring on top of the wash; (2) make the wash fainter and replace the ring with four opaque corner
brackets instead of a full perimeter. No corner-mark geometry worked out for (2) yet.
A third option once "Sprite shaders and tinting" (Medium) exists: outline the highlighted *sprite*
rather than the tile (the common Godot approach, a `canvas_item` outline shader on the selected
sprite), which also stays correct for tall sprites that overhang their tile.

#### Hotbar insufficient-mana indicator

A hotbar slot whose activation effects the player can't pay for is dimmed like any other blocked slot
(`HotbarContent`, `DisabledSlotAlpha`, from its `ActivationBlocker`), and its cost badge shows the amount, but
nothing says at a glance that the reason is the cost. Decide whether an unaffordable slot gets a signal of its own
-- a blue fill on the slot, or the cost badge drawn in a warning colour -- independent of the cooldown sweep
(`RadialFillRenderer`), since cooldown and affordability are separate reasons a slot can't be used and both are
worth showing at once.

#### Context menu amount picker

`CurrencyRowContent`'s Give/Take (and their "All" variants)
always move a currency's *entire* balance; a currency element dragged onto another entity's grid/row
does the same. Add a textbox popup (reusing `TextBox`, same mechanism `TextBox context menu wiring`
above wants for Cut/Copy/Paste) letting the player specify a partial amount instead, both for the
context menu options and (harder -- needs a way to intercept a drag-drop before it resolves) a
partial-amount drag.

#### Mark items as Sell ("junk"), and a bulk-sell-tab button in shop mode

A per-stack "Sell" marking -- the bulk-sale equivalent of other games' "junk" flag -- likely a new
`InventoryItemStackComponent` field alongside the existing `IsDisabled` one. While a shop is open
(`MapViewState.OpenShopEntityId`), add a button to the player's own inventory tab (`GridControl`/
`InventoryTabContent`) that sells every Sell-marked, currently-eligible item in the *active* tab
through `ShopActions.TrySellToShop` in one action -- any tab, not only a
dedicated "Sell" tab; marking curates what a sweep picks up, it isn't itself a tab requirement.

#### Player stats v2

Let the player choose which stats to display. Follow-on to Player stats v1.

#### EndOfLevelStairs (Presentation)

Rendering/interaction for EndOfLevelStairs. See the matching Game item.

#### Digger detection (Presentation)

Part of MapLayer interaction (overview, Game); needs Digger detection (Game) first. On the Ground view,
low-level detection draws a "disturbed earth" marker over the digger's footprint, and high-level detection
draws its sprite partially transparent (`TryDrawEntityVisual`'s `alphaMultiplier`, already used for
Phasing). Undetected draws nothing, including no `v` layer badge, and viewing the UnderGround layer
directly (Page Down) must not bypass it outside Admin Mode. Needs a disturbed-earth sprite in
`Content/SpriteManifest.json`.

#### Equipment menu

Side-by-side with inventory, collapsible either direction, click-and-drag equipping. Pauses while open
-- just call `layers.OpenMenuWindow(window)`/`CloseMenuWindow(window)` (see Pause modality,
`IMPLEMENTATION-NOTES.md`), no new modality code needed.

#### Text input undo/redo (Ctrl+Z/Ctrl+Y)

Deliberately left out of Text Input Enhanced Features (`IMPLEMENTATION-NOTES.md`) -- needs a real
edit-history design (edit stack or snapshots, coalescing rules, a depth cap), and it's not yet clear
whether the history should live on `TextBox` or a shared primitive a future second editable control
would also want.

**Godot reference:** Godot has both. `LineEdit`/`TextEdit` own their history internally and coalesce
consecutive typing into one undo step (a new step starts on a pause, a cursor jump or a
different kind of edit). Separately, the general `UndoRedo` class records actions --
`create_action(name, merge_mode)`, `add_do_method`/`add_undo_method` (or `add_do_property`/`add_undo_property`),
`commit_action` -- with a step cap (`max_steps`), and `MERGE_ENDS` folds repeated actions of the same
name into one (dragging a slider). A shared primitive shaped like `UndoRedo` answers the open
question: `TextBox` records its edits into it with its own coalescing rule, and later users (Admin Mode
spawn/apply, inventory rearranging) record theirs.

#### Scroll buttons for narrow content

For narrow scrollable content with no room for a scrollbar (see IMPLEMENTATION-NOTES.md "Scrollbars"), e.g.
TabbedContent's tab strip, which is only `TabHeaderHeight` tall: give up a little content space at each
end for a pair of scroll buttons (◀ ▶ / ▲ ▼) instead. Such an element would use
`ScrollbarVisibility.Hidden` today. Show the buttons only while that axis overflows, disable each one at
its end of the range, and scroll a step per click, repeating while held.

#### Window docking / splitters

No way to resize the boundary between two adjacent panes, or dock a window to the screen/another
window's edge.

#### Window open/close/minimize animation

Everything snaps instantly. Pure polish, lowest priority UI item. Use the tweens from "Animation
primitives -- flipbooks, tweens and curves" (Medium); Unreal does this with UMG widget animations
(`UWidgetAnimation`, played on open/close from the widget itself).

#### Show module load failures on the start menu

Depends on a start menu, which doesn't exist yet. A mod that fails to load (it throws, is missing a
built-in's components, or has an unmet `Requires`) is dropped and reported only through
`Console.Error` (`WorldSessionBootstrapper`). The game is a WinExe, so a normal launch shows nothing.
List `GameBootstrapResult.Failures` on the start menu: each mod's type name and the exception's
message, with the full exception available on demand. The start menu itself is a state in "Game flow
-- start menu, session states, floor transitions" (Game, Medium). Failures should also go to the log
("Debug/event logging with levels", Global) rather than only `Console.Error`.

#### Options menu

No settings screen exists -- Escape currently does nothing. Wanted: Escape (global, unconditional, same
as Tab) opens it, and the game pauses while open -- just `OpenMenuWindow`/`CloseMenuWindow` (see Pause
modality, `IMPLEMENTATION-NOTES.md`), no new modality code needed. Settings it changes are saved to
the user layer of "Layered config files" (Global); Unreal's equivalent is `UGameUserSettings`, one
object holding user-changeable options, loaded from and saved to the user's `GameUserSettings.ini`
with `ApplySettings`/`SaveSettings`.

Settings it holds:
- **Default Targeting Mode** -- Ground or Target (default Ground). `MapViewState.TargetingMode` is set to the
  selected value on startup; a tap of T still switches it for the rest of the
  session without changing the setting.
- **Walk Into Range** -- On or Off (default On). On is today's: a click with something armed that can't land from where
  the player stands walks into range and uses it on arrival (`MapWindow.OnContentClickAction`, `PlayerWalk`'s Aim
  walks). Off makes every armed click behave as a Shift-click does (stand and use: as far as reach goes toward the
  click, `ActionTargetingController.TryConfirmActivationInPlace`), so a cast never walks the player anywhere -- the MOBA
  complaint of a cast out of range walking into danger. Low priority.
- **Mouse buttons** -- rebinding the left and right buttons' map gestures: which button walks (a press, a hold, a click
  on a container or creature) and which confirms, cancels and opens the context menu, so a player can move on the right
  button as in League of Legends. Every gesture keeps one path whichever button runs it (`MapWindow`'s press, click and
  right-click hooks); the modifiers (Shift to stand and use, Alt to Force Move, Ctrl to inspect) go with the gesture,
  not the button. Low priority.
- **Activation Style** -- Manual or QuickCast (default Manual), a radio button group. Manual is today's hotbar: a
  press arms the slot, and a click or a second press confirms it. QuickCast is "QuickCast mode" (Presentation, High):
  holding the key arms it, and releasing it over a valid target activates it. Hovering over an option's text or its
  radio button shows a tooltip explaining that option.
- **Log File Expiration** -- how many days of each log's dated files are kept (default 31,
  `RollingLogTarget.RetentionDays`, which every host passes today as `DefaultRetentionDays`). Read by `StartupCleanup` at the next start, which is the only
  place old log files are deleted; writing a log (`RollingLogFile`) never deletes anything.
- **Save Location** -- the parent folder of the log, mods and saves folders. Today logs live apart from the other two:
  logs under the repository's `Log/` (`GameLoop.FindProjectRoot`, `RepositoryPaths.LogDirectory`), mods and saves under
  `%LocalAppData%\DungeonCrawlerWorld` (`PlayerFolders.Mods`, `PlayerFolders.Saves`). All three are read before
  anything else at startup (logs opened and pruned, mods loaded, the save opened and compacted), so a change takes
  effect on the next start, and the setting itself has to be read from somewhere that doesn't move with it.
- **Hover Delay** -- how long the pointer rests before a Delayed hover action opens (default 1.5 seconds). Every hover
  action declares which kind it is through an enum (e.g. `HoverActionDelay`: `Immediate`, `Delayed`) rather than
  holding its own delay:
  - **Immediate** -- short tooltips (resource bars, health rows, ability scores, loot box results, text boxes). Keep the
    hard-coded 0.4 s (`PopupChrome.HoverTooltipDelayFrames`); not a setting.
  - **Delayed** -- the larger hover actions: Item Details over an item cell (today its own constant,
    `ItemHoverDetails.DetailsDelayFrames`, 1.5 s) and the hotbar slot summary (today on the 0.4 s tooltip delay, so it
    moves to 1.5 s). They read this setting, stored in seconds and converted to frames with
    `GameTiming.FramesForSeconds`.
  What shows at once (an item's name above the cursor) is neither kind and is unaffected.

Controls it needs that don't exist yet:
- **Radio button group** (UIEngine, from "Standard widget set"): a group of options where exactly one is selected.
  Each option is a radio button plus its label text; clicking either one selects that option. Each option can carry
  tooltip text, shown when the pointer hovers over the option's radio button or its text. Built for Activation Style
  first. Default Targeting Mode is the same shape, so it uses the control too.

#### Floating text settings on the options menu

Needs Options menu (above). Settings for the Floating Text feature (`IMPLEMENTATION-NOTES.md`, "Floating Text"): a master
on/off, per-kind toggles (damage taken, healing, regen, status stacks, Dodge/Immune, and later XP/Level
Up/Skill Up), and possibly text size and duration. Persisted through Data storage (Global) once it
covers more than window geometry -- specifically its "Layered config files" user layer.

#### Default Item Details mode on the options menu

Needs Options menu (above). A setting, **Default Item Mode**: Simple or Advanced (default Simple). It is the mode Item
Details opens in at the start of a session (PLAN-item-details-complete.md, "The two modes"). The mode button beside
Compare still switches it for the rest of the session without changing the setting. Comparison is always Simple,
whatever the setting.

#### Keybindings page on the options menu

Needs Options menu (above) to live in, and Standard widget set (needs at least something list-like) --
today's hotkeys are hardcoded in `MapWindow.OnHotkeysAction`/`UiInputController`. Would eventually want
persisted storage for rebinds (see Data storage under Global, which today only covers window geometry).
Depends on "Input actions and mapping contexts" (High): the page lists input actions per mapping
context and edits the user's binding layer, the way Unreal's player-mappable keys
(`UEnhancedInputUserSettings`) work -- rebinds are stored per named mapping, not as a copy of the whole
context, so a later default change doesn't wipe them.

#### Targeted key-press routing instead of a full-keyboard scan

`RouteKeyPressesToFocusedWindow` calls `KeyboardState.GetPressedKeys()` every frame a window is focused
(confirmed via reflection: FNA has no non-allocating variant) -- allocates every frame for the session.
`HandleKeyPress` has exactly one real consumer (`TextBox`, caring only about Backspace). Let the focused
content declare the small key set it actually wants checked instead of scanning/diffing the whole
keyboard. Falls out of "Input actions and mapping contexts" (High): the focused content pushes a
mapping context, and only keys bound in active contexts are polled (Enhanced Input likewise only
evaluates the mappings of its active contexts).

#### Chat and speech

Glowing per-NPC speech bubbles (clickable for the full line), separate from a WoW-style configurable
chat log (Loot/Combat/Local Chat/Notifications tabs, user-routable message types). `NotificationCenter`
is the closest precedent but is popup-shaped, not a persistent scrollback -- a different, bigger widget.
NPC lines should be localizable text from the start (see "Localization", Global). Unreal's
`UDialogueWave` holds one line with per-speaker/listener variants and its subtitle text, which is a
reasonable shape for a line definition: speaker, text key, optional sound, display duration.

#### Visual improvement pass

Dedicated sizing/placement/color pass across Presentation once the HUD stops churning -- today's values
(`HudMetrics`, scattered per-content constants) were each chosen locally.

#### Investigate mask-based recoloring for shared sprites (potions as the case)

Every potion needs a fully-authored sprite even though most differ only by liquid color.
`SpriteManifest`/`SpriteSheetService` have no tinting concept. Worth investigating a mask (grayscale/
alpha region marking recolorable pixels) + a `Color` field `SpriteRenderer` tints per-instance, instead
of a duplicate sprite per color variant. Generalizes to any other "one silhouette, many colors" case
(dyed equipment, faction banners). The GPU route is the palette-swap effect in "Sprite shaders and
tinting" (Medium); Godot games do this with a `canvas_item` shader that maps greyscale mask values
through a palette texture, one palette row per variant, selected per sprite.

#### Aura glows pulse outward from the source

An aura's glow is a static tint today: `AuraGlowBlend` gives `MapRenderer` one colour per cell
(the aura colours there, weighted by strength, from `GameViews.AuraView`). Animate it instead as a
pulse that travels outward from the source, drawn as a gradient within each tile rather than one flat
colour per tile, so the wave reads as continuous across tile edges.

- The pulse's phase at a tile comes from its distance to the source (the same Manhattan distance the
  strength falloff uses), so the wave front moves outward ring by ring.
- Each aura has its own pulse interval, so several auras on one entity pulse out of step with each
  other. The interval belongs on the `AuraDefinition` beside the glow colour, never on the source.
- That needs the glow per aura at a cell, not the single blended colour `AuraGlowBlend` returns today --
  each aura's contribution has to be drawn (or blended) at its own phase. `AuraView` already reports
  power per aura per cell, so this is a Presentation change only.
- Purely visual: it is driven by render time and changes nothing about when an exposure ticks.

Related: "Animation primitives -- flipbooks, tweens and curves" and "Visual 2D lighting" (Medium).

#### Targeting effect shader for splash, drink and other activations

What a self-tagged item does on a map click depends on the targeting mode: Ground splashes at the clicked tile,
Target marks the entity there, otherwise the player drinks it. The preview should show which will happen before the
click, beyond the mode icon at the cursor (see "Target Mode Clarity", High):
- A distinct effect per kind of activation -- a splash ring over the splash area, a drink effect on the player, a
  projectile or beam line to a marked target -- drawn through the sprite effect as part of `MapGameOverlay`'s quad
  (`SpriteEffectTileOverlay`) or as a shader mode of its own.
- Driven by the same selection the activation will use (`ActionTargetingController`'s selection and
  `TargetingView.Resolve`), so the effect shown is what lands.
- Decide whether the windup telegraph uses the same effects.

#### Cast style: arm and click, or quick cast

A player setting for how a hotbar press uses an aimed action or item:
- **Arm and click** (default, today): the first press arms, a re-press or click confirms.
- **Quick cast:** the first press activates at once, on the target the re-press would pick today (Target mode: the
  marked or hovered target, then the nearest within the search distance; Ground mode: the hovered tile), and stays
  armed only when there is no target -- as GW2's "fast cast" and WoW's cast-at-cursor do.
- Possibly per slot as well as global. Self and Adjacent activations already skip arming the target choice, so they
  are unaffected. Saved with the other player settings (see "Options menu").

#### UI edit mode: detach window sections, extra hotbars, per-window layout

Let the player drag a piece of an existing window out into a standalone window of its own -- the Health window's
buffs, debuffs, or one body part's health -- and leave it over the map to watch continuously. Layout controls that
would clutter the screen in play live in a UI edit mode, as FFXIV's HUD Layout does:
- **Detaching:** a window declares which of its sections can be detached; dragging one out opens a standalone,
  persistent window showing the same live content. Decide whether the section stays in its source window as well, and
  how a detached piece is put back.
- **Per-window settings in edit mode:** transparency, size, rotation and a fixed position, each kept per window.
- **Extra hotbars:** create hotbars not bound to any hotkey -- click-only, for emergency items and actions or a
  player's own menu bars (any slot already holds a menu command, as the sidebar does).
- Layouts are saved with "Data storage, starting with window locations and sizes" (Global, High). Related: "Window
  docking / splitters" and "Options menu".

## Global

### High Priority

#### Investigate work done ahead while the game is paused

While the game is paused (`MapViewState.IsGamePaused`: the player's pause, menu mode, the inspector's Edit mode) the
simulation stands still and the frame has time to spare. Investigate which processes could be done ahead then, so the
first frames after unpausing cost less -- and the work of any frame where the result is known in advance:
- **Pathfinding.** A walk queued while paused searches at once (`PlayerWalk.Start`); its re-paths, the wide second
  try (`TrySearchWide`) and creature detours could be ready before the first step. NPC walks, once they path, could
  plan their next stretch.
- **Entity decisions.** `NpcDecisionSystem`'s choosing only reads (`Evaluate`, writes refused in Debug), and each
  decision's rolls are derived from its key and frame, so the choices for the first frames after unpausing could be
  worked out while paused, as long as nothing they read changes before they act.
- **Others to look for:** neighborhood planning already runs on a worker (`NeighborhoodStreamer`); sight and light for
  where the player is about to step; the aura field for sources about to move.
- **Decide:** what may be done ahead without breaking determinism (a seed decides everything:
  `Tests/Determinism`) -- the result must be exactly what the frame would have worked out, so anything that can change
  in between invalidates it; whether it runs on the main thread in the paused frames or on workers (workers read, the
  main thread writes, in order: the multithreading decisions); and how it is measured (`--benchmark-player-walk`, a
  paused run of the frame costs).

#### Find the one-off allocation in `WithTheLinkOn_ASimulationFrameAllocatesNothing`

Failed once in 20 idle runs of `Tests` on 2026-11-22 (4,992 bytes where it expects 0) and hasn't recurred; the cause is
unknown (`PLAN-unit-test-structure.md`, Phase 1 step 8). The test now names each allocating frame, its bytes, and the
methods compiled and gen 0 collections during the measurement. When it fails again, read that message and fix the cause,
never a retry or a looser zero.

#### Remove XNA from Game and Presentation, starting with a colour wrapper

Only Engine and UIEngine should reference `Microsoft.Xna.Framework`, so the framework can be updated or swapped
in one place. Today `Game.csproj` and `Presentation.csproj` both reference the `FNA.NET` package directly.

- **Game: a colour type is all it needs.** Game uses XNA's `Color` in about 35 files and nothing else from XNA:
  - the definitions' glow and glyph colours (`ActionDefinition`, `ActivatableDefinition`, `ItemDefinition`,
    `AuraDefinition`, `TerrainDefinition`, `LootboxTypeDefinition`);
  - appearances (`AppearanceFacet`, `AppearanceBuilder`, `EntityAppearance`, `GlyphComponent`) and the
    blueprints that set them;
  - the content codec (`ContentColors`, which packs to a `uint`);
  - the views that hand colours out (`AuraView`, `MapViews`).

  The game's `MathHelper.Clamp` calls already go through `Engine.Math.MathUtility.Clamp`.
- **The wrapper:** an engine-owned colour value in Engine (no FNA), packed RGBA like XNA's so a definition stays
  the same size and `ContentColors` still writes the same `uint`, so no content file changes. UIEngine converts
  it to XNA's `Color` where it draws (`SpriteDrawStyle`, `LabelRenderer`, `SpriteOrGlyphRenderer`).
- **Presentation needs more than colour.** It uses `Vector2` (~400), `Color` (~290), `Point` (~115),
  `Rectangle` (~65), `Keys`/`KeyboardState` (~60), `Texture2D`/`GraphicsDevice` (~50), `MathHelper` (~15) and
  `SpriteEffects`/`Viewport`. Once the colour wrapper lands, decide in turn:
  - engine geometry types for the vector, point and rectangle values;
  - an engine key enum for input, which `UiInputController` already translates;
  - moving whatever touches the device or textures into UIEngine.

  Presentation is a follow-up phase; it isn't needed to free Game.
- **Guard it:** once a project is free, drop its `FNA.NET` reference so the build enforces the rule, and add an
  architecture test beside `Game_DoesNotReferenceSpriteFormat` (`Game_DoesNotReferenceXna`, later
  `Presentation_DoesNotReferenceXna`).

#### Data storage, starting with window locations and sizes

No serialization/save-and-load system exists anywhere. Window layout
(`WindowRelativePosition`/`WindowCurrentSize`/`WindowDisplay`) is the first concrete use case -- every
launch starts from whatever `ShellBootstrapper` hardcodes. Once real per-window saved positions exist, a
manually-dragged window's saved position must always win over `WindowCascadePlacement`'s
always-cascade-and-clamp default (today's default exists *because* saved positions don't yet) -- keyed
per logical window/slot, not globally (3 customized comparison columns keep their spots; a 4th still
falls back to cascade placement).

Treat as the first slice of a general data-storage system (entity/world save state will eventually need
the same serialize-to-disk mechanism) -- but start narrow; window geometry has no cross-entity
references to untangle.

**Modded content must degrade gracefully, not corrupt a save.** Once entity/world state (inventory
items, granted abilities, `IActionActivator`/`Effect` catalog entries) is serialized, a saved `Guid` reference to mod-defined content can go
stale if that mod changes before the save reloads (RimWorld/PoE's well-known failure mode). Fail
hierarchy, decided up front: (1) prefer a mod-supplied replacement/migration, (2) fall back to dropping
just the affected reference while the rest of the save loads, (3) last resort, drop the whole entity if
the missing content is load-bearing for it. Consider letting a mod register its own fallback id per
content id it defines.

**Unreal Engine reference:**
- *What gets saved is marked, not listed:* `USaveGame` subclasses hold the data, saved with
  `UGameplayStatics::SaveGameToSlot` / `AsyncSaveGameToSlot` (serialization on a worker, the disk write
  off the game thread). For whole objects, properties tagged `UPROPERTY(SaveGame)` are written by an
  `FArchive` with `ArIsSaveGame` set, so a component opts its fields into saves where they're declared.
  The equivalent here is a per-component serializer registered with the pool, so a mod's component
  saves without the save system knowing about it, and a component with no serializer is rebuilt
  rather than saved (most skeleton data already is, from the spawn record).
- *Versioning:* `FCustomVersion` registers a Guid plus version number per subsystem. The number is
  written into the save, and loading code branches on it (`Ar.CustomVer(...)`) to migrate old data.
  One version per module (keyed by `IModule.Id`) fits the module system, so a mod bumps its own version
  without a global save format change.
- *Renames:* `CoreRedirects` in config map old class, property and asset names to new ones at load.
  That's tier (1) of the fallback hierarchy above -- a mod-supplied redirect from an old content Guid
  to its replacement.
- *Slots and user index:* saves are named slots per user, with a small header (version, timestamp,
  floor, playtime) readable without loading the whole save, for a load menu.

**Bevy reference:** reflection is the generic half. `#[derive(Reflect)]` plus `#[reflect(Component)]`
registers a component's fields in the `TypeRegistry`, and from then on any code can read, write,
serialize and deserialize it without knowing the type -- saves, the inspector, the remote protocol and
scenes all use that one registry. A component that isn't registered is simply not saved, and
`DynamicSceneBuilder`'s allow/deny lists choose which registered components go into a given save. Here,
an equivalent is a per-pool serializer registered alongside the pool, generated or hand-written, so a
mod's component joins saves by registering one. Unlike Unreal, Bevy has no built-in save versioning;
migration is left to the game, so the per-module version in the Unreal note above is still needed.

**Godot reference:** one detail from Godot's `RandomNumberGenerator`, which exposes both `seed` and
`state`: restoring a seed restarts a sequence, restoring the state continues it. A save must store
the *position* of every live random sequence (the factory's runtime sequence, the crawler-number
allocator, any per-system generator), not just the session seed, or a loaded game diverges from the
one that was saved. `SeededRandom` needs a readable and restorable state for this. Godot's
`ConfigFile` and `ResourceSaver` are simpler than either other engine's and don't add anything beyond
the notes above.

#### Save and load Beyond neighborhoods

Today a neighborhood evicted from the window's cache
is deleted: its `NeighborhoodRecord` survives, so returning regenerates the same layout with a fresh
population. Instead, write the neighborhood to disk on unload and read it back on return: the record
plus its contents (entities with their full component sets, and any terrain or structure changes
since generation), so a revisited neighborhood holds the same creatures, corpses and loot.

- **Depends on** "Data storage" above (the serialize-to-disk mechanism) and "Entity storage" below
  (snapshot and rehydrate an entity's exact component set).
- **Requires** "NeighborhoodStreamer and neighborhood records built with the session" (Game): the
  records are what a save holds, so they must be session state, and a loaded session gets its streamer
  from the build rather than the exe.
- **References:** entities come back with new ids; anything that points at another entity already
  holds its `EntityKey`, which is saved with it (plan decision 17). Crawler numbers are kept, never
  re-minted.
- **Time:** reloading catches up active timers the same way a Borough promotion does; whether more
  than that advances with elapsed time is the open question in "Unsimulated-tier time".
- **Format:** "record plus changes" for neighborhoods the player never touched, a full snapshot
  otherwise. Parsing runs on the streamer's worker, the way generation does (`TestMapBuilder.Plan`; see
  "Asynchronous neighborhood generation" in `IMPLEMENTATION-NOTES.md`).
- **Spawn records** hold a session-local blueprint id: persist the blueprint's Guid instead, and for
  a composite interned at runtime (`BlueprintRegistry.Compose`) its ordered include Guids, so loading can
  re-intern it.
- **Applied blueprints** (`AppliedBlueprintComponent`): persist each entry's blueprint Guid and order
  beside the spawn record -- together they are everything the entity was built from. A crawler's number
  is persisted once assigned; an unbuilt crawler has only its `SpawnFlags.Crawler` flag.

**Unreal Engine reference:** World Partition streams cells but never saves runtime changes to them; a
cell that unloads and reloads comes back as authored. Games that persist per-cell changes build it
themselves, usually as a per-cell save record keyed by cell and written when the cell unloads -- the
"record plus changes" format above. Unreal's async package loading (`LoadPackageAsync`) keeps that read
off the game thread, which the streamer's worker already does here.

**Bevy reference:** `DynamicScene` is close to this item's full-snapshot case: `DynamicSceneBuilder`
extracts chosen entities with their reflected components into a serializable scene, and spawning it
creates new entities. References between entities are fixed up by `MapEntities`: a component
implements it (or marks fields `#[entities]`, 0.16) to say which of its fields are entity references,
and loading rewrites each one through an old-id → new-id map. That's the mechanism the **References**
bullet above needs for anything that holds an entity id rather than an `EntityKey` -- and for
`EntityKey`s themselves if keys are re-issued on load instead of kept. A relationship's target side
(`RelatedSourceComponent`) is never saved: it rebuilds as the links, which hold keys, are loaded.

#### CI step for the performance-filtered tests

`Tests.csproj` defaults `VSTestTestCaseFilter` to `TestCategory!=Performance`, so an unfiltered `dotnet
test` no longer runs `AbilityScorePerformanceTests`. Nothing runs them automatically now, and a real
scaling regression -- per-call cost growing with population, which is the only thing those two tests
exist to catch -- would land unnoticed. They need their own step: `dotnet test Tests/Tests.csproj
--filter "TestCategory=Performance"`.

There is no CI anywhere in the repo today (no `.github/workflows`, no pipeline file), so this starts
with standing one up: build the solution, run the ordinary suite, then the performance filter.

- **Separate step, not parallel with the ordinary suite.** Contention between the two is exactly why
  the filter default exists -- the ratio assertions flaked when both ran at once on this machine.
- **If it flakes on a shared runner, raise the ceiling, don't drop the step.**
  `MaxGrantDefaultsScalingRatio`/`MaxExpiryRecomputeScalingRatio` are 20 against a linear ~10; a noisy
  neighbour can push a 10x run past that. The assertion's job is failing quadratic cost, not measuring
  absolute speed, so a looser CI ceiling still does that job.
- Unrelated to the `phase-performance-testing` skill's whole-game per-system benchmark, which needs a
  real run and a fixed seed rather than a test filter.
- The same pipeline should later run "In-world scenario tests" (Low, below) and a short headless
  benchmark as a smoke test. Unreal's equivalent is Gauntlet, which launches built game instances
  headless on CI, runs automation tests or scripted scenarios in them, and collects results and
  performance data.

### Low Priority

#### Debug/event logging with levels

`Game/Diagnostics/PlayerActivityLog.cs` is a narrow, single-purpose EventBus subscriber (Burning
damage/moves to a file), deliberately not a general logging facility. Worth a real design (log
levels, a generic "subscribe any event to a log line" mechanism, configurable sinks) once more than one
thing wants to log. See Entity storage below for a narrower, related need. More than one thing now
does: module load failures (`Console.Error` only, invisible in a WinExe launch), settings failures,
and the planned AI decision recorder ("Debug drawing and an AI debugger", Presentation).

**Unreal Engine reference:** `UE_LOG(LogCategory, Verbosity, ...)`. Categories are declared per system
(`DECLARE_LOG_CATEGORY_EXTERN(LogAI, Log, All)`) with a default verbosity and a compile-time maximum, so
`VeryVerbose` lines cost nothing in shipping builds. Verbosities: Fatal, Error, Warning, Display, Log,
Verbose, VeryVerbose. A category's verbosity can be changed at runtime with the `log LogAI Verbose`
console command or at launch with `-LogCmds="LogAI Verbose"`. Output goes to a set of output devices
(file under `Saved/Logs`, the console, the debugger). `UE_LOGFMT` (5.2+) adds structured fields.
For here: a category per module (named from `IModule`), levels settable through "Console variables and
console commands" (Engine), a file sink in `Log/`, and cheap-when-off call sites -- the same "one check
when disabled" rule as diagnostics.

**Bevy reference:** `bevy_log` is the Rust `tracing` crate. Categories are just module paths, so
nothing is declared: a filter string (`LogPlugin { filter: "wgpu=error,game::ai=debug" }`, or the
`RUST_LOG` environment variable) sets levels per module prefix. Spans (`info_span!("npc_decide")`)
group everything logged inside them and double as profiler zones (Tracy via the `trace_tracy`
feature). Taking the "category = namespace or module name, levels set by a prefix filter" idea saves
declaring categories by hand, and it composes with the Unreal-style runtime `log` command.

**Godot reference:** Godot's own logging is minimal (`print`, `push_warning`, `push_error` with a
script stack trace, a rotating file log under `user://logs`). Two useful details: 4.5's `Logger`
class, registered with `OS.add_logger`, receives every engine message and error, so a game can route
them into its own log window or crash report; and errors surface in the editor's debugger with the
stack that raised them. For here: route unhandled exceptions and `Console.Error` output into the same
sink, and keep the last N lines in memory for an in-game log window in Admin Mode.

#### Entity storage -- suspend an entity from processing without per-system checks

`World.RemoveEntityFromMap` already carries an inline TODO: it zeroes `TransformComponent.Position`
when unregistering from Map's spatial index, losing where the entity was. Broader gap: taking an entity
out of *every* system's processing, not just map occupancy, without each system needing its own check.
`ComponentManager.RemoveAllComponents` already does the mechanical half (drops entityId from every
pool, which is what actually keeps `EntityStripeSet`/`TieredEntityStripeSet` from revisiting it) but
doesn't preserve what was removed -- usable today only for a real despawn, not "store and restore."

Needs: snapshot an entity's full component set into serializable form, remove it the same way
`RemoveAllComponents` does, later rehydrate exactly what it had (not a fresh blueprint instance). Two
open questions: does this ride the general save/load system (Data storage above) or start as a narrower
same-session freeze/thaw first; how do cross-entity references (an equipped item's owner, a pet's
bonded player) stay valid across a storage/restore cycle (same class of problem Data storage's modded-
content section already raises for saves generally). Live links are relationships (CLAUDE.md).
`RemoveAllComponents` is only safe inside `DestroyEntity`, which empties a relationship's target side
first: called on its own, it removes the entity's links (raising `Unlinked`) and strips its
`RelatedSourceComponent`s without telling the sources, which then still resolve to the stored entity's
id. Storing must either keep the links in place (the `Disabled`-marker route below) or unlink both sides
through the relationship and record them to restore. Motivating case: a tamed companion or caged NPC
that can leave and rejoin the active simulation with its exact accumulated state intact.

**Bevy reference:** Bevy 0.16 solved the same-session half with entity disabling. A `Disabled`
marker component is excluded from every query by default (`DefaultQueryFilters`), so adding it takes
the entity out of every system with no per-system check and nothing removed, and removing it puts the
entity back with its exact state. Queries that must see disabled entities opt in (`With<Disabled>`,
`Has<Disabled>`). Here, the equivalent is a marker pool that `EntityStripeSet`/`TieredEntityStripeSet`
treat like removal (drop the entity from their buckets when the marker is added, re-add it when the
marker goes), with `SkeletonAccessGuard`-style Debug checks for anything that reads a disabled entity.
That gives the freeze/thaw half without serializing anything; the snapshot half (for saves and leaving
the session) is `DynamicScene`, see "Save and load Beyond neighborhoods" above.

#### Layered config files

Settings come only from the command line (`CommandLineSettingsSource`), so nothing the player changes
survives a restart, and there's nowhere to put project defaults other than code. The Options menu,
floating text settings, keybindings, audio volumes and window layout all need persistence. Add
`ISettingsSource`s for files, applied in layers where each later one overrides an earlier one:
1. Code defaults (`SettingDefinition`).
2. Game defaults shipped in `Content/` (one file, or one per module).
3. Each mod's own defaults, in mod load order.
4. The user's file (written by the Options menu, in the user's app data folder, not the install).
5. The command line, last, as today.
- The Options menu writes only what the user changed, into layer 4, so a later default change still
  reaches settings the user never touched.
- A malformed file is reported and skipped, never fatal, the way `MalformedEntries` already works.
- Console variables ("Console variables and console commands", Engine) record which layer last set
  them, so a console change during play isn't written to the user's file unless asked.

**Unreal Engine reference:** Unreal's config system is layered `.ini` files: engine `Base*.ini`, the
project's `Config/Default*.ini`, platform folders (`Config/Windows/WindowsGame.ini`), then the user's
`Saved/Config/<Platform>/*.ini`, each overriding the last, with command-line overrides on top
(`-ini:Game:[/Script/Module.Class]:Key=Value`). Classes marked `UCLASS(config=Game)` read their
`UPROPERTY(config)` fields from the matching section automatically, and `SaveConfig()` writes only
values that differ from the layers below. Array edits use `+`/`-` prefixes so a lower layer's list can
be extended or trimmed rather than replaced -- useful for mods adding to a list setting.

#### Replay by recording input

The simulation is deterministic -- seeded worlds (`--seed`), per-entity reseeding in `BuildComplete`,
streaming applied at fixed update counts, the unit budget instead of wall-clock -- so recording the
seed, settings, mod list and the player's input per simulation frame is enough to replay a run exactly.
Uses: reproducing a bug from a recording instead of a description, a benchmark driven by real play
rather than an idle player, a regression test that replays a recording and checks the end state, and
later the Crawler TV show ("Crawler TV show", Game) replaying highlights.
- Record at the boundary between Presentation and Game (the requests Presentation queues:
  moves, activations, UI commands that change the simulation), not raw keys, so UI layout changes
  don't break old recordings.
- A recording stores the build version and fails clearly on a mismatch; determinism only holds for the
  same code and mods.
- Scrubbing backwards needs periodic snapshots (checkpoints) of the whole world, which needs "Data
  storage" (above). Without them, replay only plays forward from the start.
- A determinism check (replay twice, compare a world hash every N frames) catches accidental
  nondeterminism -- iteration over a hash set, unseeded `Random` -- as soon as it's introduced.

**Unreal Engine reference:** Unreal's replay system (`UDemoNetDriver`, `UReplaySubsystem`) records the
*replicated network stream* rather than input, because Unreal's simulation isn't deterministic, and
writes periodic checkpoints (full snapshots) so playback can jump to any time by loading the nearest
checkpoint and playing forward from it. Input recording is cheaper and only works because this
simulation is deterministic; the checkpoint-plus-forward-play scheme is the part to copy for scrubbing.

#### In-world scenario tests

Unit tests build pools and systems directly, and live testing has repeatedly caught input, hit-test
and measurement bugs they missed. There's nothing in between: a test that builds a real world
session from a seed, sets up a scenario (spawn a goblin two tiles from the player, give the player a
potion), runs N frames headless and asserts on the outcome (the goblin engaged, the potion was drunk,
nothing threw).
- Built on `HeadlessBenchmark`'s session setup, run as a separate MSTest category so the default suite
  stays fast.
- Scenario setup uses the same commands as Admin Mode ("Console variables and console commands",
  Engine), so a scenario found by hand in-game can be written down as a test.
- A replay ("Replay by recording input", above) is a scenario whose inputs come from a recording.

**Unreal Engine reference:** Functional Tests: an `AFunctionalTest` actor placed in a test map runs a
scenario with `PrepareTest` / `StartTest` / `FinishTest(Result)`, reports through the automation
framework, and runs from the Session Frontend or the command line. The Automation Spec framework
(`BEGIN_DEFINE_SPEC`, `Describe`/`It` with latent steps spanning frames) covers the "run N frames then
assert" shape in code. Gauntlet then runs them against a built game on CI (see "CI step for the
performance-filtered tests", High).

**Bevy reference:** Bevy makes this the default way to test: build an `App` with `MinimalPlugins` (no
window, no renderer) plus the game's own plugins, spawn the scenario through `app.world_mut()`, call
`app.update()` N times, then query the world. The same plugins as the real game, so nothing is wired
differently for tests. The lesson for here is the same one the register-first bootstrap applied to
module builds (IMPLEMENTATION-NOTES, `GameBuildPass`): a scenario test should build the session
through exactly the path the game uses (`WorldSessionBootstrapper` in headless mode), never a
test-only assembly.

#### Remote inspection of a running game

Inspecting a running game means Admin Mode's windows, by hand. There's no way for an external tool --
a script, a test harness, Claude during live testing -- to ask the running game what's going on or to
set up a situation, so live verification is a person reading the screen.
- **A local-only endpoint** (off by default, enabled by a setting or Admin Mode) that answers
  requests: list entities matching components, read an entity's components, write or add a
  component, spawn from a blueprint, run a console command ("Console variables and console commands",
  Engine), step N frames while paused, capture the frame's diagnostics.
- Requests are applied between frames on the main thread, never mid-system.
- Components are read and written through the same serializers as saves ("Data storage", above), so a
  component registered for saving is inspectable for free.
- Uses: scripted checks against a real windowed session ("spawn a goblin next to the player, advance
  120 frames, is it engaging?"), an external inspector window, and letting Claude verify gameplay
  changes in the running game without screenshots.

**Bevy reference:** the Bevy Remote Protocol (`bevy_remote`, 0.15): a JSON-RPC server (over HTTP with
`RemoteHttpPlugin`) exposing the world. Built-in methods query entities by component, get, insert and
remove components, spawn and despawn entities, and list registered types; games register their own
methods, which run as systems with world access. Everything goes through reflection, so any registered
component is visible. The editor-style inspectors in the Bevy ecosystem are built on top of it rather
than inside the game.

**Godot reference:** when a game runs from the Godot editor, the editor's *Remote* scene tree shows
the running game's live node tree, and selecting a node shows and edits its properties in the
inspector while the game runs; the debugger adds the profiler, custom monitors (see the Diagnostics
hooks item, Engine) and a "pick an object in the running game" button. It's tied to the editor rather
than being an open protocol, so Bevy's remote protocol is the better model for scripting and tests;
Godot's is the better model for the *viewer*: a live tree of entities grouped by neighborhood and tier,
filterable by component, with an editable component view.

#### Localization

All text is English string literals in code and in content (`DisplayText` formats it but doesn't look
it up). Nothing to translate yet, but retrofitting is expensive once content grows, and mods will add
text too. This covers every player-facing string in the game, wherever it comes from -- not a feature
of the Workshop's item editing.
- Player-facing text goes through a key → string table per language, with English as the fallback.
  Blueprint names, descriptions, item text, UI labels and notifications refer to keys.
- **Every source of text, one mechanism.** Content tables (actions, items, auras, area markers and
  anything later made content: terrain, blueprints), code-held definitions until they become content,
  text the game builds (`ActivationBlockerText`, `ToggleText`, `ActivationMenuLabels`, tooltips, Item
  Details, cursor messages, the Error and refusal lines a player sees), notifications, achievements,
  window titles and labels in Presentation. The mechanism (the text type, tables, lookup, formatting,
  pseudolocalization) is the engine's, in `Cadence/` (Engine for tables and formatting, UIEngine for
  drawing), so another game takes it unchanged; the game supplies only its strings.
- **Content schemas say which text is player-facing**: a `ContentFieldKind` of its own (or a flag on
  `Text`) for a localized field, so the codec, the schema validation and the Workshop know a name or
  description from an internal string. A record's line keeps its English source; the key is derived
  from the record's Guid and the field's path, so it never needs writing by hand and survives a rename.
- **String tables are content layers**: master's per language, a mod's (adding its own keys and
  overriding a built-in's), read through `ContentLayers` like any table, with failures carrying layer,
  file and line. Decide whether a save layer may hold any (a crafted definition's name is generated and
  likely stays untranslated, as crawler names do).
- **The Workshop:** every localized field in every editing tab (not only Items) shows its English
  source editable and each language's state (translated, missing, stale -- the source changed since
  the translation); a language switch previews the tab in that language; missing and stale strings
  go to the Error List as warnings. Decide whether the Workshop's own UI is localized (likely not:
  it's a developer tool).
- **Fonts:** the shipped fonts' glyph coverage per language (FontStashSharp falls back per glyph only
  if given fallback fonts), and right-to-left layout if a language needs it.
- Formatting with named arguments and plural rules ("1 goblin", "3 goblins", and languages with more
  than two forms), and number formatting per culture.
- Mods ship their own tables and can override a built-in key.
- Crawler names and generated names stay untranslated.

**Unreal Engine reference:** `FText` is the localizable text type (vs `FString` for everything else),
created with `LOCTEXT`/`NSLOCTEXT` (a namespace, a key and the English source) or from String Tables
(CSV-backed key → text assets). The Localization Dashboard gathers every `FText` from code and assets
into `.po` files for translators. `FText::Format` uses named arguments with ICU plural and gender forms
(`{Count}|plural(one=goblin,other=goblins)`), and `FText::AsNumber`/`AsCurrency` format per culture.
The key lesson is Unreal's separation of display text from every other string at the type level, so
nothing player-facing can skip localization by accident.

**Godot reference:** `TranslationServer` with CSV or gettext `.po` tables, `tr()`/`tr_n()` (plural
forms) and automatic translation of `Control` text. The piece worth taking *now*, before any
translation exists, is pseudolocalization: a project setting that rewrites every string on the fly
-- accented characters, vowels doubled to lengthen text by a set ratio, optional brackets around each
string and fake right-to-left. It shows at once which windows clip or overflow with longer text, and
which strings aren't going through the translation path at all (they come out unaltered). A
debug-only pseudolocalization switch on whatever text lookup exists would catch layout problems in
windows that already exist.

#### Change observation for worker-thread writes

Nothing writes components off the main thread yet. When something does: a write to an observed pool
appends to that thread's change list and the main thread replays the lists in system order, then entity
order. The list carries the written value, not `(entityId, denseIndex)`: every observer reads by dense
index, which a removal invalidates. `Relationship` and `ToggleItemHolderSync` need immediate delivery as
written (IMPLEMENTATION-NOTES "Change observation is declared per pool"), so their pools stay on the main
thread or they are reworked first.

#### DungeonCrawlerWorldAdvertisement joke website + in-show ad

Meta joke, not in-engine content: a standalone `DungeonCrawlerWorldAdvertisement` website that makes fun
of and rickrolls the visitor. The Crawler TV show (Game, above) would air an in-universe ad for it;
navigating to the advertised URL (typed or via an in-show QR code) is the payoff. Two separate
deliverables (the site itself, and the in-show ad segment) -- the site has no dependency on the game
engine at all.

#### Engine tests in a project of their own

`PLAN-ide-shell-and-actions-items-tab.md` puts the engine (Engine, UIEngine, SpriteFormat, the IDE shell library) under
its own root folder, reusable by another game, and the game under another. It splits the tests only into the game's
(`Tests`) and the IDE's (`Workshop.Tests`). Engine and UIEngine tests still live in `Tests`, beside the game's, so the
engine can't be taken to another game together with its tests.
- Move the engine's tests (`Tests/Engine`, `Tests/UIEngine`, the SpriteFormat tests, and the IDE shell library's tests
  out of `Workshop.Tests`) into a test project under the engine root that references nothing from the game.
- The hard part is tests that build a real game to exercise engine code (module ordering through the built-ins, pools
  registered by `BuiltInTestComponents`). Each one either moves to fixtures of the engine's own or stays with the game's
  tests as an integration test.
- An architecture test then holds the engine's test project to the same rule as the engine: no reference under the game
  root.

## Accessibility

### Medium Priority

#### Effect Intensity setting

A user setting on the Options menu ("Options menu", Presentation; saved in the user layer of "Layered
config files", Global) that reduces visual effect intensity for photosensitive players: **Normal** and
**Low**. Name it after what it does -- "Effect Intensity" -- and never "epilepsy safe": no game can promise
that (Game Accessibility Guidelines), and the name would claim it.
- **Low removes pulsing from every glow.** Every pulse goes through `GlowAnimation.StrengthAt`, so Low
  makes it return full strength there and each pulse becomes its steady glow. Nothing else needs to know.
- **What Low should also cover** (common in other games' effect intensity / photosensitivity settings):
  - **Flashes:** hit flashes, damage flashes, full-screen fades to white and bright spell bursts, softened
    or removed (Blizzard's Photosensitivity Mode, NALE's "Screen Flashes", Alan Wake II's flash intensity).
  - **Strobing and flicker:** anything that alternates quickly -- a blinking telegraph, flickering torch
    or lava light, a rapidly cycling aura glow -- held steady.
  - **Brightness and contrast of effects:** cap glow and aura brightness and the contrast of large
    effects, since the risk grows with how bright, how large and how fast a flash is (Xbox Accessibility
    Guideline 118: reduce flash contrast, frequency and size).
  - **Large areas of motion:** screen-filling effects and high-contrast repeating patterns, made smaller or
    static.
  - **Screen shake:** often its own setting with None / Reduced / Full or a slider (Blizzard, Throne and
    Liberty, Cult of the Lamb's "Screenshake Sensitivity"). The game has none yet; add it under this
    setting or beside it when it arrives.
  - **Particle density:** fewer particles in big effects. None yet.
  - **Camera motion and motion blur:** usually a separate motion-sickness setting (Blizzard's Motion
    Sickness, Cult of the Lamb's "Reduce Camera Motion"); keep it apart, but Low and it should share how a
    value is read so an effect checks one place.
  - **Floating text:** fast-scrolling or flashing numbers slowed or steadied ("Floating text settings on
    the options menu", Presentation).
  - **Animation primitives** (tweens, flipbooks; "Animation primitives", Presentation), once they exist:
    a looping or flashing one names its Low form.
- **The OS setting:** start in Low when Windows' "Show animations in Windows" (reduced motion) is off,
  until the player picks; Playdate's "Reduce Flashing" is the model of a system flag any game reads.
- **One place to ask:** an effect reads the setting through one service (Presentation, or UIEngine for
  the glow), never its own copy, so a new effect can't forget it. A new effect states what it does at Low
  as part of being added.
- **Test for triggers whatever the setting:** XAG 118 asks that every game be checked for photosensitive
  triggers, intended or not; a Harding-style flash and pattern check on recorded play is the industry
  tool.
- Replaces nothing in Normal: Low changes how effects look, never what they tell the player (an
  unread notification still glows; a telegraph still shows where a hit lands).

### Low Priority

#### UI scale option, and screen reader support later

UI sizes are fixed pixels (`HudMetrics`, per-window Chrome constants, `FontChrome` sizes), so the UI is
small on a 4K display and large on a small laptop, and there's no player control over it. Add a UI
scale setting (for example 75%–200%) on the Options menu that scales window geometry, fonts and hit
areas together, persisted with the other settings ("Layered config files", Global). Font sizes must
scale by re-rasterizing at the new size (FontStash already rasterizes on demand), not by stretching
glyphs. Saved window positions and sizes need storing in unscaled units so changing the scale doesn't
push windows off screen. Screen reader support is much larger (every element exposing a role, name
and state) and only worth it once the UI stops churning.

**Godot reference:** `Window.content_scale_factor` (and the project's stretch mode and aspect
settings) scales the whole UI by one factor, with fonts re-rendered at the scaled size, and Godot
exposes it at runtime so games offer it as a setting. Godot 4.5 added screen reader support through
AccessKit: `Control`s report a role, name and description to the OS accessibility API. AccessKit has
C bindings, so the same library is an option here when the time comes.

### MEDIUM PRIORITY : Unsimulated-tier time -- research alternatives to freezing

Decided 2026-09-11 as a temporary position: when P2 stops simulating Borough and beyond, entities
there are **frozen** -- their timers stop and resume where they left off when they are next
simulated. That is the cheapest correct option, not
necessarily the right one: from the player's point of view, time does not pass for anything they
walked away from.

**Partly superseded 2026-09-15 by the world-scaling work:** Borough is frozen, but when an entity
is promoted out of it, every effect with an active timer **catches up** to now rather than resuming
where it left off. Interacting state (combat) doesn't catch up. What remains open here is **saved
Beyond neighborhoods**: whether reloading one from disk uses the same catch-up, and whether anything
beyond active timers (regen to full, crop-like growth, population drift) should advance with
elapsed time.

Research how other games handle time for things outside the simulated area before committing to
anything else. Starting points to verify, not settled facts:
- Minecraft: chunks beyond simulation distance are frozen outright -- nothing ticks there.
- Stardew Valley: much off-screen state advances in bulk at the day boundary rather than live.
- Animal Crossing: catches up to the real-time clock on load.
- Dwarf Fortress: off-site world simulated at a coarser, abstracted level ("world activity").
- RimWorld: world-map caravans and settlements simulated abstractly, maps unloaded otherwise.
- Catch-up on load: advance a region by the elapsed time in one bulk step when it comes back into
  range (the approach that runs into the bulk-resolution problem: bulk ticks resolve in isolation,
  so an entity can die to a lump of damage that fine-grained simulation would have offset with regen).

Things to decide from that research: whether time passes at all, whether catch-up is exact, bulk,
or statistical, and whether lethal outcomes may resolve while unobserved. Overlaps with
"Third Pause modality" -- both are "what happens to time where the player isn't". Under the 3x3
neighborhood window,
this item governs saved Beyond neighborhoods (frozen, or caught up on reload), not Borough.

### MEDIUM PRIORITY : Third Pause modality -- per-map pause

Today pause is global: `GameLoop.Update` skips `EcsContext.Update` entirely when
`MapWindow.IsPaused` or menu mode is active, so every map stops together.

Wanted: pause everything on a specific map *without* pausing the sub-map the player is currently
on. The player explores a sub-map at full speed while the map they came from is frozen rather than
running unobserved.

Notes for whoever picks this up:

- This is a third state, not a boolean. The existing two are "everything runs" and "nothing runs";
  the new one is "this map runs, those maps are frozen", which means pause stops being a property
  of the game loop and becomes a property of a map.
- It overlaps heavily with the tier rework and with P2's
  spawn-in-and-wait direction: a frozen map and a Beyond-tier region are close to the same idea
  expressed at different granularity, and it would be a shame to build two mechanisms for it. The
  tier system already carries "this entity is on a different MapLayer, therefore Beyond".
- Interacts with the off-map player reference point: while the player is on a sub-map, other maps'
  entities are tiered against the player's last on-map position. If those maps are frozen anyway,
  the reference point matters less -- but a frozen map still needs a defined tier state for when it
  unfreezes.
- Decide what "frozen" means precisely: no `ISystem.Update` visits at all (Minecraft's simulation
  distance model), or visits that are skipped per-entity. The former is cheaper and easier to
  reason about.
- Clocks: the timer wheel uses one simulation clock, passed explicitly to everything that reads
  it, so this is a wiring change. A frozen map needs its own clock (or its deadlines parked the
  same way unsimulated-tier entities are); decide which when the second map exists.
- **Bevy reference:** Bevy separates `Time<Real>` (wall clock) from `Time<Virtual>` (game time, which
  can be `pause()`d or run at `set_relative_speed(0.5)`), and `Time<Fixed>` advances from virtual
  time. Pausing is a property of a clock, not of the loop: UI and presentation read real time and keep
  animating while game time stands still. A clock per map, each pausable and with its own speed, is
  the per-map version of that, and would also give slow motion and a fast-forward for testing. Bevy
  itself has one world clock; per-map clocks would be this project's extension.
- **Godot reference:** Godot makes pause a property of a subtree. Each node has a `process_mode`
  (Inherit, Pausable, WhenPaused, Always, Disabled), inherited down the tree, and `SceneTree.paused`
  stops every Pausable node. A map's root set to Pausable and the UI set to Always gives global pause
  today; per-map pause is the same flag moved from the tree to each map's root (Disabled on the frozen
  map, Inherit on the active one). Here that's a pause state per map (or per session) checked by
  `SystemManager` when it decides which systems and tiers run, with presentation always running --
  which also argues for pause being a run condition ("Named schedules, system sets and run
  conditions", Engine) rather than `GameLoop` skipping the whole ECS.
