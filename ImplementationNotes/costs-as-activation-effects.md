# Costs are activation effects (2026-10-06)

Came out of a review of `EffectModifiers`: a spell's mana cost and a toggle's activation `ManaDrain`
were checked separately against the same mana, so a toggle spell costing 10 with a 10-mana activation
effect passed with 15 and was charged 20. Built in five phases, each checked in game. The rules are in the
`CLAUDE.md` files of `DungeonCrawlerWorld/Game/Effects` and `Modules/Actions`; this is what was decided and found.

Decisions (confirmed, not to be reopened):
- **A cost and an activation effect are the same thing.** `SpellActivator.ManaCost`, `ActionGrant.ManaCost`,
  `ActivationQueries.ManaCostOf` and the separate spell-mana spend are gone; a spell declares a
  `ManaDrain` in `ActivatableDefinition.ActivationEffects`, which every action and item has, not only
  toggles.
- **The name stays `ActivationEffects`, not `Costs`**: it leaves room for effects on the user that aren't
  costs, such as stunning the caster in place.
- **Every refusal has its own text** -- no generic "can't be used" bucket. `ActivationEffectsRefused` is
  gone; each `EffectRefusal` maps to its own `ActivationBlocker`.
- **The hotbar badge shows every cost**, one number per resource in its colour (mana sky blue, health
  red), bottom-left on action and item slots alike. Revisit only if costs outgrow a badge and a tooltip.
- **Health and mana are never rounded** -- damage, healing, mana drained and restored, costs or not.
  Rounding to the nearest made a halved 1-mana upkeep free (0.5 rounds to 0); rounding up would have made
  a -50% modifier do nothing on it. Both pools were already floats, so exact amounts cost nothing.
- **A health cost (`HealthDrain`) is refused rather than killing its payer, split evenly across a body
  plan's parts, and never reduced by damage reduction.** It has its own modifier pair
  (`Outgoing`/`IncomingHealthDrain`). A cost isn't a hit: no damage event, no floating text, no
  inflicted-damage achievement credit.

Choices made while building:
- `ActivationEffects` is an `init` property on `ActivatableDefinition`, not a positional parameter: a
  list has no constant default, and a required parameter would have touched every definition.
- `EffectSequence.CanApply` asks a whole list against one `EffectReservations`, so costs in one list are
  checked together, and returns the first refusal's reason instead of a bool.
- The action-lock check moved to one place in `ActionActivationSystem`, before anything is taken: a use
  waiting on the lock takes nothing. A spell's mana is now taken before its effects land, not after;
  no outcome changes.
- Whether a grant gives an entity a mana pool is read from the definition it will use
  (`ManaUse.DrainsUsersMana`: an activation effect or a toggle's upkeep). `EntityBuilder`,
  `EntityFactory` and `BlueprintContext` gained the action catalog, as they had the aura catalog, and
  `PlayerKit`'s `manaCost: 1` stand-in for Toxic Aura's upkeep went.
- `ManaDrain` and `HealthDrain` implement `IResourceDrain`, so the badge totals (`ActivationCosts`) and
  the mana-pool rule find costs without listing entry types.
- A toggle that is on shows no cost on its slot: turning it off takes nothing.
- NPCs check activation effects too (`TestCombatBehaviorSystem` takes `EffectServices`).
- Entries placed once per activation follow the marked entity: one that dodged or isn't simulated gets
  none of them, and only `AtLocation` entries are placed. Found in the same review.

Found in game, not by review:
- **A halved Toxic Aura upkeep drained nothing.** 1 mana x 0.5 rounded to 0 every second. This is what
  turned "round to the nearest" into "never round" for every health and mana amount.

Found while building:
- Damage was cut to a whole number at five points, and a whole-body hit lost up to (parts - 1) points
  to integer division before being spread across the parts. Both went with the no-rounding rule.
