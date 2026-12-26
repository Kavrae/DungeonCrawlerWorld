# NPC decisions (Engine.Decisions, Game.Modules.NpcBehavior)

The temporary chain (`TestCombatBehaviorSystem`) is replaced by composed behaviors: what a creature does is its
blueprint's `Behaviors` grants, chosen by the engine's dual-utility arbiter in `NpcDecisionSystem`. The rules are in
`DungeonCrawlerWorld/Game/Modules/NpcBehavior/CLAUDE.md`; this is what was decided, found and measured (2026-11-13).

Decisions, so they aren't re-asked:
- Dual utility: a rank ceiling, then a weighted random among candidates within a 0.25 cutoff. The cutoff is the game's option.
- One way to queue a turn, `IntentWriter`. A frame stamp on the action lock was rejected: it adds a field, a write and a read and
  removes nothing.
- Choosing and acting are two passes over a bucket, so a later fork (`PLAN-multithreading.md`) changes no seeded world. A creature
  can lose a visit that way: `LootNearby.Act` re-checks its target and idles when a neighbour took it. The two passes cost ~2%.
- Deciding and stepping stay two systems, because the player's steps go through `MovementSystem` too.
- No behavior names an action or item by Guid: it finds what to use by tag among what the creature holds. `SelfHeal` picks the
  stronger spell, weaker spell, stronger consumable, then weaker consumable: renewable before non-renewable.
- Weights: Boss Aggression x2 and Caution x0.25; goblins Flee x3 with a 0.1 baseline panic, pack courage and fear within 8 tiles.
- Fear is the Dread aura's `StatModifierGrant` on Caution, not a status effect. No Admin Mode weight tuner, and no Workshop tab
  until blueprints are content. Races attack the test dummy until factions exist.

As built:
- A behavior set's id is its blueprint's session id; an entity with applied parts uses the set of `BlueprintRegistry.Compose(spawn,
  applied...)`. An empty set holds no `NpcDecisionComponent`, so chests and shops are never visited.
- `LocalTierRoster` follows deciders, not movers: the map telegraphs only the Local windups it names, and a stationary fighter
  winds up too.
- **A fresh Flee needs a hostile beside it.** With one merely in sight, Flee was the only rank-3 candidate and always won, so every
  creature ran from anything it saw. Committed, it goes on while its target lives and a hostile is in sight within 3.
- **Cornered doesn't flee:** Flee applies only when a step takes the creature farther away.
- `NpcDrives.RuntimeTargets` maps a drive to its stat target; the value multiplies the weight, base 1, floored at 0.
- **Read the modified health maximum.** Against the stored one a Boss read about 160% healthy, so it never fled and healed too late.
- Later: errands ("NPCs use shops") remember their shop through the commitment's target.

Cost (Release, headless, seed 1): `NpcDecisionSystem` 0.44 ms a frame against the old chain's 0.31, about 560 decisions a frame.
Per decision in Debug: EngageMelee ~1.0 microseconds, RangedAttack 0.7, SelfHeal 0.4, LootNearby 0.2.
