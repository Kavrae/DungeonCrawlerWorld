using Engine.Math;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
using UIEngine.TileMaps;

namespace Presentation.UI;

/// <summary>The WASD keys, each a direction on the screen, and the one map step the keys held at once make in a projection.</summary>
/// <remarks>
/// Walking (PlayerMovementController) and a Dodge toward the held keys (ActionTargetingController) both read the step here,
/// so the two never disagree. Each key's step is the projection's (ScreenDirectionSteps.StepOf); the held keys' steps are
/// added and each axis kept to one tile, since in a projection where a screen direction is a grid diagonal two keys can add
/// up past one tile on an axis.
/// </remarks>
public static class MovementKeys
{
    /// <summary>The movement keys and the direction on the screen each moves toward.</summary>
    public static readonly (Keys Key, ScreenDirection Direction)[] All =
    [
        (Keys.W, ScreenDirection.Up),
        (Keys.S, ScreenDirection.Down),
        (Keys.A, ScreenDirection.Left),
        (Keys.D, ScreenDirection.Right),
    ];

    /// <summary>Adds to usedKeys each movement key that is down but whose press something else used (FrameKeys.IsHeld): it moves nothing until it is released.</summary>
    public static void AddUsed(FrameKeys keys, HashSet<Keys> usedKeys)
    {
        foreach (var (key, _) in All)
        {
            if (keys.State.IsKeyDown(key) && !keys.IsHeld(key))
            {
                usedKeys.Add(key);
            }
        }
    }

    /// <summary>The one-tile map step the movement keys down in keyboardState make together, leaving out any in ignoredKeys: each axis -1, 0 or 1; zero when none are held or they cancel out.</summary>
    public static Vector3Int HeldStep(ITileProjection projection, KeyboardState keyboardState, IReadOnlySet<Keys>? ignoredKeys = null)
    {
        var stepX = 0;
        var stepY = 0;
        foreach (var (key, direction) in All)
        {
            if (!keyboardState.IsKeyDown(key) || (ignoredKeys is not null && ignoredKeys.Contains(key)))
            {
                continue;
            }

            var step = projection.StepOf(direction);
            stepX += step.X;
            stepY += step.Y;
        }

        return new Vector3Int(System.Math.Sign(stepX), System.Math.Sign(stepY), 0);
    }
}
