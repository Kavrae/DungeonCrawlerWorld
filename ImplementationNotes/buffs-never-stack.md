# Buffs from one definition never stack (2026-12-24)

Drinking one potion twice used to hold its modifier twice; now it renews it. Different
things still add up, and no record has to ask for either.

- **The source is the definition, by Guid.** `EffectContext.GrantorId` is required, so no applier can forget it. It is
  separate from `Source`, which stays the credit and the name a tooltip shows. `Source` was the key before, and was
  wrong three ways: two casters of one buff stacked it, two definitions sharing a name counted as one, and an aura,
  whose credit moves with its strongest contributor, had to opt out.
  - A scroll's grantor is its spell for what the scroll casts, and the scroll for its own activation effects.
  - An overridden action and a wand short of charges keep their Guid, so each is one source with its original.
  - A chained effect keeps the grantor of what triggered it.
- **One modifier per grantor, target, operation, polarity and condition tag** (`StatModifierEffects.ApplyOrRefresh`).
  Strength is the magnitude's size: a stronger grant replaces the held one whole, a weaker one changes nothing, and an
  equal one keeps the later expiry and credits the latest user. A renewal therefore never shortens a buff.
- **One definition can't grant the same modifier twice** (`StatModifierContentValidation`, per record in
  `ContentChecks`): only one of them would hold, so the record fails at its line and column.
- **What no effect grants always adds.** Races, classes and injured parts use `StatModifierEffects.Apply`, whose
  modifiers hold `Guid.Empty`, which matches nothing.
- **Immunities use the same key** (`ImmunityComponent.GrantorId`; a blueprint's own immunities use its Guid). They have
  no strength, so a second grant only keeps the later expiry. What a toggle holds is known by its held-grant key.
- **Content:** the `"st"` key is gone, and `CoreModule`'s content version went to 5. A record still holding it is refused.
- **Cost** (headless Release A/B, seed 1, frames 600-3600, same fingerprint `B429C309C924FE39`):
  `EcsContext.Update` 1.295 ms/frame before and 1.297 after, inside the run-to-run spread. The 16-byte Guid adds 6.0 MB
  to a 683 MB heap (immunities 4.8, modifiers 1.3). A 4-byte session handle would save about 4.5 MB of that and need a
  table and a persistent form for snapshots, so the Guid stays.
