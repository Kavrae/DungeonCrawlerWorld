# Toggles: items and actions (aura stage 2, 2026-10-03)

The rules themselves are in `DungeonCrawlerWorld/Game/Modules/Actions/CLAUDE.md`; this is what was decided and found.

Decisions (confirmed in the plan's review, not to be reopened):
- A toggle is a field on the shared definition (`ToggleSpec`), not an activator kind. An item still gets
  `ToggleItemActivator`, because an item's activator says how units are spent: never, lit state per unit.
- Toggles stack and are independent. Each lit unit is its own toggle; an entity may hold several
  sources of one aura, one per toggle, keyed.
- Everything a toggle does is an `Effect` list: held, activation, periodic. Effects are asked first
  (`CanApply`) and are all or nothing, which is also what lets an unaffordable turn-on show disabled.
- Turning on needs only the activation effects; periodic effects that can't apply switch the toggle off.
- Death: a toggle action goes off; a lit item with periodic effects goes off; one without keeps working
  on the corpse. Any holder can hold a lit item.
- An item toggle activates like an action, by its timing, through the pending path (reverses the old
  plan's "direct call, never gated by the lock"). Delayed toggles share the action windup: one
  component for actions and items.
- Toxic Idol is a Delayed toggle item; Toxic Aura a FreeCast toggle action draining 1 mana a second.
  Potions, scrolls and wands stay Immediate. Stances wait on a reversible `StatModifierGrant`.

Choices made while building (reported at each phase):
- `Toggles.TurnOff` takes the definition from its caller; the owner registry (`IToggleOwner`) arrived
  with `ToggleUpkeepSystem`, which is what needs it.
- A holder off the map is not ticked. The trade-offer entities count as simulated, and without this a
  staged lit item with upkeep would be asked to pay and go out.
- A lit item with upkeep that arrives at a dead holder is due at once and goes out on the next upkeep
  update, not inside the stack event: flipping a stack from inside its own change event risked a
  transfer or merge in progress.
- No item cooldowns exist (cooldowns are keyed by action id), so "the cooldown starts both ways" is
  built for actions only.
- No UI binds an action to a slot, so `PlayerKit` binds Toxic Aura to Slot 7 (marked TEMPORARY) rather
  than leaving it unbound. Slot 6 and 7 are locked expansion slots until a Hotkey Expansion Potion.
- `MultiComponentPool.ComponentRemoving` and `EntityManager.IsDestroying` were added for the item
  reconcile: a removal the holder's destruction causes is ignored, so nothing is re-added to a
  recycled id.

Found in game, not by review:
- **Several hotbar slots bound to one stack.** A bought idol merges into the one already held, so two
  slots named one stack of two; lighting a unit moved "the first binding on the stack", not the slot
  pressed, and one slot cycled on, both on, one off, both off. The pressed slot now travels with the
  activation (`ActivatedFromSlot`, through `PlayerCommands`, the request and the windup), and
  `ItemHotkeyBindingActions.RepointAfterUnitMoved` moves only that slot, plus any slot left on a stack
  that is gone. Wands had the same latent fault and use the same rule.
- **A 1-2 s freeze the first time Toxic Aura was used.** Its aura definition had Scroll of Torch's
  Guid. A definition is re-registered whenever its source radiates, so the first use replaced Torch's
  definition, and a definition change rescans every aura source in the world (~370 ms headless; the
  second use, the idol and a first attack were normal). It would also have swapped back on the next
  Torch cast. Found by timing the frame in a full-size headless world, then per system, then inside
  the flip. Fixed with Toxic Aura's own Guid; `AuraContentRegistration` now fails a build with two
  different aura definitions sharing a Guid.

The windup rename (`PendingDelayedActionComponent` -> `PendingWindupComponent`, and the identifiers
built on it) changes the pool's name in diagnostics output, so a benchmark baseline saved before it
lists that pool under the old name.
