using Engine.Diagnostics;
using Engine.Math;
using Engine.Settings;

Game.GameFrameRate.Apply();

var diagnosticsFeatures = DiagnosticsFeaturesParser.Parse(args);
var diagnosticsLink = DiagnosticsLinkArgument.Parse(args);
var randomSeed = RandomSeed.Parse(args);
var benchmarkFrameRange = BenchmarkFrameRange.Parse(args);
var mapSizeOverride = DungeonCrawlerWorld.MapSizeArgument.Parse(args);
var saveName = Engine.Persistence.SaveArgument.Parse(args);
var masterContentDirectory = DungeonCrawlerWorld.MasterContentArgument.Parse(args);
var benchmarkCameraPan = DungeonCrawlerWorld.BenchmarkCameraPan.Parse(args);
var benchmarkPlayerWalk = DungeonCrawlerWorld.BenchmarkPlayerWalk.Parse(args);
var mapTileScale = UIEngine.TileMaps.MapTileScaleArgument.Parse(args, Presentation.MapRendering.GameMapView.Projection.WholePixelScaleStep);
IReadOnlyList<ISettingsSource> settingsSources = [new CommandLineSettingsSource(args)];

if (HeadlessArgument.IsPresent(args))
{
    if (benchmarkFrameRange is not { } headlessRange)
    {
        Console.Error.WriteLine(HeadlessArgument.RequiresRangeMessage);
        return 2;
    }

    return DungeonCrawlerWorld.HeadlessBenchmark.Run(randomSeed, headlessRange, settingsSources, mapSizeOverride, diagnosticsFeatures, diagnosticsLink, saveName, masterContentDirectory, benchmarkPlayerWalk);
}

using var playerStartup = Game.Bootstrap.PlayerStartup.ForGame(Game.Bootstrap.PlayerFolders.Default, Presentation.Settings.PlayerSettings.All, Console.Error.WriteLine);
using var game = new DungeonCrawlerWorld.GameLoop(settingsSources, playerStartup, diagnosticsFeatures, randomSeed, benchmarkFrameRange, mapSizeOverride, diagnosticsLink, saveName, masterContentDirectory, benchmarkCameraPan, benchmarkPlayerWalk, mapTileScale, DungeonCrawlerWorld.IconSizeReport.IsAskedFor(args));
game.Run();
return 0;
