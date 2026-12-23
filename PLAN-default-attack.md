# Plan: Default attack

**Status:** decisions confirmed 2026-12-23. Complete: Phases 1-3 built and checked, Phase 4 documented, 2026-12-23.
IMPLEMENTATION-NOTES "Default attack" has the short form. From TODO.md "Default attack: a bindable action, race-driven for the player" (Game, High).

## Goal

One left click on a creature attacks it until it dies or the player does something else. The attack is whatever is bound
to a new hotbar slot, above F, marked with a cursor instead of a key. The player's race fills the slot, and the
player can bind another action over it.

## Today

- A left press on a creature walks up to it and stops (`MapWindow.TryActOnPress`). Containers, corpses and shops open.
- A click with something armed already walks into range, follows its target and uses it on arrival
  (`ActionTargetingController.TryGetWalkIntoRangeAt`, `PlayerMovementController.WalkToUse`). The default attack reuses this.
- `HotkeySlot.DefaultAttack` already exists, but it is the F slot and holds Dodge.
- Races grant actions to every creature of the race. Quick Attack and Power Attack hit **everything** next to the attacker.

## From your request

- A new slot between the hotbar's two groups (Q/E/R and the number slots), directly above the F slot that holds Dodge. This
  replaces the first request, a slot at the far left.
- A cursor icon instead of a key.
- Only actions can be bound. Default attacks from equipment come later.
- Every race has a default attack, bound automatically. The player can replace it like any other binding.
- Used on a click on any entity with no action of its own (loot, shop). Later, hostile NPCs only.
- One click keeps attacking; the button is not held. The attack repeats until the target dies, the player activates another
  action, the player moves (a dodge doesn't count), or the action's cost can't be paid.

## Decisions

### 1. The slot

- `HotkeySlot.DefaultAttack` becomes the new slot, added at the end of the enum. The F slot is renamed `Utility1`, and
  keeps its place, its key and Dodge.
- The slot has no key: `HotkeySlotLayoutEntry.Key` becomes optional, and the key loop skips it.
- **Position:** the default attack and F make one column, the default attack on top:

  ```
              [⬉]  [1][2][3][4][5]
  [Q][E][R]
              [F]  [Z][X][C][V][B]
  ```

- F moves from the centre to the bottom row. The column lines up with the two rows of number slots, with the usual 1 px
  between slots. The 10 px gaps already on both sides of F set it apart from the rest, so the bar gets no wider.
- **The bar is now always two rows tall**, even while only one row of number slots is unlocked, as at the start of a game.
  That single row is centred vertically, level with Q/E/R. The space kept clear above the bar is already two rows, so no
  other HUD window moves.
- **Icon:** the arrow `⬉`, drawn where the key goes. The game's symbol font has it, so it needs no art. An action's cell
  in the Actions window shows it too. If it reads too much like the `⬆` for Shift, the font also has a mouse, `🖱`.
- **Clicking the slot itself** arms the action, as on any slot. Its right-click menu is also the same: Arm and Unbind.
- **Unbound**, a click on a creature walks up to it, as today. The race's attack stays in the Actions window to drag back.

### 2. What can be bound

- Items and menu commands are refused.
- **Actions that can't be aimed at someone else are refused too:** toggles, dodges, and actions that only affect their
  user (Heal, Battle Fury). Otherwise a click on a goblin could heal you.
- A refused drag shows the refusal cursor, the slot doesn't glow to invite it, and the dragged slot keeps its binding.
- The rule is Game's, enforced in `HotkeyBindingCommands`: `BindAction` and `BindMenuCommand` become `Try...`, as
  `TryBindItem` is. The hotbar asks the same rule for its glow and cursor.

### 3. A race names its default attack

- `RaceFacet` gains `DefaultAttack`, an action's Guid. It is optional, so a mod's race without one leaves the slot empty. A
  test holds that Human, Goblin, Fairy and Ghost each have one.
- `PlayerKit` reads the player's first race, grants that action and binds it. A hybrid uses its first race.
- **Only the player gets it.** Creatures pick at random among all their melee actions and aim at their own tile, which is
  fine for a swing that hits everything around them. A one-tile attack would hit the creature itself.
- The binding is an ordinary one. Equipment can later tell "still the race's" from "chosen by the player" by comparing it
  with the race's action, so nothing extra is stored.

### 4. New single-target attacks, not Quick Attack

Quick Attack hits everyone beside you, so clicking one goblin would also hit a shopkeeper next to you. Each race gets a new
record in `Actions.jsonl` that hits only the tile clicked:

| Race | Action | Damage | Reach |
|---|---|---|---|
| Human | Punch | 18-22 Blunt | 1 tile |
| Goblin | Claw | 18-22 Slashing | 1 tile |
| Ghost | Chilling Touch | 18-22 Magic | 1 tile |
| Fairy | Spark | 8-10 Energy | 5 tiles, a projectile |

- All are Immediate, cost nothing and have no cooldown. Punch and Claw are dodgeable, scale with Strength, and are
  blocked by broken arms as other melee is.
- The three melee ones have a minimum range of 1, so aiming at your own tile never hits you.
- Punch deals Quick Attack's damage to one target, so Quick Attack stays better against groups.
- Only Punch can be seen in game for now, since the player is always Human. The numbers can be edited in the Workshop.

### 5. What a click does

- **Which entity:** the same one as today, the topmost on the tile. Loot and shop still win.
- **What can be attacked** is one Game rule: anything but the player that is alive, has health, and has no loot or shop
  window. "Hostile NPCs only" later changes that one rule. Anything else, such as a wall torch, is walked up to as today.
- **For now this includes shrines**, which have health and can be destroyed. A stray click on the Healing Shrine hits it.
- **In range:** the attack starts at once, ending any walk. **Out of range:** walk into range, following the target, then
  attack. A ranged attack stops walking as soon as it has range and sight. Either way it then repeats (Decision 6).
- **It always aims at the creature clicked**, even in Ground mode. In Ground mode a ranged attack would otherwise land on
  the tile the creature has left.
- **When it can't be used at once:**

  | Reason | Result |
  |---|---|
  | Blocked (no mana, broken arms) | The cursor says why; nothing starts |
  | Its cooldown or the action lock still running | The attack starts and waits for it |
  | Paused | "Denied while Paused", as for an armed action |
  | Winding up something else | Out of range: "Can't move during a windup", nothing starts. In range: starts after it |

- **Clicking the same target again** changes nothing, so rapid clicking neither speeds up nor interrupts the attack.
  Clicking another creature switches to it.
- Delayed actions such as Fireball are allowed, and wind up as usual each time.
- **Unchanged:** anything armed takes the click first; Ctrl inspects; Alt is Force Move.
- **The creature's right-click menu gains "Attack"**, taking the same path, greyed out when blocked.

### 6. The attack repeats

One click starts it. Holding or releasing the button makes no difference, and moving the cursor never changes the target.
Each use goes as soon as the action is ready.

| What happens | The attack |
|---|---|
| The target dies, is gone or can no longer be seen | Ends. It never loots the corpse or picks another target |
| The player activates another action or an item, toggles and FreeCast ones included | Ends |
| The player moves: WASD, or a click that walks somewhere or to a container | Ends |
| The player dodges | Goes on, walking back into range if needed |
| The cost can't be paid, or the action is blocked another way (broken arms, a null zone) | Ends; the cursor says why |
| The target moves out of range | Follows it and goes on. This walking is the attack's own, not the player moving |
| No way to reach the target | Ends; the cursor says why |
| Escape or a right tap | Ends, after cancelling anything armed or winding up first, as today |
| A different action is bound to the slot, or it is unbound | Ends |
| The player dies or is teleported | Ends |
| Staggered or paralysed | Pauses, then goes on |
| Something is only armed, or a window is opened | Goes on, until what is armed is used |

- **Game holds this, not Presentation**, in `PlayerCommands`, which already writes every step and activation of the player's
  and so sees everything that ends it. It also keeps going whichever window has focus.
- The target is held by its `EntityKey`, so a new creature reusing a dead one's id is never attacked.
- Costs are checked before each use by the existing blocker rule, so nothing is half paid.

### 7. Shift

Shift + click on a creature attacks without walking, as Shift already does with something armed:

- **In reach:** repeats as above, but ends when the target leaves reach instead of following it.
- **Out of reach:** used once, as far as reach goes toward it.

### 8. Left out

- Equipment's default attacks, hostility and factions, and binding mouse buttons (each has its own TODO).
- Creatures using their race's default attack.
- Rebinding when a live player's race changes: nothing in the game does that yet, only Admin Mode's "Apply".
- Showing the default attack's range on hover.

## After `PLAN-movement-cooldown.md`

That plan has landed. Three of its rules matter here:

- Walks survive a use, so starting an attack must stop the current walk explicitly. Otherwise the player would hit the
  goblin and then carry on to the old destination.
- An Immediate attack doesn't wait for the current step (changed 2026-12-23), so chasing a target strikes as soon as it is
  in reach.
- After a dodge it searches a new path to the same destination. The attack resumes through that rule.

## Phases

Each ends with a build, the tests, and your checks in game.

### Phase 1: the slot and the race's attack

- **Game:** the enum, `RaceFacet.DefaultAttack`, the four records and their `BuiltInActionIds`, `PlayerKit`, the binding
  rule. The race's action is added to `ResolvedBlueprint.ContentActionIds` so it loads with the player.
- **Presentation:** `HotkeySlotLayout`, `HotbarChrome`, `HotbarContent`, `HotbarBindingDropHandler`.
- **Tests:** the player spawns with the race's action granted and bound; a race without one leaves the slot empty; items,
  menu commands, toggles, dodges and self-only actions are refused, and the slot dragged from keeps its binding; the slot
  is directly above F with one row of number slots and with two, and the bar's height is the same in both; no key presses it; creatures' actions are unchanged.
- **In game:** the slot shows Punch and the cursor icon; it sits above F; drink Hotkey Expansion Potions and see the second row line up
  with it; drag
  Magic Missile onto it, then try a potion, Heal and Dodge; unbind it and drag Punch back; F still dodges.

### Phase 2: the click

One use per click in this phase; Phase 3 makes it repeat.

- `EntityInteractionView` says whether an entity can be attacked, by Game's rule. `MapWindow` and the "Attack" menu option
  start the attack through one `PlayerCommands` call.
- The aim is selected in Target mode wherever the action allows it. `PlayerCommands.MoveToUse` takes the creature to follow,
  since a one-tile melee attack marks nobody.
- Shift.
- **Tests:** in range, out of range, and a target that moves on the way, for melee and ranged, in both modes; only the
  clicked creature is hit; every row of Decision 5's table; loot, shop, armed, Ctrl and Alt unchanged; an empty slot walks
  up; the menu and the click do the same thing; Shift never walks.
- **In game:** punch a goblin beside you and one across the room; click a wandering goblin; stand between a goblin and a
  shop and hit only the goblin; bind Magic Missile and click a far goblin; Shift + click one out of reach.

### Phase 3: repeating

- The attack in `PlayerCommands`: what it targets, when it goes again, and what ends it.
- **Tests:** every row of Decision 6's table; each use goes on the first frame it is ready; clicking the target again
  changes nothing; an attack with a cost stops on the use it can't pay and takes nothing for it; an entity reusing the dead
  target's id is never attacked.
- **In game:** click a goblin once and watch it die, with its corpse left unlooted; click one that flees; dodge mid-fight
  and see the attack resume; drink a potion, cast a spell or tap WASD and see it stop; bind Magic Missile and attack until
  the mana runs out.

### Phase 4: document

- IMPLEMENTATION-NOTES (a new section, and "Pathfinding and click-to-move"), CLAUDE.md's "The map's mouse", and doc
  comments that call F the DefaultAttack slot.
- TODO.md: delete this item; keep "Equipment (Game)"'s part, pointing at Decision 3; add "hostile only" to the factions
  work.
- No benchmark: nothing here runs per creature.

## Answered questions

1. **New single-target attacks** for each race, not Quick Attack (Decision 4).
2. **Toggles, dodges and self-only actions are refused** by the slot (Decision 2).
3. **No holding.** One click repeats until the target dies, the player activates another action, the player moves (dodges
   excepted), or the cost can't be paid (Decision 6).
4. **Shift + click attacks without walking** (Decision 7).
