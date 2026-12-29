# Class exceptions: runtime class grants

Covers the TODO.md entry "Class exceptions: runtime class grants" (remove that entry when the last phase is built).

**Goal:** the player can gain a class in every way the design calls for, and lose the ones that are temporary. NPCs keep at
most two permanent classes.

## The ways a class is added

| Way | When | How long | Example |
|---|---|---|---|
| At spawn | the entity is built | for good | every NPC class |
| First class | entering floor 2, player chooses | for good | any starting class |
| Subclass | entering floor 6, player chooses | for good, beside its parent class | a derivative of the first class |
| Another of a group | floors 6 and 9, player chooses | for good | Four Seasons: a second, then a third element |
| Automatic | entering floor 12 | for good | Four Seasons: the fourth element |
| Temporary | entering each floor, player chooses | until that floor ends; some effects stay | Former Child Actress |
| Achievement | its notification is closed | for good, on top of everything else | Oak Fell |

Not a class, but it follows from them: a **combination** (Ice + Fire) is granted while every class in a set is held.

## What exists, and what is wrong with it

`EntityFactory.Apply` builds a class onto a live entity, and actions, names and "never built twice" already work through its list
of applied parts. These have to change:

1. **Nothing can take a class's effects back.** `ClassEffects.Remove` and `ExpireForFloor` delete only the membership. The applied
   part stays, so the class keeps its actions and its name; its modifiers stay too, with no `GrantorId` to find them by.
2. **An expiry can take a permanent class.** A permanent grant of a class already held for one floor does nothing, so the class
   still goes when the floor ends.
3. **Order numbers repeat after a removal.** `AcquisitionOrder` and `AppliedBlueprintComponent.Order` are both the current count.
   With two of the same number, `ClassQueries.CopyTo` skips a class.
4. **How a class was gained is lost when it goes into a slot.** An achievement class gained before the first class is chosen would take slot 1 and
   count as the primary, so the floor-6 subclass would derive from the wrong class.
5. **Inspection shows two classes at most:** `EntityHeritage` never reads memberships.
6. **An NPC's third class becomes a membership.** It should be refused.
7. **A toggle that is on when its action goes could never be switched off:** `ActionToggleOwner` finds the definition through the
   action the entity no longer has.

## Decisions

### Classes are made of features
- **A class is a list of features.** Each feature is a blueprint part of its own, listed in the class's `Includes`: Tank includes
  "more health" and "faster recovery". The class itself holds only its name and its `ClassFacet`.
- One feature is one thing that can be kept, lost or shared. This is what the Former Child Actress roll works on.
- **A feature declares what it grants**: actions, immunities, NPC behaviors, and stat modifiers through a new
  `BlueprintDefinition.StatModifiers`. Each is written with the feature's Guid as its `GrantorId`, so it can be found again.
- **`Build` on a class or feature may write only what stays for good**: the action lock or simple health of something that had
  none, as Engineer and Tank do now. Mana gained from a first mana action also stays.
- **Refused when the build is configured**: a class or feature that declares a race, size, layer, occupancy, loot box or aura.
  An aura source doesn't record who granted it, so it can't be taken back safely. A class that radiates one grants a toggle action.
- Effects are still credited to the class ("Tank"), not to the feature.

### Losing a class
- **One path:** `EntityFactory.RemoveParts`, the opposite of `Apply`. A part goes only when nothing else still gives it: the spawn
  blueprint, another held class, a held combination, a direct apply or a kept feature.
- `AppliedBlueprintComponent` therefore records why a part is there: `Direct`, `Class`, `Combination` or `Kept` (with the class it
  was kept from).
- In order:
  1. Toggles whose action is about to go or change are switched off, while the definition can still be found.
  2. Modifiers and immunities are removed by `GrantorId`. Modifiers publish the same Expiring/Expired events as one running out, so
     health and ability scores follow with no second rule.
  3. The applied parts are removed, and the build steps run again.
- **Unchanged:** cooldowns (losing and regaining a class never resets one), windups already started (they captured their
  definition), hotkey bindings (the slot works again if the action returns), and spells learned from scrolls or tomes.
- **Only the player loses classes, and only ones gained at runtime.** Spawn classes and NPC classes are for good.

### Where classes are stored
- **Slots hold spawn classes and every NPC class. Everything the player gains at runtime is a membership**, permanent or not.
  This differs from the TODO entry, where permanent ones fill slots first. It fixes 4 above, and `Remove` no longer has to move
  classes between slots. The cost is a few memberships on one entity.
- An order number is the highest held plus one.
- **Gaining a class already held keeps the longer of the two.** Permanent beats temporary, and the grant that lasts longer is
  the one recorded.
- **NPCs: two classes, permanent only.** A third or a temporary one is refused before anything is built. A blueprint with more
  than two classes fails when the build is configured. Admin's "Apply >" disables the option with the reason.

### One service
`ClassGrants` (`Game.Modules.Class`) is the only thing that grants or removes a class at runtime: `CanGrant`, `Grant`, `Remove`,
`CompleteFloor`. Advancement, achievements and Admin Mode all call it. After any change it brings the combinations up to date once
and publishes `ClassesChangedEvent`.

### Combinations
- A combination is a blueprint part with a `ClassCombinationFacet` listing the classes it needs. Mods register them as they
  register any blueprint, so no separate catalog is needed.
- It is applied when the whole set is held, and removed when one is lost. The order gained never matters. Kept features don't
  count as holding the class.
- It is stored as an applied part, not worked out on each read as the TODO entry suggests. Actions, removal and the "actions
  changed" version then work with no extra code.
- **An NPC spawned with both classes gets the combination too**, resolved once per blueprint, with no cost per creature.

### Advancement
- `ClassFacet` gains `IsStartingClass`, `Subclasses` and `Advancement`, a list of rules. A rule has:
  - the floor, or "every floor from N";
  - choose or automatic;
  - the choices;
  - permanent or this floor only;
  - optionally, a group and how many of it must be held.
- **Only the first class's rules are read**: the earliest class with grant kind `Advancement`. Holding four elements therefore
  doesn't offer four sets of choices, and an achievement class never changes the path.
- A class with no rules of its own gets the default: a subclass on floor 6.

| Class | Rules |
|---|---|
| Default | 6: choose a subclass |
| Four Seasons elements | 6: choose a subclass or another element. 9: choose an element, if 2 are held. 12: gain the last element, if 3 are held |
| Former Child Actress | every floor from 3: choose a class for this floor. No floor-6 subclass |

- **Entering a floor makes an offer**, stored on the player until it is taken. A permanent offer waits across floors; a temporary
  one lapses with its floor. Its choices are read live and never include a class held for good.
- If nothing is left to choose, no offer is made.

### Former Child Actress at the end of a floor
- Each feature of the temporary class rolls on its own, from the class module's random stream.
- A kept feature becomes permanent in place: nothing is removed and added again, so health doesn't move and toggles stay on. Its
  effects are credited to "Fire Mage (kept)".
- The rest is removed with the class. A notification lists what was kept and what was lost.
- A feature already kept, or given by another held class, isn't rolled again.

### Achievements
`IAchievementDefinition` gains `Guid? Class`, beside `Lootbox`; either, both or neither. Both are granted when the notification is
closed, through the same unclaimed record. `AchievementLootboxClaims` becomes `AchievementRewardClaims`.

### No new `ActionSource` kind
The TODO entry asks for a class-grant kind. `SourceCause` already names the class on an entity's source, and the applied part
records why it is there, so a new kind would add nothing.

## Phases

Each ends with the tests passing and an in-game check. Tests use classes of their own, never the shipped ones.

**1. Features, and taking a class back.** Built 2026-12-28, awaiting the in-game check. Admin's removal goes through `ClassGrants`, which
Phase 2 extends. The player spawns with no class.
- `StatModifiers` on `BlueprintDefinition`; a facet marking a feature; the configuration checks.
- Tank and Engineer split into features.
- `RemoveParts`, removal by grantor for modifiers and immunities, the reason on applied parts, and both order fixes.
- A round-trip test over every registered class: apply it, remove it, and the entity matches its snapshot from before, apart from
  what is meant to stay. Mod validation runs the same check.
- A test removes a maximum-health class from a hurt entity: the health it is missing stays the same.
- *Check:* apply Engineer to the player, then take it off with Admin's new "Remove class >": its modifier appears in the Health
  window and goes again.

**2. `ClassGrants`, storage and the NPC limit.**
- The service, memberships for the player, the longer-grant rule, and the refusals.
- `EntityHeritage` reads every class, and notices one swapped for another.
- Admin's "Apply >" goes through the service for classes.
- *Check:* give the player four classes; inspection lists all four in order. A goblin engineer takes one more and refuses a third.

**3. Combinations.**
- The facet, resolving at spawn, and updating on change.
- *Check:* gain Ice then Fire, and Fire then Ice: the same spell appears in the Actions window. Remove one and it goes. With a
  combination toggle on, removing a class switches it off.

**4. Floors, offers and advancement.**
- `FloorProgress` holds the current floor. New `FloorCompletedEvent`; `FloorEnteredEvent` gets its first subscriber.
- Admin gets "Finish floor", which moves the floor number on without changing the map, and "Class offers >", which takes an offer.
- Provisional classes: the four elements, one or two subclasses and one combination, on existing spells.
- *Check:* go from floor 1 to 12 twice, once taking a subclass and once taking elements: the offers match the table.

**5. Temporary classes and what is kept.**
- Expiry on floor completion, the roll, the notification, and Former Child Actress.
- *Check:* over several floors, kept features stay and add up, everything else goes, and a class later gained for good stays.

**6. Achievement classes.**
- The class reward, and Oak Fell with a provisional trigger.
- *Check:* earn it on floor 1: it arrives on floor 2, and the floor-6 subclass still comes from the class chosen on floor 2.

**7. Measure and write up.**
- A `phase-performance-testing` A/B. Nothing here runs per frame; the cost to watch is building NPCs, whose class modifiers now
  come from declared data. The world fingerprint will change, because modifiers gain a grantor.
- Notes to `ImplementationNotes/`, rules to the Blueprints and Class `CLAUDE.md` files, then delete this plan.

## Not included
- **The class-selection window.** Offers are taken from Admin's menu until it is built. It will call the same command.
- **EndOfLevelStairs.** It will publish the events that "Finish floor" publishes here.
- **Balance**, and the full list of classes and subclasses.
- **Saving.** The components are described like any other, so they follow whatever saving does.

## Questions, with what I'll do unless told otherwise
1. **How likely is each Former Child Actress effect to be kept?** 25%, the same for every feature, set on her rule.
2. **Which temporary classes can she pick, and from which floor?** Any starting class she doesn't hold, the player choosing, from
   floor 3 (the floor after she takes the class).
3. **Should the player still spawn as a Tank?** Answered: no. No crawler has a class before floor 2, the player and NPC crawlers
   alike, so the player spawns with none and an achievement class earned on floor 1 is granted on entering floor 2.
4. **Do NPCs with two classes get combinations?** Yes.
5. **If a Four Seasons player takes a subclass on floor 6, do the later elements stop?** Yes: floors 9 and 12 need two and three
   elements already held.
