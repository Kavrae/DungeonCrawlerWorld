# Implementation Notes

The index of `ImplementationNotes/`: durable facts about landed work -- decisions, what was found, what was measured -- one
file per rule or feature. Open work is in `TODO.md`, pre-execution design in a `PLAN-*.md`, and the rules to follow in the
`CLAUDE.md` files.

- **Finding one.** A citation, `IMPLEMENTATION-NOTES "Title"`, names an entry below by the start of its title. Open that file only.
- **Adding one.** A new rule or feature gets its own file and a line here; more about an existing one goes in its file. Terse
  bullets, file and type names over prose. Keep a title once something cites it.
- **Plans.** A plan is deleted once it is built, so what must outlast it is written here, and nothing cites one.

## Combat, actions and items in use

- [Actions/Effect framework, Scrolls, Wands](ImplementationNotes/actions-effects-scrolls-wands.md) -- activators, effect entries, scroll and wand items
- [Melee attack](ImplementationNotes/actions-effects-scrolls-wands.md)
- [Combat Overhaul: Dodge](ImplementationNotes/combat-dodge-and-confirming.md) -- dodge rules, confirming an armed slot, the test dummy
- [In Ground mode a wall stands for the floor beside it](ImplementationNotes/aiming-at-walls-and-the-unknown.md) -- what can't be aimed at, and what the player's aim may show
- [Enemy Attack Indicator + follow-up combat/performance work](ImplementationNotes/enemy-attack-indicator.md) -- windup telegraphs, and the performance work found with them
- [Damage/heal modifier & targeting consistency](ImplementationNotes/damage-heal-modifiers.md) -- Outgoing and Incoming modifiers, who a modifier targets
- [Costs are activation effects (2026-10-06)](ImplementationNotes/costs-as-activation-effects.md) -- mana and health costs, refusals, no rounding
- [Damage types and immunities](ImplementationNotes/damage-types-and-immunities.md) -- portions, resistances, named immunities
- [Buffs from one definition never stack (2026-12-24)](ImplementationNotes/buffs-never-stack.md) -- grantor, renewing, strongest wins
- [Scrolls and wands cast their spell; Intelligence scales spells; dodges and disabled grants (2026-11-26, wands 2026-12-26)](ImplementationNotes/scrolls-spells-and-disabled-grants.md)
- [Toggles: items and actions (aura stage 2, 2026-10-03)](ImplementationNotes/toggles.md) -- held effects, upkeep, lit items
- [Input buffering, instant Dodge, and Stagger](ImplementationNotes/input-buffering-and-stagger.md)
- [Disabled actions](ImplementationNotes/disabled-actions.md) -- activation disables by tag
- [Default attack (2026-12-23)](ImplementationNotes/default-attack.md) -- one click repeats
- [Dexterity action lock (2026-10-08)](ImplementationNotes/dexterity-action-lock.md)
- [Status effect stack representation: StatusEffectStack pool deleted](ImplementationNotes/status-effect-stacks.md)
- [Gameplay tags](ImplementationNotes/gameplay-tags.md) -- roots, domains, combining
- [Stats / AbilityScores infra](ImplementationNotes/ability-scores.md)
- [Ability Score window](ImplementationNotes/ability-scores.md)
- [NPC decisions (Engine.Decisions, Game.Modules.NpcBehavior)](ImplementationNotes/npc-decisions.md) -- behaviors, weights, Flee, fear, costs

## Bodies, health, death

- [Body parts / Complex health](ImplementationNotes/body-parts.md)
- [Limb-specific gameplay penalties](ImplementationNotes/body-parts.md)
- [One body from two races (2026-12-24)](ImplementationNotes/one-body-from-two-races.md)
- [Changing size: hybrids, Grow and Shrink (2026-12-24)](ImplementationNotes/changing-size.md)
- [Corpse looting](ImplementationNotes/corpse-looting-and-rights.md)
- [Corpse loot rights and mob looting](ImplementationNotes/corpse-looting-and-rights.md) -- damage ledger, who may loot, mobs looting

## Items, currency and shops

- [Item piles and dropping](ImplementationNotes/item-piles-and-dropping.md) -- the one drop rule, piles, single-item piles
- [Storage containers and Currency](ImplementationNotes/storage-containers-and-currency.md)
- [Loot currency](ImplementationNotes/loot-currency.md)
- [Shops](ImplementationNotes/shops.md) -- pricing, stock, buying and selling
- [Junk: mark stacks, sell them in one press (2026-12-27)](ImplementationNotes/junk.md) -- the mark, who joins a marked stack, the sale
- [Loot boxes](ImplementationNotes/loot-boxes.md) -- tiers, odds, opening
- [Stack controls: all, half, one or an exact amount (2026-12-24)](ImplementationNotes/stack-controls.md) -- all, half, one, exact
- [Selecting several stacks in the item grids (2026-12-25)](ImplementationNotes/selecting-several-stacks.md)
- [Move inventory items to hotbar](ImplementationNotes/hotbar-and-window-hotkeys.md)
- [Global U/I/O window-toggle hotkeys landed](ImplementationNotes/hotbar-and-window-hotkeys.md)

## Auras and terrain

- [Aura stage 3: power and size, targeting modes, anchors, attribution, modifier checks (2026-10-06)](ImplementationNotes/aura-power-targeting-anchors.md) -- power and size, Target and Ground modes, anchors, attribution
- [Auras, terrain contact, Healing Shrine, Holy Ground](ImplementationNotes/auras-and-terrain-contact.md) -- the aura field, exposures, contacts, shrines
- [Aura scaling: strongest wins, pulses for moving sources, one tick per target (2026-11-27)](ImplementationNotes/aura-scaling.md) -- the stress benchmark, field or pulse
- [AuraExposureComponent growth: not a leak (leak detector fix)](ImplementationNotes/aura-exposure-growth-not-a-leak.md)
- [Aura look: areas coloured by meaning, and light past the aura (2026-12-24)](ImplementationNotes/aura-look.md) -- edge colours by meaning, telegraphs, light past the aura

## Sight, light and map layers

- [Field of view and darkness (2026-12-16)](ImplementationNotes/field-of-view-and-darkness.md) -- the sight rule, light, explored tiles
- [Map layers: moving between them and sensing them (2026-12-23)](ImplementationNotes/map-layers-and-senses.md) -- Sky Sense, Earth Sense
- [Reaching another layer (2026-12-23)](ImplementationNotes/reaching-another-layer.md) -- CrossLayers
- [Falling from the air (2026-12-23)](ImplementationNotes/falling-from-the-air.md)
- [Churned ground (2026-12-23)](ImplementationNotes/churned-ground.md)
- [Tremorsense (2026-12-23)](ImplementationNotes/tremorsense.md)
- [Bird's-eye view (2026-12-23)](ImplementationNotes/birds-eye-view.md)
- [Shadows under flying entities (2026-11-24)](ImplementationNotes/flying-shadows.md)

## Movement

- [Pathfinding and click-to-move (2026-12-18)](ImplementationNotes/pathfinding-and-click-to-move.md) -- search, path costs, the walk, the map's mouse
- [Movement on its own cooldown (2026-12-23)](ImplementationNotes/movement-cooldown.md)
- [Steps slide and the camera follows (2026-12-22)](ImplementationNotes/steps-slide-and-camera-follow.md)
- [Teleports](ImplementationNotes/teleports.md)

## World, generation and simulation

- [World scaling: the 3x3 neighborhood window](ImplementationNotes/world-scaling.md) -- neighborhoods, tiers, the window
- [Asynchronous neighborhood generation](ImplementationNotes/asynchronous-generation.md)
- [A session owns its floor; starting a new game (2027-01-01)](ImplementationNotes/session-owns-its-floor.md) -- `SessionFloor`, `NewGameStart` and its order
- [Deterministic world generation](ImplementationNotes/deterministic-generation.md) -- derived seeds
- [Map areas, fixed placements and the Workshop Map tab (2026-10-22)](ImplementationNotes/map-areas.md) -- areas, fixed placements, the Workshop Map tab
- [Window-shift tier drain: chunk-bucketed stripe sets rejected](ImplementationNotes/window-shift-tier-drain.md)
- [Occupied-cell scans (2026-11-24)](ImplementationNotes/occupied-cell-scans.md)

## Entities, blueprints and spawning

- [Creature definitions, spawn records and BlueprintContext](ImplementationNotes/creature-definitions-and-spawn-records.md)
- [Creature skeletons: building an NPC when it is first simulated](ImplementationNotes/creature-skeletons.md)
- [One entity factory: every entity is parts plus a seed](ImplementationNotes/one-entity-factory.md)
- [Blueprint composition: one definition kind, includes, one-id spawn records](ImplementationNotes/blueprint-composition.md)
- [Skeleton data and applied blueprints](ImplementationNotes/skeleton-data-and-applied-blueprints.md)
- [Runtime classes: gaining, losing and combining them (2026-12-29)](ImplementationNotes/runtime-classes.md) -- features, storage, offers, temporary classes, achievement classes
- [Crawler number selection](ImplementationNotes/crawler-numbers.md)

## Content

- [Loading content by id (2026-12-26)](ImplementationNotes/loading-content-by-id.md)
- [Terrain as content (2026-12-09)](ImplementationNotes/terrain-as-content.md)

## Engine: ECS and the build

- [Component writes: write scopes and struct updaters (2026-11-03, scopes 2026-11-06)](ImplementationNotes/component-writes.md) -- write scopes and struct updaters
- [Change observation is declared per pool (2026-11-03)](ImplementationNotes/change-observation.md)
- [Component shape (2026-11-03)](ImplementationNotes/component-shape.md)
- [Component property tables (2026-11-18)](ImplementationNotes/component-property-tables.md)
- [Entity relationships](ImplementationNotes/entity-relationships.md)
- [Compact per-instance layouts (phase 4)](ImplementationNotes/compact-per-instance-layouts.md)
- [Per-instance shrink (phase 5)](ImplementationNotes/per-instance-shrink.md)
- [Pool sizing and the memory report](ImplementationNotes/pool-sizing-and-memory-report.md)
- [Module dependencies: Requires / RunsAfter / RunsBefore, and no optional built-in pools](ImplementationNotes/module-dependencies.md)
- [Register-first bootstrap, self-contained build passes, settings](ImplementationNotes/register-first-bootstrap.md)
- [Module settings come in layers (2026-12-30)](ImplementationNotes/module-settings-layers.md) -- which file wins, what a mod's may set, what is reported

## Performance and diagnostics

- [Performance cleanup and the 60 fps limit (2026-12-24)](ImplementationNotes/performance-cleanup-60-fps.md) -- the limit, how it is measured, what was fixed
- [Performance pass (2026-10-29)](ImplementationNotes/performance-pass-2026-10.md)
- [Staged compilation (2026-12-24)](ImplementationNotes/staged-compilation.md)
- [Diagnostics wired through named engine hooks](ImplementationNotes/diagnostics-engine-hooks.md)
- [Named diagnostics gauges, population-aware leak detection, the Diagnostics window](ImplementationNotes/diagnostics-gauges.md)

## Map drawing

- [Tall sprites, wall faces and tops, and the sprite manifest](ImplementationNotes/tall-sprites-walls-and-manifest.md) -- the row walk, walls, variants, where the map is drawn, where the manifest lives
- [Map projection (2026-12-15)](ImplementationNotes/map-projection.md)
- [Isometric view and the Stone Crypt tiles (2026-12-22)](ImplementationNotes/isometric-view.md)
- [Isometric walls (2026-12-22)](ImplementationNotes/isometric-walls.md)
- [Sprite packs and what a build copies (2026-12-22)](ImplementationNotes/sprite-packs.md)
- [Map debug shapes, neighborhood borders and the Local squares (2026-12-28)](ImplementationNotes/map-debug-shapes-and-tier-borders.md) -- Admin Mode's lines and tier labels
- [Picking by the drawn sprite, outlines, silhouettes and item labels (2026-12-22)](ImplementationNotes/picking-outlines-silhouettes-labels.md)
- [The sprite effect: shaders, SpriteEffectBatch, the gradient glow and outlined map text](ImplementationNotes/sprite-effect.md) -- shaders, the batch, glows, clipping, outlined text
- [Sprite fit outside the map (2026-11-20)](ImplementationNotes/sprite-fit.md)
- [Icon art: the look, and how an icon is made (2026-12-26)](ImplementationNotes/icon-art.md) -- the tattoo style, families, contrast rules, adding an icon
- [Items drawn with a picture of their own on the map (2026-12-28)](ImplementationNotes/item-map-sprites.md) -- map sprites, lone tomes, what other games do

## UIEngine: the framework

- [UIEngine: the window framework out of Presentation](ImplementationNotes/uiengine-split.md) -- what belongs in UIEngine, its hooks
- [Element draw steps: one order for every element (2026-12-25)](ImplementationNotes/element-draw-steps.md)
- [Element sizing: caps, constraints and the parent's reaction (2026-11-01)](ImplementationNotes/element-sizing.md)
- [Layout passes: what a move, a scroll and a close cost (2026-11-11)](ImplementationNotes/layout-passes.md)
- [UIEngine duplicates folded together (2026-11-11)](ImplementationNotes/uiengine-duplicates-folded.md)
- [FontService lifetime, and a test-only FreeType finalizer crash](ImplementationNotes/font-service-lifetime.md)
- [Drag-drop resolution extracted into per-feature resolvers](ImplementationNotes/drag-drop-resolvers.md) -- what can be dragged, where it can drop, where a new restriction goes
- [One hit test for the pointer (2026-12-27)](ImplementationNotes/one-hit-test-for-the-pointer.md) -- why no picking port, hit only what is drawn, hover follows layout
- [UI consistency: one path for every input (2026-11-10)](ImplementationNotes/ui-consistency.md) -- one path for every input, menu options as gestures
- [Pause modality](ImplementationNotes/pause-modality-and-open-windows.md)
- [Windows that stay open through input](ImplementationNotes/pause-modality-and-open-windows.md)
- [One route for every key press (2026-12-30)](ImplementationNotes/one-route-for-every-key-press.md) -- who sees a key first, taken and typed keys, key repeat, whose undo
- [Input actions and keybinds (2026-12-30)](ImplementationNotes/input-actions-and-keybinds.md) -- actions instead of keys, which action a press is, the Keybinds tab, no contexts or triggers
- [Tab order (2026-12-01)](ImplementationNotes/tab-order.md)
- [Keyboard and editing basics for UIEngine controls (2026-11-17)](ImplementationNotes/keyboard-and-editing-basics.md)

## UIEngine: controls and text

- [Control content (2026-11-17)](ImplementationNotes/control-content.md) -- PressableElement, labels, icons
- [Context menu](ImplementationNotes/context-menu.md) -- submenus, headings
- [Scrollbars](ImplementationNotes/scrollbars.md)
- [Text input + Text Input Enhanced Features](ImplementationNotes/text-input.md)
- [Text copy to clipboard](ImplementationNotes/text-input.md)
- [Investigate TextWindow draw cost](ImplementationNotes/text-input.md)
- [Formatted text (2026-12-01)](ImplementationNotes/formatted-text.md)
- [Icons in text (2026-12-25)](ImplementationNotes/icons-in-text.md)
- [Type-ahead (2026-12-08)](ImplementationNotes/type-ahead.md)
- [Keys for lists and the Workshop browser (2026-11-17)](ImplementationNotes/keys-for-lists.md)
- [Options menu (2026-12-28)](ImplementationNotes/options-menu.md) -- when Escape opens it, one window beside it, nothing scrolls
- [Characters (2026-12-31)](ImplementationNotes/characters.md) -- what is in a character's folder, whose a folder is, who is played
- [Saves are finished copies (2026-12-31)](ImplementationNotes/saves.md) -- `Current` and `Saves`, crashes, what is kept, `--save=`, benchmarks
- [Mods per character (2026-12-31)](ImplementationNotes/mods-per-character.md) -- what off means, new, missing and unreadable
- [Save location and moving files (2026-12-28)](ImplementationNotes/save-location.md) -- where characters, mods and logs are, the folder test, how a move survives being stopped
- [The map's mouse buttons (2026-12-28)](ImplementationNotes/map-mouse-buttons.md) -- Move With and Confirm With, and what a button changed while it is held does
- [User settings (2026-12-28)](ImplementationNotes/user-settings.md) -- which file a setting is in, what a change does, the hover delays
- [Window placement (2027-01-01)](ImplementationNotes/window-placement.md) -- what a drag saves, a trade's own places, what is never saved, Reset Placement
- [Tooltips are only to be read (2026-12-01)](ImplementationNotes/tooltips-only-read.md)
- [Tooltip indicators (2026-11-24)](ImplementationNotes/tooltip-indicators.md)
- [Checking several choices of an open list (2026-12-26)](ImplementationNotes/checking-several-choices.md)
- [Selecting several rows of an editable list (2026-12-26)](ImplementationNotes/selecting-several-rows.md)
- [Folders in lists (2026-12-22)](ImplementationNotes/folders-in-lists.md)
- [Radio group and slider (2026-12-28)](ImplementationNotes/radio-group-and-slider.md) -- one tab stop, changed against committed, OnClosing
- [Tree of choices and the tag selector (2026-12-28)](ImplementationNotes/tree-and-tag-selector.md) -- the branch rule, the popup, counts, tag fields

## Game windows

- [Shell composition cleanup: GameSession, views, commands, and the item-window coordinator](ImplementationNotes/shell-composition.md) -- GameSession, views, commands, the item-window coordinator
- [Item Details on hover + Item Details Comparison](ImplementationNotes/item-details-on-hover.md)
- [Action/item ToString formatting](ImplementationNotes/item-details-on-hover.md)
- [Item Details: simple and advanced modes, values as used](ImplementationNotes/item-details-modes.md) -- effect wording, values as used
- [Comparison window (2026-12-05)](ImplementationNotes/comparison-window.md)
- [Target schematic (2026-11-27)](ImplementationNotes/target-schematic.md)
- [Actions window, menu commands and the sidebar (2026-11-25)](ImplementationNotes/actions-window.md)
- [Inventory tabs/search/sort/GridControl/Toggle](ImplementationNotes/inventory-tabs-and-grid.md)
- [Held effect icons and tooltips (2026-12-04)](ImplementationNotes/held-effect-icons.md)
- [HealthWindow](ImplementationNotes/held-effect-icons.md)
- [Inspection V2 / Player selection menu](ImplementationNotes/inspection.md)
- [Floating Text](ImplementationNotes/floating-text.md)

## The Workshop

- [Workshop content editing (2026-11-14)](ImplementationNotes/workshop-content-editing.md) -- tables, drafts, publish, adding an editing tab
- [Workshop compare with master (2026-11-15)](ImplementationNotes/workshop-compare-with-master.md)
- [The inspector offers only valid choices (2026-12-26)](ImplementationNotes/workshop-valid-choices.md) -- which field a rule blames, hidden fields, what stays an error
- [Auras as edited content (2026-12-08)](ImplementationNotes/workshop-auras.md)
- [The Sprites tab](ImplementationNotes/workshop-sprites-tab.md)
- [Sprites as an editing tab (2026-12-11)](ImplementationNotes/workshop-sprites-editing.md)
- [Sheets, and a selected cell (2026-12-12)](ImplementationNotes/workshop-sheets-and-cells.md)
- [The Workshop in isometric (2026-12-22)](ImplementationNotes/workshop-in-isometric.md)
- [The Workshop Controls tab (2026-11-17)](ImplementationNotes/workshop-controls-tab.md)
- [Workshop browser filters (2026-11-15)](ImplementationNotes/workshop-browser-filters.md)
- [Workshop browser row symbols (2026-11-17)](ImplementationNotes/workshop-browser-row-symbols.md)

## Tests

- [Clean up unit tests](ImplementationNotes/tests.md)
- [Test isolation](ImplementationNotes/tests.md)
- [The engine's own tests](ImplementationNotes/tests.md) -- what is in Cadence/Tests, how tests that built a game were split
- [Tests and UI sizes](ImplementationNotes/tests.md) -- why tests expect none, how that was checked, and which checks may still fail
