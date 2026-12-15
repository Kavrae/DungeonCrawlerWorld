using Engine.Math;
using UIEngine.TileMaps;

namespace Presentation.UI;

/// <summary>The map step a screen direction makes in a projection, on the map's own layer axis.</summary>
public static class ScreenDirectionSteps
{
    public static Vector3Int StepOf(this ITileProjection projection, ScreenDirection direction)
    {
        var step = projection.GridStepFor(direction);
        return new Vector3Int(step.X, step.Y, 0);
    }
}
