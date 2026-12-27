# Held effect icons

## Held effect icons and tooltips (2026-12-04)

Everything an entity holds -- a status effect, a stat modifier, an immunity, the
potion cooldown -- is drawn and described from one answer per question, so the Health window, the HUD and the details
views can't disagree.

- **Icons.** `HeldEffectIcons` gives a `HeldEffectIcon` (sprite, glyph, colour name, `HeldEffectIconMark`):
  - each built-in damage type has a sprite (`PresentationSpriteIds.FireDamage`, ...) and a glyph, and a type with none
    takes its nearest ancestor's (Slashing takes Physical's). A mod's type with neither shows only its name, never "?";
  - a status effect takes the sprite of the damage type its ticks deal, so Burning is Fire's and Poison is Toxic's.
    Paralysis has a sprite of its own. The glyph is Game's `StatusEffectTypeFacts.GlyphOf`, in `EffectKeywords.StatusColorOf`;
  - a modifier's sprite and glyph are derived from its target group; the glyph is coloured by its condition's damage type
    or its target, and either is marked Buff or Debuff. Every built-in group has a sprite (`ModifierSpriteOf`). A
    sprite keeps its own colours, so on the HUD a modifier limited to a damage type also carries that type's icon in its
    bottom-left corner (`HudHeldEffect.ConditionIcon`); text already writes it after the modifier's;
  - an immunity shows what it stops (its first damage type, else its first status effect), inside a shield on the HUD
    and alone in text, where it would be too small to read.
  Every glyph is in Symbola-Emoji.ttf, the font family's fallback. A glyph is never bold: the bold face has no fallback.
- **Names and descriptions.** Every status effect and damage type is written with its icon first, wherever it is named:
  lines, titles, tooltips, conditions and sources (`EffectFormatting.AppendStatusEffectName`, `AppendDamageTypeName`; both
  through `AppendIcon`, the one place an icon is written into text). Plain Physical stays unnamed but is marked
  ("4 ⚔ damage"), because its keyword has no colour.
- **Authored text gets its icons by itself** (`AuthoredText`): a word in a summary or description that names a damage type
  or status effect, in that name's own colour, has its icon put before it. Both must match, so `[color=Fire]lava[/color]`
  and a plain "fire" have none, and no record names an icon. The Workshop's previews show them too.
- **Paralysis** holds the action lock, so a Freecast action or item
  still works while paralysed -- deliberately, as a quality-of-life rule, and its description says so. Paralysis holds
  the entity in place (`ActionLockGate.HoldInPlace`, `ActionLockComponent.HeldInPlaceUntilFrame`): until the hold ends
  no lock it is given ends sooner, so Dodge's `CancelsWindup` frees nothing; a dodge takes no step
  (`PlayerCommands.CanStepToward` is false and a used dodge's step is dropped), so an armed Dodge offers only the
  player's footprint, its WASD hints are gone and the keys don't confirm it -- the player dodges where it stands.
  A hold never shortens a lock already running past its end. Being held interrupts the entity as a Stagger does -- one
  event, `EntityInterruptedEvent` with its `InterruptionCause`: ActionsModule cancels its windup, keeping the lock, and
  PlayerCommands drops the player's buffered command. Under a hold, `ActionLockComponent.UnlockedWithoutHoldAtFrame`
  keeps the lock as it would be without it (the one running when the hold began, then any `Lock` or `Release` given
  during it); curing Paralysis (`StatusEffectRemoval`, at its `now`, through the applier's `removed` hook:
  `ParalysisEffects.Cure`) ends the hold and puts that lock back (`ActionLockGate.EndHold`), keeping one running past it.
  A status effect's description is `StatusEffectTypeFacts.DescriptionOf`; a modifier's is `DescribeModifier`, worded by
  whether the magnitude raises or lowers what it changes; an immunity's is `DescribeImmunity`.
- **One tooltip.** `HeldEffectTooltip` builds every held effect's tooltip: its Health window row without the duration as
  the title ("3 ☠ Poison", "+2 🗡 Damage", "🔥 Fire Immunity", "Potion Cooldown"), then the description, the time left,
  an empty line, and the sources as rows. The row and the title come from the same `EffectFormatting` call. Item Details
  grant lines carry the same title and description, with no time or source. Every tooltip has a white exterior glow
  (`WindowPalette.TooltipGlow`); buttons keep their plain tooltips.
- **The HUD** (`PlayerStatusEffectsContent`) is always two rows tall: buffs on top, debuffs below, and the debuffs on
  top while no buff is held. Within a row the order is status effects, modifiers, then immunities or the potion
  cooldown, each in the Health window's `ColumnOrder` (permanent before temporary, then alphabetical -- never by time
  left, so nothing shuffles as it runs down). Modifiers share an icon by target, operation, condition and polarity
  from any source (`HudHeldEffect.IsGroupOf`); several in one icon get `HeldEffectTooltip.ModifierGroup`, a row per source with its own
  amount and time left. Stacks above one and the cooldown's seconds are a corner badge. A row past its width ends in a
  "+N" tile whose tooltip lists the rest. The rows are regrouped only when a signature of what is held changes; badges
  refresh in place. One hit-test covers both rows -- the tooltip path already takes a title and rows, so no element per
  icon. Icons are 24 px, each drawn from its sprite where the manifest has one (`HeldEffectIcon.SpriteId`, through
  `SpriteOrGlyphRenderer.DrawSmall`, as floating text's are), else its glyph; badge text is a `KeyedCache` per icon slot.
- **Status effect damage.** A status effect deals its own damage type (`StatusEffectTypeFacts.DamageTypeOf`: Burning
  Fire, Poison Toxic -- the type was renamed from Poison so the two read apart), read by the tick systems. Resistances
  reduce a tick once, through the same IncomingDamage path as any hit, and never below
  `HealthDamage.MinimumStatusEffectTickDamage` (1, the tick's total); only an immunity stops it. A damage-taken modifier
  that reaches a status effect's type says so: "Takes less fire damage, including status effects (min 1)."

## HealthWindow

Red-heart `Button` (`HealthWindowController`) opens
`HealthWindow`: three columns -- the body parts (one bar per part, modifier-effective current/max,
with that part's burning line; no header, the window's title says Health), then Buffs (buff
modifiers, immunities) and Debuffs, each under an always-shown header (status effects, the potion cooldown, then debuff modifiers; each effect has its own
duration formula -- no shared "remaining" field exists).
`WindowLifecycle<T>` (renamed from `WindowSlot<T>`) now shared by 3 window-toggle consumers. Not done:
Vital/disabled state per part not shown; parts list in pool order, not anatomical position.
