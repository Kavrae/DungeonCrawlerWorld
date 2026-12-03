# Plan: short, colour-coded effect lines in every details view

Goal: every view that describes an action or item -- Item Details and Action Details (inventory, shop, loot, trade,
comparison, the Actions window, the Workshop's inspector preview), the hover Item Details popup, the hotbar and
sidebar summaries, and the Health window -- reads faster: short lines, the important word coloured, and no
implementation detail the player doesn't act on.

Status: **complete 2026-12-02**: every phase and the Wrap-up built (see "Decisions" at the end).

## Where the text comes from today

- `EffectFormatting.FormatEntry` (Presentation/UI) turns one `IEffectEntry` into a **plain `string` sentence**
  ("Deals 12-16 damage to a random body part"). Everything else reads it:
  - `ItemComparisonStatExtraction` wraps each line in an `ItemComparisonStat` (`DisplayText` is a `string`), which
    `ActivatableDetailsSections` draws and Item Details Comparison ranks;
  - `CostText` builds "To use: Drains 3 mana" for Item Details, the hotbar summary (`HotbarContent.SummaryWithStateAndCostLines`)
    and the inventory hover (`ItemHoverSummary`).
- The only colour today is the whole line's (`LineStyle.TextColor`) plus the advanced change suffix ("(+2)").
- `GameTextColorNames`/`GameTextColors` already give markup colour names (`Fire`, `Poison`, `Energy`, `Positive`,
  `Negative`, `Emphasis`, rarities) and `FormattedText` already supports bold (`TextEmphasis.Bold`) and per-run colour.
- The damage element is **not on `DirectDamage`**: it is the using definition's tags (`Damage.Fire`, `Damage.Poison`,
  `Damage.Energy`, `Magic`).
- The Health window (`HealthWindow`) colours a whole row by polarity (`GetModifierColor`: LightGreen/Red) or by status
  type (`GetColor`: Burning red, Poison light green, Paralysis yellow), and its body-part headers use
  `GameWindowPalette.HeaderTextColor`.

## Rules for every phase

- **One grammar, one place.** Every line is built by `EffectFormatting` (renamed nothing; its return type changes). No
  view words an effect itself. The Health window's modifier and status rows use the same phrases.
- **Lines are `FormattedText`, never strings with markup.** The keyword is a styled run built with
  `FormattedTextBuilder`; values the line inserts are never parsed. Search, sort, comparison keys and tests read `.Text`.
- **Colour the keyword, not the line.** Body text stays white; only the word that says *what* (damage, Heal, Mana,
  Burning, Poison, Caution...) is coloured and bold. The advanced change suffix keeps its green/red, since it is a
  judgement, not a keyword.
- **Duration is a parenthesised suffix**: "+50% damage (10s)". A grant that lasts while it is held shows none.
- **Simple says what, Advanced adds how.** Body-part rules, flat-vs-falloff, the target schematic, breakdowns and
  qualifiers are Advanced (the body-part line is the one exception: see Phase 3).
- **The mode decides which sections and rows show, never which tooltips.** A row shown in both modes carries the same
  tooltip in both: Simple's effect and targeting lines keep their breakdowns, its timing word and cooldown their
  explanations; only the change suffix after a value is Advanced's (decided 2026-12-02, after Phase 3).
- **Values as used are unchanged**: every number still comes from `GameViews.ActivationPreviews`.
- Visually verify each phase in the running game (CLAUDE.md "UI changes"), and end each phase with a concrete in-game
  checklist before the next starts.

## The keyword palette

One Presentation table, `EffectKeywords` (beside `GameTextColors`), answers "what colour is this keyword", read by
`EffectFormatting`, `CostText` and the Health window. New colour names are added to `GameTextColorNames` so authored
markup (descriptions, summaries) can use the same colours.

| Keyword | Colour | Source |
|---|---|---|
| Health, Heal, health drain | a lighter tint of the health bar's green at 100% (`Color.Green` is too dark as text on the panels) | `HealthBarPalette.TextColor`, derived from `FractionColor(1f)` -- new name `Health` |
| Mana, mana drain/restore | mana-bar blue at 100% | `ManaBarPalette.FractionColor(1f)` (`Color.SkyBlue`) -- new name `Mana` |
| Fire damage, Burning | fire orange | existing `Fire` (255,130,70) |
| Poison damage, Poison | poison green | existing `Poison` (170,220,60) |
| Energy damage (Lightning Bolt), Paralysis | yellow | existing `Energy`, **changed** from light blue to yellow so it can't be mistaken for Mana |
| Non-elemental magic damage (Magic Missile) | light purple | new name `Magic` |
| Physical damage, stat modifiers' subject ("damage", "Caution") | bold body text | no colour |
| An aura's name and its dot | the aura's own glow colour | `AuraDefinition.GlowColor` (Light: white, Poison: green) |

**Damage element** is decided once, by `EffectKeywords.DamageColorOf(GameplayTagSet tags)` over the using definition's
tags plus its activator's implied tags: `Damage.Fire` → Fire, `Damage.Poison` → Poison, `Damage.Energy` → Energy, else
`Magic` → Magic, else physical. An aura's or terrain's damage reads the aura's/contact's own `Tags`.
`FormatEntry` therefore gains the tags: its parameters become one `EffectTextContext` (names, mode, previews, tags) so
the next input doesn't widen every call site again.

This plan colours by one element. TODO "Advanced damage types" (Game, High) later makes damage a mixture of types,
with the keyword split into equal colour bands, one per type; `DamageColorOf` is the one place that changes then, so
keep every damage keyword going through it.

## The line grammar (every entry)

Bold = keyword run; colour from the table above. Advanced appends the change suffix as today.

| Entry | Today | New |
|---|---|---|
| `DirectDamage` flat | Deals 12-16 damage [to a random body part] | 12-16 **fire** damage (only the type coloured; physical names no type: 12-16 **damage**) |
| `DirectDamage` % | Deals 10% of max health as damage | 10% max health **fire** damage |
| `DirectDamage` both | Deals 12-16 damage + 10% of max health | 12-16 + 10% max health **fire** damage |
| `DirectHeal` % | Heals 20% of max health [split across every body part] | 20% **Heal** |
| `DirectHeal` flat / both | Heals 16 health / Heals 16 + 20% of max health | 16 **Heal** / 16 + 20% **Heal** |
| `DirectManaRestore` | Restores 25% of max mana | 25% **Mana** |
| `ManaDrain` | Drains 3 mana | **Mana** Drain 3 |
| `HealthDrain` | Drains 3 health | **Health** Drain 3 |
| `StatusEffectGrant` Add | Applies 5 stacks of Burning for 10s | +5 **Burning** (10s) |
| `StatusEffectGrant` TopUpTo | Tops Poison up to 5 stacks | +5 **Poison** (max 5); with a duration +5 **Poison** (max 5, 10s) |
| `StatusEffectImmunityGrant` | Poison immunity for 5m | **Poison** Immunity (5m) |
| `StatusEffectRemoval` | Cures Poison | Cures **Poison** |
| `StatModifierGrant` | +50% damage dealt for 10s | +50% **damage** (10s) |
| `StatModifierGrant` drive | x4 Behavior Caution for 2s | x4 **Caution** (2s) |
| damage reduction | 50% Fire Damage Reduction for 10m | 50% **Fire** Resist (10m) |
| `ActivationDisableGrant` | Prevents spells for 2s | No **spells** (2s) |
| `AuraSourceGrant` | Grants a size 3 Light aura with strength 1 | ● Size 3 **Light** Aura (dot and name in glow colour) |
| `TerrainChange` | Turns the ground to Lava | Ground becomes **Lava** |
| `ChainedEffect` | 25% chance to also: Applies 3 stacks of Burning | 25%: +3 **Burning** |
| `HotkeyExpansionGrant`, `SpellGrant`, `DodgeActivation` | (unchanged wording, shortened where possible) | +2 hotkey slots / Teaches **Fireball** / Dodge one tile |

`EffectAmountModifierText.NameOf` gets a short noun per `StatModifierTarget` ("damage", "damage taken", "Heal",
"Mana costs", "aura size"...) used here and by the Health window; the long forms stay only where a tooltip explains a
value.

## Phase 1 -- lines become `FormattedText`, with the keyword palette

- `EffectFormatting.FormatEntry` returns `FormattedText` and takes `EffectTextContext`; the grammar table above.
- `ItemComparisonStat.DisplayText` becomes `FormattedText` (Key unchanged, so comparison is unaffected);
  `ActivatableDetailsSections.StatLineText` appends the suffix to it.
- `EffectKeywords` and the new colour names (`Health`, `Mana`, `Magic`; `Energy` → yellow).
- Body-part wording leaves every effect line (it moves to Phase 3); `AdvancedQualifiers` ("Locked Duration") stays.
- Tests: `EffectFormattingTests` rewritten to the new grammar (by `.Text`), plus one per keyword colour (Fire Fan
  orange, Lightning Bolt yellow, a spell with no Damage type purple, Power Attack bold uncoloured, Heal health-green).
  The test that fails on a type-name fallback stays.
- **Built 2026-12-02.** As built: `DamageColorOf` reads the first `Damage.*` tag's colour name (the type's segment, so
  a mod's `Damage.Void` with a `Void` colour name works), else `Magic`; Magic Missile carries `Damage.Energy`, so it is
  yellow until "Advanced damage types" makes it Magic + Energy. A permanent modifier reads "(permanent)". `CostText`
  keeps returning strings (`.Text`) until Phase 2, so the hotbar and inventory hover show the new words uncoloured;
  Item Details' cost lines are coloured. The aura section's "at the source"/"at the edge" lines take the new grammar
  ("+16 Poison (max 16) at the source") until Phase 4 replaces them.
- **Follow-ups after the first in-game check (2026-12-02):** a damage line names its type before "damage" ("27-37
  **fire** damage", only the type coloured; the type is the tag's display name, so Lightning Bolt reads "energy damage";
  physical names none). The aura section's heading row ("● Light aura") is gone in both modes: the grant line above it
  already names the aura in its glow colour, with its size and duration.

## Phase 2 -- costs, prices, and summaries

- **Cost section** lines drop the "To use:" prefix: "**Mana** Drain 3" under the Cost divider. A toggle's lines sit
  under two small labels in the section, "To turn on" and "Every 1s while on" (the labels, not every line, carry the
  timing).
- **`CostText`** returns `FormattedText` in the same words, so the hotbar/sidebar summary and the inventory hover show
  "**Mana** Drain 3" (a toggle: "On: **Mana** Drain 3", "Every 1s: **Mana** Drain 1").
- **`ItemHoverSummary`** drops "Target: Circle" (an implementation word); charges stay.
- **Prices** (`ItemDetailsWindow` beside the gold icon): Simple "Sell: 6g"; Advanced two lines, "Buy: 6g" then
  "Sell: 6g". `BuildIconTextRow` takes several lines, centred against the icon.
- **Authored summaries** (`su` in `Actions.jsonl`/`Items.jsonl`) are rewritten in the same short style with the new
  colour names (e.g. Fire Fan: "A cone of [color=Fire]fire[/color]"), through the Workshop so each is validated.
- **Built 2026-12-02.** As built: the toggle labels are dimmed (`WindowPalette.DimmedLabelTextColor`) and a label
  shows only over lines (`CostText.TurnOnLabel`/`UpkeepLabel`, `ItemComparisonStatExtraction.IsUpkeep`); a cost line's
  comparison Key is unchanged. Summaries were rewritten in the master files directly (only `su` changed), validated by
  the test build's master read rather than the Workshop. Summaries drop amounts a modifier could change (Toxic Strike,
  Toxic Flask) and the upkeep the cost lines already show (Toxic Aura); Magic Missile reads "magic" until "Advanced
  damage types". The Hotkey Expansion Potion's description change waits for Phase 6.

## Phase 3 -- the Activation section: no schematic in Simple, body parts, path

- **Simple mode drops the target schematic** (and an aura section's reach diamond). Its labels become plain lines in
  the Activation section: "Range 10", "Radius 3", "Cone 4", the timing word when it isn't Immediate, cooldown, windup.
  Advanced keeps the schematic and its callouts exactly as today.
- **Body-part line**, both modes, in the Activation section, from the definition's damage, heal and status entries:
  - "Single body part" -- `SingleTarget`, `LowestPercentage`, or a named part (`BodyPartTargeting` Random, Type,
    GroundContact); its tooltip says which rule ("a random part", "the most hurt part", "the feet");
  - "Split between all body parts" -- `BodyPartTargetMode.All` (the amount is computed once and divided).
  A rule that lands the full amount on every part ("To each body part") is out of scope: a later TODO item adds the
  mode and its line.
  One line when every entry agrees; otherwise one per distinct rule, prefixed by its keyword ("**Heal**: Split between
  all body parts"). No line for something with no such entries (a buff, an aura grant).
- **Range tooltip** gains a path line, read from `TargetingSpec.Path` (`TargetPathText`, beside `TimingText`):
  - Placed: "Placed -- appears where you aim; ignoring everything inbetween."
  - Projectile: "Direct -- Flies in a straight line until it hits something." plus the hit count's wording (one hit
    adds nothing; `ProjectileHitCount` N > 1 adds "Passes through up to N-1 creatures.");
  - Lobbed: "Lobbed - Arcs over creatures and obstacles to land where you aimed, but will hit walls."
  Shown in both modes (the range line exists in both once the schematic is gone from Simple).
- **Built 2026-12-02.** As built: Simple's targeting lines come first ("Range 10", "Radius 3", "Splash radius 2",
  "Cone 4", "Wall width 5"), then the timing lines, then the body-part line; Simple shows no cone width, ring inner
  radius or aura radius (the aura's line names its size) and no Activation section at all when it has no lines.
  `BodyPartText` (Presentation/UI) reads nested entries too; a status held on the whole entity adds nothing. A named
  part's tooltip is "Lands on the head." (no fallback wording); Ground contact's is "the feet". `TargetPathText` gives a
  0-hit projectile "Passes over every creature." and every-creature "Passes through every creature." Comparison's
  targeting lines read the Simple words and keep their keys.

## Phase 4 -- auras and toggles

- **The aura line replaces the aura section in Simple.** A held or granted aura is one line, "● Size 3 **Light**
  Aura"; Torch's whole Effects section is that line. Below it, one short line for **every aura effect except a
  TopUpTo status grant**, in the same grammar: Dread's "x4 **Caution** (2s)", the Healing Shrine's "1 **Heal**". A
  TopUpTo grant is summarised by the aura line and not shown in Simple (Toxic Aura and Lava don't list
  "+5 Poison (max 5)"/"each second"); "Each second:" is gone.
- **Toxic Aura** (While on): "**Poison** Immunity", "● Size 4 **Poison** Aura".
- **Advanced** keeps today's aura section (strength at source and edge, the reach, the description) and adds one line,
  "Flat Effect" or "Falloff Effect", with a tooltip:
  - Flat (`AuraMagnitude.Flat` or `AuraFalloff.None`): "Full strength everywhere it reaches."
  - Falloff: "Strongest at its source, weaker toward its edge."
  It replaces `AuraDetailsWindow.StrengthLines` in the section, which said the same at greater length.
- Item Details Comparison keeps its keys (`effect:aura:{id}`), so a compared aura still ranks by strength.
- **Built 2026-12-02.** As built: Simple's aura section is its effect lines alone, straight under the grant line
  (a glow-only aura adds nothing); the TopUpTo filter is Simple's only, so Advanced's "at the source"/"at the edge"
  lines keep every entry. Advanced keeps "Each second:" over the effects. "Flat Effect"/"Falloff Effect"
  (`AuraDetailsWindow.EffectStrengthLine`) shows only for an aura with effects, as the Strength lines did; the
  standalone Aura Details window keeps its Strength lines. The Toxic aura is named "Toxic" since Phase 2, so the
  toggle's line reads "● Size 4 **Toxic** Aura".
- **Follow-ups after the in-game check (2026-12-02):** the strength line ("Strength 16 at the source, 4 at the edge")
  and "Flat Effect"/"Falloff Effect" are gone from Advanced too -- the source and edge lines under "Each second:" say
  more, and flat is the unmarked default. The lines under "Each second:" are indented (`GroupIndent`), as are the
  Cost section's upkeep lines under their label, now "Each second" (`CostText.UpkeepLabel`; another interval reads
  "Every 2s"). A toggle's Effects heading is "Toggle - While On". The aura's description shows in Simple too. The
  Toxic aura's description is "A cloud of toxins. Continuously poisons anyone stuck inside it."

## Phase 5 -- the Health window

- Rows are white; **only keywords are coloured**, through `EffectKeywords` (Health green, Mana blue, Poison green,
  Burning orange, Paralysis yellow...). `GetModifierColor` and the per-status `GetColor` go. Which column a row is in
  already says buff or debuff.
- Modifier rows use the same phrases as Item Details ("+50% **damage**: 12s"), so a buff reads the same where it is
  granted and where it is held. `FormatModifierRow`/`FormatStatusEffectRow`/`FormatImmunityRow` return
  `FormattedText`; `UpdateText` already skips unchanged content.
- **Body-part headers are white** (`BuildDivider` for parts passes `BodyTextColor`); "Buffs"/"Debuffs" keep the header
  colour.
- The status-source popup (`StatusEffectSourcePopup`) and burning lines follow the same rule.
- **Built 2026-12-02.** As built: a modifier row is `EffectFormatting.FormatModifier` (the phrase Item Details' grant
  line uses, now shared) then ": 12s"/": 10m", so the Health window's own wordings are gone -- "50% Poison Resist",
  "+25% damage taken" (was "25% Fire Vulnerability"), "x10 move delay" (the multiplier as applied: magnitude 9; the old
  row printed the raw magnitude), "-25% max Health", and a Burning immunity reads "Burning Immunity" as Item Details
  grants it (was "Fire Immunity"). Status rows colour the glyph (not bold) and the name (bold) in the effect's colour;
  the potion cooldown colours only its glyph. The source popups' body is `FormattedText`
  (`ModifierDisplayFormatting.SourcePopupShowingSeconds`), so the hovered row's keyword keeps its colour there.
- **Follow-ups after the in-game check (2026-12-02):** a status effect's glyph and name are coloured but not bold
  (hard to read bold); immunity and modifier keywords stay bold. A body part's burning line is indented to its bar's
  left edge (`BarIndent`). Every header is white, Buffs and Debuffs included. Each of the two columns lists all its
  rows (status effects, modifiers, immunities, the potion cooldown) in one order (`HealthWindow.ColumnOrder`):
  permanent first, by what they change as the row words it (alphabetical), additive before multiplicative, then by
  amount; a row's height of space; then temporary rows, soonest to end first.

## Phase 6 -- potions are self + lobbed

- Every `Potion` activator in `Items.jsonl` gets `"pa":"Lobbed"`, `MinimumRange` 0, so the player can drink it (aim at
  their own tile) or throw it. Areas, ranges and `MarkedOnly` stay as they are. **No exemptions**: the Hotkey
  Expansion Potion loses its Self/`Caster` targeting and is lobbed like the rest, a range 3 single target.
- **A hotkey expansion works on anyone, differently on the old inventory system.** Lore: NPCs carry the old
  inventory system crawlers used to be stuck with; crawlers have the updated one. NPCs never get hotbar slots, so
  `HotkeyExpansionGrant` on a target without `HotkeyExpansionUnlockComponent` grows its inventory instead: its
  count is added to the target's stack cap.
  - A new `InventoryStackCapacityBonusComponent` (Inventory, Packed, `ExtraStackCount`), added or raised by the grant;
    `InventoryCapacity` reads `MaxNonPlayerStackCount` plus it. An inventory that is already unlimited (the player,
    a shop's `UnlimitedStackCountComponent`) gains nothing.
  - The write goes through Inventory's API (`InventoryCapacity.AddStackCapacity`), keeping dependencies one way:
    if Inventory already depends on Actions, the grant's NPC half is reached through a seam Inventory registers
    rather than Actions naming Inventory.
  - Item Details stays "+5 hotkey slots" (values as used: the player is the user).
  - The description gains a line, through the Workshop: "Behaves strangely when applied to old inventory systems."
  - Admin inspection shows the bonus on the creature.
- A content rule, `PotionTargetingContentValidation` (beside `TargetingContentValidation`), fails a potion that isn't
  Lobbed or can't reach its user's tile, so new ones follow.
- Check in play that aiming a Lobbed path at your own footprint lands on you (a zero-length path) in both modes, and
  that NPC `SelfHeal` still drinks.
- The Workshop's new-item default for a potion becomes the same.
- **Built 2026-12-02.** As built: all 12 master potions and ExampleMod's two are Lobbed; the Hotkey Expansion Potion is
  `SingleTarget` r3 `MarkedOnly`. The seam is `InventoryStackExpansion` (Actions, on `GameModuleContext` and in
  `EffectServices`), which Inventory fills with `InventoryStackGrowth` over `InventoryCapacity.AddStackCapacity` (a
  summing merge on `InventoryStackCapacityBonusComponent`); `InventoryCapacity.StackCapacityOf` (and
  `InventoryView.StackCapacityOf`) is what the transfer rules, the drop handler and a container window's "N/cap" header
  read -- the grid keeps its four rows and scrolls past them. `PotionTargetingContentValidation` also requires a
  `PathEnd` anchor, and runs in the build and in `ContentChecks`. A lobbed potion aimed at its user's tile lands on
  them in both modes (`TargetResolutionTests`), and a goblin out of mana drinks one and heals. The Workshop has no
  new-potion record as such: choosing Potion as an activator starts its targeting thrown
  (`IContentInspectorSource.MemberStart`, `ActivatablePlaceholder.ThrownPotionStart`), ahead of what the old
  activator kept.
- **Follow-ups after the in-game check.** Target mode on the user now keeps the footprint tile aimed at, as it always
  did for anyone else (`TargetResolution.Mark`). A container grid shows no scrollbar until it decides to scroll: 17-20
  cells opened at two rows used to raise one, drop to four columns and keep it.

## Phase 7 -- UI cleanup

- **Opening a menu that is already open** (by hotkey or button): if it is the frontmost window it closes, as today;
  if another window is on top of it, it is brought to the front instead.
- **Item Details and Action Details**: the sprite and the details text line up with the left edge of the header
  line.
- **Timing tooltips** (`TimingText.Tooltip`):
  - Delayed: "Activates after a set windup. Can be cancelled or interrupted."
  - Immediate: "Activates immediately with no windup."
  - Freecast: "Activates immediately while ignoring the action lock."
- **Lava** is written in the fire orange (`Fire`) wherever its name is coloured: the Ring of Lava's lines.
- **Wall of Fire's description** drops its length, which spell scaling changes.
- **Built 2026-12-02.** As built: "on top of it" means a visible window later in its layer overlapping it
  (`UiLayerStack.IsCoveredWithinItsLayer`), read by `WindowLifecycle.Toggle` (Health, Actions, Inventory, Ability
  Scores) and the Diagnostics window's F3; a window beside it doesn't count. The details windows' section dividers span
  the whole row, so their line starts where the sprite and text do. The timing tooltip takes no lock length any more.
  A terrain's name takes its contact's damage colour (`EffectTextNames.TerrainColorOf`), so Lava is Fire.

## Wrap-up

- IMPLEMENTATION-NOTES "Item Details: simple and advanced modes, values as used" gains the grammar and keyword rules;
  CLAUDE.md's Item Details clause ("Effect text is `EffectFormatting.FormatEntry`: one plain sentence per entry") is
  rewritten to "one short line per entry, keyword coloured".
- `TODO` entry, if any, removed.
- **Done 2026-12-02.** The notes and CLAUDE.md are rewritten; no TODO entry was this plan's own (the ones naming it, "Advanced damage types" and "Every crawler gets the updated inventory system", stay open).

## Decisions

- **Keywords are coloured in both modes** (2026-12-02): damage takes its element's colour and is bold in Simple and
  Advanced alike; physical damage is bold with no colour. The modes differ only in which lines they show, never in
  how a line is coloured.
- **"To each body part" is out of scope**: the body-part line shows "Single body part" and "Split between all body
  parts" only; a later TODO item adds the per-part mode and its line.
- **Every potion is lobbed, the Hotkey Expansion Potion included**, and its expansion works on NPCs: unusual
  applications like this are wanted for emergent play.
- **Aura effects in Simple**: every effect except a TopUpTo status grant gets a line.
- **Health text is a lighter tint** of the health bar's full green.
- **TopUpTo wording** (2026-12-02): "+5 **Poison** (max 5)", or "+5 **Poison** (max 5, 10s)" with a duration.
- **Hotkey expansion on NPCs expands their inventory** (2026-12-02): NPCs use the old inventory system and never
  get hotbar slots; the grant adds its count to their stack cap. Other crawlers getting the updated (unlimited)
  inventory is a Low TODO.
- **Path wording** (2026-12-02): the user's own sentences for Placed, Direct and Lobbed (Phase 3).
