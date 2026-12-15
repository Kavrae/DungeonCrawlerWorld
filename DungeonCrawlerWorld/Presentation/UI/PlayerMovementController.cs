using Engine.Math;
using Game.Modules.Actions;
using Microsoft.Xna.Framework.Input;
using UIEngine.TileMaps;

namespace Presentation.UI;

/// <summary>Turns the player's WASD input into moves for PlayerCommands: each key a direction on the screen, made a map step by the camera's projection as it is now.</summary>
/// <remarks>
/// A freshly pressed movement key buffers a move in the direction of every movement key held this frame, so a tap
/// is kept after the key is released. Every frame, the held direction is also handed to the buffer's flush, which
/// uses it once the lock clears and nothing newer is buffered. Releasing keys cancels nothing.
///
/// claimedKeys is MapWindow's per-frame set of keys an earlier handler already used (today, Dodge's directional
/// confirm in ActionTargetingController.TryClaimDodgeDirectionalKey). A claimed key is neither a press nor held
/// for this frame, so any future handler can intercept a movement key without this class knowing why.
/// </remarks>
public sealed class PlayerMovementController(PlayerCommands playerCommands, TileMapCamera camera)
{
    private static readonly (Keys Key, ScreenDirection Direction)[] MovementKeys =
    [
        (Keys.W, ScreenDirection.Up),
        (Keys.S, ScreenDirection.Down),
        (Keys.A, ScreenDirection.Left),
        (Keys.D, ScreenDirection.Right),
    ];

    public void HandleInput(KeyboardState keyboardState, KeyboardState previousKeyboardState, IReadOnlySet<Keys> claimedKeys)
    {
        var heldDirection = new Vector3Int();
        var isFreshPress = false;
        foreach (var (key, direction) in MovementKeys)
        {
            if (!keyboardState.IsKeyDown(key) || claimedKeys.Contains(key))
            {
                continue;
            }

            heldDirection += camera.Projection.StepOf(direction);
            isFreshPress |= previousKeyboardState.IsKeyUp(key);
        }

        if (isFreshPress)
        {
            playerCommands.QueueMove(heldDirection);
        }

        playerCommands.Flush(heldDirection);
    }
}
