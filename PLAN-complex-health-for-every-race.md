# Plan: Complex health for every race, or none

**Status:** Complete 2026-12-25. Decisions 1, 2 and 4 confirmed; Decision 3 replaced by the user's own Ghost body. All phases built, and
Phases 1 and 2 checked in game. The measurements below are from a throwaway prototype with a different Ghost; the finished build's are in
IMPLEMENTATION-NOTES "Body parts / Complex health".
From TODO.md "Complex health for every race, or none -- decide before body parts spread further".

## Recommendation

**Every race has body parts. Things that aren't creatures (shrines, shops, chests) keep simple health.** A race that has no
anatomy declares a single part, which plays exactly as simple health does.

The TODO entry's case against this was memory: about 400 MB. That cost is gone, because the three fixes it asked for
have been built since:

| The entry asked for | Now |
|---|---|
| Part names in a shared table | `BodyPartTemplate`s on the race, shared by every creature of it |
| Parts made only when needed | `BodyPartStateComponent` is added the first time something happens to a creature; an unhurt one holds nothing |
| Cached health totals | Not built, and not needed: see the timings below |

An unhurt creature is now cheaper with body parts (0 B) than with simple health (8 B plus the pool's bookkeeping).

## Measured

Prototype: Fairy with 13 parts totalling 100, Ghost with 6 totalling 50, their totals today. Release, headless, seed 1,
frames 600-3600, map 3072, 3 interleaved runs a side; memory from one run a side.

| | Today | Every spawned race with parts |
|---|---|---|
| All systems, ms a frame (median) | 1.273 | 1.100 |
| Health, limb and burning systems together | 0.140 | 0.126 |
| All pools | 235.5 MB | 234.8 MB |
| `BodyPartStateComponent` | 11,577 holders, 5.6 MB | 23,050 holders, 8.1 MB |
| `SimpleHealthComponent` | 67,764 holders, 3.8 MB | 9,515 holders, 0.6 MB |
| Corpses at the end | 2,394 | 7,953 |

**The faster frame isn't a saving to count on.** The two builds played different worlds: with parts, 3.3 times as many
creatures died, and the dead cost less. What the numbers do show is that body parts for every race add no memory, and no cost
large enough to matter against 16.67 ms.

**The deaths are the real consequence.** A creature dies when any one vital part reaches 0, so the same total health lasts
fewer hits. Simulated average hits to kill, each on a random working part:

| | 5 damage | 10 damage | 20 damage |
|---|---|---|---|
| Fairy, simple 100 | 20 | 10 | 5 |
| Fairy, 13 parts totalling 100 | 12.9 | 6.0 | 3.5 |
| Ghost, simple 50 | 10 | 5 | 3 |
| Ghost, 6 parts totalling 50 | 7.4 | 3.3 | 2.3 |
| Ghost, 1 part of 50 | 10 | 5 | 3 |

## Why not the alternatives

- **No race has body parts:** takes out limb injuries, burns on a part, poison on Internal, the Health window's sections and merged
  bodies, and ends the planned work on injury states, limb requirements, severed limbs and equipment slots.
- **Leave it mixed:** every new body part feature must also say what it does for a creature without parts. "Body part
  disablement that lasts" and "Limb requirements" both carry that question now.
- **Give objects parts too:** a chest has nothing to injure. Simple health stays for them, so its code stays too. What goes
  is a *race* with simple health, and the rules for mixing the two kinds.

## Decisions

1. **The rule.** A race must declare at least one part, and at least one vital part, or the build fails naming it (beside the
   16-part check in `BlueprintRegistry`). Without a vital part nothing could kill it.
2. **Fairy: 13 parts, 100 in total.** The first race with wings.

   | Part | Health | Vital |
   |---|---|---|
   | Head | 14 | yes |
   | Torso | 20 | yes |
   | Internal | 10 | yes |
   | Wings | 10 each | no |
   | Arms | 5 each | no |
   | Hands | 3 each | no |
   | Legs | 7 each | no |
   | Feet | 3 each | no |

   A working wing already cancels leg injuries (`BodyPartEffectsSystem`). Losing both wings does nothing more in this plan:
   falling or being grounded belongs to "Limb requirements" (`Flight`).
3. **Ghost: seven parts, 50 in total, and only the Binding is vital** (the user's, in place of a single part). The Binding is the
   magic that binds it to the physical world, to be explored in a ghost feature of its own. Head 8, Body 14, Binding 10, arms 5
   each, hands 4 each. All can be injured by whatever it isn't immune to. `BodyPartType.Binding` is a type of its own, so nothing
   aimed at `Internal` finds it. Average hits to kill at 5, 10 and 20 damage: 7.8, 4.2 and 4.0 (10, 5 and 3 with simple health).
   The test dummy has one vital part.
4. **Totals stay as they are,** so Fairies die in about 40% fewer hits at 10 damage. Test balance isn't being tuned yet. The
   alternative is to raise the Fairy's total now.

**What changes for hybrids.** A race without parts scales the other's whole body today. That rule goes, and ordinary part
matching replaces it:
- Goblin Fairy: 245 today, 255 after (the eleven shared parts average to 235, and the wings add 20).
- Goblin Ghost: 220 today, 305 after: the shared parts average, and the Binding is added as a fourth vital part, with only 10 health.

## Phases

Each ends with a build, green tests and a stop for in-game checks.

**Phase 1: the races.** Body parts for Fairy, Ghost and the test dummy, and the build check (Decision 1).
- Tests: the prototype failed 15 of 7,595 game tests, nearly all in `SimpleHealthRaceTests`, which asserts the old mixing. They are
  rewritten to the new rule. The Workshop's tests weren't run on the prototype.
- In game: hit a Fairy and see the injured part in the inspector; destroy its legs and see it still move at full speed while a wing
  works; destroy both arms and hands and see its melee attacks refused; hurt a Ghost with magic and see its parts injured, and see it die only when its Binding does; poison and burn a
  Fairy; apply Goblin to a Fairy and Fairy to a Goblin from the Admin menu.

**Phase 2: remove what nothing uses.** `RaceFacet.SimpleMaximumHealth`, the scaling in `BodyPlanMerge`, and their branches in
`MaximumHealthShift.GrantRace`. `MaximumHealthScale` stays: a chest that gains a race still turns its simple health into parts.
- In game: apply a race to a chest and to a shrine.

**Phase 3: measure and document.** An A/B against the build before Phase 1, the IMPLEMENTATION-NOTES sections "Body parts / Complex
health" (which still describes `BodyPartComponent`) and "One body from two races", and CLAUDE.md. Remove the TODO entry, and the
simple-health questions in "Body part disablement that lasts" and "Limb requirements" that this answers.

## Not in this plan

Injury states, limb requirements, falling when wings are lost, a balance pass, and moving races into content.
