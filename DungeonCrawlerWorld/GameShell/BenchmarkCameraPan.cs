using Microsoft.Xna.Framework;
using Presentation.UI;

namespace DungeonCrawlerWorld;

/// <summary>The "--benchmark-camera-pan" command-line argument: the map's camera moves on its own while the game simulates, so a benchmark measures the map's images being rebuilt as they are while the player runs.</summary>
/// <remarks>One tile diagonally every FramesPerStep simulation frames (10 tiles a second, about running speed), turning back every StepsPerLeg tiles, so it stays over the same ground; the same every run.</remarks>
public sealed class BenchmarkCameraPan
{
    public const string Argument = "--benchmark-camera-pan";

    private const int FramesPerStep = 6;
    private const int StepsPerLeg = 40;

    private int _framesSinceStep;
    private int _stepsThisLeg;
    private int _direction = 1;

    public static BenchmarkCameraPan? Parse(IEnumerable<string> args) =>
        args.Contains(Argument, StringComparer.OrdinalIgnoreCase) ? new BenchmarkCameraPan() : null;

    /// <summary>Called once for each simulation frame.</summary>
    public void AfterSimulationFrame(MapWindow mapWindow)
    {
        if (++_framesSinceStep < FramesPerStep)
        {
            return;
        }

        _framesSinceStep = 0;
        mapWindow.UpdateScrollPosition(new Point(_direction, _direction));
        if (++_stepsThisLeg == StepsPerLeg)
        {
            _stepsThisLeg = 0;
            _direction = -_direction;
        }
    }
}
