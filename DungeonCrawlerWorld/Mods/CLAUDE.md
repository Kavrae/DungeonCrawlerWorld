# Mods

- **Mods.ExampleMod**: real mod pattern — refs Engine/Game with `Private="false"` (no duplicate copies shipped), and content in `Definitions/` (a new item, Health Potion replaced, and Example room placed beside the starting area); `dotnet build -p:DeployToGame=true` installs it in `%LocalAppData%\DungeonCrawlerWorld\Mods\ExampleMod`. **Mods.TestFixtures**: mod DLLs for ModuleLoader failure-path tests, and `BrokenContentMod` and `BrokenAreaMod`, content-only mod folders with a failing record and an area holding an undefined symbol.
