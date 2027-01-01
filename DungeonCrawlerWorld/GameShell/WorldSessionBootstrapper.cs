using Engine.Content;
using Engine.Diagnostics;
using Engine.Math;
using Engine.Persistence;
using Engine.Settings;
using Game.Bootstrap;
using Game.Characters;
using Game.Content;
using Game.Diagnostics;
using Game.Floors;
using Game.World;

namespace DungeonCrawlerWorld;

/// <summary>
/// Builds the world/simulation session -- validates the mods, builds the map, builds every ECS
/// module and the World over that map via GameBootstrapper, then starts a new game in it
/// (NewGameStart). Composition-root-specific orchestration (which floor, the
/// Crawler-number range, where mods live) that GameBootstrapper itself deliberately stays
/// ignorant of -- see its own doc comment ("GameLoop calls this and supplies only the runtime
/// pieces it uniquely owns"). Lives in DungeonCrawlerWorld, not Game, for the same reason
/// ShellBootstrapper lives here rather than in Presentation: this is the concrete app's own
/// composition step, not a reusable layer.
/// </summary>
public static class WorldSessionBootstrapper
{
    /// <param name="playerActivityLogTarget">Where PlayerActivityLog writes, and how long StartupCleanup keeps its files before anything is built.</param>
    /// <param name="modsDirectory">The folder of mods -- PlayerFolders.Mods for a game -- or null to load none.</param>
    /// <param name="modsToLoad">Which of them to load -- the character's (CharacterMods.ModsToLoad) -- or null for every one.</param>
    /// <param name="randomSeed">The session seed: neighborhood seeds are derived from it (NeighborhoodSeeds) and every gameplay roll draws from a stream derived from it (GameModuleContext.RandomStreams) -- see RandomSeed.</param>
    /// <param name="settingsSources">Where setting overrides come from besides the mods' files; each applies by its layer.</param>
    /// <param name="mapSizeOverride">Square map width and height from "--map-size=", or null for FloorBuilder's default -- see MapSizeArgument.</param>
    /// <param name="playedGame">The game whose folder the session reads its definitions from and creates them in; null for a session that saves nothing.</param>
    /// <param name="masterContentDirectory">The master manifest to read -- the Workshop passes the source tree's -- or null for the copy in the game's own output (GameContent.DefaultMasterDirectory).</param>
    public static WorldSessionContext Build(
        int floorNumber,
        string? modsDirectory,
        IReadOnlySet<string>? modsToLoad,
        int initialEntityCapacity,
        int initialComponentCapacity,
        int minCrawlerNumber,
        int crawlerNumberBits,
        RollingLogTarget playerActivityLogTarget,
        int randomSeed,
        IReadOnlyList<ISettingsSource> settingsSources,
        int? mapSizeOverride = null,
        PlayedGame? playedGame = null,
        string? masterContentDirectory = null)
    {
        var save = playedGame?.Folder;
        using (EngineHooks.DiagnosticScope("Startup Cleanup"))
        {
            foreach (var line in StartupCleanup.Run([playerActivityLogTarget], save).ReportLines())
            {
                Console.WriteLine(line);
            }
        }

        var crawlerNumberAllocator = new UniqueNumberAllocator(RandomStreams.SeedFor(randomSeed, Game.Spawning.EntityFactory.CrawlerNumberStream), minCrawlerNumber, crawlerNumberBits);
        var floor = new SessionFloor(new NeighborhoodRecords(randomSeed, floorNumber));
        var content = GameContent.MasterOnly(masterContentDirectory ?? GameContent.DefaultMasterDirectory);

        ValidatedMods validatedMods;
        using (EngineHooks.DiagnosticScope("Mod Validation"))
        {
            validatedMods = ModValidation.Validate(modsDirectory, content, settingsSources, modsToLoad: modsToLoad);
        }

        Map map;
        using (EngineHooks.DiagnosticScope("World/Map Build"))
        {
            map = FloorBuilder.CreateMap(floorNumber, mapSizeOverride);
        }

        GameSession gameSession;
        using (EngineHooks.DiagnosticScope("Module Load"))
        {
            gameSession = GameBootstrapper.Build(validatedMods, map, content, randomSeed, initialEntityCapacity, initialComponentCapacity, crawlerNumberAllocator, settingsSources: settingsSources, save: save, floor: floor);
        }

        foreach (var failure in gameSession.ModuleFailures)
        {
            Console.Error.WriteLine($"[ModuleLoad] {failure.Source}: {failure.Exception}");
        }

        foreach (var settingOverride in gameSession.SettingsOverrides)
        {
            Console.WriteLine($"[Settings] {settingOverride.Setting} = {settingOverride.Value} ({settingOverride.Layer}: {settingOverride.Source})");
        }

        foreach (var failure in gameSession.SettingsFailures)
        {
            Console.Error.WriteLine($"[Settings] {failure.Source}: {failure.Setting}: {failure.Message}");
        }

        var loadedSaveNotice = playedGame is null ? null : BeginPlayedGame(playedGame, gameSession, content.Layers[0], modsToLoad ?? new HashSet<string>(), randomSeed);

        ReportContentLayers(gameSession, save);
        foreach (var failure in gameSession.ContentFailures)
        {
            Console.Error.WriteLine($"[Content] {failure}");
        }

        var playerActivityLog = new PlayerActivityLog(gameSession.World, gameSession.EcsContext.EventBus, gameSession.EcsContext.Clock, playerActivityLogTarget.BasePath, gameSession.Views.EntityNaming, gameSession.Views.ActionSourceNaming);
        Console.WriteLine($"[PlayerActivityLog] Writing to {playerActivityLog.FilePath}");

        var reservedEntityIds = NewGameStart.Run(gameSession, compactsHeap: true);

        gameSession.EcsContext.BeginSession();

        return new WorldSessionContext(gameSession, playerActivityLog, new Game.Admin.AdminTools(gameSession), reservedEntityIds, loadedSaveNotice);
    }

    /// <summary>Records what the game is played with; for one that went on from a save, reports each way it differs from the game that made it.</summary>
    /// <returns>What of that the player should know (LoadedSaveNotice); null for nothing.</returns>
    private static PlayerStartupNotice? BeginPlayedGame(PlayedGame playedGame, GameSession gameSession, ContentLayer masterLayer, IReadOnlySet<string> modsToLoad, int randomSeed)
    {
        var facts = new GameFacts(
            randomSeed,
            masterLayer.ComputeContentHash(),
            gameSession.Catalogs.ContentTypes.ModuleContentVersions,
            [.. modsToLoad.Order(StringComparer.OrdinalIgnoreCase)],
            gameSession.SettingsOverrides.ToDictionary(static applied => applied.Setting, static applied => applied.Value, StringComparer.Ordinal));
        try
        {
            playedGame.Begin(facts);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"[Save] What this game is played with isn't recorded, so it is only saved if it closes normally. {exception.Message}");
        }

        if (playedGame.Loaded is not { } loaded)
        {
            Console.WriteLine($"[Save] New game at {playedGame.Folder.Directory}");
            return null;
        }

        Console.WriteLine($"[Save] Going on from the save {playedGame.LoadedName} at {playedGame.Folder.Directory}");
        foreach (var difference in loaded.DifferencesFrom(facts))
        {
            Console.Error.WriteLine($"[Save] {playedGame.LoadedName} differs from this game: {difference}");
        }

        return LoadedSaveNotice.For(playedGame.LoadedName!, loaded.Mods, facts.Mods, [.. gameSession.ContentFailures.Where(failure => failure.Layer == playedGame.Folder.DefinitionsLayer.Name)]);
    }

    /// <summary>One line per content layer: its kind and path, then for each table how many records it won and how many of those are loaded yet, left out, and -- for the save -- holds as drafts.</summary>
    private static void ReportContentLayers(GameSession gameSession, SaveFolder? save)
    {
        var content = gameSession.Content;
        foreach (var layer in content.Layers.Layers)
        {
            var tables = new List<string>();
            foreach (var tableName in GameContent.TableNames)
            {
                var (records, loaded, leftOut) = content.CountIn(layer, tableName);
                var drafts = save is not null && layer.Kind == ContentLayerKind.Save && tableName is not GameContent.AreasTable ? Game.Content.ContentStore.DraftCountIn(save, GameContent.FileNameOf(tableName)) : 0;
                var counts = records == loaded ? $"{tableName} {records} loaded" : $"{tableName} {records} found, {loaded} loaded";
                counts += leftOut > 0 ? $", {leftOut} left out" : string.Empty;
                counts += drafts > 0 ? $", {drafts} as drafts" : string.Empty;
                tables.Add(counts);
            }

            var label = layer.Name.StartsWith(layer.Kind.ToString(), StringComparison.Ordinal) ? layer.Name : $"{layer.Kind} {layer.Name}";
            Console.WriteLine($"[Content] {label} ({layer.Directory}): {string.Join("; ", tables)}");
        }
    }
}
