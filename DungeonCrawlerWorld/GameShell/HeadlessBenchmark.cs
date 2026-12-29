using Game;
using Engine.Diagnostics;
using Engine.ECS.Components;
using Engine.ECS.Systems;
using Game.Bootstrap;
using Game.Modules.Core.Components;
using Game.Modules.Health.Components;

namespace DungeonCrawlerWorld;

/// <summary>Runs the simulation with no window, no Presentation and no frame pacing, for FrameRangeBenchmark -- launched by "--headless".</summary>
/// <remarks>
/// Builds exactly the world GameLoop builds (same WorldSessionBootstrapper, same constants, same
/// seed), then calls EcsContext.Update back to back until the benchmark range closes, and exits.
///
/// Why it exists, beside the windowed benchmark:
/// - Speed. The windowed game is paced to 60 frames per second, so 3000 frames takes 50 seconds
///   however little work each frame does. Here it takes as long as the work itself -- a few
///   seconds -- which makes several repeats per measurement affordable.
/// - Fewer confounders. No Draw between frames evicting simulation data from cache, no GPU driver
///   threads, no idle time for power management to downclock the CPU in.
///
/// It does hold the same 1 ms Windows timer resolution SDL3 sets for the windowed game (see
/// WindowsTimerResolution), so short runtime waits cost what they cost the player.
///
/// What it does not measure: anything in Presentation (MapWindow alone is ~1.3 ms/frame), and the
/// in-game cost of a system with Draw running between frames, which is higher. Use it to compare
/// simulation changes against each other; use the windowed run for what the player actually pays.
///
/// The simulation is the same one: Game never reads EngineTime's wall-clock fields, only
/// FrameCount, and the shell adds no simulation input when nobody touches it. The player simply
/// stands still, as in a windowed benchmark nobody plays.
///
/// Prints a fingerprint of the final world state. Two runs of the same build and seed must print
/// the same one -- the phase-performance-testing script checks that, which is also the only
/// end-to-end test that the seed really does make the simulation deterministic.
/// </remarks>
/// <cleanupVersion>1</cleanupVersion>
internal static class HeadlessBenchmark
{

    /// <param name="diagnosticsFeatures">Memory adds a PoolMemoryReport and Gauges a GaugeSeriesReport over the same frame range; the other features have nothing to report headless.</param>
    /// <param name="diagnosticsLink">Where an IDE listens for this run's frame records and benchmark completion, or null.</param>
    /// <param name="saveName">The save to read definitions from, in the player's folders, or null for none: unlike a windowed game, a run with no "--save=" makes no save of its own, so benchmarks never fill the saves folder.</param>
    /// <param name="masterContentDirectory">The master manifest to read, or null for the copy in the output.</param>
    /// <param name="benchmarkPlayerWalk">Walks the player on their own, or null for a player who stands still -- see BenchmarkPlayerWalk.</param>
    /// <remarks>Loads no mods: a mod installed in PlayerFolders.Mods would change the world a seed builds, so a benchmark measures the game alone.</remarks>
    public static int Run(int randomSeed, BenchmarkFrameRange frameRange, IReadOnlyList<Engine.Settings.ISettingsSource> settingsSources, int? mapSizeOverride = null, DiagnosticsFeatures diagnosticsFeatures = DiagnosticsFeatures.None, System.Net.IPEndPoint? diagnosticsLink = null, string? saveName = null, string? masterContentDirectory = null, BenchmarkPlayerWalk? benchmarkPlayerWalk = null)
    {
        using var playerStartup = saveName is null ? null : PlayerStartup.ReadOnly(PlayerFolders.Default, Console.Error.WriteLine);
        using var timerResolution = WindowsTimerResolution.Request(milliseconds: 1);
        using var diagnostics = new DiagnosticsEngine(diagnosticsFeatures & (DiagnosticsFeatures.Memory | DiagnosticsFeatures.Gauges), randomSeed, frameRange, writesPeriodicReports: false, diagnosticsLink, isHeadless: true);
        diagnostics.Start();
        // Its own file, so benchmark runs never append to the player's log.
        var activityLogTarget = new RollingLogTarget(Path.Combine(GameLoop.FindProjectRoot(), "Log", "diagnostics", "headless-activity.log"));

        var session = WorldSessionBootstrapper.Build(
            GameLoop.FloorNumber,
            modsDirectory: null,
            GameLoop.InitialEntityCapacity,
            GameLoop.InitialComponentCapacity,
            GameLoop.MinCrawlerNumber,
            GameLoop.CrawlerNumberBits,
            activityLogTarget,
            randomSeed,
            settingsSources,
            mapSizeOverride,
            playerStartup is null ? null : new SessionSave(playerStartup.Folders.Saves, WorldSessionBootstrapper.SaveNameFor(saveName, randomSeed)),
            masterContentDirectory);

        try
        {
            var frameDuration = TimeSpan.FromTicks(TimeSpan.TicksPerSecond / GameFrameRate.FramesPerSecond);

            for (var frame = 1; !diagnostics.IsBenchmarkComplete; frame++)
            {
                benchmarkPlayerWalk?.BeforeSimulationFrame(session.GameSession);
                session.GameSession.EcsContext.Update(new EngineTime(frameDuration * frame, frameDuration, IsRunningSlowly: false, frame));
            }

            Console.WriteLine(HeadlessArgument.FormatFingerprintLine(Fingerprint(session)));
            if (benchmarkPlayerWalk is not null)
            {
                Console.WriteLine(benchmarkPlayerWalk.FormatSummary(session.GameSession));
            }
            return 0;
        }
        finally
        {
            var activityLogFilePath = session.PlayerActivityLog.FilePath;
            session.Dispose();
            File.Delete(activityLogFilePath);
        }
    }

    /// <summary>Holds the process's Windows timer resolution at a given period until disposed, the way SDL3 does for the windowed game.</summary>
    /// <remarks>
    /// Windows wakes a sleeping or timed-waiting thread on its timer tick, 15.6 ms unless the process asks
    /// for finer. The runtime waits briefly in places the simulation reaches -- measured as the end of a
    /// background gen-2 collection -- so without this a headless run shows 15 ms frames the player never
    /// gets. A no-op off Windows.
    /// </remarks>
    private sealed class WindowsTimerResolution : IDisposable
    {
        private readonly uint _milliseconds;

        private WindowsTimerResolution(uint milliseconds) => _milliseconds = milliseconds;

        public static WindowsTimerResolution? Request(uint milliseconds) =>
            OperatingSystem.IsWindows() && TimeBeginPeriod(milliseconds) == 0 ? new WindowsTimerResolution(milliseconds) : null;

        public void Dispose() => TimeEndPeriod(_milliseconds);

        [System.Runtime.InteropServices.DllImport("winmm.dll", EntryPoint = "timeBeginPeriod")]
        private static extern uint TimeBeginPeriod(uint milliseconds);

        [System.Runtime.InteropServices.DllImport("winmm.dll", EntryPoint = "timeEndPeriod")]
        private static extern uint TimeEndPeriod(uint milliseconds);
    }

    /// <summary>
    /// A hash of the final world state: living entity count, every pool's size, every positioned
    /// entity's position, every simple-health entity's health, and every hurt creature's body part
    /// healths and disabled parts (one holding no BodyPartStateComponent is unhurt). Cheap relative
    /// to a run (one pass over each), and sensitive to any divergence that matters -- one extra
    /// step, hit, death or spawn changes it.
    /// </summary>
    private static string Fingerprint(WorldSessionContext session)
    {
        var componentManager = session.GameSession.EcsContext.ComponentManager;
        var hash = new StableHash();

        hash.Add(session.GameSession.EcsContext.EntityManager.LivingEntityCount);

        foreach (var pool in componentManager.AllPools
            .OfType<IMemoryReportingComponentPool>()
            .OrderBy(static pool => pool.ComponentType.FullName, StringComparer.Ordinal))
        {
            hash.Add(pool.ComponentType.FullName ?? pool.ComponentType.Name);
            hash.Add(pool.Count);
        }

        var transforms = componentManager.GetDirectPool<TransformComponent>();
        for (var entityId = 0; entityId < transforms.Capacity; entityId++)
        {
            if (transforms.TryGetReadonly(entityId, out var transform))
            {
                hash.Add(entityId);
                hash.Add(transform.Position.X);
                hash.Add(transform.Position.Y);
                hash.Add(transform.Position.Z);
            }
        }

        var health = componentManager.GetPackedPool<SimpleHealthComponent>();
        for (var denseIndex = 0; denseIndex < health.Count; denseIndex++)
        {
            hash.Add(health.GetEntityIdByDenseIndex(denseIndex));
            hash.Add(BitConverter.SingleToInt32Bits(health.GetReadonlyByDenseIndex(denseIndex).CurrentHealth));
        }

        var bodyPartStates = componentManager.GetPackedPool<BodyPartStateComponent>();
        for (var denseIndex = 0; denseIndex < bodyPartStates.Count; denseIndex++)
        {
            ref readonly var bodyPartState = ref bodyPartStates.GetReadonlyByDenseIndex(denseIndex);
            hash.Add(bodyPartStates.GetEntityIdByDenseIndex(denseIndex));
            hash.Add(unchecked((int)bodyPartState.DisabledMask));
            for (var partId = 0; partId < BodyPartStateComponent.MaximumParts; partId++)
            {
                hash.Add(BitConverter.SingleToInt32Bits(bodyPartState.CurrentHealthOf(partId)));
            }
        }

        return hash.Value.ToString("X16");
    }

    /// <summary>
    /// 64-bit FNV-1a. Not System.HashCode or string.GetHashCode: both are seeded randomly per
    /// process, so two identical worlds would fingerprint differently -- exactly the comparison
    /// this exists for.
    /// </summary>
    private struct StableHash()
    {
        private const ulong Prime = 1099511628211;

        public ulong Value { get; private set; } = 14695981039346656037;

        public void Add(int value)
        {
            for (var shift = 0; shift < 32; shift += 8)
            {
                Value = (Value ^ (byte)(value >> shift)) * Prime;
            }
        }

        public void Add(string value)
        {
            foreach (var character in value)
            {
                Add(character);
            }
        }
    }
}
