# Aura stage 3: power and size, targeting modes, anchors, attribution, modifier checks (2026-10-06)

The rules are in the `CLAUDE.md` files of
`DungeonCrawlerWorld/Game/Modules/Auras` and `Modules/Actions`; this is what was decided, found and measured.

Decisions (confirmed in the plan's reviews, not to be reopened):
- **Totals are dense chunks**, 32x32 `int`, per aura per neighborhood, allocated on first write and
  freed at zero. `int`, not `ushort`: overlapping `ushort` powers pass 65535, and a total wrapping to
  exactly 0 would read as empty and free a chunk still in reach.
- **A source is a power (`ushort`) and a size (`byte`)**; `AuraSourceComponent` stays 8 bytes. Halving
  per tile is gone. Falloff is per aura: `Linear`, `power * (size + 1 - distance) / (size + 1)` rounded
  up, so the edge fades to about 1, or `None`, full power to the edge. Content kept its numbers as
  power and size, so the middle of each aura got stronger (the shrine heals 16, 13, 10, 7, 4).
- **Targeting modes, Ground (default since 2026-10-31) and Target**, the player's choice (T), kept in
  Presentation for the session. Game resolves targets: a request carries a `TargetSelection`, and one
  function (`TargetResolution.Resolve`) turns it into tiles for the activation, the preview, the
  telegraph and NPCs, so what is drawn is what lands. Which activations have a mode and what Target
  affects are the targeting spec's (`Modes`, `TargetModeAffects`); melee, Adjacent shapes and Dodge
  are Ground only.
- **An effect entry says where it lands** (`IEffectEntry.Placement`: `OnEachTarget`,
  `OncePerActivation`, `AtLocation`), so Torch's "attachment mode" is the targeting mode: Target lights
  the entity, Ground anchors the light on the tile.
- **Anchors are ordinary entities** (`AuraAnchor`), ended with their last source, their placer's
  destruction or their neighborhood's unloading; a toggle holding one switches off with it. A maximum
  distance from the caster is a TODO.
- **Attribution is credit only**, to the strongest single contributor at the cell: an entity source's
  entity (an anchor's placer), else the terrain's share, else the aura when several terrain types
  radiate it. The effect still has no source entity. Kill credit follows it.
- **An anchor reaches its placer.** Only sources an entity carries leave it alone; an aura that
  shouldn't hit its placer grants an immunity first -- what makes droppable healing auras and
  explosives work. Toxic Aura holds a Toxic immunity on its user while on.
- **Modifiers are read live, at application**, not snapshotted at the start of a windup. CPU is the
  same either way (one chain walk per amount); snapshotting would add bytes or an allocation to every
  windup -- NPC combat has over 10,000 in flight -- and a capture step beside every entry's apply.
  Incoming modifiers are the target's, unknown until resolution in Target mode, so they are live
  regardless.

Choices made while building:
- `NeighborhoodBits` and `AuraTotals` keep freed bitmaps, chunks and neighborhoods for reuse: freeing
  and reallocating a 131 KB-per-layer bitmap on every step across a seam cost 54 MB over the test walk.
  Found by the zero-allocation test.
- The field used to fix an aura's falloff while it held any source of it, so a definition replaced
  mid-session couldn't strand totals. Since 2026-11-05 no definition changes during a session (a Guid's
  first registration stands; see the data-driven plan's Phase 4 note), so the field reads the falloff
  from the catalog, and the terrain redefinition handlers (`TerrainRegistry.DefinitionChanged`,
  `TerrainCells`) are gone too.
- A Ground windup is resolved from its aimed tile when it ends, like a Target one: the same tiles unless
  the caster moved. A Target selection with nothing on the tile marks nothing and resolves as Ground.
- An emptied anchor is destroyed by `AuraAnchorEndingSystem` the next frame: removals happen inside
  other systems' timer callbacks. Anchors are `NonBlockingKind.None`, so Target never marks one.
- A toggle action switched on in Ground mode anchors what it places on the holder's tile; toggle items
  always place on the holder.
- `AuraSourceIndex` (entity sources by 32x32 chunk, attribution fixed at first placement) lives in
  `AuraField`; an entity source wins a tie with the terrain share; ties between entities go to the
  lowest key. `StatusEffectImmunityGrant` became reversible under a toggle's key: a held immunity is its
  own instance (`StatusEffectImmunityEffects.GrantHeld`/`RevokeHeld`).
- `EffectModifiers.Scale` runs Outgoing on the source entity when there is one and Incoming on the target
  when there is one; damage's Incoming stays at `HealthDamage` and healing's both passes at
  `HealthHeal`, the chokepoints DoTs and regeneration share. Twelve targets were appended to
  `StatModifierTarget` (mana restore and drain, status stacks, proc chance, aura power and size,
  Outgoing and Incoming), so existing values kept their numbers. `IEffectEntry.AmountModifiers` declares
  each entry's pairs.
- **A spell's mana cost goes through the ManaDrain modifiers**: the caster drains itself, so Outgoing
  and Incoming both apply. Before, a spell's cost bypassed every modifier, which the Thrift check found.
  The cost has since become a `ManaDrain` activation effect (see "Costs are activation effects").
- TEMPORARY test content: Fireball (Slot8), the Lantern toggle (Slot9, 4 expansion potions), the Fairy
  Magic Missile override (Delayed, range 8, mode rolled per cast) and 15 mana, the "Radiant" trait,
  30 starting mana, and the four `ModifierTestPotions`.

Measured (Release, headless, seed 1, frames 600-3600, A/B against the commit before the stage; each
phase's run is a different world, since content changed):

| Phase | `EcsContext.Update` ms/frame | Notes |
|---|---|---|
| 1 storage | +7.3% (A's spread 4.3%) | heap 1,225.6 -> 847.6 MB; totals 26,297 chunks, 103.8 MB |
| 2 power/size | 1.764 -> 1.687 (-4.4%) | `AuraSystem` -11.4% |
| 3 targeting | 1.726 -> 1.610 | all within the run's 22% spread |
| 4 placement | 1.790 -> 1.662 | `AuraAnchorEndingSystem` 0.0002 ms |
| 5 attribution | 1.619 -> 1.617 | attribution about 0.04 ms/frame in `AuraSystem` |
| 6 modifiers | 1.555 -> 1.549 | no system flagged |

Storage variants measured in phase 1: 16x16 `int` 91.5 MB, 32x32 `ushort` 52.4 MB, 16x16 `ushort`
47.8 MB, all within noise on frame cost and 11-13 ns a cell. 32x32 `int` was chosen for the `int`
reason above, and because a 16x16 neighborhood's slot array is 96 KB, on the large object heap.
