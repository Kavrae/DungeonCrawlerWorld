# Damage types and immunities

Landed 2026-12-04 in five phases. Every point of damage has exactly one type, a hit
may carry several, and everything that reacts to a type reacts to that type's share of the hit and nothing else.

- **A hit is one `DirectDamage` made of portions** (`DamagePortion(Type, Minimum, Maximum, PercentageDamage)`):
  one body part chosen, one crit roll, one dodge, one floating number, one ledger record, one
  `EntityDamagedEvent`. A portion's flat damage may leave either end out: one number alone is one amount, a
  minimum of 0 or more with a maximum above 0 a range (`MinFlatDamage`/`MaxFlatDamage`/`IsSingleAmount`).
  `DamagePortions.ProblemWith` is the one rule for a portion list (none, untyped, a type twice): the codec
  fails the record at `"p"`, and `DirectDamage` refuses the same lists in code.
- **Types are a tag domain** (`GameTagDomains.DamageType`): `Damage.Physical` (with `.Slashing`, `.Piercing`,
  `.Blunt`), `Damage.Magic`, `Damage.Lightning`, `Damage.Energy` (raw, rare), `Damage.Fire`, `Damage.Toxic` (what Poison deals, as Burning deals `Damage.Fire`),
  `Damage.Blast`. Bare `Damage` is never a type and nothing may carry it; physical is never a fallback. A mod
  declares `Damage.Void` under the `Damage` root and adds it to the domain. A definition's tags include its
  portions' types (`IEffectEntry.ImpliedTags`), so tag rules and browser filters still see "a Fire attack".
- **`Damage.Magic` and `Magic` answer different questions.** `Damage.Magic` is a share of a hit ("magic
  resistance" reduces only it); `Magic` is the activation's ("spells hit you softer" reduces every portion of a
  spell). To be revisited when other magic systems arrive.
- **One matching rule** (`ModifierConditionTags`, `StatModifierMath`): a condition under `Damage` is matched
  against the portion's type only, parent-aware; any other condition against the activation's tags. Non-damage
  targets pass no type, so a `Damage.*` condition never matches them.
- **Order for one hit:** base per portion (roll, percentage, x Magnitude) -> the ability bonus added once to the
  hit and split back by each portion's share of the flat rolls (the first takes it all when none has one; a
  percentage of maximum health takes no share, so a preview splits it as the hit does) -> Outgoing per portion -> one crit for the hit -> immunity per
  portion (zeroed) -> Incoming per portion, where each resistance (negative multiplicative) is its own factor, so
  resistances multiply and only immunity reaches 0. Then the portions are summed and land as one hit. Nothing
  rounds before the health write: every amount is a float, and only the display rounds, once per hit. The
  resistance rule is interim, until TODO "Damage mitigation (armor)".
  Most actions deal several types, so each per-portion step is one walk for the whole hit, not one per portion:
  Outgoing (`StatModifierMath.GetEffectiveValues` over the portions), immunity (`Immunities.FindStoppedDamage`) and
  Incoming (`StatModifierMath.GetIncomingDamage` over the portions) each read the entity's modifiers or immunities
  once, matching a condition that isn't a damage type once for every portion; up to 16 portions use the stack.
- **Immunities are named content**, never inferred: an `ImmunityDefinition` (Guid, name, description,
  `DamageTypes` parent-aware, `StatusEffects`) in `Immunities.jsonl`, `ImmunityCatalog` with session-local ids,
  fixed for the session like an aura. Fire stops fire damage and Burning, Toxic toxic damage and Poison,
  Electrical lightning damage and Paralysis, Physical all physical damage, Energy energy damage. They replaced
  status-effect immunity: `ImmunityComponent` (Multi pool: a held instance per toggle key, else one per immunity and
  grantor, numbered by `Instance` so each is a timer of its own, a second grant by the same grantor extending it), `Immunities` (`IsImmuneToStatus`, the damage check in `DamageImmunities`),
  `ImmunityGrant` (an `IReversibleEffectEntry`). A blueprint declares its immunities on the definition
  (`Immunities`), never in `Build`. A hit an immunity stops entirely lands nothing and publishes
  `DamageImmunityBlockedEvent` (logged `BLOCKED`); a refused status publishes `ImmunityBlockedEvent`.
- **Display** is a line per portion, coloured by its own type (Item Details, "Effect text"); an immunity's tooltip
  lists the damage types it stops on one line and the status effects on the next (`EffectFormatting.DescribeImmunity`).
  The Health window shows an immunity held several times (a race's, a potion's, a toggle's) as one row with its
  longest-lasting instance's time (`HealthView.CopyImmunities`); hovering it lists every source and its own time left,
  longest first (`HealthView.CopyImmunityInstances`, `HealthWindow.BuildImmunitySourceRows`) -- the non-stacking
  buffs of other games, with the sources in the tooltip; one grantor (`ImmunityComponent.GrantorId`, the granting
  definition, whoever used it) holds one instance ("Buffs from one definition never stack"). A blocked hit shows "Immune" where its number would be
  (`FloatingTextKind.DamageImmune`), and a refusal is announced once per application (`EffectSequence.ApplyEntry`): lava
  whose fire damage and Burning are both refused shows one "Immune".
- **Content as of 2026-12-04:** Magic Missile Magic + Energy (+ a little Blunt); Lightning Bolt Lightning;
  Fireball and Wand of Fireball Fire + Blast, about 60/40; Quick and Power Attack Physical.Blunt (races' overrides
  name the portion they override by type, `ActionOverrideEffects.OverrideFlatDamage`); Volatile Concoction Blast +
  Fire + Poison; Ghost immune to Physical, Fire and Poison; shrines to Fire, Poison and Electrical; Draught of
  Dampening (Energy) and Vial of Warding (Fire, Poison) last 5 minutes.
