# CLAUDE.md

Guidance for Claude Code in this repo.

## Git
Local, read-only inspection/comparison commands (`git status`, `git diff`, `git log`, and similar) are allowed. Do not run anything that writes to the repo or touches a remote — `add`, `commit`, `push`, `fetch`, `pull`, `stash`, `reset`, `checkout`/`restore`, branch/tag creation or deletion, etc. Leave those to the user.

## Commands
```
dotnet build DungeonCrawlerWorld.sln
dotnet test Tests/Tests.csproj
dotnet test Tests/Tests.csproj --filter "FullyQualifiedName~ClassName.MethodName"
dotnet test Tests/Tests.csproj --filter "TestCategory=Performance"
dotnet run --project DungeonCrawlerWorld/GameShell/GameShell.csproj
dotnet run --project DungeonCrawlerWorld/Workshop/App/DungeonCrawlerWorld.Workshop.csproj
dotnet run --project DungeonCrawlerWorld/Workshop/App/DungeonCrawlerWorld.Workshop.csproj -- --tab=Items
dotnet test Cadence/Tests/Cadence.Tests.csproj
dotnet test Workshop.Tests/Workshop.Tests.csproj
dotnet test Analyzers.Tests/Analyzers.Tests.csproj
```
- net10.0, Nullable enabled, LangVersion latest, all projects. Nullable warnings are build errors (root `Directory.Build.props`): a non-nullable type is the guarantee a dependency is present, so internal code takes it as non-nullable with no runtime null guard. Guards (`ArgumentNullException`) stay only at the mod-facing boundary -- public entry points a mod calls directly -- and in post-construction `Wire` methods.
- Tests: MSTest (`Microsoft.VisualStudio.TestTools.UnitTesting` global using). `TestCategory=Performance` tests (wall-clock ratio checks) are excluded from an unfiltered run by Tests.csproj's default `VSTestTestCaseFilter` — pass any `--filter` and that default is replaced, not ANDed.
- **The performance limit is a steady 60 fps, 16.67 ms a frame** (IMPLEMENTATION-NOTES "Performance cleanup and the 60 fps limit"): getting gradually slower within it is accepted, and periodic cleanups take the drift back.
- `--icon-sizes` writes the sizes icons are drawn at to `Log/diagnostics/icon-sizes.txt` (IMPLEMENTATION-NOTES "Sprite fit outside the map").
- `--save=NAME` goes on from a save and `--character=ID` picks who plays (IMPLEMENTATION-NOTES "Saves are finished copies").
- Benchmarks: `--seed=N` (deterministic world), `--benchmark-frames=START-END` (one-shot per-system report, frames START to END-1), `--benchmark-camera-pan` (the map camera moves on its own while simulating, so the map's images rebuild: `BenchmarkCameraPan`), `--benchmark-player-walk` (the player walks a fixed tour of destinations, re-pathing as a click does: `BenchmarkPlayerWalk`), `--headless` (simulation only, no window, exits when done), `--diagnostics=frame,memory,startup,leak` (or `all`; opt-in, off by default; reports land in `Log/diagnostics/`), `--diagnostics-link=127.0.0.1:PORT` (stream them to a listening IDE: `DiagnosticsLink`, inside `DiagnosticsEngine`; a ring the simulation writes and a sender thread drains, never waiting, allocating nothing per frame; any failure closes it with one error line). Drive them through the `phase-performance-testing` skill, which also does before/after A/B runs.

## Where the rules are
This file holds what applies everywhere. Each area's rules are in a `CLAUDE.md` in its folder, and the reasons, findings and
measurements behind them in `ImplementationNotes/`, one file per rule or feature, indexed by title in `IMPLEMENTATION-NOTES.md`
(a citation `IMPLEMENTATION-NOTES "Title"` names an entry there; open that file only).

- **Read an area's file before changing the area, or anything that calls into it.** It loads by itself only when a file in its
  folder is opened with the Read tool, not through a shell command or a search, and not for a change elsewhere that depends on it.
- **A new rule goes in the file of the folder it governs**; here only if it holds across areas. Keep this file short.

| Working on | Read |
|---|---|
| Components, systems, timers, tiers, relationships, property tables | `Cadence/Engine/ECS` |
| Modules, mod loading, settings | `Cadence/Engine/Modules` |
| Random choices, gameplay tags, engine tile math | `Cadence/Engine` |
| Frame costs, gauges, reports | `Cadence/Engine/Diagnostics` |
| Elements, controls, input, layout, text, drawing, shaders | `Cadence/UIEngine` |
| The sprite format | `Cadence/SpriteFormat` |
| The IDE's shell, Play, the Debug tab | `Cadence/Workshop` |
| The IDE's tabs, content editing, publishing | `DungeonCrawlerWorld/Workshop` |
| Reading or writing Game from outside it (views, commands) | `DungeonCrawlerWorld/Game` |
| The game's build, mod validation, content checks; the player's folders, characters, saves and mods | `DungeonCrawlerWorld/Game/Bootstrap` |
| Content records, codecs, layers | `DungeonCrawlerWorld/Game/Content` |
| Effects, costs, stat modifiers, buffs, immunities, scrolls | `DungeonCrawlerWorld/Game/Effects` |
| Targeting, activation, windups, toggles, cooldowns, the default attack | `DungeonCrawlerWorld/Game/Modules/Actions` |
| Auras, terrain contact | `DungeonCrawlerWorld/Game/Modules/Auras` |
| Sight, light, layer senses | `DungeonCrawlerWorld/Game/Modules/Sight` |
| Paths, the player's walk, the movement cooldown | `DungeonCrawlerWorld/Game/Modules/Movement` |
| Dropping, item piles | `DungeonCrawlerWorld/Game/Modules/ItemPiles` |
| What creatures do | `DungeonCrawlerWorld/Game/Modules/NpcBehavior` |
| Which entities are simulated, and how often | `DungeonCrawlerWorld/Game/Modules/ProcessingTier` |
| Blueprints, races, spawning, skeletons | `DungeonCrawlerWorld/Game/Blueprints` |
| Classes gained and lost while playing, floor offers | `DungeonCrawlerWorld/Game/Modules/Class` |
| The map, occupancy, neighborhoods, generation | `DungeonCrawlerWorld/Game/World` |
| Map areas | `DungeonCrawlerWorld/Game/Areas` |
| Windows, item grids, details, the map's mouse | `DungeonCrawlerWorld/Presentation` |
| Drawing the map, picking on it | `DungeonCrawlerWorld/Presentation/MapRendering` |
| The exe, startup, capacities | `DungeonCrawlerWorld/GameShell` |
| What the content project copies; example and fixture mods | `DungeonCrawlerWorld/Content`, `DungeonCrawlerWorld/Mods` |
| Tests, the engine's (`Cadence/Tests`) included: isolation, folders, shared helpers | `Tests` |

## Folders: the engine root and the game root
- **`Cadence/`** is the engine, reusable by another game: `Engine`, `UIEngine`, `SpriteFormat`, `Workshop` (the IDE shell library), `Tests` and `Tests.Support` (their tests, and what those share with a game's), and `Analyzers` (Roslyn rules wired into every project by `Directory.Build.props`). A project under it references only projects under it; `EngineRootArchitectureTests` reads every `.csproj` under `Cadence/`, the tests' too, and checks this, so a new engine project is covered without being listed.
- **`DungeonCrawlerWorld/`** is the game, built on the engine: `Game`, `Presentation`, `Content`, `GameShell` (the exe, for playing), `Workshop` (the game's IDE, for developing: `Workshop/App` the exe, `Workshop/Builders` its tabs), and `Mods/`.
- **The repository root** holds the solution, `Directory.Build.props`, `Tests` (the game's tests), `Workshop.Tests` (its IDE's), `Analyzers.Tests` (the analyzers') and `Tests.Support` (what the game's test projects share). Solution folders mirror the roots.
- Assembly and namespace names did not change in the move: `GameShell.csproj` keeps `AssemblyName`/`RootNamespace` `DungeonCrawlerWorld`, so the exe is still `DungeonCrawlerWorld.exe`, under `DungeonCrawlerWorld/GameShell/bin/`.
- Code that finds a source file walks up to the `.sln` and then names its root: `DungeonCrawlerWorld/Content/...` for the master tables, `DungeonCrawlerWorld/Mods/<project>/bin` for the mod tests.

## Layers (one-way deps)
`Engine → Game → Presentation → GameShell(exe)`, with `UIEngine` (on Engine) under Presentation
- **Engine**: generic ECS and modding infrastructure, no game knowledge. **SpriteFormat**: the sprite manifest's format, on Engine only.
- **UIEngine**: the window framework. References only Engine, SpriteFormat, FNA and FontStashSharp, never Game, Presentation or Content.
- **Game**: the world, blueprints and built-in modules. Never references SpriteFormat.
- **Presentation**: the game's windows and map renderer. No gameplay logic, and it never touches the component store.
- Only IDE projects may reference IDE projects. Architecture tests hold all of these.

## Rules that cross areas
Each is in full in the file named; these are the ones a change elsewhere breaks most easily.

- **Time** (`Cadence/Engine/ECS`): a timer is a deadline frame, never a countdown. Anything a tiered system adds up per visit is
  scaled by `framesPerVisit`, never a constant.
- **Naming another entity** (`Cadence/Engine/ECS`): past the current frame hold its `EntityKey`, never its id, which is recycled. A
  live link that must be cleaned up is a relationship.
- **Component writes** (`Cadence/Engine/ECS`): `using var write = pool.Write(id)`, or a struct updater. Blueprints `Merge`, never `Add`.
  Every component is a `partial` struct marked `[DescribedComponent]`.
- **Randomness** (`Cadence/Engine`): generated content derives its seed; a gameplay roll draws from its own module's stream.
- **Dependencies between features** (`Game`): from a feature to what it builds on, never back.
- **Health and mana** (`Game/Effects`): a stored maximum is a base, so read the modified one. Amounts are never rounded; only display rounds.
- **Amounts** (`Game/Effects`): every amount an effect carries goes through stat modifiers on both ends, read live. No applier lists
  entry types, and no entry knows what applied it.
- **Actions and items** (`Game/Modules/Actions`) run one activation sequence and differ only by decision: check a change to one against
  the other.
- **One rule each**: targets resolve only in `TargetResolution` (`Game/Modules/Actions`), sight only through `LineOfSight`
  (`Game/Modules/Sight`), steps and paths only by the step rule (`Game/Modules/Movement`), drops only through `ItemDrops`
  (`Game/Modules/ItemPiles`). Never add a second.
- **What the player can't see can't be read** (`Presentation/MapRendering`): anything that names an entity or a tile's contents asks the sight.
- **Presentation** (`Presentation`) reads through `GameSession.Views` and writes through `GameSession.Commands`.
- **Content** (`Game/Content`): code names a record by its Guid constant and never enumerates a whole catalog; definitions don't change
  during a session; tests never expect a value of shipped content.
- **UI text and drawing** (`Cadence/UIEngine`): text is built when what it shows changes, never per frame, and everything draws through
  the one sprite effect pass.
- **Diagnostics** (`Cadence/Engine/Diagnostics`): measured code emits to a hook; never pass a recorder into it.

## Interaction principles
- Core design principles: remove ambiguity, remove unexpected actions. When an interaction could mean more than one thing (e.g. a drag with no single underlying identity to act on), don't guess — either resolve it to something concrete first, or refuse it outright with clear feedback (a disabled cursor, a no-op) rather than doing something the player didn't ask for.
- **Whenever several inputs can do one action, they share one path** (`Presentation`; IMPLEMENTATION-NOTES "UI consistency: one path for
  every input"): a gesture calls exactly what its menu option calls, and the option's Enabled is that path's own "can I" answer.

## UI changes
Visually verify any Presentation/UI change by running the game and looking at it — no screen captures.
