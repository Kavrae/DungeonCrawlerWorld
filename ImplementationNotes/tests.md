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
  of them. The game's suites read the test master (`Tests.Support/TestMaster`, through `TestMaster`): a copy of each table, its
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

## The engine's own tests

- **`Cadence/Tests` goes with the engine.** It holds the tests of Engine, SpriteFormat, UIEngine and the IDE shell library,
  and `Cadence/Tests.Support` the helpers a game's tests use too. Neither references anything outside `Cadence/`
  (`EngineRootArchitectureTests`), so the engine can be taken to another game with its tests.
- **A test that built the game to exercise the engine was split.** The engine half runs on fixtures of its own: the startup
  stages on one empty module, the content inspector and record diff on `EditingTestSchema`'s boxes. The game half stays
  as an integration test: `StartupStagesTests`, `DiagnosticsLinkWorldTests`, `GameContentInspectorTests`,
  `GameContentRecordDiffTests`, and `ShippedSpriteManifestTests` for what every shipped sprite must satisfy.
- **Each test project chooses its fonts** (`TestFonts.Use` in its `AssemblySetup`). The engine's are a small regular and bold pair
  of its own (`Cadence/Tests/Fixtures/Fonts`); its bold must lack letters the regular has, and it has no italic, because
  `TextFaceTests` checks both. It has no fallback fonts, so an emoji there has no width: a test that needs one drawn uses
  joined symbols the regular has (`FormattedTextBoxTests`), or goes in the game's (`GameFontBaselineTests`). The game's suites measure with the fonts the game ships, so changing those touches nothing
  under `Cadence/`.
- **The inspector's and diff's helpers are compiled into both projects** (`Workshop.Tests.csproj` links
  `EditingTestSchema`, `ContentInspectorTestKit` and `ContentRecordDiffTestKit`). They use the shell library, and
  `WorkshopArchitectureTests` lets only IDE projects reference that, so they can't be in `Cadence/Tests.Support`.
- **`Analyzers.Tests` stays at the root.** It wasn't part of the move; it already uses nothing of the game's.

## Tests and UI sizes

- **A test must survive retuning the UI.** Fonts, padding, gaps, row heights and window sizes change whenever the UI is tweaked,
  so a test sets the sizes it needs or checks a relation or a change, never where something ends up.
- **How it was checked.** In a copy of the repository every UI size constant was changed at once (about 500: 13-15% up and down,
  then 40% up and 30% down, fonts 2-4 px), and the suites run against each copy. Reading the tests for literals finds
  hundreds that are the test's own sizes; changing the constants finds the ones that aren't. Repeat it that way.
- **What broke, and its fix.** A copied private gap became a relation (the hotkey ends where a label without one does) or the
  constant's name; a click at a fixed point became one from the element's rectangle; text meant to be cut or wrapped is long
  for any font, or its room is measured from it; a layout planned for a 1600x900 screen is given an area worked out from the
  sizes it must hold.
- **Checks of the shipped numbers alone were removed**, since they ran no code: that a shop fits beside the inventory on a 1600
  pixel wide screen, and that the longest count and price fit a card. Whether the UI still looks right is judged by running it.
- **Relations that may still fail are real problems**: a stack's count drawn no larger than its key label
  (`ACountsFont_IsLargerThanAKeyLabels`), or the inventory opening over the sidebar.
