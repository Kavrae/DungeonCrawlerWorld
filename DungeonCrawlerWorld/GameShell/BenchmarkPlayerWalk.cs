using Engine.Math;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Core.Components;

namespace DungeonCrawlerWorld;

/// <summary>The "--benchmark-player-walk" command-line argument: the player walks on their own while the game simulates, from one destination to the next, so a benchmark measures the walk's searches and steps as a player clicking around pays them.</summary>
/// <remarks>
/// Destinations are a fixed tour around where the player stands when the first simulation frame runs -- across the
/// starting area and out into the generated rooms around it --, the next asked for as soon as a walk ends, so the
/// same seed walks the same way every run. A destination no tile nearer can be reached from is skipped.
/// </remarks>
public sealed class BenchmarkPlayerWalk
{
    public const string Argument = "--benchmark-player-walk";

    private static readonly Vector3Int[] TourOffsets =
    [
        new(24, 0, 0),
        new(24, 24, 0),
        new(0, 24, 0),
        new(-24, 24, 0),
        new(-24, 0, 0),
        new(-24, -24, 0),
        new(0, -24, 0),
        new(24, -24, 0),
        new(60, 10, 0),
        new(10, 60, 0),
        new(-60, -10, 0),
        new(-10, -60, 0),
    ];

    private Vector3Int? _tourCentre;
    private long _walkTicks;
    private long _slowestWalkTicks;
    private int _framesWalked;
    private int _nextOffsetIndex;

    /// <summary>How many walks were started.</summary>
    public int WalksStarted { get; private set; }

    public static BenchmarkPlayerWalk? Parse(IEnumerable<string> args) =>
        args.Contains(Argument, StringComparer.OrdinalIgnoreCase) ? new BenchmarkPlayerWalk() : null;

    /// <summary>Called before each simulation frame: starts the next walk when none is under way, and writes the walk's next step.</summary>
    public void BeforeSimulationFrame(GameSession gameSession)
    {
        var startTicks = System.Diagnostics.Stopwatch.GetTimestamp();
        WalkOneFrame(gameSession);
        var elapsedTicks = System.Diagnostics.Stopwatch.GetTimestamp() - startTicks;
        _walkTicks += elapsedTicks;
        _slowestWalkTicks = System.Math.Max(_slowestWalkTicks, elapsedTicks);
        _framesWalked++;
    }

    private void WalkOneFrame(GameSession gameSession)
    {
        var playerCommands = gameSession.Commands.PlayerCommands;
        if (!gameSession.Views.PlayerWalk.IsWalking)
        {
            StartNextWalk(gameSession, playerCommands);
        }

        playerCommands.Flush(default);
    }

    /// <summary>The line a headless run prints about the walking it did: how many walks and searches, and what walking cost a frame on average and at worst (outside EcsContext.Update, so in no benchmark row).</summary>
    public string FormatSummary(GameSession gameSession) =>
        $"Player walk: {WalksStarted} walks, {gameSession.Views.PlayerWalk.SearchCount} searches, {Milliseconds(_walkTicks) / System.Math.Max(1, _framesWalked):0.0000} ms a frame, slowest frame {Milliseconds(_slowestWalkTicks):0.000} ms";

    private static double Milliseconds(long ticks) => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

    private void StartNextWalk(GameSession gameSession, PlayerCommands playerCommands)
    {
        var transforms = gameSession.EcsContext.ComponentManager.GetDirectPool<TransformComponent>();
        if (!transforms.TryGetReadonly(gameSession.World.PlayerEntityId, out var transform))
        {
            return;
        }

        _tourCentre ??= transform.Position;
        for (var attempt = 0; attempt < TourOffsets.Length; attempt++)
        {
            var destination = _tourCentre.Value + TourOffsets[_nextOffsetIndex];
            _nextOffsetIndex = (_nextOffsetIndex + 1) % TourOffsets.Length;
            if (playerCommands.MoveTo(destination) == PlayerWalkRefusal.None && gameSession.Views.PlayerWalk.IsWalking)
            {
                WalksStarted++;
                return;
            }
        }
    }
}
