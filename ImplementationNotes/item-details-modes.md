# Item Details: simple and advanced modes, values as used

**Modes:**
- Item Details starts each session in the player's Default Item Mode setting, **Simple** unless changed, and the mode button on the name row switches it to **Advanced**. The button
  is labelled with the mode it switches to.
- The choice is `ShellServices.DetailsMode` (`ItemDetailsModeSetting`), shared by both Item Details popups and Action Details
  for the session. Switching it never changes the setting; changing the setting switches it.
- The Comparison window has both modes: its own mode button reads and switches the same setting, and both sides follow
  it.
- The Workshop's details are always advanced.
- Simple leaves out:
  - Shape, Range and Area Size, which the grid shows;
  - Immediate timing (Delayed and Freecast show as one word);
  - body parts, "Locked Duration", the aura's edge strength and description;
  - every change after a value.
- The mode decides which sections and rows show, never which tooltips: a row shown in both carries the same tooltip,
  breakdown included.

**Wording** (2026-12-02). Every effect is one short
line, its keyword coloured, from `EffectFormatting.FormatEntry(entry, EffectTextContext)` (names, mode and previews, one
record so a new input widens no call site):
- Lines are `FormattedText`, built with `FormattedTextBuilder`, never strings with markup; search, sort, comparison
  keys and tests read `.Text`. No view words an effect itself: costs (`CostText`), the hover and hotbar summaries and
  the Health window's modifier and status rows use the same phrases.
- **Colour the keyword, not the line**, in both modes: body text stays white, the word saying *what* ("fire damage",
  "Heal", "Mana", "Burning", "Caution", "Lava") is bold in its colour. The palette is one table, `EffectKeywords`:
  Health (`HealthBarPalette.TextColor`, a lighter tint of the full bar), Mana (the mana bar's full colour), Fire,
  Poison, Energy, Lightning (yellow, apart from Mana), Blast, Magic (light purple); physical damage and a modifier's subject are bold
  with no colour; an aura's name and dot take its glow colour; a terrain its contact's damage colour
  (`EffectTextNames.TerrainColorOf`). Every colour is also a markup name (`GameTextColorNames`).
- **A damage keyword's colour is its portion's type** (`EffectKeywords.DamageTypeColorOf`), never guessed from a
  definition's tags: **a hit is one line per damage type** ("12-15 **magic** damage", "8-10 **energy** damage"), each with
  its own amounts as used, breakdown and change, and no total line (`ItemComparisonStatExtraction.AddDamageStats`);
  a comparison sets a type's line against the same type's (`effect:damage:Damage.Fire`). A portion's flat damage is
  one amount unless it is a range (`DamagePortion`: either end may be left out; a minimum alone or a
  maximum alone is one amount, equal ends too; a minimum of 0 or more with a higher maximum is a range, and a minimum
  above its maximum fails the record), and one
  amount stays one with a bonus: "4 damage", its tooltip "Base: 2" and the bonus. Plain Physical is "4 damage"; a physical subtype is named, bold with no colour (white): "4 blunt
  damage". Where one line must hold the hit (a chained effect, a cost) the
  type lines are joined by ", " (`EffectFormatting.FormatEntry`). What is coloured by damage it deals -- a spell taught,
  a terrain -- takes its first hit's first type (`EffectKeywords.FirstDamageColorOf`); an immunity its first damage
  type, else its first status effect; Paralysis is Lightning.
- Shapes: "12-16 **fire** damage", "20% **Heal**", "**Mana** Drain 3", "+5 **Burning** (10s)", "+5 **Poison** (max 5)",
  "**Poison** Immunity (5m)", "+50% **damage** (10s)", "No **spells** (2s)", "● Size 3 **Light** Aura",
  "Ground becomes **Lava**", "25%: +3 **Burning**". A duration is a parenthesised suffix; a held grant shows none.
- Simple says what, Advanced adds how (body-part rules other than the body-part line, flat versus falloff, the target
  schematic, breakdowns); the advanced change suffix keeps its green and red.
- An entry with no case prints its type name, and `EffectFormattingTests` fails any built-in record that does.
- `EffectTextNames` carries tags (with plural names, `GameplayTagRegistry.GetPluralDisplayName`), terrain, status
  tick lengths (`IStatusEffectDisplay.FramesPerDurationTick`), modifier sources and items. Each is optional, with a
  raw-name fallback, so the hover and hotbar summaries need none of them.
- There is no "Stackable" line: nothing stacks with itself ("Buffs from one definition never stack").

**Values as used.** The player is the source and the target has no modifiers:
- Each entry works out its own amounts with `IEffectEntry.PreviewAmounts`, beside `Apply` and through the same
  helpers.
- While previewing, `EffectContext.AmountPreview` is set. `StatModifierMath.GetEffectiveValue` and
  `AbilityScoreTagBonus.Compute` then record each step they fold in as a `ValueContribution`, and `EffectDurations`
  records a scroll's multiplier.
- A percentage of the target's maximum keeps only its multipliers (`EffectAmountPreview.EndFraction`).
- `GameViews.ActivationPreviews` runs a preview for the player (`Preview`), for an aura at a strength (`PreviewAura`,
  through `AuraDefinition.MagnitudeAt`, the tick's own rule) and gives a change stamp, so Item Details rebuilds only
  when the player's modifiers or ability scores change.
- Advanced mode shows a changed value's change after it, "(+7)" or "(x2)", green for a rise and red for a fall,
  in the same formatted line (`LineStyle`, `ActivatableDetailsSections.AddStatLine`).
- Its tooltip is "Base" and each step, with no total, which the line already shows; a damage range changed by the same steps is one list, "Base: 10-14" then each step (`PreviewedValueText`).

**Comparison.** The compared side shows its difference from the baseline in both directions ("(+25%)", "(-3s)", in
its `StatUnit`), and a mark column holds a green plus or a red minus beside it; the baseline is plain (see
"Comparison window").

**Sections, top to bottom:**
- the name, with the buttons top-right;
- "Active", the blocker and "Cooling down";
- Effects, each `AuraSourceGrant` followed by its aura's section: a heading, "Each second" at the grant's strength,
  the reach as a diamond shaded by falloff, and in advanced mode the source and edge strengths, the strength rules,
  the edge's effects and the description;
- Cost;
- Activation (a toggle has no grid or targeting lines);
- Resources (a wand's charges);
- Opens into (`ItemFactsText.Contents`);
- the description;
- the gold row ("Sell price", or "Buy price, sell price"; the open shop's flat prices through
  `IItemShopPricingSource.ReferencePricesFor`, else `GoldValue`);
- the Shop section;
- the restrictions (`ItemRestrictions.Of`, today only "Untradable");
- the tags.

**One screen.** Every built-in item fits a 1600x900 window with about half to spare (tallest 456 px). Every built-in
comparable pair, in both modes, fits the Comparison window's budget below the shrunk grid windows (see "Comparison
window").
