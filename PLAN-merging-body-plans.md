# Plan: Merging body plans when an entity gains a second race

**Status:** Complete 2026-12-24, every phase built and checked; written up in IMPLEMENTATION-NOTES "One body from two races" and "Changing size: hybrids, Grow and Shrink". Decisions 1-4, 6 and 8 confirmed 2026-12-23, with a Rat race (Decision 9) in place of the Lizard first proposed.
Decisions 5 and 7, the Rat's numbers and "More than two races" are proposals.
Phase 1 built and checked 2026-12-23. Phase 2 built and checked 2026-12-23. Phase 3 built 2026-12-23 and checked 2026-12-24, with the inspector now listing every race and class. Phase 4 built and checked 2026-12-24, with the Grow and Shrink test spells and Tiny as a size added on request. Phase 5 measured 2026-12-24: +1.4% a frame within a 1.7% spread, +2.5 MB of pools.
From TODO.md "Merging body plans when an entity gains a second race" (Game, High).

## Goal

Any two races combine into one sensible body by rule, with no pair written by hand: at spawn or on a live entity, hurt or
not, whichever race came first, and for races a mod adds.

## Today

Found by reading the code; not reproduced in a running game.

- `EntityBodyParts.TemplatesOf` puts the second race's parts after the first's, so a Human Goblin has 22 parts: two heads,
  four arms.
- **Undamaged hybrid:** the first hit calls `CreateState`, which throws, since 22 is more than `MaximumParts` (16).
- **Damaged, then gains a race:** the state component already exists, so the new parts are never seeded. Parts 11-15 read
  0 health. Reading part 16 or later is past the end of the array, so even listing the parts should throw.
- **One race with body parts, one without** (not in the TODO entry): a Goblin Fairy holds both a body plan and a
  `SimpleHealthComponent`. Damage, healing, totals, costs and the Health window all check simple health first, so its body
  parts are ignored. A burn on a body part still damages that part, so the two disagree. `GoblinFairy` is a built-in
  composite, so this one is in the game now.
- Two races without body parts already merge: the pool averages their maximums and keeps missing health.

## How other games do it

Only games that combine creatures by a general rule. Games whose pairings are each written by hand are left out.

| Game | What combines | Rule for parts | Rule for numbers |
|---|---|---|---|
| **Cassette Beasts** | Any two of its 120 monsters | Each monster is also built as separate animated parts; fusing mixes the two sets by procedure. Order changes the look. | Form stats are averaged. On unfusing, both get the same *proportion* of health the fusion had left. |
| **Impossible Creatures** | Any two animals | The player picks which animal supplies each place: head, front legs, torso, back legs, tail. One part per place. | Stats come from the chosen parts (torso: defence; legs: speed). |
| **Jade Cocoon** | Any two minions, repeatedly | The first keeps its general build and gains traits of the second. Swapping the order gives a different creature. | Elements average (100 water with another element is 50/50). |
| **Pokémon Infinite Fusion** (fan game) | Any two Pokémon | One is the head, one the body. | Each stat is `(2 x dominant + other) / 3`, the dominant one depending on the stat. |

Two that don't merge two races, but whose body models are useful:

- **Dwarf Fortress** makes animal people by applying a shared template to an animal. They get arms even if the animal has
  none, and their size is the average of the animal's and a human's. Each still has its own entry, so this isn't any two.
- **Caves of Qud**'s Chimera grows a random limb from any body, attached to any existing limb. The extra limb works fully.

**What they agree on:**
- Matching places give **one** part, never two. None of the four stacks both bodies.
- The **first** creature sets the overall form.
- Numbers are **averaged**, sometimes weighted.

I found none that merges per-part health on a creature that is already hurt, so Decision 5 is ours.

Weaker evidence: the Impossible Creatures rules come from search excerpts of its manual and a review, as the manual
wouldn't load for me. The others were read directly.

## Decisions

### 1. Matching parts become one; unmatched parts are added

- A part of the second race matches a part of the first with the same `BodyPartType`: same name first, then in order. Each
  part matches once.
- What is left over is added at the end.
- So the merged body has, for each type, **the larger of the two counts**: Human + Goblin has 11 parts, and a two-armed
  race with a four-armed one has four arms.
- A second head appears only if one race has two. No existing pair changes what kills a creature.

### 2. A matched part averages the two maximums

- The first race gives the part's name and position (Decision 4). It is vital if either race says so.
- Averaging is what two simple-health races already do. It also makes health the same whichever race came first.
- `BodyPartTemplate.BaseMaximumHealth` becomes a `float`, so averages aren't rounded.

| Part | Human | Goblin | Both |
|---|---|---|---|
| Head | 40 | 90 | 65 |
| Torso | 65 | 100 | 82.5 |
| Internal | 15 | 90 | 52.5 |
| Each arm | 20 | 15 | 17.5 |
| Each hand | 5 | 5 | 5 |
| Each leg | 30 | 25 | 27.5 |
| Each foot | 10 | 10 | 10 |
| **Total** | **250** | **390** | **320** |

An added part keeps its own race's maximum, so a race with extra limbs adds health.

### 3. A race without body parts scales the other's

- The body plan wins, and the entity holds no simple health.
- Every part is scaled so the total is the average of the two races: Goblin (390) + Fairy (100) gives 245, so each part is
  x0.63.
- For this the maximum must be known without building, so it moves from `Build` to `RaceFacet.SimpleMaximumHealth`
  (Fairy, Ghost, the test dummy). `EntityBuilder` grants it.
- An entity whose simple health came from something else (a chest, a shop) and then gains a race with body parts converts
  the same way, its own maximum standing in for the race's. Its share is kept on the entity
  (`BodyPartStateComponent.MaximumHealthScale`), since no race pair knows it. A Tank built before its race is the same case.
- `MergeBaseMaximum` on an entity with a body plan adds no simple health, so the two can never coexist again.

### 4. Part ids never move, and the first race sets the posture

**Ids.** The first race's parts keep their ids, and added parts come after them. A burning part, a saved snapshot and the
damage already taken all stay on the right part, with nothing to remap.

**Positions.** `VerticalPosition` orders the parts of one body, and each race numbers its own. It decides which part is
topmost and bottommost, and nothing else. Two races may put the same part at different heights: a human's head is above
its torso, and a rat's is level with it.

- **A matching part takes the first race's position.** Human first is upright; Rat first is horizontal. A hybrid already
  looks like its first race, so its body agrees with its picture.
- **Not averaged:** the races' numbers aren't on one scale (a rat's head at 2 is as high as it gets, while a human's 2 is
  a hand), and a half-raised head would fit neither race.
- **An added part keeps its place between the parts the two races share.** Its height is read off between the nearest
  shared parts below and above it, then placed at the same point between them on the first race's body. Beyond the
  highest or lowest shared part, it keeps its distance. If shared parts sit level on its own race, the one lowest on the
  first race is used. With no shared parts, the two bodies' lowest and highest points are lined up.
- **Level parts:** the one listed first wins, as now. So a race lists its head first, and a rat's topmost part is its head.
- `VerticalPosition` becomes a `float`, so an added part can fall between two others. Existing numbers don't change.

A rat with four legs and no arms, merged with a human both ways:

| Part | Human | Rat | Human first | Rat first |
|---|---|---|---|---|
| Head | 5 | 2 | **5** | **2** |
| Torso, Internal | 4 | 2 | 4 | 2 |
| Arms | 3 | none | 3 | 1.67 (added) |
| Hands | 2 | none | 2 | 1.33 (added) |
| Legs | 1 (two) | 1 (four) | 1 (two of them added) | 1 |
| Feet | 0 (two) | 0 (four) | 0 (two of them added) | 0 |

Either way there are 15 parts, the topmost is the head and the bottommost a foot. With Rat first, the arms hang between
the body and the legs. One height scale shared by every race, as this plan first proposed, would have put them above the
head.

### 5. Gaining a race while alive

- **Existing part:** current health moves by as far as its modified maximum did, so missing health is kept, as
  `MaximumHealthShift` does. It never drops below 1 because of this.
- **Disabled part:** stays at 0 and disabled, with its regen lockout.
- **Added part:** starts at its full modified maximum.
- **Simple health turning into a body plan:** every part starts at the same fraction of health the entity had.
- **A corpse** gains no health: every part it gains is at 0.
- **This also happens during a spawn:** a Tank's bonus writes the state component before a later race is built. So the
  rule runs wherever a race is granted, not only in `Apply`.
- A third race is still dropped, and now adds no health either. Losing a race isn't built, since nothing does it.

### 6. Limits: 16 parts per race, 32 per entity

- The merged count can never exceed the two races' counts added together, so with these limits **every pair fits**, mods'
  races included. There is no per-pair check, and no crash in the middle of a fight.
- A race with more than 16 parts fails the build by name, so a mod finds out in validation.
- **Cost:** `BodyPartStateComponent` grows from 132 to 260 bytes, and the disabled mask from `ushort` to `uint`. Only
  creatures that have been hurt hold one. The pool starts at 20,000, so that is about 2.6 MB more at startup.

### 7. Where the merged plan lives

- `BodyPlanMerge`: one pure function from an ordered list of `RaceFacet`s to a `BodyPartTemplate[]`. It is only ever given
  two for now (see "More than two races").
- `BlueprintRegistry.BodyPlanOf(race1, race2)` caches the result per pair, and clears it when a definition is replaced. A
  single race returns its own array.
- The TODO suggested `ResolvedBlueprint`. A race gained through `Apply` belongs to no single resolved blueprint, while
  `RaceSlotsComponent` always names the pair, so the pair is the better key.
- `EntityBodyParts` then reads one array instead of two, which removes the "first or second" branch from every read.

### 8. Size is the average of the two races, rounded down

- Each side of the footprint is averaged on its own and rounded down. A race that names no size is 1x1.

| First | Second | Both |
|---|---|---|
| 1x1 | 2x2 | 1x1 |
| 1x1 | 3x3 | 2x2 |
| 2x2 | 3x3 | 2x2 |
| 3x1 | 1x1 | 2x1 |

- The order of the races doesn't matter, and the result is never larger than the larger race, so it stays within 3x3.
- **This replaces "the first race's size"** in `BlueprintRegistry.Resolve`. Skeletons read the same value, so a frozen hybrid
  already has its right size.
- **At spawn, a size set by something other than a race still wins:** a composite's (Goblin Foreman, 2x2) or the spawn's own.
- **On a live entity, its current size is averaged with the new race's,** whatever set it: a 3x3 fairy that gains Human
  becomes 2x2, and a 2x2 Goblin Foreman becomes 1x1. A third race, which is dropped, changes nothing.
- **Tiny isn't a size here.** It is an occupancy marker and merges as it does today. (Grow and Shrink, added later, do treat it as the size below 1x1.)
- Every built-in race is 1x1, but the test map spawns some fairies at 2x2 and 3x3, so those can shrink today. Nothing can
  grow until a race is larger than 1x1.

**Gaining a race while on the map** can change the footprint, which nothing does today:
- **Shrinking** always fits, and keeps the same origin tile.
- **Growing** takes the first position that still covers where it stands and is clear of walls and blocking entities. If
  there is none, it moves to the nearest open space within 3 tiles. If there is none of those either, it keeps its old size.
- `World` gets one resize method, which updates every tile the entity covers. The change is recorded as a move, so auras,
  tiers and terrain contact follow it. `EntityMovedEvent` gains the old size, so terrain contact charges only the tiles newly
  covered.
- The player's walk finds a new path when their size changes, to a destination worked out again for the new size (added in Phase 4).

### 9. A Rat race

- The first race that isn't upright, so Decision 4 can be seen in the game. It becomes the first Janitor Mob later (TODO.md
  "Janitor Mobs"), and the source material has human and rat hybrids.
- The body in Decision 4's table: Head, Torso, Internal, four legs and four feet. There is no tail, as no body part type
  exists for one.
- 1x1, Ground, blocking, glyph `r`, and Claw as its default attack. Its Quick Attack deals 5, half a goblin's.
- Weak, as the least dangerous janitor: 60 health. A Human Rat has 185, whichever race came first.

| Part | Rat | Human Rat |
|---|---|---|
| Head | 10 | 25 |
| Torso | 20 | 42.5 |
| Internal | 10 | 12.5 |
| Each arm, hand | none | 20, 5 |
| Two of the legs, feet | 4, 1 each | 17, 5.5 each |
| The other two legs, feet | 4, 1 each | 4, 1 each |

- Spawned only from Admin Mode until Janitor Mobs are built.

## More than two races

The rules can be chained: the merged body of two races is itself a body, so a third can be merged into it. This plan still
stops at two. What already works for three or more, and what doesn't:

| Rule | Chained |
|---|---|
| One of each matching part, larger count | Works. The order doesn't change the counts. |
| Part ids | Works. Each new race's parts go after the existing ones. |
| Positions | Works. The first race still sets the posture. |
| Averaged health and size | **The last race counts most.** Averaging pair by pair gives shares of 25%, 25% and 50%. |
| 32 parts per entity | **No longer always fits.** Two races of 16 can fill it. |
| `RaceSlotsComponent` | **Holds two races** and drops a third. |

Size shows the problem with averages: 1x1, 1x1, 3x3 chains to 2x2, but 3x3, 1x1, 1x1 chains to 1x1.

**To allow three later:**
- Every race counts equally: average over the whole list, not over the last result. So the merge function takes a list from
  the start (Decision 7), and only the callers change.
- Size on a live entity gives the new race one share among all of them.
- A race that would push the body past 32 parts is refused with a clear message. Human + Goblin + Rat has 15.
- `RaceSlotsComponent` needs more slots, 2 bytes per creature for each, unless padding covers it. Its comment gives that cost
  as the reason for two.

## Not in this plan

- A third race: see above.

- **Limb penalties.** They read the merged body as it is. Their known faults (penalties multiply per limb, any working
  wing cancels leg damage) belong to TODO "Limb requirements". A Human Rat's extra legs meet the first one.
- Appearance, layer and default attack: still the first race's.
- Converting Fairy and Ghost to body parts (TODO "Complex health for every race, or none"). Decision 3 works either way.

## Phases

Each phase stops for your check.

### Phase 1: one body from two races

- Decisions 1, 2, 4, 6, 7 and 9.
- Admin Mode's "Apply >" leaves out anything that can be spawned on its own, which hides Goblin, Fairy and Ghost. It offers
  every race from now on, or the later checks can't be done in game.
- **Tests:** Human + Goblin in both orders (11 parts, the table's numbers); a four-armed and a winged test race; same
  names in a different order; two 16-part races with nothing in common; a 17-part race refused by name; every pair of
  built-in races; Decision 4's table in both orders, with level, missing and out-of-range shared parts; replacing a race
  drops the cached plan.
- **In game:** in Admin Mode, "Apply > Human" on an unhurt goblin, then hit it. It has 11 parts and nothing crashes. Spawn
  a Rat and apply Human, and apply Rat to an unhurt goblin: both have 15 parts. Human first waits for Phase 2: the only
  Human in the game is the player, whose Tank bonus already counts as a change to their parts.

### Phase 2: gaining a race while hurt

- Decision 5, for races that both have body parts.
- **Tests:** the TODO's case (damage a Goblin, apply Human, check every part's health, the count, topmost and bottommost,
  and that a burning part keeps its id); a disabled arm stays disabled; a Boss and a Tank, whose modifiers scale the shift;
  a corpse; a snapshot saved and restored.
- **In game:** hurt a goblin and set it alight, apply Human, and watch the Health window: same wounds, same burning part.

### Phase 3: body parts with simple health

- Decision 3, and its conversion in Decision 5.
- **Tests:** Goblin + Fairy in both orders and by `Apply`; never both kinds of health at once; Fairy + Ghost unchanged; the
  Tank baseline; a chest given a race; damage, healing, regeneration, costs and Poison on a converted creature.
- **In game:** spawn a Goblin Fairy: the inspector lists body parts. Apply Goblin to a half-dead fairy: every part is at half.

### Phase 4: size

- Decision 8.
- **Tests:** the table, in both orders; a composite's size and a spawn's size win; a skeleton and a built entity agree;
  growing in the open, beside a wall, beside a creature and with no room; shrinking frees the tiles it left; terrain contact
  hits only newly covered tiles; an aura source and the player's walk after a change.
- **In game:** apply Human to a 3x3 fairy: it shrinks to 2x2, and you can walk where it stood. Growing is covered by tests
  only, since no built-in race is larger than 1x1.

### Phase 5: measure and document

- A headless A/B against a baseline saved before Phase 1: damage and burning paths, pool memory, startup.
- Seeded worlds change if a Goblin Fairy is among the spawns, so compare timings, not fingerprints.
- IMPLEMENTATION-NOTES (new section), CLAUDE.md's Blueprints section, and delete the TODO entry.

## Questions

Answered 2026-12-23:

1. **Matching parts average their maximums** (Decision 2).
2. **The larger count of each part, not the sum** (Decision 1).
3. **A race without body parts scales the other's** (Decision 3).
4. **16 parts per race and 32 per entity** (Decision 6).
5. **Positions follow the first race** (Decision 4), and **size is averaged, rounded down** (Decision 8).
6. **A Rat race** rather than a Lizard (Decision 9).

## Sources

- Cassette Beasts: [Fusion](https://wiki.cassettebeasts.com/wiki/Fusion), [Stat](https://wiki.cassettebeasts.com/wiki/Stat)
  and a [developer interview](https://filmstories.co.uk/gaming/creature-collecting-gets-an-analogue-upgrade-in-cassette-beasts/)
- Impossible Creatures: [manual](https://manualmachine.com/gamespc/impossiblecreatures/1118220-user-manual/) and
  [TweakTown review](https://www.tweaktown.com/gaming/1855/impossible_creatures_review/index.html) (search excerpts only)
- Jade Cocoon: [The Art of Merging](https://lparchive.org/Jade-Cocoon/Update%2004/)
- Pokémon Infinite Fusion: [fusion calculator](https://www.poketools.com/fusion-calculator)
- Dwarf Fortress: [Animal people](https://dwarffortresswiki.org/index.php/Animal_people)
- Caves of Qud: [Chimera](https://wiki.cavesofqud.com/wiki/Chimera)
