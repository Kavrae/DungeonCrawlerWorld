using System.Diagnostics;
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
/// claimedKeys is MapWindow's per-frame set of keys an earlier handler already used (today, the movement keys a
/// dodge stepped along, ActionTargetingController.ClaimKeysOfThisFramesDodge). A claimed key is neither a press nor held
/// for this frame, so any future handler can intercept a movement key without this class knowing why.
///
/// A left press on the map walks the player there (WalkTo), holding it follows the cursor (HoldWalkTo), and Shift makes
/// either a Force Move. A walk may carry an arrival purpose -- opening a container, using an armed action once in range
/// (WalkToEntity, WalkToUse) -- run only when the walk stops as Arrived, or at once when the player is already there, with
/// its label drawn over the destination (ArrivalLabel). A refused walk says why at the cursor and marks the tile
/// (WalkRefused, RefusedMark). A WASD press ends the walk, as any new move does.
/// </remarks>
public sealed class PlayerMovementController
{
    private readonly PlayerCommands _playerCommands;
    private readonly TileMapCamera _camera;
    private Action? _onArrival;

    /// <param name="playerWalk">The player's walk as GameViews shows it, or null where this session walks nowhere.</param>
    public PlayerMovementController(PlayerCommands playerCommands, IPlayerWalkView? playerWalk, TileMapCamera camera)
    {
        _playerCommands = playerCommands;
        _camera = camera;
        Walk = playerWalk;
        if (playerWalk is not null)
        {
            playerWalk.Stopped += OnWalkStopped;
        }
    }

    public void HandleInput(KeyboardState keyboardState, KeyboardState previousKeyboardState, IReadOnlySet<Keys> claimedKeys)
    {
        var heldDirection = MovementKeys.HeldStep(_camera.Projection, keyboardState, claimedKeys);
        var isFreshPress = false;
        foreach (var (key, _) in MovementKeys.All)
        {
            isFreshPress |= keyboardState.IsKeyDown(key) && !claimedKeys.Contains(key) && previousKeyboardState.IsKeyUp(key);
        }

        if (isFreshPress)
        {
            _playerCommands.QueueMove(heldDirection);
        }

        _playerCommands.Flush(heldDirection);
    }

    /// <summary>What the cursor says when a walk is asked for while the player winds up.</summary>
    public const string RefusedDuringWindupText = "Can't move during a windup";

    /// <summary>What the cursor says when a click can get the player no closer than they are.</summary>
    public const string NoWayCloserText = "Can't get any closer";

    /// <summary>What the cursor says when no place the player can reach is in range of what they aimed.</summary>
    public const string OutOfReachText = "Out of reach";

    /// <summary>How long a refused click's tile stays marked.</summary>
    public static readonly TimeSpan RefusedMarkDuration = TimeSpan.FromSeconds(0.6);

    /// <summary>Raised with what the cursor should say when a walk is refused: a walk into range while paused, any walk during a windup, or with nowhere nearer to go.</summary>
    public event Action<string>? WalkRefused;

    /// <summary>The player's walk, or null where this session walks nowhere.</summary>
    public IPlayerWalkView? Walk { get; }

    /// <summary>What arriving will do, shown over the destination -- or over the entity the walk follows (IPlayerWalkView.FollowedEntityId) -- ("Loot", "Shop", the armed action's name); null for a plain walk.</summary>
    public string? ArrivalLabel { get; private set; }

    /// <summary>The tile of the last refused click and when it was refused (Stopwatch timestamp): marked red for RefusedMarkDuration.</summary>
    public (Vector3Int Tile, long Timestamp)? RefusedMark { get; private set; }

    /// <summary>Walks the player to tile (PlayerCommands.MoveTo) -- a left press on the map, or the menu's "Walk here" --, Force Move ignoring every path cost; returns whether a walk started, saying why at the cursor when it didn't.</summary>
    /// <remarks>While paused it is queued: the destination and the path are set, and the player follows them once the game runs again.</remarks>
    public bool WalkTo(Vector3Int tile, bool isForceMove = false) =>
        Begin(isPaused: false, tile, () => _playerCommands.MoveTo(tile, isForceMove), arrivalLabel: null, onArrival: null);

    /// <summary>Walks the player until its footprint touches entityId's, following it, then runs onArrival (opening a container); a walk already touching it runs onArrival at once. Queued while paused, as WalkTo is.</summary>
    public bool WalkToEntity(int entityId, Vector3Int entityTile, string? arrivalLabel, Action? onArrival) =>
        Begin(isPaused: false, entityTile, () => _playerCommands.MoveToEntity(entityId), arrivalLabel, onArrival);

    /// <summary>Walks the player into range of an armed action or item's aim (PlayerCommands.MoveToUse), then runs onArrival (the confirm); refused, saying why, when no reachable place allows the aim, or while paused, as a confirm is -- with isForceMove (Alt), ignoring every path cost on the way.</summary>
    public bool WalkToUse(ArmedWalk armedWalk, bool isPaused, Action onArrival, bool isForceMove = false) =>
        Begin(isPaused, armedWalk.Selection.AimedTile, () => _playerCommands.MoveToUse(armedWalk.EffectiveSpec, armedWalk.Selection, isForceMove), armedWalk.Label, onArrival);

    /// <summary>Points the walk at tile while the left button stays down (PlayerCommands.HoldWalkTo): quiet, and queued while paused, as WalkTo is.</summary>
    public void HoldWalkTo(Vector3Int tile, bool isForceMove) => _playerCommands.HoldWalkTo(tile, isForceMove);

    /// <summary>Stops the player's walk (Escape, once nothing else was cancelled). Returns whether the player was walking.</summary>
    public bool StopWalking() => _playerCommands.StopWalking();

    /// <summary>Stops a walk that would use something on arrival (a right-click tap with nothing armed or pending to cancel); returns whether there was one.</summary>
    public bool StopWalkingToUse()
    {
        if (Walk is not { IsWalking: true } walk || walk.Target.Kind != PlayerWalkTargetKind.Aim)
        {
            return false;
        }

        _playerCommands.StopWalking();
        return true;
    }

    private bool Begin(bool isPaused, Vector3Int tile, Func<PlayerWalkRefusal> start, string? arrivalLabel, Action? onArrival)
    {
        if (isPaused)
        {
            WalkRefused?.Invoke(ActionTargetingController.DeniedWhilePausedText);
            return false;
        }

        var refusal = start();
        switch (refusal)
        {
            case PlayerWalkRefusal.None:
                _onArrival = onArrival;
                ArrivalLabel = arrivalLabel;
                return true;
            case PlayerWalkRefusal.AlreadyThere:
                onArrival?.Invoke();
                return false;
            case PlayerWalkRefusal.DuringWindup:
                WalkRefused?.Invoke(RefusedDuringWindupText);
                return false;
            case PlayerWalkRefusal.NoWayCloser:
                Refuse(tile, NoWayCloserText);
                return false;
            case PlayerWalkRefusal.OutOfReach:
                Refuse(tile, OutOfReachText);
                return false;
            default:
                return false;
        }
    }

    /// <summary>Says text at the cursor and marks tile red for RefusedMarkDuration, as a refused walk does: also a press the map refuses for its own reason (a container whose loot is reserved).</summary>
    public void Refuse(Vector3Int tile, string text)
    {
        RefusedMark = (tile, Stopwatch.GetTimestamp());
        WalkRefused?.Invoke(text);
    }

    private void OnWalkStopped(PlayerWalkStop reason)
    {
        var onArrival = _onArrival;
        _onArrival = null;
        ArrivalLabel = null;
        if (reason == PlayerWalkStop.Arrived)
        {
            onArrival?.Invoke();
            return;
        }

        if (onArrival is not null && Walk is { } walk && WhyNotArrivedText(reason) is { } text)
        {
            Refuse(walk.Destination, text);
        }
    }

    /// <summary>What the cursor says when a walk with something to do on arrival ends without arriving for a reason the player didn't choose: blocked, stopped short or its target gone; null for a walk the player replaced or stopped, or for death.</summary>
    private static string? WhyNotArrivedText(PlayerWalkStop reason) => reason switch
    {
        PlayerWalkStop.ArrivedShort => NoWayCloserText,
        PlayerWalkStop.Blocked => BlockedText,
        PlayerWalkStop.TargetGone => TargetGoneText,
        _ => null,
    };

    /// <summary>What the cursor says when a walk with something to do on arrival is stopped by something standing in the way.</summary>
    public const string BlockedText = "Something is in the way";

    /// <summary>What the cursor says when a walk with something to do on arrival loses what it walked to.</summary>
    public const string TargetGoneText = "Target gone";
}

/// <summary>A walk into range of what is armed: what it uses on arrival, whatever is armed by then, its effective targeting, the selection a click out of range made, and the name shown over the destination.</summary>
public readonly record struct ArmedWalk(ArmedActivation Activation, TargetingSpec EffectiveSpec, TargetSelection Selection, string Label);
