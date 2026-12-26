# Body parts

## Body parts / Complex health

- **Every race has body parts; what isn't a creature (a chest, a shrine, a shop) has simple health** (2026-12-25).
  A race has at least one Vital part or the build refuses it by name: with none, nothing could kill it. One with nothing to injure (the test dummy) declares a single part.
- Body parts are the race's `BodyPartTemplate`s, shared, plus a `BodyPartStateComponent` a creature gets the first time
  something happens to it. No marker component: `EntityBodyParts.Has` is what "Complex" means. Simple health is
  `SimpleHealthComponent`, ticked by `SimpleHealthRegenSystem`.
- `HealthQueries.TryGetTotals` is the one chokepoint for current/max HP (Simple first, else sums
  parts). Its maximum has the `MaximumHealth` stat modifiers applied -- to each part, then summed, for
  Complex -- so callers never apply them again; the base is read only as `TryGetBaseMaximum`.
- Regen: Simple ticks its pool; Complex regens the single lowest-%-HP part per due entity.
- Death: Simple at 0 HP. Complex the instant any Vital part hits 0 (Goblin and Fairy: Head, Torso, Internal), independent
  of summed total. So the same total lasts fewer hits as parts than as simple health: a Fairy's 100 took 20 hits of 5 before
  and takes about 13 now. Accepted: totals are a balance pass's to change.
- **A Ghost dies only by its Binding**, the magic that holds it to the physical world: every other part can be destroyed.
  `BodyPartType.Binding` is a type of its own so that nothing aimed at `Internal` finds it. A hybrid keeps it Vital beside the
  other race's vital parts, at its own 10 health.
- **A Fairy's wings keep it at full speed** while either works, whatever happens to its legs (`BodyPartEffectsSystem`).
- Non-vital part at 0 -> `IsDisabled` + 10s regen lockout (not death). `BodyPartEffectsSystem` turns injured and disabled
  limbs into movement and melee penalties.
- **Measured** (headless Release A/B, seed 1, frames 600-3600, 6 runs a side): no cost found and no memory added. Median all systems
  1.488 to 1.344 ms a frame, but runs spread 1.38-1.81 before and 1.23-2.22 after, and the builds played different worlds
  (8,001 corpses against 2,394), so the drop isn't a saving. The health, limb, burning and poison systems together: 0.179 to
  0.170 ms. Pools 246.9 to 246.2 MB: `BodyPartStateComponent` 5.8 to 8.5 MB, `SimpleHealthComponent` 4.0 to 0.6 MB.
  `ItemActivationSystem`'s worst frame rose from 2-4 to 6-8 ms in every run; not traced, and within the frame limit.
- `HealthDamage.Apply`/`HealthHeal.Apply` dispatch Simple/Complex; targeting mode (single part --
  random/most-damaged/a specific type -- or every part at once) is now shared by damage and heal, see
  "Damage/heal modifier & targeting consistency".

## Limb-specific gameplay penalties

`Game/Modules/BodyPartEffects/BodyPartEffectsSystem`:
Leg/Foot condition -> `StatModifierTarget.MovementCooldownFrames` (MovementCooldown); Arm/Hand condition ->
`StatModifierTarget.OutgoingDamage` scoped to `ConditionTag: Tag.Melee` (DirectDamage).
Each damaged part has its own linear-lerp penalty (1x-2x step time, 1x-0x damage by HP%): Leg/Foot penalties
compound multiplicatively across however many parts the entity has, Arm/Hand ones are averaged, so one destroyed
hand costs its share of melee damage and never all of it. All-parts-disabled -> hard block
(`MovementDisabledComponent`/`MeleeDisabledComponent`) replaces the multiplier. `BodyPartType.Wing`
suppresses the penalty entirely (unused by any race yet). Movement/melee consumption landed;
lifting/pickup gating still open.
