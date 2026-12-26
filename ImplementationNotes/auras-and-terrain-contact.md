# Auras, terrain contact, Healing Shrine, Holy Ground

Landed 2026-10-01. The healing aura was the second aura effect after lava's Burning; the work made
auras, terrain contact and the glow generic enough that it is content.

What was built:
- **Auras are their own definitions**, not status effects. `AuraDefinition` (Guid, name, glow colour,
  its `Effects`) in `AuraCatalog`, registered by the module that owns each: Burning and
  Poison (`StatusEffectGrant`, topping up), Healing (`DirectHeal`), Light (glow only; the fake
  `StatusEffectType.Light` is gone). A source is an aura id and a strength.
- **One aura field.** `AuraField` holds where every aura reaches and derives the glow from the same
  totals; `MapTintGrid`, its store-access exemption and `AuraSourceAddedEvent` are deleted.
  `AuraSystem` observes the source pool for adds and keeps where each entity source is in the field.
- **Terrain contact is a list of effects** (`TerrainContact`), applied on stepping on and at an
  optional repeat. `ContactDamage*` became `TerrainContact*`. The effects are the shared `Effect`
  lists (`Game.Effects`), not a vocabulary of their own: the first version had `ContactDamage` and
  `ContactStatModifier`, hand-written copies of `DirectDamage` and `StatModifierGrant` that a new
  terrain behaviour would have had to keep adding to.
- **`StatModifierEffects.ApplyOrRefresh`**: one modifier per source, its expiry replaced (since 2026-12-24 one per
  granting definition, keeping the later expiry: "Buffs from one definition never stack").
- **One effect vocabulary** (`Game.Effects`): auras and terrain contacts hold
  the same `Effect` lists actions and items do. Decisions: no source entity means no crit, no
  ability bonus and no Outgoing modifiers; an aura's effects are attributed to the aura
  (`ActionSourceKind.Aura`), not to a source of it; an aura's strength scales amounts only, chosen
  per aura (`AuraMagnitude`); nothing caches whether an entity can be affected -- every tick tries
  again, and a refused tick is reported once per stay; stacks land through
  `IStatusEffectApplier.ApplyStacks` in one call. The aura grid no longer clips a source's reach on
  an unbounded map, so adding and removing one always mirror each other across window shifts. The
  entity-level Burning display shows the highest stack among the entity and its burning parts.
- **Body-part targeting is explicit** (`BodyPartTargeting`). A burn used to land on a body part because
  the entity happened to hold a terrain contact exposure, which tied what an aura did to where the
  entity stood and to the contact dealing damage. Now the granting entry names the part and
  `BurningApplier` knows nothing about terrain. Lava's contact holds 8 stacks on the ground-contact
  part and deals its damage there; lava's aura tops a random part up to its strength each tick, so
  an entity near lava accumulates burning parts -- deliberately far more dangerous than before (a
  goblin standing in lava dies in two to four seconds).
- **Content:** `HealingShrine` (100 health, strength-16 healing aura, half damage, no fire damage,
  immune to Burning, Poison and Paralysis), one per 1,000 Ground cells plus one by the spawn; Holy
  Ground (strength-8 healing aura, 10% damage reduction for five minutes), one cell by the spawn.
- `IStatusEffectAuraApplier` and its registry lost "Aura" from their names: actions use them too.

Decisions:
1. **Glow colour belongs to the aura, not the source.** It is what lets the glow be read from the
   gameplay grid: a cell's tint is the auras' colours weighted by their strength there. One source may
   carry several auras, each with its own reach and colour. Since 2026-10-13 (epic child 2) the blend is
   Presentation's: Game reports power per aura per cell through `AuraView` (`GameViews.AuraView`),
   with each aura's colour as content, and `AuraGlowBlend` mixes them; `AuraField.TryGetGlow` is gone.
   `AuraGlowBlend.BeginPass` reads each aura's colour once per render of the glow cache, so a replaced
   definition shows on the next render, which the field's `Version` moving starts.
2. **Every aura applies on its one-second tick only**, never on entering range -- Healing, Burning and
   Poison alike. Decided for healing (stepping in and out would heal faster than once a second) and
   applied to all for one rule. A fast or lucky entity crosses an aura untouched. This reversed
   grant-on-entry.
3. **Heal amount is the strength at the cell, flat, and overlapping healing auras add.** On a
   creature with body parts the whole amount goes to its most damaged part (regen's rule). Split
   evenly across parts, most of it landed on full parts and was lost, and the floating text -- the
   change in displayed health -- almost never showed.
4. **Holy Ground's blessing is granted on stepping on and every second while standing.** That is the
   pattern for any buff or protection tied to an area or terrain: a repeating contact refreshing a
   timed modifier.
5. **Shrines never move, may stand on lava, never on walls**, and are fixed per neighborhood: rolled
   from the layout seed with their own sequence, so a revisit finds them where they were and no
   creature's roll shifts.
6. **Every contact hit lands on the terrain's body part or the bottommost one.** Lava's repeat hits
   used to land wherever `HealthDamage` picks by default.
7. **A status-effect immunity does not stop contact damage**: the Vial of Warding blocks the burn,
   not lava's hit. Fire immunity that covers both is a 100% `IncomingDamage` reduction conditioned on
   `Damage.Fire` plus Burning immunity, which is what the shrine has.
8. **An aura definition lives with its source; no module registers one.** The first version had
   `BurningAura`, `PoisonAura`, `HealingAura` and `LightAura` classes, each registered by a module,
   named by Guid from the content that radiated them and checked by `AuraContentValidation`, with a
   `HealingAurasModule` existing only to register an aura and the shrine together. That doesn't
   scale to the number of auras real content will have, and it stops an aura being made at runtime.
   Now lava, Holy Ground, the shrine, the Toxic Idol and the torch scroll each declare their own,
   sources hold the definition itself, and the build fills the catalog from the content
   (`AuraContentRegistration`). Holy Ground and the shrine have separate healing auras, so standing
   in both is two ticks a second rather than one tick of their sum -- the same healing.
9. **`AuraField` holds no component pool**, so `GameModuleContext` can build it without making Auras
   a foundation module. Terrain auras are the field's; entity sources are `AuraSystem`'s to place.
10. **Nothing unsimulated gains an exposure**; an entity is exposed when it resumes. Before, a
    stationary entity whose neighborhood became simulated was never exposed.

What went wrong, and what it taught:
- **Spawn order decides what pools cost.** Random shrines planned a row at a time had ids interleaved
  with the creatures', so their components touched every page of four pools' entity indexes: +31 MB
  of pools for 9,000 shrines and the aura system 18% slower. The slowdown was cache pressure, not
  aura logic -- two experiments with healing disabled still showed it. Planning a neighborhood's
  shrines first, in batches of 64, took it to +7.5 MB and no measurable frame cost. Recorded as a
  rule for the real generator in TODO.md "Real map generation".
- **A second aura costs every move a lookup.** With Healing in the field beside Burning, each move
  checked two auras. A coverage bit per cell (`NeighborhoodBits`) settles a move that is in no aura;
  a move inside one still pays a hash lookup per aura.
- **The world fingerprint hashes component type names**, so a rename changes it with no change in
  behaviour. Compare every pool's count and distinct values between builds instead
  (`Invoke-MemoryReport.ps1`) when a phase renames a component.
- **Building the field before the startup heap compaction** raised peak working set by 210 MB. It is
  built after it, under its own startup scope ("Aura Field Build"). It is built from the radiating cells
  population's plans listed (`AuraField.EnsureBuiltFrom`), not by reading the map for them (290 ms of 1.7 s); terrain
  announced as changed before it is built makes it scan the map after all, and `EnsureBuilt` alone always scans.
- **The skeleton guard caught a real bug**: a source placed in a frozen neighborhood re-checked the
  exposures of the unbuilt creatures around it.
- **Shrine planning took 125-210 ms on the worker** until its rolls moved from `new Random(seed)` to
  `SeededRandom` (4.8 ms). The first walk on that build had a 54 ms frame with a gen-2 collection;
  the walk after the fix had neither. Not proven to be cause and effect.

Measured, final build against the build before the work (2026-10-01, seed 1, frames 600-3600, map 3072):

| | Before | After |
|---|---|---|
| Headless Release, whole update (`ab-20261001-153812.json`, 5 runs, spread 3.9%) | 1.4473 | 1.4759 ms/frame (+2.0%) |
| ... aura system | 0.2901 | 0.3141 (+8.3%) |
| ... terrain contact system | 0.0308 | 0.0330 (+7.1%) |
| ... MovementSystem / BurningSystem | 0.1953 / 0.1491 | 0.1999 / 0.1362 |
| ... worst frame | 4.6-6.0 ms | 6.5-8.8 ms |
| Headless Debug, whole update (`ab-20261001-153450.json`, 3 runs) | 4.1099 | 4.1755 (+1.6%) |
| ... aura system | 0.7290 | 0.8013 (+9.9%) |
| Windowed Release: update / `MapWindow` draw / worst frame | 2.55 / 0.61 / 21.1 ms | 2.11 / 0.41 / 7.3 ms |
| Memory: pools / live heap / peak working set | 171.8 / 969 / 1,419 MB | 179.4 / 1,002 / 1,464 MB |
| Entities at start / built | 654,259 / 73,210 | 663,205 / 82,524 |
| Startup: session setup + presentation + shell | 2,561 ms | about 2,350 ms |
| Window shift walk: mid-load worst frame | 21.31 ms | 20.83 ms |
| ... loads done, worst frame | 14.37 ms | 8.37 ms |

Nothing is flagged by the benchmark's rule. The refactor alone (through Holy Ground) was within a few
percent everywhere and removed a grid, a terrain scan and 190 ms of startup. The aura system's 8% is
the second aura's lookup on moves inside an aura; the memory is 9,300 shrines and their aura's reach.
The windowed figures are one run each, hours apart, so they show direction only. Open items are in
TODO.md "Aura follow-ups".

## Aura stage 1: source-move scans, source names, planning rolls (2026-10-02)

What changed:
- **A cell's occupants are read as a span** (`IMapQuery.GetOccupantEntityIdSpanAt`), valid until that
  cell's occupants change. A reader that runs open-ended code per occupant copies first
  (`ActivationEffectResolver`, `ProcessingTierSystem`, `TerrainContactSystem`): a stale span fails
  silently where the old list threw. The frame's moves are read the same way
  (`FrameEventBuffer.ItemSpan`).
- **A source is scanned by its own reach, and a move scans only the cells that changed sides.** An
  exposure can end only where the source's old diamond covered and its new one doesn't, and start
  only in the reverse: about `2R + 1` cells each way for a one-tile step instead of the whole
  diamond. The whole diamond is scanned when a source is added, removed or first placed, and when its
  last placement exposed nobody because it wasn't simulated then (`SourcePlacement.ExposedOccupants`).
  `AuraField.MaxScanRadius` and `SourceSplatting` are deleted. (Since 2026-12-16 walls stop auras, and a tile in both
  diamonds may be seen from one place and not the other, so a move scans both whole diamonds again: "Field of view and
  darkness".)
- **A resync adds each source at its new position before removing it at the old one.**
  `NeighborhoodBits` drops a neighborhood's coverage bitmap when its last bit clears, so the other
  order freed and reallocated 393 KB on every step of a neighborhood's only source. Found by the
  zero-allocation test, not by review.
- **Sources have names** (`ActionSourceNaming`, `GameViews.ActionSourceNaming`): an entity's recorded
  name, a terrain's or an aura's `Name` read by id at display time, or the kind. The Health window
  shows the Ability Score window's source popup for stat-modifier and status-effect rows
  (`IStatusEffectDisplay.GetSource`); a row whose effect records no source has no popup. Both windows
  read the cursor from `PointerState`.
- **Layout and population roll from `SeededRandom`.** Planning one 1024x1024 neighborhood went from
  109 to 87 ms (Release, tiered compilation off, median of 9); a roll is 4.2 ns against 6.8. The
  saving is per roll, about 8 million of them a neighborhood. **Every world for a given seed changed**
  (seed 1 ends frames 600-3600 at fingerprint `A66729EC8E9FEBC4`), so benchmarks saved before this
  are a different world; the default A/B baselines were re-recorded. The 110 ns-a-roll anomaly once
  seen in the shrine loop did not appear in either pass.

Measured (headless, seed 1, frames 600-3600, 5 runs a side, against the commit before the work, before
the planning-roll switch):

| | Before | After |
|---|---|---|
| Release, whole update (`ab-20261002-161607.json`) | 1.9065 | 1.8001 ms/frame (-5.6%) |
| ... `TestCombatBehaviorSystem` | 0.6014 | 0.5211 (-13.3%) |
| ... `ProcessingTierSystem` / `TerrainContactSystem` | 0.0211 / 0.0575 | 0.0185 / 0.0536 |
| ... `AuraSystem` / `DeathSystem` | 0.5075 / 0.0071 | 0.4991 / 0.0069 |
| ... worst frame | 7.1-10.2 ms | 7.3-8.9 ms |
| Debug, whole update (`ab-20261002-161332.json`) | 5.3308 | 5.3125 (-0.3%) |
| Allocated over the range (one run each) | 229.7 MB | 204.2 MB |

The aura system is flat because the benchmark world has almost no moving sources; the scan work shows
only where one moves. The two builds end in different worlds, cause not established. `DeathSystem`
did not fall, so the removal scan a dying source pays is not what raised it, and neither is the death
count (TODO.md "Aura follow-ups"). Unloading a neighborhood with its shrines is covered by a
teleported walk through the whole session (`AuraEvictionWalkTests`): the field afterwards matches one
built from scratch across the border.
