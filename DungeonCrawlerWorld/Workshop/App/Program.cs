using Builders;
using DungeonCrawlerWorld.Workshop;
using Engine.Settings;
using Presentation.Rendering;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using Workshop;
using Workshop.Debug;

Game.GameFrameRate.Apply();

IReadOnlyList<ISettingsSource> settingsSources = [new CommandLineSettingsSource(args)];
var tabName = TabArgument.Parse(args);
IReadOnlyList<string> tabTitles = [.. BuilderTabs.Titles, ControlGalleryTab.TabTitle, DebugTab.TabTitle];
if (tabName is not null && !tabTitles.Contains(tabName, StringComparer.OrdinalIgnoreCase))
{
    Console.Error.WriteLine($"--tab={tabName} names no tab. Tabs: {string.Join(", ", tabTitles)}.");
    return 2;
}

var gameOutputLogPath = Path.Combine(RepositoryPaths.LogDirectory(), "workshop-game-output.log");
foreach (var line in Engine.Persistence.StartupCleanup.Run([new Engine.Diagnostics.RollingLogTarget(gameOutputLogPath)], save: null).ReportLines())
{
    Console.WriteLine(line);
}

var spritesheetsDirectory = RepositoryPaths.SpritesheetsDirectory();
var spriteManifestPath = Path.Combine(RepositoryPaths.MasterContentDirectory(), SpriteFormat.SpriteManifest.FileName);
var gameShellOutputDirectory = RepositoryPaths.GameShellOutputDirectory();
var options = new WorkshopHostOptions(
    WindowTitle: "Cadence Workshop - DungeonCrawlerWorld",
    FontsDirectory: "Fonts",
    FontFamilyFiles: GameFontFamily.Files,
    SpritesheetsDirectory: spritesheetsDirectory,
    SpriteManifestPath: spriteManifestPath,
    SpritePlacementRules: Presentation.MapRendering.GameMapView.PlacementRules,
    MapTileScaleStep: Presentation.MapRendering.GameMapView.Projection.WholePixelScaleStep,
    EffectsDirectory: "Effects",
    GameLaunchTarget: new GameLaunchTarget(RepositoryPaths.GameExecutablePath(), RepositoryPaths.GameLaunchArguments(), gameShellOutputDirectory, RepositoryPaths.GameShellBuildCommand()),
    CreateTabs: uiEngine =>
    {
        var builds = new WorkshopContentBuilds(Game.Bootstrap.PlayerFolders.Mods, RepositoryPaths.MasterContentDirectory(), RepositoryPaths.DraftsContentDirectory(), settingsSources, Console.Error);
        var gameSession = builds.BuildSession();
        var workspace = new Builders.Editing.ContentWorkspace(gameSession, builds.Saving() with { TodoMarksPath = RepositoryPaths.TodoMarksPath(), RecordFoldersPath = RepositoryPaths.RecordFoldersPath() });
        uiEngine.SpriteSheetService.Sprites.ReportManifestProblems(Console.Error);
        MissingSpriteCheck.Report(gameSession.Views.ContentSpriteIds, uiEngine.SpriteSheetService.Sprites, Console.Error);
        var builderTabs = BuilderTabs.Create(uiEngine, builds.BuildPreview, workspace, spritesheetsDirectory);
        var tabs = TabArgument.Select([.. builderTabs.Tabs, new ControlGalleryTab()], tabName);
        var editing = new WorkshopContentEditing(builderTabs.Editing, ContentSession.LoadProblems);
        return new WorkshopTabSet(tabs, editing.LoadProblems) { Editing = editing };
    })
{
    TextColorsByName = GameTextColors.ByName,
    GameOutputLogPath = gameOutputLogPath,
    DebugLaunchOptionsPath = DebugLaunchOptionsStore.FilePathForGame("DungeonCrawlerWorld"),
    BrowserFiltersPath = Workshop.Browsing.BrowserFilterStore.FilePathForGame("DungeonCrawlerWorld"),
    DiagnosticsReportDirectories = [Path.Combine(RepositoryPaths.LogDirectory(), "diagnostics"), Path.Combine(RepositoryPaths.LogDirectory(), "phase-benchmarks")],
};

using var workshop = new WorkshopHost(options);
workshop.Run();
return 0;
