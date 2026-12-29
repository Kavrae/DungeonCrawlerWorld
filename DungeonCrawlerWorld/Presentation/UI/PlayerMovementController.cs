using System.Diagnostics;
using Engine.Math;
using Game.Modules.Actions;
using Microsoft.Xna.Framework.Input;
using UIEngine.Input;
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
/// A movement key pressed while Ctrl is held is a command (Ctrl+A selects every item), so it moves nothing until it is
/// released and pressed again. One already held when Ctrl goes down goes on walking.
///
/// A press of the Move button on the map walks the player there (WalkTo), holding it follows the cursor (HoldWalkTo), and Shift makes
/// either a Force Move. A walk may carry an arrival purpose -- opening a container, using an armed action once in range
/// (WalkToEntity, WalkToUse) -- run only when the walk stops as Arrived, or at once when the player is already there, with
/// its label drawn over the destination (ArrivalLabel). Arriving beside an entity, the purpose waits for the player's last
/// step to finish sliding (UpdateArrival), so a chest never opens while they are still drawn on their way to it; a walk
/// into range arrives as soon as the player stands there and the action lock is clear, mid-slide or not. Using
/// something on the way, a dodge included, leaves the walk and its purpose alone, and a dodge during that last slide walks back
/// to the entity for the same purpose. A refused walk, or a waiting use walked out of its reach (PlayerCommands.WaitingUseRefused), says why
/// at the cursor and marks the tile (WalkRefused, RefusedMark). A WASD press ends the walk, as any new move does, and drops
/// an arrival still waiting.
/// </remarks>
public sealed class PlayerMovementController
{
    private readonly PlayerCommands _playerCommands;
    private readonly TileMapCamera _camera;
    private Action? _onArrival;

    /// <summary>The movement keys held down since a press made with Ctrl held.</summary>
    private readonly HashSet<Keys> _keysPressedWithControl = [];

    /// <summary>The movement keys that move nothing this frame: claimed, or pressed with Ctrl.</summary>
    private readonly HashSet<Keys> _ignoredKeys = [];

    /// <summary>What a walk that has arrived will do once the player is drawn where they stand; null with nothing waiting.</summary>
    private (Action OnArrival, string? Label)? _waitingArrival;

    /// <summary>Where the player stood when the wait began, known from the first UpdateArrival on.</summary>
    private Vector3Int? _waitingArrivalPosition;

    /// <param name="playerWalk">The player's walk as GameViews shows it, or null where this session walks nowhere.</param>
    public PlayerMovementController(PlayerCommands playerCommands, IPlayerWalkView? playerWalk, TileMapCamera camera)
    {
        _playerCommands = playerCommands;
        _camera = camera;
        Walk = playerWalk;
        playerCommands.AttackRefused += SayWhyAttackRefused;
        playerCommands.WaitingUseRefused += aimedTile => Refuse(aimedTile, ActionTargetingController.NoTargetInReachText);
        if (playerWalk is not null)
        {
            playerWalk.Stopped += OnWalkStopped;
        }
    }

    public void HandleInput(KeyboardState keyboardState, KeyboardState previousKeyboardState, IReadOnlySet<Keys> claimedKeys)
    {
        var isControlHeld = (keyboardState.HeldModifiers() & KeyModifiers.Control) != 0;
        var isFreshPress = false;
        _ignoredKeys.Clear();
        foreach (var (key, _) in MovementKeys.All)
        {
            var isDown = keyboardState.IsKeyDown(key);
            var isPressed = isDown && previousKeyboardState.IsKeyUp(key);
            if (isPressed && isControlHeld)
            {
                _keysPressedWithControl.Add(key);
            }
            else if (isPressed || !isDown)
            {
                _keysPressedWithControl.Remove(key);
            }

            if (claimedKeys.Contains(key) || _keysPressedWithControl.Contains(key))
            {
                _ignoredKeys.Add(key);
                continue;
            }

            isFreshPress |= isPressed;
        }

        var heldDirection = MovementKeys.HeldStep(_camera.Projection, keyboardState, _ignoredKeys);
        if (isFreshPress)
        {
            DropWaitingArrival();
            _playerCommands.QueueMove(heldDirection);
        }

        _playerCommands.Flush(heldDirection);
    }

    /// <summary>What the cursor says when a walk is asked for while the player winds up.</summary>
    public const string RefusedDuringWindupText = "Can't move during a windup";

    /// <summary>What the cursor says when a click can get the player no closer than they are.</summary>
    public const string NoWayCloserText = "Can't get any closer";

    /// <summary>What the cursor says over a tile a Force Move is refused at, and when one is clicked.</summary>
    public const string TileBlockedText = "Can't move there";

    /// <summary>What the cursor says when no place the player can reach is in range of what they aimed.</summary>
    public const string OutOfReachText = "Out of reach";

    /// <summary>How long a refused click's tile stays marked.</summary>
    public static readonly TimeSpan RefusedMarkDuration = TimeSpan.FromSeconds(0.6);

    /// <summary>Raised with what the cursor should say when a walk is refused -- a walk into range while paused, any walk during a windup, or with nowhere nearer to go -- or a waiting use is, walked out of its reach.</summary>
    public event Action<string>? WalkRefused;

    /// <summary>The player's walk, or null where this session walks nowhere.</summary>
    public IPlayerWalkView? Walk { get; }

    /// <summary>What arriving will do, shown over the destination -- or over the entity the walk follows (IPlayerWalkView.FollowedEntityId) -- ("Open", "Loot", "Trade", the armed action's name, the default attack's); null for a plain walk.</summary>
    public string? ArrivalLabel => _arrivalLabel ?? _playerCommands.AttackName;

    private string? _arrivalLabel;

    /// <summary>The tile of the last refused click and when it was refused (Stopwatch timestamp): marked red for RefusedMarkDuration.</summary>
    public (Vector3Int Tile, long Timestamp)? RefusedMark { get; private set; }

    /// <summary>Walks the player to tile (PlayerCommands.MoveTo) -- a press on the map, or the menu's "Walk here" --, Force Move ignoring every path cost; returns whether a walk started, saying why at the cursor when it didn't.</summary>
    /// <remarks>While paused it is queued: the destination and the path are set, and the player follows them once the game runs again.</remarks>
    public bool WalkTo(Vector3Int tile, bool isForceMove = false) =>
        Begin(isPaused: false, tile, () => _playerCommands.MoveTo(tile, isForceMove), arrivalLabel: null, onArrival: null);

    /// <summary>Walks the player until its footprint touches entityId's, following it, then runs onArrival (opening a container); a walk already touching it runs onArrival at once. Queued while paused, as WalkTo is.</summary>
    public bool WalkToEntity(int entityId, Vector3Int entityTile, string? arrivalLabel, Action? onArrival) =>
        Begin(isPaused: false, entityTile, () => _playerCommands.MoveToEntity(entityId), arrivalLabel, onArrival);

    /// <summary>Walks the player into range of an armed action or item's aim (PlayerCommands.MoveToUse), then runs onArrival (the confirm); refused, saying why, when no reachable place allows the aim, or while paused, as a confirm is -- with isForceMove (Alt), ignoring every path cost on the way.</summary>
    public bool WalkToUse(ArmedWalk armedWalk, bool isPaused, Action onArrival, bool isForceMove = false) =>
        Begin(isPaused, armedWalk.Selection.AimedTile, () => _playerCommands.MoveToUse(armedWalk.EffectiveSpec, armedWalk.Selection, isForceMove), armedWalk.Label, onArrival);

    /// <summary>What stops the player using their default attack now, or null when the DefaultAttack slot holds none (PlayerCommands.DefaultAttackBlocker).</summary>
    public ActivationBlocker? DefaultAttackBlocker => _playerCommands.DefaultAttackBlocker;

    /// <summary>What the player's default attack is called, or null when the DefaultAttack slot holds none (PlayerCommands.DefaultAttackName).</summary>
    public string? DefaultAttackName => _playerCommands.DefaultAttackName;

    /// <summary>Attacks entityId with the player's default attack until something ends it (PlayerCommands.Attack), walking into range unless standsInPlace -- the one path a press on a creature and the menu's "Attack" take. Refused, saying why at the cursor and marking tile, while paused, blocked or out of reach.</summary>
    public bool Attack(int entityId, Vector3Int tile, bool isPaused, bool standsInPlace = false)
    {
        if (isPaused)
        {
            WalkRefused?.Invoke(ActionTargetingController.DeniedWhilePausedText);
            return false;
        }

        var result = _playerCommands.Attack(entityId, standsInPlace);
        if (result.Refusal != PlayerAttackRefusal.None)
        {
            SayWhyAttackRefused(tile, result);
            return false;
        }

        DropWaitingArrival();
        return true;
    }

    private void SayWhyAttackRefused(Vector3Int tile, PlayerAttackResult result)
    {
        switch (result.Refusal)
        {
            case PlayerAttackRefusal.Blocked:
                Refuse(tile, ActivationBlockerText.Describe(result.Blocker));
                break;
            case PlayerAttackRefusal.DuringWindup:
                WalkRefused?.Invoke(RefusedDuringWindupText);
                break;
            case PlayerAttackRefusal.OutOfReach:
                Refuse(tile, OutOfReachText);
                break;
            case PlayerAttackRefusal.WayBlocked:
                Refuse(tile, BlockedText);
                break;
        }
    }

    /// <summary>Points the walk at tile while the left button stays down (PlayerCommands.HoldWalkTo): quiet, and queued while paused, as WalkTo is.</summary>
    public void HoldWalkTo(Vector3Int tile, bool isForceMove) => _playerCommands.HoldWalkTo(tile, isForceMove);

    /// <summary>Stops the player's walk (Escape, once nothing else was cancelled), an arrival still waiting included. Returns whether there was either.</summary>
    public bool StopWalking()
    {
        var wasArriving = DropWaitingArrival();
        return _playerCommands.StopWalking() || wasArriving;
    }

    /// <summary>Does what a finished walk came to do, once the player is no longer drawn sliding to where they stand. Once a frame, after the slides are updated.</summary>
    /// <remarks>Dropped if the player has moved on since, by a new walk or any other step -- except a dodge, which walks back to what the walk reached, or waits where it landed when that still touches it.</remarks>
    /// <param name="playerPosition">The tile the player stands on, or null when they are nowhere.</param>
    /// <param name="hasDodged">Whether a dodge brought the player to playerPosition.</param>
    public void UpdateArrival(Vector3Int? playerPosition, bool isSliding, bool hasDodged)
    {
        if (_waitingArrival is not { } waiting)
        {
            return;
        }

        if (playerPosition is null || Walk is not { IsWalking: false } walk)
        {
            DropWaitingArrival();
            return;
        }

        if (hasDodged && playerPosition != _waitingArrivalPosition)
        {
            if (!TryStayAfterDodge(walk, waiting.OnArrival, waiting.Label))
            {
                return;
            }

            _waitingArrivalPosition = playerPosition;
        }

        _waitingArrivalPosition ??= playerPosition;
        if (playerPosition != _waitingArrivalPosition)
        {
            DropWaitingArrival();
            return;
        }

        if (isSliding)
        {
            return;
        }

        DropWaitingArrival();
        if (walk.FollowedEntityId is null)
        {
            Refuse(walk.Destination, TargetGoneText);
            return;
        }

        waiting.OnArrival();
    }

    /// <summary>Whether the player still touches what the finished walk reached after a dodge, so the arrival goes on waiting; otherwise walks back there for the same purpose, or says why it can't.</summary>
    private bool TryStayAfterDodge(IPlayerWalkView walk, Action onArrival, string? label)
    {
        var refusal = walk.FollowedEntityId is { } entityId ? _playerCommands.MoveToEntity(entityId) : PlayerWalkRefusal.TargetGone;
        if (refusal == PlayerWalkRefusal.AlreadyThere)
        {
            return true;
        }

        DropWaitingArrival();
        switch (refusal)
        {
            case PlayerWalkRefusal.None:
                _onArrival = onArrival;
                _arrivalLabel = label;
                break;
            case PlayerWalkRefusal.TargetGone:
                Refuse(walk.Destination, TargetGoneText);
                break;
            default:
                SayWhyRefused(refusal, walk.Destination);
                break;
        }

        return false;
    }

    /// <summary>Forgets an arrival still waiting for the player's slide to end: the player has moved on, or opened something else. Returns whether there was one.</summary>
    public bool DropWaitingArrival()
    {
        var wasWaiting = _waitingArrival is not null;
        _waitingArrival = null;
        _waitingArrivalPosition = null;
        return wasWaiting;
    }

    /// <summary>Stops a walk that would use something on arrival, or the default attack (the map's cancel click with nothing armed or pending to cancel); returns whether there was one.</summary>
    public bool StopWalkingToUse()
    {
        if (_playerCommands.AttackName is null && Walk is not { IsWalking: true, Target.Kind: PlayerWalkTargetKind.Aim })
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
                DropWaitingArrival();
                _onArrival = onArrival;
                _arrivalLabel = arrivalLabel;
                return true;
            case PlayerWalkRefusal.AlreadyThere:
                DropWaitingArrival();
                onArrival?.Invoke();
                return false;
            default:
                SayWhyRefused(refusal, tile);
                return false;
        }
    }

    private void SayWhyRefused(PlayerWalkRefusal refusal, Vector3Int tile)
    {
        switch (refusal)
        {
            case PlayerWalkRefusal.DuringWindup:
                WalkRefused?.Invoke(RefusedDuringWindupText);
                break;
            case PlayerWalkRefusal.NoWayCloser:
                Refuse(tile, NoWayCloserText);
                break;
            case PlayerWalkRefusal.TileBlocked:
                Refuse(tile, TileBlockedText);
                break;
            case PlayerWalkRefusal.OutOfReach:
                Refuse(tile, OutOfReachText);
                break;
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
        var label = _arrivalLabel;
        _onArrival = null;
        _arrivalLabel = null;
        if (reason == PlayerWalkStop.Arrived)
        {
            if (Walk is { Target.Kind: PlayerWalkTargetKind.Entity })
            {
                _waitingArrival = onArrival is null ? null : (onArrival, label);
                _waitingArrivalPosition = null;
                return;
            }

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
