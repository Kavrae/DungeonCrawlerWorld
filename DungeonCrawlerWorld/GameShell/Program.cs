using Engine.Diagnostics;
using Engine.Math;
using Engine.Settings;
using Game.Bootstrap;
using Game.Characters;

Game.GameFrameRate.Apply();

var diagnosticsFeatures = DiagnosticsFeaturesParser.Parse(args);
var diagnosticsLink = DiagnosticsLinkArgument.Parse(args);
var givenSeed = RandomSeed.ParseGiven(args);
var benchmarkFrameRange = BenchmarkFrameRange.Parse(args);
var mapSizeOverride = DungeonCrawlerWorld.MapSizeArgument.Parse(args);
var saveName = Engine.Persistence.SaveArgument.Parse(args);
var characterId = CharacterArgument.Parse(args);
var masterContentDirectory = DungeonCrawlerWorld.MasterContentArgument.Parse(args);
var benchmarkCameraPan = DungeonCrawlerWorld.BenchmarkCameraPan.Parse(args);
var benchmarkPlayerWalk = DungeonCrawlerWorld.BenchmarkPlayerWalk.Parse(args);
var mapTileScale = UIEngine.TileMaps.MapTileScaleArgument.Parse(args, Presentation.MapRendering.GameMapView.Projection.WholePixelScaleStep);
IReadOnlyList<ISettingsSource> settingsSources = [GameSettingsFile.Read(), new CommandLineSettingsSource(args)];

try
{
    if (HeadlessArgument.IsPresent(args))
    {
        if (benchmarkFrameRange is not { } headlessRange)
        {
            Console.Error.WriteLine(HeadlessArgument.RequiresRangeMessage);
            return 2;
        }

        using var savesToRead = saveName is null ? null : PlayerStartup.ReadOnly(PlayerFolders.Default, Console.Error.WriteLine, characterId);
        using var copiedGame = savesToRead?.BeginGame(saveName, savesNewGame: false);
        return DungeonCrawlerWorld.HeadlessBenchmark.Run(RandomSeed.Choose(givenSeed, copiedGame?.Loaded?.Seed), headlessRange, settingsSources, mapSizeOverride, diagnosticsFeatures, diagnosticsLink, copiedGame, masterContentDirectory, benchmarkPlayerWalk);
    }

    using var playerStartup = PlayerStartup.ForGame(PlayerFolders.Default, Presentation.Settings.PlayerSettings.Application, Presentation.Settings.PlayerSettings.Character, Presentation.Settings.UiLayoutSettings.All, Console.Error.WriteLine, characterId);
    using var playedGame = playerStartup.BeginGame(saveName, savesNewGame: benchmarkFrameRange is null);
    TimeSpan timePlayed;
    using (var game = new DungeonCrawlerWorld.GameLoop([.. settingsSources, .. playerStartup.ModuleSettings], playerStartup, diagnosticsFeatures, RandomSeed.Choose(givenSeed, playedGame?.Loaded?.Seed), benchmarkFrameRange, mapSizeOverride, diagnosticsLink, playedGame, masterContentDirectory, benchmarkCameraPan, benchmarkPlayerWalk, mapTileScale, DungeonCrawlerWorld.IconSizeReport.IsAskedFor(args)))
    {
        game.Run();
        timePlayed = game.TimePlayed;
    }

    // The window is gone by now, so however long the save takes, nobody waits on it.
    try
    {
        if (playedGame?.Finish(timePlayed) is { } autoSave)
        {
            Console.WriteLine($"[Save] Saved as {autoSave}");
        }
    }
    catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
    {
        Console.Error.WriteLine($"[Save] The game wasn't saved, and will be recovered at the next start. {exception.Message}");
        ShowMessage(SDL3.SDL.SDL_MessageBoxFlags.SDL_MESSAGEBOX_WARNING, $"Your game couldn't be saved as it closed. {exception.Message}\n\nIts files are still in {playedGame!.Folder.Directory}, and are made a save the next time the game starts.");
    }

    return 0;
}
catch (GameStartRefusedException refusal)
{
    Console.Error.WriteLine($"[Startup] {refusal.Message}");
    ShowMessage(SDL3.SDL.SDL_MessageBoxFlags.SDL_MESSAGEBOX_ERROR, refusal.Message);
    return 2;
}

// For when there is no game window to say it in. A benchmark has nobody to close it.
void ShowMessage(SDL3.SDL.SDL_MessageBoxFlags flags, string text)
{
    if (benchmarkFrameRange is null)
    {
        SDL3.SDL.SDL_ShowSimpleMessageBox(flags, "Dungeon Crawler World", text, IntPtr.Zero);
    }
}
