using Engine.Diagnostics;
using Engine.ECS.Systems;
using Engine.Math;
using Game.Characters;
using Presentation.Input;
using Engine.Settings;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Presentation.Rendering;
using Presentation.UI.Chrome;
using Presentation.UI.ColorPalettes;
using System.Net;
using UIEngine.Bootstrap;
using UIEngine.Rendering;

namespace DungeonCrawlerWorld;

/// <summary>The main game loop for the Dungeon Crawler World.</summary>
/// <remarks>This class should be kept as minimal as possible.</remarks>
/// TODO : Many of these hard coded values should live in a configuration file.
public sealed class GameLoop : Microsoft.Xna.Framework.Game
{
    // Entity capacity is sized for the default 3x3-neighborhood (3072x3072) test map across all three
    // MapLayers -- ~660k NPC entities from TestMapBuilder. Component capacity is only where a pool's
    // dense storage starts; pools grow geometrically, so most start small.
    internal const int InitialEntityCapacity = 720_000;
    internal const int InitialComponentCapacity = 1_024;

    // Floor 1 of (eventually) 18 -- floors are strictly sequential, no skipping or
    // backtracking. There's no advance trigger yet (that needs a win-condition system that
    // doesn't exist), so this stays a constant rather than tracked state until something
    // actually needs to change it.
    internal const int FloorNumber = Game.Floors.FloorBuilder.FirstFloorNumber;

    // Range for CrawlerComponent.CrawlerNumber: 1 to 2^24 (16,777,216), rounded up from the source
    // material's 13,000,000 so the allocator's permutation covers the range exactly.
    internal const int MinCrawlerNumber = 1;
    internal const int CrawlerNumberBits = 24;

    private static readonly FrameCostRowId ShellUpdateFrameCostRow = FrameCostRowIds.Of(FrameCostCategory.Update, "GameLoop", "Shell.Update");
    private static readonly FrameCostRowId ShellDrawFrameCostRow = FrameCostRowIds.Of(FrameCostCategory.Draw, "GameLoop", "Shell.Draw");
    private static readonly FrameCostRowId SpriteBatchEndFrameCostRow = FrameCostRowIds.Of(FrameCostCategory.Draw, "GameLoop", "SpriteBatch.End");

    private readonly GraphicsDeviceManager _graphics;

    private WorldSessionContext _worldSession = null!;
    private UiEngineContext _uiEngine = null!;
    private ShellContext _shell = null!;
    private readonly DiagnosticsEngine _diagnostics;
    private readonly bool _reportsIconSizes;
    private IconSizeReport? _iconSizeReport;
    private int _frameCount;

    /// <summary>The seed this session's simulation was generated from.</summary>
    /// <remarks>Every seed of the session derives from it: neighborhood layouts and populations, blueprint rolls, and each gameplay random stream (damage variance, crits, NPC decisions).</remarks>
    private readonly int _randomSeed;

    private readonly int? _mapSizeOverride;

    private readonly int _mapTileScale;

    /// <summary>What this game writes to and may have gone on from; null when it saves nothing. The caller finishes and disposes it.</summary>
    private readonly PlayedGame? _playedGame;

    /// <summary>The master manifest this game reads, from "--master-content="; null for the copy in its own output.</summary>
    private readonly string? _masterContentDirectory;

    /// <summary>False for a benchmark, whose frames are only counted while no notice stands open and pauses them.</summary>
    private readonly bool _opensStartupNotices;

    private readonly BenchmarkCameraPan? _benchmarkCameraPan;
    private readonly BenchmarkPlayerWalk? _benchmarkPlayerWalk;

    private readonly IReadOnlyList<ISettingsSource> _settingsSources;

    private readonly Game.Bootstrap.PlayerStartup _playerStartup;

    /// <summary>FNA/SDL's own default window title is empty at the point Initialize() runs (nothing else in this codebase sets one), so the OS title bar is set explicitly here rather than captured. See _lastAdminModeOn.</summary>
    private const string BaseWindowTitle = "Dungeon Crawler World";

    /// <summary>Mirrors AdminMode.IsOn as of the last frame Window.Title was synced -- Window.Title is only ever written on an actual change, not every frame.</summary>
    private bool _lastAdminModeOn;

    /// <param name="settingsSources">Where setting overrides come from besides the mods' files: Program.cs passes the game's file, the player's two and the command line.</param>
    /// <param name="playerStartup">The player's settings, opened with PlayerSettings.Application, PlayerSettings.Character and UiLayoutSettings.All, their folders and their character; the caller disposes it after the game.</param>
    /// <param name="diagnosticsFeatures">Which Diagnostics engine features to enable -- opt-in, defaults to None. See DiagnosticsFeaturesParser (Program.cs passes --diagnostics= here).</param>
    /// <param name="randomSeed">The session seed every other seed and random stream is derived from -- see RandomSeed. Defaults to a generated one so a caller that doesn't care (tests constructing a GameLoop directly) still gets a reproducible, reportable session rather than an unseeded one.</param>
    /// <param name="benchmarkFrameRange">Simulation frames to benchmark, or null -- see FrameRangeBenchmark (Program.cs passes --benchmark-frames= here).</param>
    /// <param name="mapSizeOverride">Square map width and height, or null for the default -- see MapSizeArgument (Program.cs passes --map-size= here).</param>
    /// <param name="diagnosticsLink">Where an IDE listens for this run's diagnostics, or null -- see DiagnosticsLinkArgument (Program.cs passes --diagnostics-link= here).</param>
    /// <param name="playedGame">The game begun (PlayerStartup.BeginGame), or null for one that saves nothing; the caller finishes and disposes it.</param>
    /// <param name="masterContentDirectory">The master manifest to read, or null for the copy in the output -- see MasterContentArgument (Program.cs passes --master-content= here).</param>
    /// <param name="benchmarkCameraPan">Moves the camera on its own while simulating, or null -- see BenchmarkCameraPan (Program.cs passes --benchmark-camera-pan here).</param>
    /// <param name="benchmarkPlayerWalk">Walks the player on their own while simulating, or null -- see BenchmarkPlayerWalk (Program.cs passes --benchmark-player-walk here).</param>
    /// <param name="mapTileScale">Pixels a map tile is drawn at, or null for GameMapView.DefaultTileScale -- see MapTileScaleArgument (Program.cs passes --map-tile-scale= here).</param>
    /// <param name="reportsIconSizes">Whether to write the sizes icons are drawn at -- see IconSizeReport (Program.cs passes --icon-sizes here).</param>
    public GameLoop(IReadOnlyList<ISettingsSource> settingsSources, Game.Bootstrap.PlayerStartup playerStartup, DiagnosticsFeatures diagnosticsFeatures = DiagnosticsFeatures.None, int? randomSeed = null, BenchmarkFrameRange? benchmarkFrameRange = null, int? mapSizeOverride = null, IPEndPoint? diagnosticsLink = null, PlayedGame? playedGame = null, string? masterContentDirectory = null, BenchmarkCameraPan? benchmarkCameraPan = null, BenchmarkPlayerWalk? benchmarkPlayerWalk = null, int? mapTileScale = null, bool reportsIconSizes = false)
    {
        _reportsIconSizes = reportsIconSizes;
        _mapTileScale = mapTileScale ?? Presentation.MapRendering.GameMapView.DefaultTileScale;
        _opensStartupNotices = benchmarkFrameRange is null;
        _benchmarkCameraPan = benchmarkCameraPan;
        _benchmarkPlayerWalk = benchmarkPlayerWalk;
        _randomSeed = randomSeed ?? RandomSeed.Generate();
        _mapSizeOverride = mapSizeOverride;
        _playedGame = playedGame;
        _masterContentDirectory = masterContentDirectory;
        _settingsSources = settingsSources;
        _playerStartup = playerStartup;

        // Constructed and started here, not in Initialize(), so its FrameBudget/Startup trackers'
        // clocks -- and the startup scopes it records, from Initialize's own down to each module's
        // build phases -- start as close to process start as this class can observe; Initialize()
        // itself is one of the things being timed. Memory/LeakDetection attach when the session
        // begins.
        _diagnostics = new DiagnosticsEngine(diagnosticsFeatures, _randomSeed, benchmarkFrameRange, linkEndPoint: diagnosticsLink);
        _diagnostics.Start();

        //TODO : Make this configurable as a set size OR full screen calculation.
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = 1600,
            PreferredBackBufferHeight = 900,
            PreferredDepthStencilFormat = SpriteEffectBatch.DepthStencilFormat,
        };
        Content.RootDirectory = "Content";
        IsMouseVisible = true;
    }

    /// <summary>How long the game has been played, once it runs.</summary>
    public TimeSpan TimePlayed => _worldSession.GameSession.TimePlayed;

    protected override void Initialize()
    {
        var playerFolders = _playerStartup.Folders;
        var modsDirectory = playerFolders.Mods;
        Directory.CreateDirectory(modsDirectory);
        var modsToLoad = _playerStartup.Mods.ModsToLoad;
        Console.WriteLine($"[Mods] On for this character in {modsDirectory}: {(modsToLoad.Count == 0 ? "none" : string.Join(", ", modsToLoad.Order(StringComparer.OrdinalIgnoreCase)))}");
        var playerActivityLogTarget = new RollingLogTarget(playerFolders.PlayerActivityLog, _playerStartup.LogRetentionDays);
        using (EngineHooks.DiagnosticScope("World Session Setup"))
        {
            _worldSession = WorldSessionBootstrapper.Build(FloorNumber, modsDirectory, modsToLoad, InitialEntityCapacity, InitialComponentCapacity, MinCrawlerNumber, CrawlerNumberBits, playerActivityLogTarget, _randomSeed, _settingsSources, _mapSizeOverride, _playedGame, _masterContentDirectory);
        }

        using (EngineHooks.DiagnosticScope("Presentation Bootstrap"))
        {
            _uiEngine = UiEngineBootstrapper.Build(GraphicsDevice, "Fonts", GameFontFamily.Files, GameTextColors.ByName, "Spritesheets", SpriteFormat.SpriteManifest.Load(_worldSession.GameSession.Content.Layers, Presentation.MapRendering.GameMapView.PlacementRules), "Effects");
            _uiEngine.SpriteSheetService.Sprites.ReportManifestProblems(Console.Error);
            _iconSizeReport = _reportsIconSizes ? new IconSizeReport(_uiEngine.SpriteSheetService, Path.Combine(FindProjectRoot(), "Log", "diagnostics")) : null;
            MissingSpriteCheck.Report(_worldSession.GameSession.Views.ContentSpriteIds, _uiEngine.SpriteSheetService.Sprites, Console.Error);
        }

        var screenSize = new Vector2(_graphics.PreferredBackBufferWidth, _graphics.PreferredBackBufferHeight);
        using (EngineHooks.DiagnosticScope("Window/Shell Setup"))
        {
            _shell = ShellBootstrapper.Build(_uiEngine, _worldSession, screenSize, _mapTileScale, Exit, _playerStartup, _opensStartupNotices, _diagnostics);
        }

        Window.Title = TitleWithSeed();

        base.Initialize();
    }

    protected override void LoadContent()
    {
        _uiEngine.LoadContent(GraphicsDevice);

        base.LoadContent();
    }

    protected override void Update(GameTime gameTime)
    {
        _shell.PreSimulationUpdate();

        var simulates = !(_shell.MapWindow.IsPaused || _shell.Layers.IsMenuModeActive);
        if (simulates)
        {
            _frameCount++;
            _benchmarkPlayerWalk?.BeforeSimulationFrame(_worldSession.GameSession);
            _worldSession.GameSession.EcsContext.Update(new EngineTime(gameTime.TotalGameTime, gameTime.ElapsedGameTime, gameTime.IsRunningSlowly, _frameCount));
            _benchmarkCameraPan?.AfterSimulationFrame(_shell.MapWindow);
            _playedGame?.RecordTimePlayed(TimePlayed);
        }

        EngineHooks.HostFrames.Listener?.HostUpdated(simulates);

        using (EngineHooks.FrameCost(ShellUpdateFrameCostRow))
        {
            _shell.Update(gameTime);
        }

        SyncAdminMode();

        base.Update(gameTime);
    }

    /// <summary>Carries an Admin Mode toggle to the window title and to Game's Admin Mode sight (SightAdminCommands), so Game decides what the player may target and drop into with it on.</summary>
    /// <remarks>Runs after _shell.Update (UiInputController's own Update, where F12 is handled) so this frame's toggle is already reflected before the frame is drawn -- only on an actual change, not every frame.</remarks>
    private void SyncAdminMode()
    {
        if (AdminMode.IsOn == _lastAdminModeOn)
        {
            return;
        }

        _lastAdminModeOn = AdminMode.IsOn;
        Window.Title = _lastAdminModeOn ? $"{TitleWithSeed()} - ADMIN" : TitleWithSeed();
        _worldSession.AdminTools.SightAdminCommands.SeesEverything = _lastAdminModeOn;
    }

    /// <summary>The window title with this session's seed appended -- see _randomSeed for why it is shown rather than only logged.</summary>
    private string TitleWithSeed() => $"{BaseWindowTitle} [seed {_randomSeed}]";

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.LightGray);

        _uiEngine.RenderService.BeginFrame();

        using (EngineHooks.FrameCost(ShellDrawFrameCostRow))
        {
            _shell.Draw(gameTime);
        }

        using (EngineHooks.FrameCost(SpriteBatchEndFrameCostRow))
        {
            _uiEngine.RenderService.EndFrame();
        }

        EngineHooks.HostFrames.Listener?.HostDrew();
        _iconSizeReport?.FrameDrawn(gameTime.TotalGameTime);
        base.Draw(gameTime);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _iconSizeReport?.Dispose();
            _worldSession?.Dispose();
            _diagnostics.Dispose();
        }

        base.Dispose(disposing);
    }

    internal static string FindProjectRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "DungeonCrawlerWorld.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? AppContext.BaseDirectory;
    }
}
