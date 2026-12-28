# Actions effects scrolls wands

## Actions/Effect framework, Scrolls, Wands

- `Game/Effects/` (entries in `Entries/`; the action-only ones stay in `Game/Modules/Actions/Effects/`): `Effect` (composable `IEffectEntry` list -- `DirectDamage`,
  `DirectHeal`, `DirectManaRestore`, `HotkeyExpansionGrant`, `StatusEffectGrant`, `StatModifierGrant`,
  `ChainedEffect`, `AuraSourceGrant`) + `IActionActivator` (`PotionActivator`/`ScrollActivator`/
  `WandActivator`/`SpellActivator`) replaced the old `AbilityEffect`/`ConsumableEffect` split.
- `TargetShape.Adjacent | TargetShape.Self` = Adjacent's ring + the caster's own tile, used so a
  `Tag.Self` scroll/spell can resolve a manual click on the caster's own tile (plain `Adjacent`
  excludes it). `TargetShape` is a `[Flags]` enum specifically so this composes instead of needing
  a dedicated `AdjacentWithSelf` value (retired) -- see `TargetShapeResolver`'s own doc comment.
- `ScrollScalingEffects` scales Range/AreaSize/duration by caster Intelligence (100% @1 -> 400% @300).
- `ScrollMasteryEffects`: 200 uses of scrolls sharing a `SpellId` permanently grants that spell
  (`ActionCatalog` lookup, else synthesized from the scroll's `ItemDefinition`).
- `AuraSourceGrant`: permanent flip-toggle (`DurationFrames: null`, `AuraSourceEffects.Toggle`) or
  timed grant-refresh (`AuraSourceEffects.Apply` + `ExpireAt`: one `AuraSourceExpiryComponent` per aura, so timed
  sources of two auras each end in their own time). Always targets
  `context.TargetEntityId` -- no separate Source/Target field (tried, removed); self-targeting is a
  Self-shaped `TargetingSpec` instead.
- `WandActivator`: per-instance `Charges`/`MaxCharges` fixed at grant off Intelligence
  (`WandGrantEffects`), ticks down via `InventoryActions.MoveOneUnit` -- the first
  per-unit item state. Forced item-hotkey binding to key by `StackInstanceId`, not
  `ItemDefinitionId`. No Equipment gate (doesn't exist yet).
- `ActionInstanceComponent.Override: ActionDefinition?` replaced the old bare `DamageAmount: ushort`,
  mirroring `InventoryItemStackComponent.Override`'s shape/resolution pattern -- a full nullable clone
  of the catalog definition (any field, not just damage), resolved via
  `ActionInstanceQueries.TryResolveEffectiveAction` (Override if set, else `ActionCatalog.TryGet`).
  `ActionActivationSystem`/`DelayedActionSystem` resolve `instance` first, then the effective `action`
  off it -- `ActivationEffectResolver.Apply` no longer takes `instance` at all, and
  `EffectContext.DamageOverride` is gone (a fixed value is now just `DirectDamage` with
  `MinFlatDamage == MaxFlatDamage` baked into the granted `Override`, built via
  `ActionOverrideEffects.OverrideFlatDamage` so a targeted `with` on the matched entry can't silently
  drop unrelated fields, e.g. Magic Missile's `BodyPart: BodyPartTargeting.Of(BodyPartType.Head)`).
  `PendingActionActivationComponent` needed no change -- same as Items, it only ever carried an
  identity reference.

## Melee attack

Shares `ActionLockComponent` with movement (tactical move-vs-attack tradeoff). Targets any entity in
Adjacent's footprint including non-Blocking (Tiny/Phasing, no-health) -- enables status effects on
otherwise-immortal entities. `QuickAttackAction` (renamed from `PunchAction`) is the concrete case;
every race uses it via `TestCombatBehaviorSystem`, which now also randomly picks `PowerAttackAction`
instead (see "Combat Overhaul: Dodge").
