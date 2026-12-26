# Tests

## Clean up unit tests

`dotnet test` had drifted to 25 failures across 6 independent root causes, all fixed:
- `MapWindowTests.cs` camera math: the game's tile is 36 px (`GameMapView.TileScale`), test file assumed stale 18px.
  Added `TileSizePixels`/`ViewportColumns`/`ViewportRows`/`ScreenCenterColumn`/`ScreenCenterRow`
  constants, verified against the real camera.
- `ContextMenuController.Open` NRE: `ElementPoolService.GraphicsDevice` never wired in tests. Fixed via
  internal `ScreenBoundsOverrideForTests` + `TestElementPoolServiceFactory.CreateContextMenuController`.
- `FreeIdPool`/`EntityManager`: `Release` on an unissued/already-released id is a deliberate no-op, not
  a bug -- tests rewritten to assert the no-op contract.
- `PlayerActivityLog.DescribeEntity`: doc comment and output never agreed (doc said `"id (Name)"`, code
  produced `"Name (#id)"`) -- fixed the doc comment + tests to match the real output.
- `Fairy.PunchDamage` balance edit (5->3) had left a stale test literal.
- `SimpleHealthComponent.ToString()` casing typo in test assertion ("invalid" vs "Invalid").

## Test isolation

- **Tests have content of their own.** The shipped tables are retuned, renamed and deleted freely, so no test expects a value
  of them. Both suites read the test master (`Tests.Support/TestMaster`, through `TestMaster`): a copy of each table, its
  sprites and sheets cut to the ones code, content and tests name. Its values change only with a test. It is a copy, not
  the shipped files, because expectations worked out from live content still break when a record changes shape or goes.
- **Shipped content is checked, never expected.** `ShippedContentTests` and the few files `ShippedContentArchitectureTests`
  lists read it through `ShippedMaster`: it builds, is written canonically and in Guid order, its sprites load, and it
  holds every record the game's code names by constant. Deleting one of those fails; deleting any other record doesn't.
- **Three kinds of test.** Isolated (the default, in parallel), shared read-only, and serial (`[DoNotParallelize]`). A
  shared fixture is never written, and a catalog read that caches counts as a write: `ActionCatalog.GetOrCreateDerived`
  writes an unlocked dictionary, so `BlueprintTestContext` keeps one built session per test thread.
- **`CAD0004` (`SerialTestResourceAnalyzer`).** Runs only in a compilation that can see `TestSupport`'s attribute. It
  follows what each member names, lambdas and field initializers included, and counts a test class's constructors,
  `TestInitialize` and `TestCleanup` as part of every test. The error gives the path to the resource. It doesn't follow
  a virtual or interface call to its implementations, or a call into another assembly: following them would flag every
  test that calls `Dispose`.
- **Allowances are exact counts** (`TestIsolationArchitectureTests`), so a new use in an allowed file fails, and so does
  a listed use that has gone.
- **A blocking wait on a dedicated thread must not depend on the thread pool.** `DiagnosticsLink` waited on
  `ConnectAsync(...).Wait(5 s)`; with the pool busy the completion arrived late and it closed a connection that had
  already been accepted. Its sender thread now connects synchronously.
- **A test that waits is `async`** (`TestWait.UntilAsync`), so it holds no pool thread while what it waits for needs
  one, and neither suite raises the pool's minimum. A per-thread measurement (`GC.GetAllocatedBytesForCurrentThread`)
  stays between two awaits, because a continuation can resume on another thread.
- **A test of concurrent access forces the overlap.** Dedicated threads released together from a `Barrier`, never
  `Parallel.For`, which may run the body one at a time and pass without the race ever happening
  (`ARecordDecodedFromManyThreadsAtOnce_IsOneInstance`).
- **Determinism checks** (`Tests/Determinism`) run a mixed NPC scenario through the real system, with each behavior
  wrapped by Guid to record it. `SimulationTrace` holds entity keys and definition Guids only, because ids, handles and
  stack counters differ between sessions in one process. They hold that a seed decides the trace, that each creature
  chooses the same in either order, and that choosing moves no component version or random stream. They run on one
  thread, so they don't show that choosing is safe to run concurrently: `NpcDecisionServices.BlueprintActions` can still
  write a cache and a derived action on first ask.
