# Change observation is declared per pool (2026-11-03)

- **Shape.** `RegisterPackedPool`/`RegisterMultiPool` (and the pool constructors) take a `ComponentChangeObservation`,
  `Unobserved` by default and fixed for the build. `ComponentChanged` and `ComponentRemoving` have guarded `add`
  accessors: subscribing to an unobserved pool throws, naming the component. A pool of an `IScheduledTimer` component is
  always `Observed` (the timer wheels schedule from it), and `RegisterRelationship` registers its link pool `Observed`.
  The game declares three: `AuraSourceComponent` (AuraSystem), `InventoryItemStackComponent` (ToggleItemHolderSync) and
  `StatModifierComponent` (StatModifierExpirySystem), each in the module that registers and observes it. A module (or
  mod) that observes a pool another module owns asks for it in its own `RegisterComponents` with
  `ComponentManager.ObserveChanges<T>()`, before or after the owner registers it, rather than replacing the owner. A Direct
  pool can't be observed (it raises no change events). `EcsBuilder` closes requests once every module has registered its
  components: a later request, or one for a type nobody registered, fails the build. A replacement only has to keep the
  observation its replaced module registered; another module's request applies to whichever module registers the pool.
- **Why per pool, not per write.** Automatic timer scheduling, relationship consistency and lit-item toggles all hold
  only because no writer can skip the notification. Declaring it once per pool keeps that and tells a future scheduler,
  before the build runs, which pools need their changes collected and which can be written in parallel with no
  bookkeeping.
- **Cost.** None per write: the mode is checked only when subscribing; a write still pays the null check on the backing
  delegate it always did.
- **The contract** (on `ComponentChangeObservation`): a change reaches an observer no later than the end of the system that
  made it. Every delivery is still immediate. Checked against today's observers, for when writes move to workers:
  - Every observer reads the written component by the dense index it is handed, and a dense index is only valid until
    the next removal from that pool. A deferred change list has to carry the written value (or a stable instance key),
    not `(entityId, denseIndex)`.
  - `Relationship` needs immediate delivery: it checks a link when it is written (a refused one is removed and throws),
    and `TryGetTargetEntityId` reads the target side it keeps. Link pools stay main-thread only.
  - `ToggleItemHolderSync` needs immediate delivery as written: `ComponentRemoving` reads the stack before it goes,
    `SwitchOff` passes which toggle it is ending through a field set around the write, and the `IsDestroying` check
    reads the moment of delivery.
  - The timer wheels, `StatModifierExpirySystem` and `AuraSystem` fit, once the value travels with the change.
