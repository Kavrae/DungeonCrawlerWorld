# The inspector offers only valid choices (2026-12-26)

- **A list and its check are one rule.** A targeting, timing, activator or held-spell rule returns `ContentRuleProblem(FieldKey, Message)`:
  the field it blames and the sentence. The build, `ContentChecks` and `ModValidation` use the message. The inspector offers a
  value when the same rule, run with that value in place, doesn't blame that field (`IContentInspectorSource.Offers` over a
  `ContentInspectorPlace`; the game's answers are `GameChoiceRules` and `ActivatableRecordRules`, which only call rules in Game).
- **A rule blames the field that follows, never the one that leads.** Filtering both sides of a two-field rule locks them: a new action is
  Self on the caster, SingleTarget isn't allowed on the caster and PathEnd isn't allowed with Self, so neither could ever be
  changed. The order: Activator, Toggle and Tags; Path; Shape; Anchor; Targeting modes and Path walls; the rest. The inspector
  shows them in it, so a leader is above what it limits.
  - Self with SingleTarget blames Shape (no anchor suits both), as does Self on a potion and SingleTarget on a toggle.
  - `ActivatableRecordRulesTests` walks every targeting through offered values alone, for each kind of use: every valid one can be
    reached from every other. It is what catches a locked pair.
- **A leader never changes a follower.** The follower stays in error, its list holding what fixes it, until the user chooses.
- **A refused value already held stays in its list, not greyed,** with its error: a greyed tag or flag couldn't be unticked.
- **Whatever can't be decoded is refused nothing:** everything is offered. So is a held spell whose action doesn't decode: the
  table holds only a stand-in for it (`FailsToDecode`). A rule runs on the smallest object that decodes (the
  `TargetingSpec` or `ActionTiming` alone), so a half-filled record still gets short lists.
- **Add leaves a new entry unfinished** (a DirectDamage with no portions, in error): a value the user must choose is never filled in.
- **An aura's or terrain's effects list only entries they can hold,** by entry type. Only the record's own entries: one nested in a
  `ChainedEffect` isn't limited, as the checks have it.
- **References**: a scroll's or wand's Spell lists only what it can cast (`HeldSpellContentValidation`), over the Actions table as edited,
  and Select on the Actions tab is disabled with the same reason (`ContentReferencePick.RefusalOf`).
- **Which activators actions and items may have is a rule** (`ActivatorContentValidation`), for mods too.

## Fields nothing reads

- **Hidden, unless they hold a value**, whose row stays, in error, with Remove: otherwise the error has no row. A default written out
  counts as no value (`ContentSchema.HoldsMoreThanDefault`).
- **On one enum field beside it**: `ContentField.ReadWhen`, followed by the reader, `ContentSchemaValidation` and the inspector.
  **On more, or on the record**: `UnreadKeys`, from the predicate the check uses (`TargetingContentValidation.UnreadKeysOf`, a wand's or
  scroll's own effects, an item's toggle, `TakesDuration`, a terrain's aura grant).
- An aura's light extension is hidden without a check (`IsFieldShown`): held but unused, it is harmless.
- **Either-or pairs are one stored choice and its value**, never two rival fields: cooldown, stat modifier duration, body part. A
  single optional number, whose label says what blank means, was left alone. The old forms have no reader.
- **Definitions made in code** can still hold what no record can. The writer leaves out what nothing would read (a body part beside another
  target mode, a fallback on a part with no type), so what is saved reads back. A timing with both cooldowns is refused
  (`ActivatorContentValidation`): both would apply in play.
- Two settings the checks had let through are refused: `TargetModeAffects` on a ground-only spec, and a minimum range on a shape
  with no size placed around the caster (on Self, a minimum of 1 left out the caster's own tile).

## The rows

- After an edit `Refresh` compares what the lists offer and which fields show with what the rows were built for, and rebuilds only
  on a difference, **never while a list is open**: ticking several tags keeps the tag list open.

## Left as errors

- Rules about amounts or several values: a dodge's range, a minimum range past the maximum, one aura or modifier granted twice, a
  toggle holding what it can't take back.
- A terrain's contact fields when no effect is a contact: that depends on entries nested anywhere.
- Paste, Duplicate, mods and JSON edited by hand bring in anything, checked as before.
- Nothing says why a choice is missing from a list. If that confuses, a line in the field's tooltip ("Limited by: Toggle") is
  the small fix.
