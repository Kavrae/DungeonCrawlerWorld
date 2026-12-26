# Component writes: write scopes and struct updaters (2026-11-03, scopes 2026-11-06)

- **Two forms, one notification.** Every in-place write is versioned and observed, whichever form makes it.
  - **A write scope** (`PackedComponentWrite<T>`, `MultiComponentWrite<T>`, `DirectComponentWrite<T>` in Engine's
    `Stores`): a `ref struct` from `Write(id)` (throws when the entity has none), `TryWrite(id)` (check `.Found`),
    `WriteByDenseIndex(index)`, or a Multi pool's `TryWriteFirst(id, matcher)`. `.Value` is a `ref T`; `Dispose` marks
    the write changed and fires `ComponentChanged` once, after the write, as an updater does. It is always the variable
    of a `using`: the `CAD0001` analyzer (`Cadence/Analyzers`, on `[MustBeDisposedByUsing]`) fails the build otherwise,
    a discarded result or a chained `pool.Write(id).Value.X = 1` included.
  - **A struct updater**: `TryUpdate`/`UpdateByDenseIndex<TUpdater>` with `where TUpdater : unmanaged,
    IComponentUpdater<T>` (`void Update(ref T component)`), and Multi's `TryUpdateFirst(id, matcher, updater)`. No
    delegate overloads and no state tuples.
- **Which one.** An updater stays when it is shared by several call sites (`MovementComponentUpdates`,
  `ShiftCurrentHealthUpdate`, `ShiftCurrentManaUpdate`, `AddQuantityUpdate`, ...), carries logic (a clamp, a check, a
  condition: `TakeHealthUpdate` clamps at 0, `ShiftedHealthUpdate` floors at 1), or is an engine timer helper
  (`Engine.ECS.Systems.ScheduledTimerUpdates`: `SkipOwedPeriodsUpdate<T>`, `SetNextTickUpdate<T>`). A periodic timer's
  re-arm is `timer.AdvanceOnePeriod(period)` on the `ref` either form hands it. A single-site write that only assigns fields is a scope at its call site, with no struct. A
  shared updater sits beside its component (`internal`); the rest are private nested structs in the type that uses them.
- **Matchers.** Multi's operations by match (`TryGetFirst`, `RemoveFirst`, `CountMatching`, `TryUpdateFirst`,
  `TryWriteFirst`) take an `unmanaged` `IComponentMatcher<T>` (`Matches(in T)`), so one matcher picks out an instance
  for every operation; a timer's is `TimerKeyMatcher<T>` by `IKeyedScheduledTimer.TimerKey`. An unconditional "remove
  any one" is `RemoveByDenseIndex(GetFirstDenseIndex(id))`. Writes and updates are called on the pool, where the type
  arguments are inferred: `ComponentManager` has neither (it couldn't infer the component type, and each call paid a
  lookup and a type test).
- **Find-or-add** writes inside the scope and returns when found; the `Add` goes after the block. **No structural
  change to a pool while one of its scopes is open**: in Debug a pool counts its open scopes, and `Add`, every removal,
  `Clear`, `ReserveDenseCapacity` and `Resize` throw while the count isn't zero (a resize would leave the scope writing
  to the old array, a removal would swap another entity into its slot). A Direct pool's `Add` moves nothing and isn't
  guarded. Release checks nothing and pays nothing. The observers `Dispose` fires run after the scope's last use of its
  `ref`, so they may change the pool.
- **No raw mutable `ref`.** There is no public mutable `GetByDenseIndex`, no `IncrementVersion*` and no mutable
  `DirectComponentPool.Get`: each let a caller write without notifying. Only the timer wheels claim and release a
  deadline without notifying, through Engine's `internal` `GetByDenseIndexUnobserved`, because their own
  `ComponentChanged` handler schedules from that pool and a notifying claim would schedule itself again.
- **Scopes are main-thread only.** A scope is a write made now, on the thread running the system. A write recorded on a
  worker and applied later by the main thread in a fixed order would be an updater: a plain value, and `unmanaged`, so
  it holds no pool, bus or reference and its result depends only on the component and its own fields. Nothing records
  one yet (`PLAN-multithreading.md`).
- **Reference-typed fields** (an override definition) are written through a scope; an `unmanaged` updater can't carry
  one. Anything else an updater needs is read before it is built: `HealthDamage` and `ManaCost`/`ManaRestore` resolve
  the effective maximum first.
- **Why the 2026-11-03 "no `ref struct` writer" was reversed.** It gave three reasons. "It can't be stored or queued":
  still true, which is why updaters stay for anything that ever will be. "It holds a `ref` across a resize": the Debug
  structural-change check. "A block can do anything": accepted for an immediate write, since the block is code the
  system could run anyway, and an updater's purity matters only for a write recorded and replayed later.
- **Why, measured.** Field, auto-property and `record struct` writes through a `ref` compile to identical Tier1 machine
  code, so a component's shape costs nothing; the update path does. Over 60k entities, sequential: struct updater about
  1.6 ns per update, a raw `ref` 1.7, the old static-lambda delegate 1.85-1.9; `with` plus a set of the whole struct about
  25% more than an in-place write. Moving 18 single-site updaters onto scopes was neutral in a headless Release A/B
  (2026-11-06, seed 1, frames 600-3600, 5 runs a side, same world fingerprint): `EcsContext.Update` 1.143 -> 1.131
  ms/frame, every system within its own run-to-run spread.
- **Tests** set up state with `pool.TrySet(id, pool.GetReadonly(id) with { ... })` or a scope; only the tests of the
  update path itself define updaters.
