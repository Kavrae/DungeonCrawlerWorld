# Plan: Movement on its own cooldown

**Status:** approved 2026-12-23, the one-frame pause of an Immediate use included. Complete:
Phases 1-4 are built and checked, Phase 5 measured and documented. **Changed later on 2026-12-23:** no use waits for the
step under way or a dodge any more (built and checked the same day); where this plan says one does (Decision 2's table, Decision 5), IMPLEMENTATION-NOTES
"Movement on its own cooldown" holds the current rule. From TODO.md "Movement off the action lock again: walking and casting together" (Game, High) and the first part
of "Walking and action animations" (Presentation, High).

## Goal

A walk carries on through whatever you use on the way. The action lock no longer slows walking, a step delays an action
by no more than the rest of that step, a dodge costs movement time only, and a walk is drawn as one steady movement at
any speed. Turning on a lantern mid-walk doesn't show in the walk at all.

## Today

- `MovementSystem` waits for the action lock, and each step sets it (about 30 frames, 42 on a diagonal). A step
  therefore delays the next cast, and a cast delays the next step.
- The player's input is one turn at a time. `PlayerCommands` buffers one command. `IntentWriter` clears the step when an
  action is queued and the pending action when a step is. Any activation ends a walk.
- Dodge has a cooldown of its own as long as the action lock (`"cl"`), and frees whatever lock is running (`"rl"`).
- The slide lasts until the lock ends, at most 15 frames, so an ordinary 30-frame step glides and then stands still.
- **There is also a one-frame gap between steps.** Input is read after the simulation's frame, so the next step is only
  written once the lock has already ended, and is taken a frame late.

## Already decided

- Movement has its own cooldown, from Dexterity on its own curve, not reading `ActionLockFrames`. The diagonal x1.41
  and the Legs/Feet penalties move onto it.
- Dodge uses the movement cooldown, with a step's length, and never the action lock.
- A windup starts once the current step has finished, and blocks walking until it completes or is cancelled.
- The slide lasts exactly the movement cooldown.
- NPCs follow the same rules.
- **While moving (2026-12-23):**
  - Immediate and Delayed uses finish the current step, act, then resume the path.
  - A FreeCast use fires at once and doesn't affect movement at all.
  - A dodge cancels the current step, happens at once, then walks a new path from its new tile to the same destination.
  - A toggle behaves as its timing does.
  - Walking resumes by the movement cooldown, never the action lock. A cancelled step stays on its new tile.

## Decisions

### 1. The cooldown lives on `MovementComponent`

- New fields: the frame the entity may step again, the cooldown's total length (for the hotbar wedge), what set it (a
  step, a dodge or a windup), and whether the next step is a dodge's, already paid for (Decision 4). Nothing ticks; readers compare frames.
- One static class in Movement, `MovementCooldown`, is the only code that reads or writes it.
- **Length:** 30 frames at Dexterity 1 down to 15 at 300, the same numbers as the action lock to start with but as
  separate constants. Movement modifiers apply next, then the diagonal, then rounding, with a minimum of 1 frame.
- `StatModifierTarget.MovementLockFrames` is renamed `MovementCooldownFrames`. ExampleMod's Moss and
  Example Chill use it and change with it.
- **Side effect:** Engineers and Goblin Engineers lose their 10-20% faster walk, because it came from
  `ActionLockFrames`. They still act faster. Giving them a movement modifier too would restore it.

### 2. What touches which timer

Timing alone decides. A toggle has no rule of its own: a FreeCast toggle behaves as FreeCast, an Immediate one as
Immediate, a Delayed one as Delayed.

| | Action lock | Movement cooldown |
|---|---|---|
| Step | not waited for, not set | waited for, set to the step's length |
| Immediate | waited for, set | waited for, not set |
| Delayed (windup starts) | waited for, set to its end | waited for, set to its end |
| FreeCast | not waited for, not set | not waited for, not set |
| Dodge | not waited for, not set | cancels a step's, then adds its own (Decision 4) |
| Windup cancelled by the player | released | released |
| Stagger | kept | kept |
| Paralysis | held, as today | not written: a step also checks `IsHeldInPlace` |

- **A step never reads the action lock.** Walking resumes when the movement cooldown is clear, whatever the lock is doing.
- Reading Paralysis's hold directly means a cure needs to restore nothing for movement.
- **Stagger:** the Animation TODO says it "sets both". Today a Stagger sets no lock: it cancels a windup and keeps that
  windup's lock. This plan keeps that rule for both timers, so staggering someone who isn't winding up still only drops
  their buffered input.

### 3. A running cooldown keeps its length

- A leg wounded mid-step changes the next step, not the current one, as locks and cooldowns already work.
- The slide reads the cooldown's end every frame, so if anything does change it, the slide's remaining time follows
  without a jump in position.
- **Alternative:** rescale the running cooldown when speed changes. The TODO's "a leg wounded, a slow" example asks for
  this. It needs every Dexterity and movement modifier change watched, to correct at most the rest of one step.

### 4. A dodge pays for the step it cancels

- It goes at once over a step's cooldown, then **adds** its own length to what was left. Only another dodge's cooldown
  makes it wait.
- So over time dodging is never faster than walking, and a dodge right after a step is followed by up to two steps' wait.
- A dodge in place costs a straight step. A diagonal dodge adds the diagonal's extra when its step is taken.
- **A dodge still cancels a windup** and frees both its timers, with no penalty. It no longer frees an attack's lock:
  it doesn't need to, since the lock no longer stops movement. Attack, dodge, attack is therefore no faster than
  attack, attack.
- After a Stagger, a dodge moves you at once but the rest of the Stagger is still owed.
- **Content:** `"rl"` becomes `"cw"` (cancels a windup) and `"cl"` becomes `"mc"` (uses the movement cooldown). `"mc"`
  is refused beside `"cd"` or on anything but FreeCast. Three records change: Dodge, "Example Long Step copy", and
  ExampleMod's Long Step.

### 5. Using something while moving

| | Immediate, Delayed | FreeCast | Dodge |
|---|---|---|---|
| Current step | finishes first | carries on, untouched | cancelled |
| The use | once the step has ended | at once | at once |
| Then | the path resumes | the path was never interrupted | a new path to the same destination |

- **Position:** the rules move an entity to its new tile the moment a step starts, and only the drawing lags behind. Every
  use fires from the tile the entity is on when it activates, so a FreeCast in the middle of a step fires from the new
  tile.
- **A cancelled step stays on its new tile**, whether a dodge or the player cancelled it, and never goes back. That
  forgives an action pressed a few frames early. A dodge carries the figure on from where it is drawn.
- **FreeCast never touches movement:** it holds back no step, delays none and clears none. Turning on the Lantern
  mid-walk leaves the walk and its slide exactly as they were.
- **When a use is over:** an Immediate use when it lands, a Delayed one when its windup ends or is cancelled. The next
  step then waits only for the movement cooldown, which is already clear after an Immediate use.
- **If the action lock outlasts the step,** walking goes on, since steps don't read the lock. The use goes at the end of
  the first step to finish once the lock is clear.
- **The 0.25 s input buffer never drops a use that is waiting for a step.** (Built in Phase 1.)
  - A use is refused, as today, unless the lock and its own cooldown will clear within 0.25 s, or by the end of the
    current step if that is later.
  - Once accepted it stays until it goes, however long the step under way, or one that starts afterwards, still takes.
  - Only a step counts. A windup also holds movement, and a use pressed early in a windup is still refused.
  - When a use and the next step are both due, the use goes first, so a walk can't starve it (Phase 3).
  - A newer use, Escape, a Stagger and Paralysis still drop it.
- So an Immediate or Delayed use normally fires from the tile it was confirmed on. One that waited for the lock, or a
  FreeCast that waited for its own cooldown, may fire from a step further on, still aimed where it was confirmed.
- **Cost:** a crawler with badly wounded legs waits out a long step before anything but a FreeCast. Today the same press
  is refused.
- **Buffer:** `PlayerCommands` holds one use and one move, each newest-wins, so tapping a movement key doesn't drop a
  waiting cast. When both are ready, an Immediate or Delayed use goes first. Escape clears both.
- **`IntentWriter`** stays one turn at a time for Immediate and Delayed. A FreeCast use no longer clears the step, and a
  step no longer withdraws a pending FreeCast use.
- Actions and items share all of this.

### 6. The path survives a use

- **Every use leaves the walk's destination alone**, whether it is a tile, an entity, or into range of something. Held
  WASD and a held button resume the same way.
- **After a dodge** a new path to the same destination is searched from the new tile, before the next step.
- **Only these end a walk:** arriving, a new destination, a WASD press, Escape, a teleport, death, its target gone, and
  being blocked. Confirming an armed action out of range is a new destination: it walks into range of that instead.
- **Escape during a windup** cancels the windup and the walk resumes. A second Escape stops the walk. A walk stopped
  mid-step finishes sliding onto its new tile and stays there.
- A new walk is still refused during a windup, with today's cursor text.
- **A walk into range** arrives when the player may step **and** the action lock is clear, following its target while it
  waits. Otherwise a spell cast on the way could get the arrival's confirm refused.

### 7. The slide

- It lasts the step's cooldown, and the next step is taken on the frame the slide ends: `PlayerCommands` writes a step
  one frame early, for the frame the cooldown ends on, and a use the same way. Never while a windup is resolving or a waiting use is due on that
  frame: both go first.
- The cap rises from 0.25 s to 1 s. A normal step is at most 42 frames, so only badly wounded walkers reach it. Without
  a cap they could be drawn up to a tile from where they can be hit for several seconds.
- A dodge still slides 2.5 times as fast as its own step's length, not counting what it owes from Decision 4.
- An Immediate use mid-walk holds the figure still for one frame between two steps. A FreeCast use holds it for none.
- **For later: action animations are anchored on the sprite's slide position, not the entity's tile.** A FreeCast fires
  mid-step from the new tile while the figure is still drawn on its way there, so an animation placed on the tile would
  play ahead of the character. It reads `MapEntityMotion.OffsetOf` every frame, as health bars and badges do. Also
  noted in TODO.md, "Walking and action animations".
- **Creatures** are visited every 15 frames near the player, so a 27-frame cooldown really means 30. `MovementSystem`
  rounds a creature's cooldown up to its next visit. Their speed is what it is today, the slide becomes exact, and it
  costs nothing. Finer creature speeds would mean visiting them more often, and are left out.

### 8. Creatures follow the same rule

- A creature decides once its step has finished, and makes one choice, as today. An action therefore always falls between
  two steps, and "fight or flight" stays one choice.
- Its lock doesn't stop it moving either, but it chooses to stand while the lock runs unless it is committed to a move
  (Flee). So a goblin can drink and keep running, but doesn't wander off between punches.
- While locked it is asked only whether it carries on with its commitment (`BehaviorArbiter.Continue`): nothing else is
  weighed, so it can't pick a new move. A creature held in place (Paralysis) decides nothing.
- A windup holds steps through the frame it resolves on (`MovementCooldown.HoldsStep`), since steps are taken before
  windups resolve: a creature deciding on that frame would otherwise step first and land its attack from the new tile.
- FreeCast could be used mid-step, as the player's can, but no creature behavior uses one today. "NPCs dodge" (TODO) will
  need to decide mid-step.
- This replaces the first draft's second choice per decision, which let creatures act in the middle of a step.

### 9. Left out

- Walk-cycle and action animation frames: they need flipbooks and the character art that hasn't arrived.
- A creature that has stepped away is on its new tile at once, though drawn in between, as today.
- Balance: retreating while firing gets stronger for the player, since the action lock no longer holds them still. Tune
  by the curve after playing.

## Phases

Each ends with a build, the tests, and your checks in game.

### Phase 1: the cooldown, and dodge on it (complete 2026-12-23)

- `MovementComponent`, `MovementCooldown`, `MovementSystem`; `StandardActionLockFrames` loses its movement half.
- `Windups.Begin` and `WindupCancel` write both timers. `ActivationQueries.FramesUntilReady` counts the movement cooldown
  for Immediate and Delayed, never for FreeCast, and only another dodge's for `"mc"`, for actions and items alike.
  `Activations.TryUse` checks the same rule.
- Dodge: the timing flags, their codec and records, the charge, and the paid step (`IntentWriter.StepFromActivation`).
- Readers: `EntityStepView`, the hotbar wedge, Item and Action Details text ("Cooldown: one step"), `NpcDecisionView`.
- `PlayerCommands` waits on the movement cooldown to step. Still one slot, and a use still ends a walk until Phase 3.
- **Tests:** length by Dexterity, wound and diagonal; every row of Decision 2; dodge mid-step, twice, in place, diagonal,
  mid-windup, staggered and paralysed; many steps and dodges never outpace walking; the codec's refusals.
- **In game:** walk on straight after an attack; dodge mid-step; hold a direction and press dodge repeatedly; wound a leg
  and dodge; cancel a Power Attack with a dodge; the blue action dial stays still while walking.

### Phase 2: the slide (complete 2026-12-23)

- `MapEntityMotion` follows the cooldown's end, with the new cap. Steps are written a frame early. Creature cooldowns are
  rounded to their visits.
- **Tests:** steps back to back leave no still frame, straight and diagonal; a changed end keeps the position; the cap;
  a dodge's length; a creature's slide ends on the visit it steps on.
- **In game:** a long walk, straight and diagonal, looks steady; the same with a wounded leg; watch goblins wander.

### Phase 3: using things without losing the walk (complete 2026-12-23)

- The use and move slots, an Immediate or Delayed use going ahead of the next step, FreeCast beside a step in
  `IntentWriter`, walks that survive a use, the new path after a dodge, and arrival for a walk into range.
- **Tests:** for each kind of use, action and item, mid-step: when it fires, from which tile, and that the walk reaches its
  original destination; a walk with FreeCast uses and toggles in it takes the same steps on the same frames as one
  without; steps go on while a use waits for the lock; the next step after an Immediate use ignores the lock; a dodge's
  new path; Escape during a windup, then again; a WASD tap while a cast waits; a walk into range with the lock running.
- **In game:** on one long click walk, use Magic Missile, a potion, the Lantern, Fireball, Battle Fury and a dodge, and
  arrive where you clicked; toggle the Lantern repeatedly and see no hitch in the walk; the same with WASD held;
  walk to a chest, dodge on the way, and it still opens.

### Phase 4: creatures (complete 2026-12-23)

- The decision gate, and the inspector's lines for what a creature is waiting on.
- **Tests:** no Immediate or Delayed action starts mid-step; a fleeing creature that heals keeps fleeing; one that attacked doesn't wander off
  while its lock runs; the determinism scenario; a Dread-frightened goblin still flees.
- **In game:** a hurt goblin drinks while fleeing; goblins in melee stand and fight.

### Phase 5: measure and document (complete 2026-12-23)

Results: IMPLEMENTATION-NOTES "Movement on its own cooldown". Cost per step wasn't measured: no gauge counts steps, and
`MovementSystem`'s total didn't change (0.084 ms a frame on both sides).

- Headless A/B with the `phase-performance-testing` skill against a build saved before Phase 1, watching
  `NpcDecisionSystem`, `MovementSystem` and `AuraSystem`. Creatures behave differently, so compare cost per decision and
  per step as well as totals.
- IMPLEMENTATION-NOTES ("Dexterity action lock", "Input buffering, instant Dodge, and Stagger", "Steps slide and the
  camera follows"), CLAUDE.md, and doc comments that say a step sets the lock.
- TODO.md: delete this item and the Animation entry's first part, keeping its note on where action animations are drawn; update "NPCs dodge" and "Crawling", which name the
  action lock and `MovementLockFrames`.
