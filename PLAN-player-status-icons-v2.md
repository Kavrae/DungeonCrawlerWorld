# Plan: player status icons v2 -- every held effect an icon, one tooltip everywhere

Goal: the HUD row under the player's health and mana bars shows everything the player holds -- status effects, stat
modifiers and immunities -- as icons in a buff row and a debuff row, each with the tooltip the Health window gives
the same effect; that tooltip has the effect's name as its title and a one-sentence description; and every status
effect name, wherever it is written, carries its icon before it, so a player who can't tell the name colours apart
tells the effects apart by icon.

Status: **decisions settled 2026-12-04 (see "Decisions"); Phase 1 built and checked 2026-12-04; Phase 2 built 2026-12-04; Phase 3 built and checked 2026-12-04; wrap-up done -- complete 2026-12-04.** Replaces TODO "Player status icons v2"
(Game, High) and "Vertical status effect list under HP and mana" (Medium), which decision 1 retires.

## Where it stands today

- **The HUD row** is `PlayerStatusEffectsContent` (Presentation/UI/Content), one `IElementContent` in a fixed-size
  window (`Size`: one icon tall, the health bar's width) placed by `HudChrome.PlayerStatusEffectsPosition`. It draws
  one icon per active status effect type (`StatusEffectQueries.GetActiveEffectTypes`) -- a white tile, 1px black
  border, the display's glyph (`IStatusEffectDisplay.Glyph`: Burning 🔥, Poison ☠, Paralysis ⚡) in a colour from its
  own switch (`GetColor`) -- then the potion cooldown (the Health Potion's glyph). Stack counts and the cooldown's
  seconds are drawn *below* the icon, hanging past the window (`HudChrome.StatusEffectCountClearance` keeps the
  inspection window clear of them). No stat modifiers, no immunities. Hover is hit-tested by hand
  (`HoveredIconIndex`) and shown through `TooltipController.Show` with no title.
- **Polarity.** `StatusEffectTypeFacts.PolarityOf` (Game) says every status effect is a Debuff today;
  `StatModifierComponent.Polarity` is per modifier; an immunity is always a buff (the Health window lists it under
  Buffs).
- **The Health window** (`HealthWindow`) lists buff status effects, buff modifiers and immunities under Buffs, debuff
  status effects, the potion cooldown and debuff modifiers under Debuffs, one row per modifier instance (ability-score
  targets left to the Ability Score window). Its row popups: a status effect's is `StatusEffectSourcePopup`, a
  modifier's `ModifierDisplayFormatting.SourcePopupShowingSeconds`, an immunity's `BuildImmunitySourcesPopup` (line,
  `EffectFormatting.DescribeImmunity`, one row per source with its time left). None has a title.
- **Lines.** `EffectFormatting.FormatStatusEffect` / `FormatHeldStatusEffect` / `FormatModifier` / `FormatImmunity`
  are the one wording, shared by Item Details, Action Details, the Actions window (through `FormatEntry`) and the
  Health window. Name colours are `EffectKeywords.StatusColorOf` / `ModifierColorOf` / `ImmunityColorOf`.
- **What's missing to draw an icon** for anything but a status effect: a `StatModifierComponent` has no glyph, and a
  damage type has none either (an immunity to Physical or Energy stops no status effect, so it has nothing to borrow).
- **Tooltips can take a title**: `TooltipController.Show(..., titleText:)` and the tooltip chrome already show one.
- **Text can hold a glyph**: the HUD already draws the status glyphs through `FontService` fonts, whose families carry
  fallback faces, so a glyph run inside a `FormattedText` line draws in the same pass (to be confirmed for every font
  the lines use, Phase 1).

## Rules for every phase

- **One table per question.** What icon an effect shows, what colour it is, and the sentence that describes it are each
  answered in one place, read by the HUD, the Health window, the details views and their tooltips alike. No view keeps
  its own switch (`PlayerStatusEffectsContent.GetColor` goes).
- **One tooltip builder.** A held status effect, modifier or immunity's tooltip is built by one function from what is
  held (`HeldEffectTooltip`, below); the HUD icon and the Health window row call it with the same key, so they can't
  differ. A grant's line in Item Details carries the same title and description (no source or time: nothing is held).
- **Built when it changes, never per frame** (CLAUDE.md "Text is built when what it shows changes"): icon lists, counts
  and tooltips are keyed on what they show (`KeyedCache`), durations at whole seconds.
- **Presentation reads through views.** Anything the HUD needs that a view doesn't hand out yet (the player's modifiers
  and immunities) is a method on `StatModifierView` / `HealthView`, never a pool.
- Every phase ends with an in-game check list and stops for it.

## Phase 1 -- the icon and description tables

- **`HeldEffectIcons`** (Presentation/UI): the icon of a status effect (its display's glyph, its `StatusColorOf`
  colour), of a damage type (a new glyph per built-in type under `Damage`, coloured by `DamageTypeColorOf`; a type
  with no glyph of its own takes its nearest ancestor's), of a modifier (decision 2) and of an immunity (its first
  status effect's icon, else its first damage type's, with the strike-through flag set). Each icon is a value
  (`HeldEffectIcon`: glyph, colour, `IsStruckThrough`) a renderer draws; the colour table replaces
  `PlayerStatusEffectsContent.GetColor` and the potion cooldown's icon moves here too.
- **Descriptions** (decision 3 says where): one sentence per status effect ("Takes fire damage every second, a stack
  burning off each time."), per modifier target and polarity ("Deals more damage." / "Takes less fire damage." with
  the condition tag folded in), and an immunity's what-it-stops lines (`DescribeImmunity`, unchanged).
- **The glyph before every status effect name**: `EffectFormatting.FormatStatusEffect` prepends the effect's glyph, in
  its colour and not bold, then a space -- one change that reaches Item Details, Action Details, the Actions window,
  the Health window and every tooltip built from those lines. `EffectFormattingTests` pins it; text compared by `.Text`
  (search, sort, compare keys) gains the glyph, so the comparison keys (`effect:status:...`) are checked to still use
  the type, not the text.
- Check every font the lines are drawn in renders 🔥 ☠ ⚡ and the new damage glyphs (a missing glyph is a box, never a
  crash); pick glyphs the fallback face holds.

**As built:** a status effect's glyph moved from each display (`IStatusEffectDisplay.Glyph`, the modules' `Glyph`
constants) to `StatusEffectTypeFacts.GlyphOf`, beside `DescriptionOf`; `HeldEffectIcons` (icon, `HeldEffectIconMark`)
and `EffectFormatting.DescribeStatusEffect`/`DescribeModifier` (by whether the magnitude raises or lowers what it
changes) are the tables; `EffectFormatting.AppendStatusEffectName` writes every status name (lines, `DescribeImmunity`'s
list, `BodyPartText`), its glyph never bold; floating text reads its glyph and sprite name from `HeldEffectIcons`. The
HUD tile turned dark (panel colour, grey border) so the icon reads in its name's colour, as the Health window's text
does. Every glyph is in Symbola-Emoji.ttf, the family's fallback (checked against each font's cmap).

**Check in game:** Item Details for Fireball, the Poison and Paralysis items, Action Details, the Actions window and
the Health window all show the glyph before Burning / Poison / Paralysis, in the name's colour.

## Phase 2 -- one tooltip, with a title and a description

- **`HeldEffectTooltip`** (Presentation/UI, beside `StatusEffectSourcePopup`, which it absorbs): built from a key
  naming a held status effect, modifier group or immunity on an entity, it returns the title (the effect's name, in
  its colour, with its icon), the body (its line, its description, its time left) and the rows (source and cause; an
  immunity's, and a HUD modifier group's, one row per source with its own amount and time left), with **an empty
  line between the body and the source rows** (decision 7). `TooltipController.Show` is called with the title wherever
  it is shown.
- The Health window's three popups become calls to it (`SourcePopupKey` keys it); `ModifierDisplayFormatting`'s popup
  stays for the Ability Score window, which isn't in scope.
- A status effect's or immunity's grant line in Item Details / Action Details takes the same title and description as
  its tooltip (an immunity's already carries `DescribeImmunity`).

**Check in game:** hover a Poison row, a buff modifier row and an immunity row in the Health window: a titled tooltip
with the line, the sentence, the source and the time left; the same Poison grant hovered in Item Details shows the same
title and sentence.

**As built:** `HeldEffectTooltip` returns a `HeldEffectTooltipContent` (title, body, rows); `StatusEffectSourcePopup`
is gone. An element names its tooltip's title with `Element.TooltipTitle` (UIEngine, beside `TooltipText`), which
`UiInputController` passes to the tooltip, so Item Details' lines take one through `ItemComparisonStat.TooltipTitle`:
status grants and removals, modifier grants and immunity grants are titled and described. The empty line before the
sources is `ModifierDisplayFormatting.BeforeSourceRows`, so the Ability Score window's popups have it too. An
unconditioned resist is titled "Damage Resist".

**Phase 2 review changes (2026-12-04):**
- A held effect's tooltip is titled by its row without the duration ("5 ☠ Poison", "+2 🗡 Damage", "50% 🛡 Fire Resist",
  "🔥 Fire Immunity"), and its body is the description, the time left, an empty line, then the sources.
- Row and title come from the same `EffectFormatting` call. Every modifier line has its icon's glyph and a name with
  every word capitalised (`ModifierNameOf`), and every immunity line has its icon's glyph. Item Details grant lines
  follow the same rule.
- The potion cooldown has a tooltip in the Health window and on the HUD (`HeldEffectTooltip.PotionCooldown`).
- Every tooltip has a white exterior glow (`WindowPalette.TooltipGlow`).
- A Burning or Poison tick deals at least 1 however far resistances reduce it
  (`HealthDamage.MinimumStatusEffectTickDamage`); only an immunity stops one. A damage-taken modifier's description
  says when it reaches status effects (`StatusEffectTypeFacts.DamageTypeOf`): "Takes less fire damage, including status effects (min 1)."
- The damage type Poison deals is Toxic (`Damage.Toxic`, colour `Toxic`), so the type and the status effect have
  different names: Burning deals Fire, Poison deals Toxic. The immunity to both is Toxic. The tick systems read
  their damage type from `StatusEffectTypeFacts.DamageTypeOf`.
- Heal received notes that it includes regeneration. Mana received does not change mana regeneration, so it says
  nothing about it.
- Caution and Aggression read "Is more likely to choose a … action". Aura modifiers name the holder's auras ("Its
  auras", "Auras it carries").
- Targeting, timing, cooldown, casts and charges lines in Item Details and Action Details are titled ("Lobbed 3",
  "Splash 2", "Timing: Immediate", "Cooldown: 3s") over a sentence saying what the value means.

## Phase 3 -- the HUD shows everything held, in two rows

- **What it reads**: the player's status effects (as now), modifiers other than ability-score ones (decision 5, as
  the Health window leaves them out) grouped by target, condition tag and polarity whatever their source
  (decision 4: one icon, its tooltip a row per source), immunities (one per immunity, as the Health window lists
  them), and the potion cooldown, each turned into an entry
  (`HudHeldEffect`: icon, count or seconds, polarity, the tooltip key). Built in `Update` only when what is held
  changes (a signature list, as `HealthWindow` keeps), counts and seconds refreshed in place.
- **Layout**: buffs on the top row and debuffs on the bottom; with no buffs, the debuffs take the top row. Order within
  a row: status effects, then modifiers, then immunities (buffs) / the potion cooldown (debuffs); permanent before
  temporary, as the Health window orders. A row that overflows the bar's width ends with a "+N" tile whose tooltip
  lists the rest (one line each).
- **Counts move onto the icon**: a stack count or the cooldown's seconds is a badge in the icon's bottom-right corner
  (`ContrastTextRenderer`, the inventory's quantity badge convention), so nothing hangs below a row and
  `StatusEffectCountClearance` goes.
- **Immunities** draw their icon with a red diagonal line across it, corner to corner (`FillRectangle` steps or a
  rotated quad through the batch -- whichever stays one pass).
- **Each icon is an element** (a pooled `IconElement` child per entry, its tooltip through the element's own tooltip
  path) rather than a hand hit-test, if the tooltip path can carry a title and rows; otherwise the content keeps one
  hit-test, extended to two rows. Decided in the phase, reported.
- **`HudChrome`**: the window is always two rows tall (decision 6), and `InspectionWindowPosition` is placed from that
  height, about 20px further down than the current gap would put it (`InspectionWindowGap` 8 -> 28, measured from the
  bottom row's edge now that `StatusEffectCountClearance` is gone), so it doesn't crowd the icon rows (decision 8).
- `PlayerStatusEffectsContentTests` cover: two rows, debuffs moving up with no buffs, grouping, the immunity flag, the
  overflow tile, and a hover showing the titled tooltip (through a real `UiInputController`, as now).

**As built:** the content keeps one hit-test, extended to two rows, rather than an element per icon: the tooltip path
already takes a title and rows (`TooltipController.Show`), and an element per icon would have added pooling for no
gain. Each icon is a `HudHeldEffect`; the rows are regrouped and reordered only when a signature of what is held (every
held effect without its time left) changes, and badges refresh in place. Order follows the Health window's
`ColumnOrder` (temporary ones soonest-ending first), so Paralysis can sit before Poison. A modifier group's tooltip is
its lone member's Health window tooltip, or for several `HeldEffectTooltip.ModifierGroup`: the name as title
("🛡 Fire Resist"), the description, then one row per source with its own amount and time left
(`EffectFormatting.ModifierAmountOf`). A modifier group has no badge (a source count read like an amount). A modifier's
polarity is a small ▲ (Positive) or ▼ (Negative) in the icon's top-right corner; an immunity's strike is a red line of
2px squares, bottom-left to top-right, in the same pass. The "+N" tile's tooltip is titled "N more", one title per
line. The inspection window's top gap is its own constant (`HudChrome.HeldEffectsToInspectionWindowGap`, 28);
`InspectionWindowGap` (8) still spaces it from the hotbar. The badge font is `GameFontChrome.PlayerStatusBadgeFontFraction`
(0.55, was the countdown's 0.6), the arrow's `PlayerStatusMarkFontFraction` (0.45). Icons are 24px (`PlayerStatusEffectsContent.IconSize`), 11 to a row. An unconditioned damage-taken modifier reads "Takes less damage, including status effects (min 1)." The player's temporary built-in Fire immunity is gone.

**Check in game:** drink a Vial of Warding and a Draught of Dampening (immunities, struck through, top row), stand in
lava (Burning with a count, bottom row) and on Holy Ground (a buff modifier, top row), take Poison with no buff (it sits
on the top row), drink a potion (cooldown seconds); hover each.

## Wrap-up

- TODO: remove "Player status icons v2" and "Vertical status effect list under HP and mana".
- CLAUDE.md (Presentation): the icon and description tables and the one tooltip builder.
- IMPLEMENTATION-NOTES: "Held effect icons and tooltips".

## Decisions

Settled 2026-12-04:

1. **Two rows**, counts as corner badges; the vertical list is not built.
2. **A modifier's icon is derived** from its target group, coloured by `ModifierColorOf`, with an arrow for polarity.
3. **Status effect descriptions live in `StatusEffectTypeFacts`** (Game); modifier descriptions in Presentation.
4. **Modifiers share an icon by target, condition tag and polarity, from any source**; the tooltip lists each source.
5. **Ability-score modifiers stay off the HUD**, as in the Health window (the Ability Score window shows them).
6. **The HUD is always two rows tall**; the inspection window never moves.
7. **Tooltips put an empty line before the sources** (the source and cause rows, or an immunity's or modifier group's
   row per source).
8. **The inspection window sits about 20px lower** below the icon rows.

### The options as asked

1. **Layout: two rows or a vertical list.** Two rows (buffs over debuffs) keep the HUD compact and match the TODO;
   the vertical list (icon, then number and name, one row per effect) has room for every count but grows downward
   into the inspection window as effects pile up. *Recommended: two rows, counts as corner badges.*
2. **A modifier's icon.** Derived from what it changes (one glyph per target group -- damage, health, mana, crit,
   speed/lock, durations, ability score, behaviour -- coloured by `ModifierColorOf`, with an up or down arrow for
   polarity), or named by the grant (a new optional content field on `StatModifierGrant`, falling back to the derived
   one). *Recommended: derived now; a grant-named icon when content wants one.*
3. **Where the status effect descriptions live.** In Game's `StatusEffectTypeFacts` (beside name and polarity, so the
   Workshop's inspector can show it) or in Presentation beside the icon table. *Recommended: `StatusEffectTypeFacts`;
   modifier descriptions stay in Presentation, built from target, polarity and condition tag.*
4. **Which modifiers share an icon.** Same source and same target and condition tag (Holy Ground's two refreshes are
   one icon) -- or same target and condition tag from any source (fewer icons, the tooltip listing each source).
   *Recommended: same source, target and condition tag, as the TODO says ("from one source ... as stacks do").*
5. **Ability-score modifiers on the HUD.** The Health window leaves them to the Ability Score window. *Recommended:
   show them on the HUD (it is the at-a-glance view of everything held); the Health window keeps leaving them out.*
6. **The HUD's height.** Always two rows tall (the inspection window never moves), or one row that grows to two when
   both buffs and debuffs are held (the inspection window moving with it). *Recommended: always two rows.*
