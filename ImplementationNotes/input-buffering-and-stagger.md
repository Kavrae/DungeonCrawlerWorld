# Input buffering, instant Dodge, and Stagger

Replaced the "New user input cancels buffered input" TODO. Model follows action-game convention (single-slot
buffer with a short expiry; held movement sampled, taps buffered; dodge cancels windups; hitstun clears the
buffer). Decisions, so they aren't re-asked:

- `Game.Modules.Actions.PlayerCommands` is the only writer of the player's `NextMapPosition`,
  `PendingActionActivationComponent` and `PendingItemActivationComponent`. One slot (move / action /
  consumable) until 2026-12-23, now one for a use and one for a move, each newest-wins; `ExpiryFrames` = 0.25s on the
  simulation clock (pausing doesn't age it; tune after more play). When each is written: "Movement on its own cooldown".
  The Game-side requests stay one-shot -- buffering lives entirely in `PlayerCommands`.
- Writing a command that takes a turn withdraws what the game hasn't taken yet: a use clears an untaken step, a move
  removes an unconsumed activation request (a FreeCast use that moves nobody is no turn, and does neither). A move is buffered as a direction, resolved at write time; a
  blocked newest direction clears the step rather than falling back to an older one.
- Held movement is not a command: with no move waiting, the held direction is written only while the player is at
  rest and no use that takes a turn is pending. Releasing keys cancels nothing. The old 0.25s repeat cooldown and
  the "only while at rest" queue gate in `PlayerMovementController` are gone; the movement cooldown alone paces
  steps. Opposing keys still sum to neutral, and a fresh neutral press clears a buffered step.
- A FreeCast use ignores the lock, so one that's ready is written at once.
  Escape/right-click cancel order: disarm -> clear the buffer -> cancel the windup; each reports "cancelled" so
  a no-op still falls through to the corpse context menu.
- `ActionTiming.CancelsWindup` (`"cw"`, Dodge only): a successful activation cancels the caster's windup and frees the
  lock and movement that windup held, never a lock an attack set, for NPCs too. The Dodge's step is written by the buffer only on the player's
  `ActivationUsedEvent` for that Dodge, so a refused Dodge gives no free step.
- The map's "Inspect" option neither checks nor starts the action lock (2026-11-20; `PlayerActionGate`, which
  only it used, is gone): checking new targets costs only the time it takes to read them.
- `MovementSystem` moves the player every frame (`BeginFrame`) and skips them in its tiered buckets --
  otherwise the player was only visited every 15 frames and a step (Dodge's included) landed up to 0.25s late.
- Stagger = cancelling a buffered action. `Tag.Staggering` (PowerAttack only; keep it rare) makes
  `ActivationEffectResolver.Apply` publish `EntityInterruptedEvent` (`InterruptionCause.Stagger`; Paralysis publishes it as `HeldInPlace`, handled the same way) per target hit, after the dodge skip and never
  for the source. `ActionsModule` cancels the target's windup and **keeps** its lock (the windup's time is
  lost -- that cost is what justifies windup attacks' power); `PlayerCommands` clears its slot. A pending
  Dodge step survives a Stagger, and held movement isn't staggered (a deliberate choice for now: a key held
  through a Stagger still steps once the movement cooldown clears). `WindupCancel.TryCancel(..., releaseLock)`
  is the one cancel path for Escape (release), Dodge (release) and Stagger (keep). Unrelated to
  `FrameDeadline.AfterStaggered`.
