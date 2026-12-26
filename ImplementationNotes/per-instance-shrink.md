# Per-instance shrink (phase 5)

Phase 5 of the same entry: the components that stayed per-entity, made smaller rather than shared.

- **`InventoryItemStackComponent`, 56 -> 24 B** (2026-09-23), the largest pool in the game at 584,429
  stacks: 133.5 -> 74.6 MB. Its two `Guid`s were 32 of those bytes. The item definition id is interned
  to a `ushort` handle (`ItemIds`, the same append-only shape as `EntityIdentities`) and exposed as the
  same `ItemDefinitionId` property, so no caller changed. The stack instance id became a `uint`
  counter, which did ripple: it is the id a hotkey binding, a pending activation, a drag payload and a
  shop transfer all carry, and `IHotkeySlotBinding` had to become generic in its id type because an
  action is still a catalog `Guid` while a stack is now a counter. `FirstAcquiredUtcTicks` became a
  4-byte `AcquiredSequence` counter -- the "recently acquired" sort only ever needed the order, and
  building a stack no longer reads the clock.
- **`MovementComponent`, 40 -> 32 B**: `TargetMapPosition`/`NextMapPosition` are stored as sentinel
  positions (`TransformComponent.UnplacedCoordinate`) and still read as `Vector3Int?`, so the 4 bytes
  of padding each `Vector3Int?` spent on its flag are gone and no call site changed.

Pools 397.7 -> 178.0 MB against the pre-phase-4 baseline, peak working set 1,717 -> 1,389 MB,
allocation building the world 1,922 -> 1,477 MB, `EcsContext.Update` -8.5% with no regression above
threshold.

What is left in that pool is the `ItemDefinition? Override` reference (8 of the remaining 24 bytes):
moving it out needs a side table with a real owner, since a stack can be removed by its entity being
destroyed. See `TODO.md`'s "Component size audit".
