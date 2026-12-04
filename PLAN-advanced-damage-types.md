# Plan: advanced damage types -- a hit split by type

Goal: every point of damage has exactly one type, a hit may carry several, and everything that reacts to a type --
immunity, resistance, vulnerability, a buff to outgoing damage -- reacts to that type's share of the hit and nothing
else. Magic Missile's 5 damage can be 3 Magic and 2 Energy: Energy immunity stops the 2, 20% Magic resistance takes
20% off the 3, and the target loses 2.4.

Status: **decisions settled 2026-12-03; Phases 1-3 built and checked in game 2026-12-04 (the rest went to TODO "Player status icons v2"); Phases 4-5 built and checked in game 2026-12-04; wrap-up done 2026-12-04 -- complete.** Replaces the TODO item "Advanced damage types" (Game,
High), with the changes asked for on 2026-12-02 and 2026-12-03: damage is set per type rather than a hit being every
type at once; immunities are named and cover damage types and status effects together; the striped keyword colour
is dropped because each type gets its own line; Lightning is its own type and Energy is raw, non-elemental and rare.

## Where damage comes from today

- **One amount, typed by the definition's tags.** `DirectDamage(MinFlatDamage, MaxFlatDamage, PercentageDamage,
  BodyPart, BodyPartTargetMode)` carries no type. What type a hit is is the using definition's tags
  (`EffectContext.ActivatorTags`): Fireball is `Damage.Fire`, Magic Missile and Lightning Bolt `Damage.Energy`; a
  definition with no `Damage.*` tag is physical by fallback.
- **Every modifier sees every tag.** `StatModifierComponent.ConditionTag` is matched, parent-aware, against the whole
  activation's tags (`StatModifierMath.GetEffectiveValue(..., activeTags)`), Outgoing in `DirectDamage.ScaleBySource`
  and Incoming at `HealthDamage.IncomingDamageOf` (Simple and both Complex paths). So a definition tagged Fire and
  Energy would take a Fire resistance and an Energy resistance on its whole amount, and multiplicative magnitudes sum:
  50% + 50% would be 100%.
- **DoTs and contacts** pass their own one-tag set: Burning `[Damage.Fire]`, Poison `[Damage.Poison]`, lava's contact
  its `TerrainContact.Tags`.
- **Immunity is per status effect only**: `StatusEffectImmunityComponent` (Multi pool, a `StatusEffectType`, expiry,
  held-grant key), `StatusEffectImmunityEffects`, `StatusEffectImmunityExpirySystem`, `StatusEffectImmunityGrant`,
  checked by each status's `ApplyStacks` (`StatusEffectImmunity.IsImmune`), shown by `HealthView`/`HealthWindow`,
  logged through `StatusEffectImmunityBlockedEvent`. Holders: Ghost (Burning, Poison), shrines (Burning, Poison,
  Paralysis), Shop and Treasure Chest (Poison, Paralysis), Toxic Aura (Poison, held), Vial of Warding (Burning,
  Poison, 10 min), Cure Poison Potion (Poison, 5 min), the immunity test potion. There is no damage immunity;
  resistance is an `IncomingDamage` stat modifier with a `Damage.*` condition (Draught of Insulation: -50% on
  `Damage.Fire`).
- **Display** takes the first `Damage.*` tag, else `Magic`, else physical (`EffectKeywords.DamageTypeOf`), and words
  one line per `DirectDamage` ("12-16 fire damage", `EffectFormatting.FormatDirectDamage`).
- **Content that deals damage:** Wall of Fire (+ Burning), Fire Fan, Fireball, Lightning Bolt, Magic Missile, Quick
  Attack, Power Attack, Wand of Fireball, Volatile Concoction, lava's contact (`BuiltInTerrain`), Burning, Poison,
  the aura stress test, ExampleMod's Example Spark. Ring of Lava carries `Damage.Fire` and deals none (it lays lava).

## The model

- **A `DirectDamage` is one hit made of portions.** `DirectDamage(Portions, BodyPart, BodyPartTargetMode)`, where a
  `DamagePortion(Type, MinFlatDamage, MaxFlatDamage, PercentageDamage)` is one damage type's share. A single-type hit
  has one portion. Portions are one hit, not several entries, because a hit is one event: **one body part chosen,
  one critical roll, one dodge, one floating number, one ledger record, one `EntityDamagedEvent`**.
- **A portion's type is exactly one `Damage.*` tag** in a new tag domain, `GameTagDomains.DamageType` (Damage's
  descendants only). A hit names each type at most once.
- **Types:**
  | Tag | Colour | Notes |
  |---|---|---|
  | `Damage.Physical` | bold, no colour (as now) | never a fallback |
  | `Damage.Physical.Slashing`, `.Piercing`, `.Blunt` | as Physical | each always physical, so they nest |
  | `Damage.Magic` | `Magic` (light purple) | magic damage (see "Magic, the type and the tag") |
  | `Damage.Lightning` | `Lightning`: today's Energy yellow (255, 225, 80) | **new**; Lightning Bolt's |
  | `Damage.Energy` | `Energy`: pale pink (255, 150, 210), clear of Magic's purple, Mana's blue and Lightning's yellow | **raw, non-elemental energy; rare** (Magic Missile) |
  | `Damage.Fire` | `Fire` | |
  | `Damage.Poison` | `Poison` | |
  | `Damage.Blast` | new `Blast`: halfway between white and Lightning's yellow | |
  A mod adds `Damage.Void` under the extensible `Damage` root without touching Game; with no colour name its keyword
  is bold, like Physical.
- **Colour names follow:** the existing `Energy` name changes colour, `Lightning` takes the yellow, so Paralysis
  (`EffectKeywords.StatusColorOf`) and authored markup that meant lightning (`[color=Energy]` in Lightning Bolt's
  summary) move to `Lightning`.
- **Bare `Damage` is never a type**, and nothing may carry it: the domain check fails a portion or a definition tag
  naming it.

### Magic, the type and the tag

With damage split by type, magic damage needs its own tag: Magic Missile is a spell, so a resistance conditioned on
the activation tag `Magic` would reduce its Energy portion too. Two tags, each meaning one thing (combine, don't nest,
still holds):

- `Damage.Magic` -- **magic damage**, a share of a hit. "Magic resistance" conditions on it and reduces only that share.
- `Magic` -- **done by magic** (a spell, a scroll, a wand), the activation's, unchanged. A modifier conditioned on it
  ("spells hit you 20% softer") reduces every portion of a spell, because what it asks about is the use, not the type.

The top-level `Magic` tag will be re-evaluated later, when other spell sources and magic systems are added; nothing
here depends on more than "this use was magical".

### Which tags a modifier is matched against

One rule, in `StatModifierMath`, for every damage modifier, Outgoing and Incoming:

- **A condition under `Damage` is matched against the portion's type only** (parent-aware: `Damage.Physical` matches a
  Slashing portion).
- **Any other condition is matched against the activation's tags** (`Delivery.Melee`, `Spell`, `Magic`,
  `Stats.AbilityScore.*`), so it applies to every portion of the hit. An unconditional modifier applies to every
  portion.

So the matcher takes `(GameplayTagSet activationTags, GameplayTag damageType)` -- a small struct,
`ModifierConditionTags`, replacing the `GameplayTagSet activeTags` parameter -- and never builds a tag set per portion
or per frame. Non-damage targets (healing, durations, mana) pass no damage type, so a `Damage.*` condition never
matches them.

### Order of operations for one hit

1. **Base, per portion:** the portion's roll (`Min..Max`, one draw per portion) plus `PercentageDamage` x the target's
   modified maximum health, x `Magnitude`.
2. **Ability-score bonus, on the whole hit before the split:** the source's tag bonus (`AbilityScoreTagBonus`) is
   added once to the hit's base, and split back into portions by each portion's share of the flat rolls (all of it to
   the first when none has one: a percentage of maximum health takes no share, so the preview, which can't know the
   target's health, splits it exactly as the hit does).
   So splitting a hit never adds or loses bonus.
3. **Outgoing, per portion:** `OutgoingDamage` modifiers matched by the rule above. Within one portion they combine as
   every stat does today: additive first, then `x (1 + the sum of multiplicative magnitudes)`.
4. **Critical:** rolled **once per hit**; on a crit every portion takes the multiplier.
5. **Immunity, per portion** (target): a portion whose type any of the target's immunities covers is 0 and stops here.
6. **Incoming, per portion:** `IncomingDamage` modifiers matched by the rule above, floored at 0. **Resistances
   multiply**: each negative multiplicative modifier is its own factor, so 50% Physical and 50% Slashing on a Slashing
   portion leave 25%, never 0. Additive modifiers and positive multiplicative ones (vulnerabilities) keep today's
   rule: `(amount + additive sum) x (1 + vulnerability sum) x product of (1 + each resistance)`. Only immunity reaches
   0. This is an interim rule: "Damage mitigation (armor)" will overhaul it.

Then the portions are summed and taken from the one body part chosen once (or split across all parts for
`BodyPartTargetMode.All`), clamped against the modified maximum, recorded in the ledger once and shown as one floating
number. Steps 2-4 are skipped with no source entity, as now.

**Worked example (a buff reaches only the portions it matches).** A spell deals 10 Lightning + 10 Fire; its caster
holds +100% Fire damage (multiplicative, conditioned on `Damage.Fire`) and +100% damage (multiplicative,
unconditional). Lightning matches only the unconditional buff: 10 x (1 + 1) = **20**. Fire matches both, which sum
within the portion: 10 x (1 + 1 + 1) = **30**. The hit deals 50. The Fire buff never reaches the Lightning portion.
(This is a Phase 2 test, with no ability-score tag so step 2 adds nothing.)

**No rounding, no lost fractions.** Every amount from step 1 to the health write is a `float`, and nothing rounds,
truncates or floors it to a whole number on the way: rolls are whole, but `Magnitude`, the percentage term, the
shared ability bonus (a whole bonus divided by share, e.g. 3 shared 2:1 is 2 and 1, and 1 shared 1:2 is 0.333 and
0.667), every modifier and the crit multiplier keep fractions; each portion's fraction is kept when the portions are
summed; health is held as a float (`ShiftCurrentHealthUpdate`), and the ledger records the float difference. The
`max(0, ...)` in step 6 removes only a negative amount, never a fraction. Only display rounds: the one floating number
(nearest, at least 1, on the sum -- rounding once per hit, so two 0.4 portions show "1", not "0 + 0"), and Item
Details' values, where they are drawn. Phase 2 holds this with tests: the shared bonus sums to exactly the bonus; a hit
of 0.4 + 0.4 takes 0.8 health; `BodyPartTargetMode.All` across 3 parts loses nothing.

### Immunities: named, covering damage types and status effects

An immunity is **defined**, never inferred: a named definition listing the damage types and the status effects it
stops. "Fire immunity" stops fire damage *and* Burning; "Poison immunity" stops poison damage *and* Poison. More
intuitive than separate damage and status immunities, at the cost of some flexibility -- a definition that should stop
only the status is a definition of its own.

- **`ImmunityDefinition`** (Guid, name, description, `DamageTypes` -- a tag set in the DamageType domain, parent-aware
  -- and `StatusEffects` -- a list of `StatusEffectType`; at least one of the two). **Every immunity is content**: a
  new table, `Immunities.jsonl`, codec Core's (every build reads it, as auras), `BuiltInImmunityIds`, `ImmunityCatalog`
  with session-local ids, fixed for the session by first registration like an aura. A mod's `Damage.Void` brings its
  own `Void` immunity with no code.
- **Built-ins:**
  | Immunity | Damage types | Status effects |
  |---|---|---|
  | Physical | `Damage.Physical` (all three sub-types) | -- |
  | Fire | `Damage.Fire` | Burning |
  | Poison | `Damage.Poison` | Poison |
  | Electrical | `Damage.Lightning` | Paralysis |
  | Energy | `Damage.Energy` | -- |
  Others (Magic, Blast) are added when something grants them.
- **It replaces status-effect immunity**, not beside it: `ImmunityComponent` (Multi pool: immunity id, expiry,
  `Source`, held-grant key) replaces `StatusEffectImmunityComponent`; `Immunities` (`IsImmuneToDamage(entity, type)`,
  `IsImmuneToStatus(entity, status)`, `Grant`/`GrantHeld`/`GrantPermanent`/`Revert`; a second grant of the same
  immunity extends) replaces `StatusEffectImmunity`/`StatusEffectImmunityEffects`; the expiry system and the blocked
  event are renamed in place; `ImmunityGrant(ImmunityId, DurationFrames?)` (an `IReversibleEffectEntry`, held by a
  toggle, duration scaled as a buff's) replaces `StatusEffectImmunityGrant`. Status appliers ask
  `IsImmuneToStatus`, `HealthDamage` asks `IsImmuneToDamage` per portion (step 5), and DoTs are single-type portions:
  an entity immune to Fire takes no Burning stacks, and Burning that was already on it deals nothing.
- **Consequences for existing holders** (all deliberate under the new rule; checked in Phase 3):
  | Holder | Today | Becomes | New effect |
  |---|---|---|---|
  | Ghost | Burning, Poison statuses | **Physical**, Fire, Poison | immune to physical, fire and poison damage too: hurt only by Magic, Energy, Lightning and Blast |
  | Shrines | Burning, Poison, Paralysis | Fire, Poison, Electrical | immune to fire, poison and lightning damage too |
  | Shop, Treasure Chest | Poison, Paralysis | Poison, Electrical | immune to poison and lightning damage too; the chest still burns |
  | Toxic Aura (held) | Poison | Poison | its holder also takes no poison damage while it is on |
  | Vial of Warding (10 min) | Burning, Poison | Fire, Poison | **also blocks fire and poison damage for 10 minutes** -- a big step up; retune its duration in Phase 5 |
  | Cure Poison Potion (5 min) | Poison | Poison | also blocks poison damage |
  | Immunity test potion | as authored | the matching immunity | -- |
- **Draught of Dampening** (new item, a potion): Energy immunity, 5 minutes. The player starts with 5 (`PlayerKit`, listed
  in its `UsesItems`). Against it, Magic Missile deals only its Magic share.

## Phases

Each phase builds, passes every test and ends with an in-game checklist before the next starts.

### Phase 1 -- types and portions (Game, content)

- `GameTags`: `DamagePhysical` (+ Slashing, Piercing, Blunt), `DamageMagic`, `DamageLightning`, `DamageBlast`, and
  `DamageEnergy`'s description changed to raw, non-elemental energy; `GameTagDomains.DamageType`, declared by Core
  over the built-in types, extensible for mods.
- `DamagePortion` record; `DirectDamage` takes `IReadOnlyList<DamagePortion> Portions`. Codec and schema: `"p"` a list
  of `{"ty", "mn", "mx", "pct"}` (`ty` a `ContentField.Tag` in the DamageType domain); the old top-level
  `mn`/`mx`/`pct` keys go. Core's content version goes up (`ContentTypeDeclarations.ContentVersion`); master, ExampleMod and the test
  fixtures are rewritten in the new shape (no compatibility read: nothing is released).
- **A definition's tags include its portions' types**, implied the way an activator implies `Spell`
  (`ImpliedTags`-style, computed once at decode): `ActivationDisableGrant` rules, browser filters and activation-tag
  conditions keep seeing "this is a Fire attack". A definition may still hand-list a `Damage.*` tag for something that
  deals none (Ring of Lava keeps `Damage.Fire`).
- Content checks (beside `ContentTagValidation`): a `DirectDamage` with no portion, a portion with no type, a type
  outside the domain, a type named twice in one hit, or the bare `Damage` tag anywhere fails at its file, line and
  column. Code-declared definitions held to the same rule.
- `ActionOverrideEffects.OverrideFlatDamage` (a race's fixed number, Goblin's Punch) names the portion it overrides by
  type; an override naming a type the action doesn't deal fails.
- Mechanical migration only: every existing `DirectDamage` becomes one portion of the type it is treated as today
  (Fire, Energy, physical -> `Damage.Physical`); the new types and mixes are Phase 5.
- Tests: codec round trip, schema, each content check, implied tags, override by type.

Checks: the game starts; every action and item deals what it dealt before; the Workshop opens every record; a record
with a bare `Damage` tag or an untyped portion is in the Error List with its line.

**Built 2026-12-03** (tests pass: Tests 5349, Workshop.Tests 423, Analyzers.Tests 47; in-game checks passed 2026-12-04). As
built, where it differs from or adds to the above:

- The DamageType domain accepts the seven built-in types (`GameTags.DamageTypes`), not the whole `Damage` subtree, so
  the reader itself refuses a bare `Damage` portion at its column. It is extensible: a mod's `Damage.Void` is declared
  under the Damage root and added with `AddToDomain(GameTagDomains.DamageType, ...)`.
- The portion keys are `ty`, `mn`, `mx`, `pct` (`pct` as every other entry spells it). Core's content version is 2;
  the master, ExampleMod and Auras table headers say so.
- Hand-listed `Damage.*` tags that a portion now implies were taken out of master and ExampleMod (Ring of Lava keeps
  its own). Implied tags come from `IEffectEntry.ImpliedTags` (`EffectEntries.ImpliedTagsOf`) on actions and items;
  terrain contacts and auras still list their own tags. The Workshop's tags note reads "Implied by the activator and
  damage".
- Portion rules are one check, `DamagePortions.ProblemWith`: the codec fails the record at the `"p"` list (an untyped
  portion included), and `DirectDamage`'s constructor and `with` refuse the same lists in code. The type's domain is
  `IEffectEntry.ReferencedDamageTypes`, checked by `ContentTagValidation`, which also refuses the bare `Damage` tag
  among a definition's or an entry's tags (at the record's line). Engine: `ContentObject.Problem(key, message)` fails
  a value at its column, and locating a value inside a list no longer misses an empty list or a nested one.
- `OverrideFlatDamage(definition, damageType, flatDamage)` throws for a type the action doesn't deal. Races name
  `Damage.Physical` for Quick and Power Attack and `Damage.Energy` for Magic Missile: Phase 5 changes these with the
  content.
- Damage still lands as one amount scaled by the activation's tags (now holding the portion types), so nothing deals
  differently; Phase 2 scales each portion. Display until Phase 4: one line, every portion's amount together, named by
  the first portion's type (physical unnamed, as before). The `Lightning` and `Blast` colour names exist already
  (Lightning the old yellow); `Energy` keeps the yellow until Phase 4.
- A `DirectDamage` added in the Workshop's inspector starts with no portion and fails its record until one is added.
- The installed ExampleMod (`%LocalAppData%\DungeonCrawlerWorld\Mods\ExampleMod`) holds the old shape until it is
  deployed again (`dotnet build -p:DeployToGame=true`); until then a windowed game leaves it out as failing.

### Phase 2 -- per-portion damage (Game)

- `StatModifierMath`: `ModifierConditionTags` and the matching rule above in `GetEffectiveValue`/`GetEffectiveValues`
  (and the preview's contributions). Every existing caller passes its activation tags and no damage type, which
  matches today's behaviour except for damage.
- `HealthDamage.Apply` takes a hit: a `ReadOnlySpan<DamagePortionAmount>` (type and post-crit amount) plus activation
  tags, and reports one sum to the floating text and ledger. Simple and Complex (`ComplexHealthDamage.Apply`/
  `ApplyToAllParts`) apply steps 5-6 per portion before choosing or splitting across parts. `IncomingDamageOf` takes
  one portion and multiplies resistances (step 6) -- an `IncomingDamage`-only rule in `StatModifierMath` (every other
  stat keeps summing), shared by the preview's contributions. Step 5 is a seam here, filled in Phase 3.
- `DirectDamage.Apply`/`PreviewAmounts` run steps 1-4; previews are keyed per portion (`EffectAmount` with a portion
  index) so Item Details shows each type's values as used.
- DoTs: Burning, BodyPartBurning and Poison pass one portion of their type instead of a tag set; lava's contact entry
  names `Damage.Fire` on its portion (its `Tags` stay for activation conditions).
- Tests: the Magic Missile example (3 Magic + 2 Energy; 20% Magic resistance -> 2.4 + 2 = 4.4); the Lightning + Fire
  example above (20 and 30); a Physical and a Slashing resistance both match a Slashing portion and multiply (25%
  taken; a vulnerability with them still sums); a `Magic`-conditioned resistance reduces both portions of a spell and
  neither of a sword's; one crit per hit; one body part per hit; the ability bonus added once before the split; the
  no-rounding tests above; preview equals what lands (`ActivationPreviews`).

Checks: Draught of Insulation halves Fireball's fire damage; a melee hit is unchanged by it; numbers in Item Details
match what lands.

**Built 2026-12-03** (tests pass: Tests 5365, Workshop.Tests 423; in-game checks passed 2026-12-04). As built, where it differs
from or adds to the above:

- `ModifierConditionTags(ActivationTags, DamageType)` converts implicitly from a `GameplayTagSet`, so every non-damage
  caller is unchanged. A `Damage.*` condition no longer matches an activation's tags at all, so a modifier conditioned on
  a damage type never reaches stacks, durations or healing, even from an activator that deals that damage.
- `StatModifierMath.GetIncomingDamage` is the IncomingDamage rule: `(amount + additive) x (1 + vulnerabilities) x
  product of (1 + each resistance)`, each factor at least 0. `HealthDamage.IncomingDamageOf` takes one portion (or the
  hit's span, summed); `HealthDamage.Apply` works out the sum once, before choosing a Simple or Complex path, and
  `ComplexHealthDamage.Apply`/`ApplyToAllParts` now take that already-reduced amount.
- **A flat reduction applies to each portion**: a goblin's racial -1 takes 1 from each of Magic Missile's two portions.
  This follows from step 6 being per portion; armour will revisit it.
- `DamagePortionAmount(Type, Amount)` is a portion as it reaches the target. DoTs pass one (Burning and
  BodyPartBurning Fire, Poison Poison) and no activation tags. Lava's contact already named Fire on its portion in
  Phase 1.
- The bonus share: each portion takes `bonus x its flat roll / the hit's flat rolls`, and the last takes what the others left, so
  the shares add up to exactly the bonus.
- Previews: `EffectAmountPreview.Begin(..., portion:)`, `PreviewedValue.Portion`, `TryGet(amount, out, portion)`.
  `ValueOr` sums every portion, which is what the one-line display reads until Phase 4. The preview shares the bonus as the hit does, by
  the portions' flat amounts, all of it to the first portion when none has a
  flat amount.
- Tests: `DamagePortionTests` (Game). `StatModifierMathTests` and `EffectModifierTests` now use the new matching rule,
  and the terrain contact test types its damage by portion.

### Phase 3 -- immunities (Game, content)

- `ImmunityDefinition`, its codec and schema, `Immunities.jsonl` with the built-ins above, `BuiltInImmunityIds`,
  `ImmunityCatalog`, and the build check that every immunity an entry or blueprint names exists (`ReferencedImmunities`
  on `IEffectEntry`, the way auras are found).
- `ImmunityComponent`, `Immunities`, the expiry system and `ImmunityGrant` replace the status-effect immunity types;
  every status applier, `StatusEffectGrant`'s immunity-first check, `HealthDamage` step 5 and the DoTs ask them.
- Holders move over: Ghost (Physical, Fire, Poison), shrines, Shop, Treasure Chest, Toxic Aura, Vial of Warding, Cure
  Poison Potion, the immunity test potion. Draught of Dampening added; the player starts with 5.
- `GameViews`/`HealthView` list an entity's immunities by name, with what each covers.
- Tests: an immune portion is zeroed and the others untouched; parent-aware (Physical stops Slashing); Fire immunity
  refuses Burning stacks and Burning's damage; held by a toggle and reverted; timed and expiring; extending; an
  unknown immunity Guid fails the build.

Checks: a Ghost takes nothing from Power Attack, Fireball or poison, and takes Magic Missile; with a Draught of
Dampening, Magic Missile deals only its Magic share and Lightning Bolt all of its damage; the immunity shows in the
Health window and ends on time; a Vial of Warding blocks Fireball.

**Built 2026-12-03** (tests pass: Tests 5375, Workshop.Tests 423; in-game checks passed 2026-12-04). As built, where it differs
from or adds to the above:

- `Game.Modules.Immunity`: `ImmunityDefinition` (a status effect bit mask, `StopsDamage` parent-aware, `StopsStatus`),
  `ImmunityContentCodecs` (`n`, `d`, `dt` in the DamageType domain, `se` by status name; a record stopping nothing
  fails), `ImmunityCatalog` (byte ids, follows redirects, `TryGet` by Guid), `GameContent.Immunities`,
  `GameModuleContext.Immunities`, `GameCatalogs.Immunities`. Core's content version is 3.
- `ImmunityComponent` copies its definition's status bits, so a status check reads no catalog
  (`Immunities.IsImmuneToStatus`/`HasStatusImmunity`); a damage check does (`Immunities.IsImmuneToDamage`,
  `DamageImmunities`, which `EffectServices.DamageImmunities` and the DoT systems hold). `ImmunityBlockedEvent` keeps
  the status type it blocked.
- **A blueprint declares its immunities** (`BlueprintDefinition.Immunities`, merged by `Resolve`), granted for good by
  `EntityBuilder` after its auras, credited to Admin: Ghost, Shop, Treasure Chest and the shrines no longer grant them
  in `Build`. `ImmunityContentValidation` checks blueprints and entries at build, and `ContentChecks` per record.
- **The shrines lost their -100% fire modifier**: Fire immunity now covers it; the -50% to everything else stays.
- Vial of Warding (Fire and Poison) and Cure Poison (Poison) last 5 minutes; Draught of Dampening is Energy, 5 minutes.
- The Health window lists each immunity as "Fire Immunity (Fire damage, Burning): 5m" (`EffectFormatting.FormatImmunity`,
  coloured by `EffectKeywords.ImmunityColorOf`: a damage type's colour, else its first status's); an `ImmunityGrant`
  line reads "Fire Immunity (5m)" by its catalog name (`EffectTextNames.Immunities`).
- The Workshop names and picks immunities in an `ImmunityGrant`'s field (`ContentRecordKind.Immunity`,
  `SessionContentTables`); no tab edits the table yet.
- A hit an immunity stops entirely shows no floating text, as one modifiers absorb doesn't.
- **Electrical replaces Paralysis** (2026-12-04, same Guid): `Damage.Lightning` and Paralysis, so the shrines, Shop and
  Treasure Chest also take no lightning damage. Nothing deals Lightning yet: Lightning Bolt is Energy until Phase 5.
- `GameContent.FileNameOf`/`IsFileOf` name `Immunities.jsonl` (a windowed start opening a save threw without it), and
  a test holds every table but Areas to one file. A Ghost stands on Ground in the starting area (`ground-ghost`, x 12,
  y 14) for testing its immunities beside the spawn.
- 2026-12-04 follow-ups: the Ghost has simple health (50; it had none, so nothing ever hurt it). A hit every portion
  of which an immunity stops lands nothing and publishes `DamageImmunityBlockedEvent` (the activity log's "BLOCKED
  ... (immune)" in place of "DAMAGE amount=0"). The Health window's rows read as the lines that grant them ("5 Poison
  (18s)", "+50% damage (12s)", "Fire Immunity (5m)", "Potion Cooldown (12s)"; no glyph), one line each cut with
  "...", and what an immunity stops moved from its row to its tooltip (`EffectFormatting.DescribeImmunity`), shared
  by the grant's line in Item Details and the held row's popup, which now also names its source. The tooltip lists
  the damage types on one line and the status effects on the next ("Damage: Fire", "Status effects: Burning"); the
  record's `Description` is no longer shown there, since it only repeated them. Magic Missile still passes through a
  ghost: it has no shape, so it reaches only what its path meets, and Phasing and Tiny entities never stop a
  projectile (PLAN-targeting-model.md decision 5).
- Tests: `ImmunitiesTests`, `ImmunityExpirySystemTests`, `ImmunityContentTests`, `ImmunityGrantTests` (Game; they
  replace the four status-effect immunity test classes); an unknown Guid is checked per record through `ContentChecks`.

### Phase 4 -- one line per type (Presentation, Workshop)

- `EffectFormatting.FormatDirectDamage` writes **one line per portion**, each keyword in its own type's colour
  ("3 magic damage", "2 energy damage"); the line's tooltip carries that portion's breakdown. The striped colour from
  the TODO is not built.
- `EffectKeywords.DamageTypeOf(tags)` and `DamageColorOf(tags)` go; `DamageTypeColorOf(tag)` stays (portion types and
  modifier conditions). `BodyPartText`, `SpellGrant`'s "Teaches" line and terrain names read a portion's type or
  their own tag instead of guessing from a set. Colour names: `Lightning` (the old yellow), `Energy` (new colour),
  `Blast`, in `GameTextColorNames`/`GameTextColors`; Paralysis's keyword moves to `Lightning`.
- `ImmunityGrant` and the Health window: "Immune to fire (fire damage, Burning)" -- the immunity's name in the
  colour of its first damage type, or its status's, with what it covers.
- Comparison: a stat per type (`effect:damage:Damage.Fire`) plus the hit's total.
- Floating text stays one number per hit.
- The Workshop inspector shows the portion list (generated from the schema) with the type field limited to the
  DamageType domain, and `ImmunityGrant` names its immunity from the catalog.

Checks: Item Details, hover, comparison, hotbar summary and Actions window show one coloured line per type in simple
and advanced; the Health window names each immunity; the Workshop edits a portion's type and amount and publishes.

**Built 2026-12-04** (tests pass: Tests 5391, Workshop.Tests 425; in-game checks pending). As built, where it differs
from or adds to the above:

- Each type's line is its own `ItemComparisonStat` (`effect:damage:Damage.Fire`), its amounts the portion's own preview
  values (`PreviewedValue.Portion`), so its tooltip breakdown and advanced change are that type's alone. There is no
  total line (a "Total 20-25 damage" line was built and taken out the same day, at the user's request). Where one line
  must hold a hit (a chained effect, a cost) its type lines are joined by ", ".
- `DamageTypeOf`/`DamageColorOf` are gone, and with them `EffectTextContext.Tags` and every `tags` parameter that fed
  it. A spell taught and a terrain are coloured by their first hit's first type (`EffectKeywords.FirstDamageColorOf`),
  an immunity by its first damage type. Paralysis's keyword is Lightning.
- The Health window's immunity rows were settled in Phase 3's follow-ups ("Fire Immunity (5m)", what it stops in its
  tooltip), not as written above.
- The Workshop needed nothing new: the portion's type field already offers only the DamageType domain (Physical's
  subtypes included) and `ImmunityGrant`'s field the immunities by name (`SessionContentTables`); a test holds both.
- A portion's ends are optional (2026-12-04, at the user's request): `DamagePortion(Type, Minimum?, Maximum?, ...)`,
  "mn" and "mx" optional in the codec, `MinFlatDamage`/`MaxFlatDamage` worked out from them. One number alone is one
  amount -- a minimum with no maximum, a maximum with no minimum, or equal ends -- and a minimum of 0
  or more with a higher maximum a range (a minimum above its maximum fails the record; a maximum of 0 is 0, never
  "none"); one amount with a bonus reads "4 damage", "Base: 2" and the bonus, never
  "Base: 2-0". No shipped record left out a minimum of 0, so none changed meaning.
- A physical subtype is named in its line, bold and white ("4 blunt damage"); plain Physical stays "4 damage".
- No built-in record deals more than one type until Phase 5, so in game the per-type lines show only on a test
  definition; the colours and single-type lines are what change today.

### Phase 5 -- content

Amounts to be tuned in the Workshop:

| Record | Today | Becomes |
|---|---|---|
| Magic Missile | 20-25 Energy | Magic 12-15 + Energy 8-10 |
| Lightning Bolt | Energy | **Lightning** (summary markup to `[color=Lightning]`) |
| Fireball, Wand of Fireball | Fire | Fire + Blast, about 60/40 |
| Wall of Fire, Fire Fan | Fire | Fire |
| Quick Attack (unarmed) | physical | Physical.Blunt |
| Power Attack | physical | Physical.Blunt |
| Volatile Concoction | physical | Blast + Fire + Poison |
| Lava contact, Burning | Fire | Fire |
| Poison | Poison | Poison |
| Example Spark (mod) | Energy | Energy |
| Vial of Warding | 10 min | 5 min, now that it blocks damage |

Checks: each record in game against a target with and without Draught of Insulation and Draught of Dampening.

**Built 2026-12-04** (tests pass: Tests 5391, Workshop.Tests 425). As built:

- Fireball Fire 15-21 + Blast 10-14 (was Fire 25-35); Wand of Fireball Fire 21-24 + Blast 14-16 (was 35-40).
- Volatile Concoction Blast 10-15 + Fire 5-8 + Poison 5-7 (was physical 20-30); its summary names all three.
- Lightning Bolt Lightning 15-20, summary `[color=Lightning]`. Quick and Power Attack Physical.Blunt, and the Fairy,
  Ghost and Goblin overrides of them name `Damage.Physical.Blunt`. Magic Missile was already retyped in the Workshop
  (Magic 12-15, Energy 8-10, Blunt 2); PlayerKit and Fairy still override only its Energy portion.
- Vial of Warding was already 5 minutes (18000 frames).

### Wrap-up

CLAUDE.md (Effects bullets: amounts and modifiers, immunity; the tags bullet's domains; the auras bullet's "every aura
is content" gains immunities), IMPLEMENTATION-NOTES "Gameplay tags" and a new "Damage types and immunities" section,
TODO: remove "Advanced damage types"; update "Damage mitigation (armor)" -- step 6 is the interim rule it replaces,
and armor becomes a physical-only mitigation or a per-type one.

## Compared with Unreal's Gameplay Ability System and similar games

| System | How a hit is typed | Mixed types | Resistance | Immunity |
|---|---|---|---|---|
| **Unreal, old `UDamageType`** | one class per hit (`TSubclassOf<UDamageType>`), no data, no hierarchy | no | game code reads the class | game code |
| **Unreal GAS (Lyra, community GAS projects)** | hierarchical gameplay tags; magnitudes passed to the effect spec as **SetByCaller values keyed by tag** (`Damage.Fire` -> 30) | yes, one SetByCaller per type in one spec | an execution calculation looks up a resistance attribute per type tag and reduces that type's magnitude | tag-based: an effect can block effects whose tags match (`GrantedApplicationImmunityTags`, the Immunity effect component in UE 5.3+) -- per whole effect, not per type within one |
| **Path of Exile** | every hit is per type: physical, fire, cold, lightning, chaos | yes, each mitigated separately | per-type resistances, additive within a type, capped (75% by default) | effectively 100% resistance or "cannot take X damage" |
| **D&D 5e / Baldur's Gate 3** | each damage roll has a type (1d8 slashing + 1d4 fire) | yes, one line per type | per type, halves; several resistances to one type don't stack | per type, zero; damage and condition immunities are listed separately |
| **World of Warcraft** | spell schools as bit flags; multi-school spells (Frostfire) | one amount, several schools at once | the target's **best-for-the-attacker** resistance of the schools applies | per school |
| **Diablo IV / Grim Dawn** | per-type damage lines on gear, conversion between types | yes | per-type resistance, capped | rare, via caps |

What this plan takes from them:

- **Tags, not classes** -- as GAS replaced `UDamageType`. Our `GameplayTag` hierarchy and parent-aware `Has` are the
  same idea as Unreal's `FGameplayTag::MatchesTag`; `Damage.Physical` covering Slashing is what a GAS project gets from
  matching `Damage.Physical` against `Damage.Physical.Slashing`.
- **Per-type amounts in one hit** -- our `DamagePortion` list is GAS's "one SetByCaller magnitude per damage-type tag"
  pattern, and BG3/PoE's per-type lines. The difference: GAS leaves it to each project's execution calculation to
  iterate types and find resistances; here the one rule (portion type for `Damage.*` conditions, activation tags for
  the rest) is in `StatModifierMath`, so every modifier and every content author follows it without code.
- **Type conditions vs activation conditions** -- GAS distinguishes the spec's *asset/source tags* (what the ability
  is: a spell, melee) from the per-type magnitudes; our activation tags vs portion type is the same split. That is
  why `Magic` (done by magic) and `Damage.Magic` (magic damage) both exist.
- **Immunity as a gate, per type** -- finer than GAS's built-in immunity, which blocks a whole effect by tag; per-type
  immunity in GAS projects is done inside the execution calculation, as step 5 does here.

Where it differs on purpose:

- **Immunities bundle damage and status** ("Fire" stops fire damage and Burning). 5e and PoE keep damage immunity and
  condition/ailment immunity apart, which is more flexible; here a named definition is clearer to the player, and a
  definition that wants only the status is still possible as its own record. Closest to GAS's idea of an immunity as
  one effect carrying a tag query, made data.
- **WoW's multi-school rule** (one amount, the target's weakest resistance) -- the old TODO's "a hit is every type at
  once" was close to it; the per-type split replaces it.
- **Resistance caps (PoE, Diablo)** -- not added. Multiplying resistances (step 6) already keeps a stack of them from
  reaching 0, as 5e's "resistances don't stack" does in its own way; caps and the real formula belong with "Damage
  mitigation (armor)", which will overhaul step 6.
- **Damage conversion** ("50% of physical converted to fire", PoE/Diablo) -- a natural follow-up: an Outgoing rule
  that moves amount between portions before step 3. Not in scope.
- **Attributes per resistance** (GAS's usual `FireResistance` attribute) -- we keep resistance as conditioned
  `IncomingDamage` modifiers, so a new type needs no new attribute, `StatModifierTarget` or code.

## Decisions

Settled 2026-12-03:

1. `Damage.Magic` is the type; `Magic` stays for "done by magic", to be re-evaluated when other spell sources and
   magic systems arrive.
2. One hit with portions: one crit, one body part, one floating number.
3. Matching resistances within one portion multiply (step 6); interim until "Damage mitigation (armor)".
4. Floating text: one number per hit.
5. Immunities are named definitions covering damage types and/or status effects, explicitly listed (Fire = fire damage
   + Burning, Poison = poison damage + Poison); they replace status-effect immunity.
6. Ghosts are immune to all physical damage (with their Fire and Poison immunities, now covering damage too). Draught
   of Dampening (Energy immunity) is added and the player starts with 5.
7. The ability-score bonus is added to the hit's base before it is split by type.
8. Power Attack is Physical.Blunt; Volatile Concoction is Blast + Fire + Poison.
9. `Damage.Lightning` is a type of its own (Lightning Bolt); `Damage.Energy` is raw, non-elemental and rare (Magic
   Missile stays Magic + Energy).

10. Energy's colour is pale pink (255, 150, 210).
11. Draught of Dampening and Vial of Warding last 5 minutes each; both grow comparatively weaker as damage types are
    added.
