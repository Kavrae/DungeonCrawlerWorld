# Movement on its own cooldown (2026-12-23)

A step no longer waits for the action lock or sets it, and
(since later the same day, replacing the rule that a use waits for the step under way) no use waits for the movement
cooldown, a dodge's included. The two timers are independent: **the action lock delays uses, the movement cooldown delays
steps and dodges, and only a windup holds both.**

- **`MovementCooldown`** (`Game.Modules.Movement`) is the only code that reads or writes it: a deadline on
  `MovementComponent`, its total length, what set it (`MovementCooldownCause`: a step or a dodge) and whether a
  dodge has already paid for the next step. A windup's hold is a deadline of its own beside it (`HeldByWindupUntilFrame`), so
  starting and cancelling a windup mid-step never shortens that step. Nothing ticks.
- **Length:** 30 frames at Dexterity 1 down to 15 at 300, on constants of its own, then `MovementCooldownFrames` modifiers
  (legs and feet), then the diagonal, rounded once. A running cooldown keeps its length. Engineers and Goblin Engineers
  lost the 10-20% faster walk their `ActionLockFrames` modifier used to give; accepted.
- **Timing alone decides what a use waits for**, toggles included:

  | | Action lock | Movement cooldown |
  |---|---|---|
  | Step | ignored | waited for, set |
  | Immediate | waited for, set | ignored |
  | Delayed | waited for, set to the windup's end | ignored; the windup holds steps until it ends |
  | FreeCast | ignored | ignored |
  | Dodge | ignored | waits only for another dodge's; adds a step's length to what is left |

- **A dodge adds, never resets** (`"ck":"CostsMovement"`, `ActionTiming.UsesMovementCooldown`, FreeCast only and in place of a cooldown of its own), so
  dodging is never faster than walking. It cancels the step under way and leaves its user on the new tile. Its step is
  taken the frame after the dodge, and a use of the player's that takes a turn is held until then
  (`PlayerCommands.HasPaidStep`): writing one clears the step.
- **A windup holds steps through the frame it resolves on** (`MovementCooldown.HoldsStep`): steps are taken before windups
  resolve, so one taken on that frame would have the windup land from the wrong tile.
- **Every use leaves the walk alone.** `PlayerCommands` writes a step or a use a frame early, for the frame it may go, so
  no frame is lost between two steps. When a use that takes a turn and a step are both
  due on the same frame, the use goes first, from the tile it was aimed from, and the step a frame later. A FreeCast use is written beside a step (`IntentWriter`'s `keepsStep`, `keepsPendingUse`).
- **A walk into range arrives, and uses what it came to use, the frame its tile is reached** and the action lock is clear
  (`PlayerWalk.StopIfArrived`), in the middle of the last step's slide.
- **A waiting use walked out of its reach is refused, spending nothing.** Steps go on while it waits for the lock, so when it
  comes due from another tile `PlayerCommands` asks `TargetResolution.WouldLand` (Resolve itself, never a second aim rule);
  one that would land on nothing is dropped with "No target in reach" at the cursor (`WaitingUseRefused`).
- **A step a use withdraws is given back:** a walk's to the walk, a tapped move's to the move slot until it would have
  expired. A dodge gives back neither, being the newer move.
- **A dodge during a walk's last slide** walks back to the chest or shop for the same purpose, or opens it where the dodge
  lands when that still touches it (`PlayerMovementController.UpdateArrival`). Any other step drops the arrival.
- **Creatures** follow the same timers but decide only between steps, so nothing they use starts mid-step. A locked one is asked only whether it carries on
  with its commitment (`BehaviorArbiter.Continue`): it drinks while fleeing and keeps running, but doesn't wander off
  between attacks. Their cooldown is rounded up to a whole number of visits, so the slide is drawn at the speed it has.
- **Measured** (Release, headless, seed 1, frames 600-3600, 3 runs a side against the `pre-movement-cooldown` baseline; the
  worlds differ, since creatures behave differently): `EcsContext.Update` 1.326 against 1.289 ms a frame, with no
  row past the script's threshold of 10% and 0.02 ms (ab-20261223-180853). A decision costs
  0.88 against 0.87 microseconds. With `--benchmark-player-walk`, 1.320 against 1.314 (ab-20261223-181401). The worst frame
  moved because one-off spikes in `ItemActivationSystem` and `DeathSystem` (about 10-13 ms) fall on different frames; the
  baseline has them too.
