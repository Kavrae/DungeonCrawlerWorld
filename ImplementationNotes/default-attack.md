# Default attack (2026-12-23)

One left click on a creature attacks it until it dies or the player does
something else. Decisions, so they aren't re-asked:

- **The slot** is `HotkeySlot.DefaultAttack`, above F in the hotbar's Utility column. It has no key
  (`HotkeySlotLayoutEntry.Key` is null) and shows the cursor arrow `⬉` where the key goes. F is `Utility1` and still holds
  Dodge. The bar is always two rows tall; a single row of number slots is centred.
- **What it holds is Game's rule** (`DefaultAttacks.CanBe`, enforced by `HotkeyBindingCommands`): an action that can be aimed
  at someone else. Items, menu commands, toggles, dodges and self-only actions are refused, with the refusal cursor and no
  glow, and the slot dragged from keeps its binding.
- **A race names the player's** (`RaceFacet.DefaultAttack`, optional; a hybrid's is its first race's). `PlayerKit` grants and
  binds it: an ordinary binding, so "still the race's" is a comparison with the race's action and nothing more is stored.
  Creatures don't get it: they pick among all their melee actions and aim at their own tile, which a one-tile attack
  would hit.
- **New single-target actions, not Quick Attack**, which would also hit the shopkeeper beside the goblin clicked: Punch
  (Human), Claw (Goblin), Chilling Touch (Ghost) and Spark (Fairy, a projectile). The melee three have a minimum range of 1,
  so none can hit its user.
- **What can be attacked is one rule**, `AttackTargets.CanBeAttacked`: anything else on the player's layer that is alive, has
  health and has no loot or shop window. Shrines count for now. "Hostile only" will change this rule alone.
- **It aims at the creature, never a tile** (`PlayerAttackRules`): at its nearest footprint tile in range, whichever was
  clicked, and in Target mode wherever the action allows it, whatever mode the player is in.
- **`PlayerCommands.Attack` holds the attack**, not Presentation, because it already sees everything that ends one. It isn't in
  the use slot, so a wait of any length never expires it, and a use the player asks for goes ahead of it. The target is an
  `EntityKey`, so a creature reusing a dead one's id is never attacked.
  - **Goes on through** a dodge, a Stagger, a hold in place, arming something, opening a window and the target moving away,
    which it follows. The walk it makes is its own, not the player moving.
  - **Ends when** the target dies, goes or is out of sight; the player uses anything else, moves or walks; the slot holds
    something else; Escape or a right tap reaches it; its own windup is cancelled; or the player dies or is teleported.
  - **Ends with the reason at the cursor** (`AttackRefused`) when a cost can't be paid, the action is blocked, or there is no
    way to the target. The blocker is asked only when a use is due, so mana regained while the lock ran counts.
  - **Clicking the same target again changes nothing**, so rapid clicks neither speed it up nor interrupt it.
- **Shift never walks.** In range it repeats, and ends when the target leaves range. Out of range it is used once, as far as
  its reach goes toward the target.
- **A click and the menu's "Attack"** are one path, `MapWindow.TryAttack`. The option is greyed out while the action is
  blocked.
- **Tests:** `DefaultAttackTests` (the slot, the races, the binding rule) and `PlayerAttackTests` (what starts, repeats and
  ends an attack). It was not benchmarked: nothing here runs per creature.
