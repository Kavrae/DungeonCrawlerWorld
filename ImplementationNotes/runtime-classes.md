# Runtime classes: gaining, losing and combining them (2026-12-29)

The player gains classes in play, any number of them; an NPC holds two at most, all for good. The rules are in
`Game/Modules/Class/CLAUDE.md` and `Game/Blueprints/CLAUDE.md`; these are the reasons.

**The ways a class is gained**

| Way | When | How long | Example |
|---|---|---|---|
| Spawn | the entity is built | for good | an NPC's classes |
| First class | floor 2, chosen | for good | any starting class |
| Subclass | floor 6, chosen | for good, beside its parent | Cryomancer |
| Another of a group | floors 6 and 9, chosen | for good | a second and third element (Four Seasons) |
| Automatic | floor 12 | for good | the fourth element |
| Temporary | every floor from 3, chosen | that floor, some features kept | Former Child Actress |
| Achievement | its notification is closed | for good, on top of the rest | Oak Fell |

- **Floor 2, not 1, for every crawler**, the player and NPCs alike. The source has no player classes on floor 2 either; that is
  too long to wait in a game. So the player spawns with none.
- **Features exist so there is something to take back.** Before them a class's modifiers held no grantor, so losing it left them
  behind. A feature is also the unit Former Child Actress keeps or loses, and what two classes can share.
- **No aura on a class or feature**: an aura source doesn't record who granted it. A class that radiates one grants a toggle action.
- **What the player gains is always a membership, never a slot.** An achievement class gained first would otherwise have taken slot 1
  and counted as the first class, so the floor 6 subclass would have come from the wrong one.
- **Offers are worked out, not stored.** Each held class records the floor that gave it, so an offer is open while its floor is
  reached and no class came from it. One left alone waits, and the next opens once it is taken. Nothing can fall out of step.
- **Only the first class's rules are read**, or four elements would make four sets of offers. A Four Seasons player who takes a
  subclass on floor 6 leaves the elements: floors 9 and 12 need two and three held.
- **Automatic classes are checked after a gain, never after a loss**: a check on every `ClassesChangedEvent` would give a removed
  automatic class straight back, and one for a single floor would never end.
- **Combinations are applied parts, not worked out on each read**, so their actions, their removal and the "actions changed"
  version need no code of their own. NPCs get them too, resolved once per blueprint.
- **Former Child Actress keeps each feature at 25%** (`FeatureKeepChance`, on her rule). A kept feature is made permanent in place
  rather than removed and added back, so health doesn't move and a lit toggle stays on.
- **An achievement's class has its own record of being owed** (`UnclaimedAchievementClassComponent`), apart from its loot box's: closed
  on floor 1, it outlives the notification until floor 2.
- **No `ActionSource` kind for class grants.** `SourceCause` already names the class, and an applied part records why it is there.
- **Admin's "Apply" once made a second path**: it gave a class on floor 1 and left the first-class offer open. Hence the refusal in
  `ClassGrants` itself, and "Apply" of a starting class taking the open offer.
- **Temporary content**: the four elements, Cryomancer, Pyromancer, Frostfire and Oak Fell (its trigger, binding an action to a
  hotkey, included) are there to test with, marked TEMPORARY. "Finish floor" moves the floor number only; no other floor's map is built.

**Measured** (Release, headless, seed 1, 3072², frames 600-3600) against the commit before the feature, which also takes in a code
review committed with its first phase: `EcsContext.Update` 1.083 -> 1.058 ms/frame with the player still, 1.164 -> 1.147 walking,
nothing flagged. Pools 230.5 MB both. Starting up and building the world 3.61 -> 3.73 s. The world fingerprint changed: modifiers
hold a grantor, and the fingerprint counts pools, so each new component changes it even with the same world.
