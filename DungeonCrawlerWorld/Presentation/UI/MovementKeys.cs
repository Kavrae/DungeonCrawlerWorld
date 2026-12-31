using Engine.Math;
using Presentation.Input;
using UIEngine.Input;
using UIEngine.TileMaps;

namespace Presentation.UI;

/// <summary>Any of the four directions on the screen a movement key moves toward.</summary>
[Flags]
public enum MovementDirections : byte
{
    None = 0,
    Up = 1 << 0,
    Down = 1 << 1,
    Left = 1 << 2,
    Right = 1 << 3,
    All = Up | Down | Left | Right,
}

/// <summary>The movement actions, each a direction on the screen, and the one map step the keys held at once make in a projection.</summary>
/// <remarks>
/// Walking (PlayerMovementController) and a Dodge toward the held keys (ActionTargetingController) both read the held keys and
/// their step here, so the two never disagree. Each direction's step is the projection's (ScreenDirectionSteps.StepOf); the
/// steps are added and each axis kept to one tile, since in a projection where a screen direction is a grid diagonal two keys
/// can add up past one tile on an axis.
/// </remarks>
public static class MovementKeys
{
    /// <summary>The movement actions and the direction on the screen each moves toward.</summary>
    public static readonly (InputAction Action, MovementDirections Direction, ScreenDirection ScreenDirection)[] All =
    [
        (GameInputActions.MoveUp, MovementDirections.Up, ScreenDirection.Up),
        (GameInputActions.MoveDown, MovementDirections.Down, ScreenDirection.Down),
        (GameInputActions.MoveLeft, MovementDirections.Left, ScreenDirection.Left),
        (GameInputActions.MoveRight, MovementDirections.Right, ScreenDirection.Right),
    ];

    /// <summary>The directions whose key is held: one something else used, or pressed as part of another action (Ctrl+A), moves nothing until it is released.</summary>
    public static MovementDirections HeldIn(FrameKeys keys)
    {
        var heldDirections = MovementDirections.None;
        foreach (var (action, direction, _) in All)
        {
            if (keys.IsHeld(action))
            {
                heldDirections |= direction;
            }
        }

        return heldDirections;
    }

    /// <summary>The directions whose key was pressed this frame and used by nothing.</summary>
    public static MovementDirections PressedIn(FrameKeys keys)
    {
        var pressedDirections = MovementDirections.None;
        foreach (var (action, direction, _) in All)
        {
            if (keys.CanTake(action))
            {
                pressedDirections |= direction;
            }
        }

        return pressedDirections;
    }

    /// <summary>The one-tile map step directions make together: each axis -1, 0 or 1; zero for none, or when they cancel out.</summary>
    public static Vector3Int StepOf(ITileProjection projection, MovementDirections directions)
    {
        var stepX = 0;
        var stepY = 0;
        foreach (var (_, direction, screenDirection) in All)
        {
            if ((directions & direction) == 0)
            {
                continue;
            }

            var step = projection.StepOf(screenDirection);
            stepX += step.X;
            stepY += step.Y;
        }

        return new Vector3Int(System.Math.Sign(stepX), System.Math.Sign(stepY), 0);
    }
}
