# Disabled actions

Replaced the "Disable actions that destroyed body parts make unusable, and show why" TODO. Decisions, so
they aren't re-asked:

- **One rule in Game.** `ActivationQueries.GetBlocker` returns an `ActivationBlocker` -- `NotActivatable` (no
  activator), `MeleeDisabled` (`Delivery.Melee` + `MeleeDisabledComponent`), `NotEnoughMana`, checked in that
  order (structural before transient). `ActionActivationSystem`, `ItemActivationSystem` and
  `TestCombatBehaviorSystem` refuse through it; Presentation reads it through `ActionStateView.GetActionBlocker`/
  `GetItemBlocker`, which resolve the entity's effective action/item (an override's mana cost counts). The
  Presentation-side mana checks are gone.
- **Unavailable vs not ready.** Only a blocker disables: the hotbar dims the slot, arming refuses (key, click,
  double-tap, Inventory "Activate"/double-click), and `ActionTargetingController.Tick` disarms whatever becomes
  blocked while armed. Cooldown and action lock are timers, not blockers: the radial wedge shows them, the slot
  still arms.
- **No silent confirm.** `ActivationQueries.FramesUntilReady` = later of cooldown and (unless FreeCast) lock.
  `PlayerCommands` holds a buffered action until it's 0, and `QueueAction`/`QueueItemActivation` refuse (return
  false, keep whatever was buffered) a command that couldn't be ready before `ExpiryFrames`; `CanQueueAction`/
  `CanQueueItemActivation` ask without queuing. A refused confirm leaves the action armed.
- **Showing why.** `ActivationBlockerText` owns the words and tooltip rows: the hotbar summary (rebuilt when the
  blocker changes), the inventory hover (player's own activatable stacks only -- a sword isn't "deactivated"),
  and an Item Details line (player's own stack, rebuilt when the blocker changes). `UiInputController` shows
  `MouseCursor.No` over a disabled hotbar slot and over the map while the armed action can't be confirmed
  (`MapWindow.IsArmedConfirmRefused`); both are checked ahead of the stationary-mouse shortcut and re-run the
  hover hit test the frame they end.
- **Melee wording is generic** ("No usable arms or hands") until actions declare the parts that perform them.
  Known weakness: regen lifts a 0 HP part within frames, and `BodyPartEffectsSystem` scores once a second, so
  the melee block is rarely seen -- TODO "Body part disablement that lasts".
