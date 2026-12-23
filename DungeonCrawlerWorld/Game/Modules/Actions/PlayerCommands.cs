using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Engine.Utilities;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Game.World;

namespace Game.Modules.Actions;

/// <summary>Holds the player's one waiting use and one waiting move until each can be carried out, and is the only writer of the player's step and activation requests.</summary>
/// <remarks>
/// Two slots, each newest-wins: a use of an action or item replaces a waiting use, a move a waiting move, and neither
/// drops the other -- except a use that moves the player (Dodge), which is a newer move too. A move waits until the player may step on the next frame (MayWriteStep); a use of an action or
/// item waits until it is ready (ActivationQueries.FramesUntilReady: its cooldown and, unless FreeCast, the action lock
/// and the step under way). A buffered command expires ExpiryFrames after it was queued, measured on the simulation
/// clock so a pause does not age it. A command queued while it is already ready is written the same frame.
///
/// Input is read between simulation frames, so a step or a use is written on the frame before it may go and goes on the
/// frame it may (NextWritableFrame), with no frame lost between two steps and one between two with a use in between.
///
/// A use that takes a turn -- Immediate, Delayed, or one that moves the player -- goes ahead of the next step when both
/// are due, withdrawing one already written, and no step is written while it is pending. Any other FreeCast use never
/// touches movement: a step is written beside it and goes on the same frame. A step withdrawn is given back: a walk's to
/// the walk, a tapped move's to the move slot -- but not to a use that moves the player, which is the newer move.
///
/// Waiting for a step never expires a use. One is accepted when its lock and cooldown clear within ExpiryFrames or by
/// the end of the step under way, whichever is later, and then stays until that step, or one that started after it was
/// accepted, has ended. A windup's hold on movement is not a step, so a use pressed early in a windup is refused.
/// Steps go on while a use waits for the lock, so one the player has walked out of reach of its aim is refused when it comes
/// due (WaitingUseRefused), spending nothing.
///
/// A use that couldn't be ready in time is refused rather than buffered: nothing is
/// queued, whatever was buffered stays, and the caller is told, so a confirm is never silently dropped.
///
/// A move is buffered as a direction, not a tile, and resolved against the player's position when it is written. A
/// move whose tile can't be occupied clears NextMapPosition rather than leaving an older step in place.
///
/// An action can carry a step to take once it activates (Dodge's direction). The step is resolved against the
/// player's position and written to NextMapPosition only when the player's ActivationUsedEvent for that action
/// arrives, so an activation that fails (on cooldown, say) never moves the player, and a move taken while it waited
/// never turns it into a longer one. A request the game consumed without that event drops its step.
///
/// An interruption (EntityInterruptedEvent on the player: a Stagger or Paralysis) drops the waiting use and move. A Dodge's step waiting on its activation
/// is kept: a Staggering hit can't land on a dodging player, and the step is taken at once (or, held in place, dropped then).
///
/// With no move waiting, the held direction is written instead, but only while the player is at rest -- holding a key is
/// not a new command, so it never replaces one.
///
/// A walk (MoveTo, PlayerWalk) is followed the same way: with no move waiting and no key held, its next step is written
/// whenever the player could take a held step. No use ends it, a Dodge included: the walk goes on once the player may
/// step, by a new path when the Dodge moved them. Another move or walk ends it, and so do a teleport, the player's death
/// and StopWalking (Escape). An interruption only pauses it: a Stagger or a hold in place keeps the player still until it
/// ends, and the walk goes on.
/// </remarks>
public sealed class PlayerCommands
{
    public static readonly ushort ExpiryFrames = GameTiming.FramesForSeconds(0.25f);

    private enum UseKind : byte
    {
        None,
        Action,
        Item,
    }

    private readonly World.World _world;
    private readonly DirectComponentPool<TransformComponent> _transformPool;
    private readonly PackedComponentPool<MovementComponent> _movementPool;
    private readonly IntentWriter _intents;
    private readonly PackedComponentPool<ActionLockComponent> _actionLocks;
    private readonly PackedComponentPool<PendingActionActivationComponent> _pendingActions;
    private readonly PackedComponentPool<PendingItemActivationComponent> _pendingItemActivations;
    private readonly PackedComponentPool<PendingWindupComponent> _pendingWindups;
    private readonly MultiComponentPool<InventoryItemStackComponent> _inventoryStacks;
    private readonly ItemCatalog _itemCatalog;
    private readonly SimulationClock _simulationClock;
    private readonly EntityActions _entityActions;
    private readonly TargetResolution _targetResolution;
    private readonly PlayerWalk? _walk;

    /// <summary>The tapped move waiting to be written, and the frame it is dropped on.</summary>
    private (Vector3Int Direction, uint ExpiresAtFrame)? _waitingMove;

    /// <summary>The tapped move last written as a step, with the frame it would have been dropped on; null once anything newer has been written.</summary>
    private (Vector3Int Direction, uint ExpiresAtFrame)? _writtenMove;

    private UseKind _useKind;
    private Guid _actionId;
    private uint _stackInstanceId;
    private HotkeySlot? _activatedFromSlot;
    private TargetSelection _selection;
    private Vector3Int? _stepDirectionOnActivation;
    private uint _useExpiresAtFrame;

    /// <summary>Where the player stood when the waiting use was confirmed.</summary>
    private Vector3Int _useConfirmedFrom;

    /// <summary>Whether the pending activation this wrote is FreeCast and moves nobody, so steps are written beside it.</summary>
    private bool _isPendingUseBesideMovement;

    private (Guid ActionId, Vector3Int Direction)? _pendingActivationStep;

    public PlayerCommands(
        World.World world,
        DirectComponentPool<TransformComponent> transformPool,
        PackedComponentPool<MovementComponent> movementPool,
        PackedComponentPool<ActionLockComponent> actionLocks,
        PackedComponentPool<PendingActionActivationComponent> pendingActions,
        PackedComponentPool<PendingItemActivationComponent> pendingItemActivations,
        PackedComponentPool<PendingWindupComponent> pendingWindups,
        MultiComponentPool<InventoryItemStackComponent> inventoryStacks,
        ItemCatalog itemCatalog,
        SimulationClock simulationClock,
        EntityActions entityActions,
        TargetResolution targetResolution,
        EventBus eventBus,
        PlayerWalk? walk = null)
    {
        _world = world;
        _transformPool = transformPool;
        _movementPool = movementPool;
        _intents = new IntentWriter(movementPool, pendingActions, pendingItemActivations);
        _actionLocks = actionLocks;
        _pendingActions = pendingActions;
        _pendingItemActivations = pendingItemActivations;
        _pendingWindups = pendingWindups;
        _inventoryStacks = inventoryStacks;
        _itemCatalog = itemCatalog;
        _simulationClock = simulationClock;
        _entityActions = entityActions;
        _targetResolution = targetResolution;
        _walk = walk;

        eventBus.Subscribe<ActivationUsedEvent>(OnActivationUsed);
        eventBus.Subscribe<EntityInterruptedEvent>(OnEntityInterrupted);
        eventBus.Subscribe<EntityTeleportedEvent>(OnEntityTeleported);
        eventBus.Subscribe<EntityDiedEvent>(OnEntityDied);
    }

    /// <summary>Raised with the aimed tile when a waiting use came due but would land on nothing from where the player has moved to since; it is dropped, spending nothing.</summary>
    public event Action<Vector3Int>? WaitingUseRefused;

    /// <summary>Buffers a one-tile move in <paramref name="direction"/>, replacing a waiting one and ending any walk; a waiting use stays.</summary>
    /// <remarks>A zero direction is a request to stand still: it clears any step already written once it is written itself.</remarks>
    public void QueueMove(Vector3Int direction)
    {
        StopWalk(PlayerWalkStop.Replaced);
        _waitingMove = (direction, FrameDeadline.After(_simulationClock.CurrentFrame, ExpiryFrames));
        TryWriteUse();
        TryWriteMove();
    }

    /// <summary>Buffers an activation of <paramref name="actionId"/> against <paramref name="selection"/>, replacing a waiting use; a walk goes on after it. Returns false, buffering nothing, when <see cref="CanQueueAction"/> is false.</summary>
    /// <remarks>An action that is ready now is written immediately. <paramref name="stepDirectionOnActivation"/> is a one-tile step, taken from wherever the player stands once the action activates.</remarks>
    public bool QueueAction(Guid actionId, TargetSelection selection, Vector3Int? stepDirectionOnActivation = null)
    {
        if (!CanQueueAction(actionId))
        {
            return false;
        }

        BufferUse(UseKind.Action, selection);
        _actionId = actionId;
        _stepDirectionOnActivation = stepDirectionOnActivation;
        if (stepDirectionOnActivation is not null)
        {
            _waitingMove = null;
        }

        TryWriteUse();
        return true;
    }

    /// <summary>Whether the player has <paramref name="actionId"/> and it will be ready before a command buffered now would expire, or as the step under way ends.</summary>
    public bool CanQueueAction(Guid actionId) => WaitOfAction(actionId, _simulationClock.CurrentFrame) is { IsAccepted: true };

    /// <summary>Buffers an activation of the stack <paramref name="stackInstanceId"/> against <paramref name="selection"/>, replacing a waiting use; a walk goes on after it. Returns false, buffering nothing, when <see cref="CanQueueItemActivation"/> is false.</summary>
    /// <param name="activatedFromSlot">The hotkey slot the activation came from, if any: the slot that follows the unit when activating it moves it to another stack.</param>
    public bool QueueItemActivation(uint stackInstanceId, TargetSelection selection, HotkeySlot? activatedFromSlot = null)
    {
        if (!CanQueueItemActivation(stackInstanceId))
        {
            return false;
        }

        BufferUse(UseKind.Item, selection);
        _stackInstanceId = stackInstanceId;
        _activatedFromSlot = activatedFromSlot;
        TryWriteUse();
        return true;
    }

    /// <summary>Whether the player holds the stack <paramref name="stackInstanceId"/> and its item will be ready before a command buffered now would expire, or as the step under way ends.</summary>
    public bool CanQueueItemActivation(uint stackInstanceId) => WaitOfItem(stackInstanceId, _simulationClock.CurrentFrame) is { IsAccepted: true };

    /// <summary>How long a use has to wait, and how much of that is the step under way.</summary>
    /// <param name="FramesUntilReady">ActivationQueries.FramesUntilReady.</param>
    /// <param name="FramesUntilStepEnds">MovementCooldown.FramesUntilStepEnds; 0 for a FreeCast use, which waits for no step.</param>
    /// <param name="IsBesideMovement">Whether the use is FreeCast and costs no movement, so steps go on beside it.</param>
    private readonly record struct UseWait(int FramesUntilReady, int FramesUntilStepEnds, bool IsBesideMovement)
    {
        public bool IsReady => FramesUntilReady == 0;

        public bool IsWaitingForAStep => FramesUntilStepEnds > 0;

        /// <summary>Whether it is ready soon enough to buffer: within ExpiryFrames, or as the step under way ends.</summary>
        public bool IsAccepted => FramesUntilReady < ExpiryFrames || FramesUntilReady <= FramesUntilStepEnds;
    }

    /// <summary>The wait of the player's use of <paramref name="actionId"/>; null when the player doesn't have it.</summary>
    private UseWait? WaitOfAction(Guid actionId, long now)
    {
        var playerEntityId = _world.PlayerEntityId;
        return _entityActions.TryGetEffectiveAction(playerEntityId, actionId, out var action)
            ? new UseWait(ActivationQueries.FramesUntilReady(playerEntityId, action, _entityActions, _actionLocks, _movementPool, now), StepWaitOf(action.Activator.Timing, now), IsBesideMovement(action.Activator.Timing))
            : null;
    }

    /// <summary>The wait of the player's use of the item in its stack <paramref name="stackInstanceId"/>; null when the player doesn't hold the stack.</summary>
    private UseWait? WaitOfItem(uint stackInstanceId, long now)
    {
        var playerEntityId = _world.PlayerEntityId;
        return InventoryQueries.TryFindByStackInstanceId(_inventoryStacks, playerEntityId, stackInstanceId, out var stack) &&
            InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var item)
                ? new UseWait(InventoryQueries.FramesUntilReady(playerEntityId, in stack, item, _actionLocks, _movementPool, now), item.Activator is { } activator ? StepWaitOf(activator.Timing, now) : 0, item.Activator is { } timed && IsBesideMovement(timed.Timing))
                : null;
    }

    private static bool IsBesideMovement(ActionTiming timing) =>
        timing is { Category: ActionTimingCategory.FreeCast, UsesMovementCooldown: false };

    private int StepWaitOf(ActionTiming timing, long now) =>
        timing.Category == ActionTimingCategory.FreeCast ? 0 : MovementCooldown.FramesUntilStepEnds(_movementPool, _world.PlayerEntityId, now);

    /// <summary>Starts walking the player to <paramref name="tile"/> by the cheapest path it knows, replacing a waiting move or any walk; returns why not, starting nothing, when it can't.</summary>
    /// <remarks>Refused while the player winds up (only a Dodge moves them then), and when no tile nearer <paramref name="tile"/> can be reached. The first step is written at once when the player may step. Force Move walks every tile as neutral, whatever it costs.</remarks>
    public PlayerWalkRefusal MoveTo(Vector3Int tile, bool isForceMove = false) =>
        StartWalk(PlayerWalkTarget.ToTile(tile, isForceMove));

    /// <summary>Starts walking the player until its footprint touches <paramref name="entityId"/>'s, following it as it moves, as MoveTo does.</summary>
    public PlayerWalkRefusal MoveToEntity(int entityId)
    {
        if (_walk is null)
        {
            return PlayerWalkRefusal.NoWayCloser;
        }

        var key = _walk.KeyOf(entityId);
        return key.IsNone ? PlayerWalkRefusal.TargetGone : StartWalk(PlayerWalkTarget.ToEntity(key));
    }

    /// <summary>Starts walking the player until <paramref name="selection"/> could be confirmed from where they stand (<paramref name="effectiveSpec"/>'s aim rule), following the entity it marks, as MoveTo does.</summary>
    /// <remarks>
    /// With nothing marked and a shape that ignores where it is aimed (a melee swing), the walk follows the creature on the aimed
    /// tile the player sees (PlayerWalk.CreatureToFollow), aiming at the tile of its footprint that was aimed at. Refused
    /// (OutOfReach) when no place the player can reach allows the aim: nothing walks. What is used on arrival is the caller's
    /// (IPlayerWalkView.Stopped).
    /// </remarks>
    /// <param name="isForceMove">Force Move: the walk into range ignores every path cost, as an Alt-click's walk to a tile does.</param>
    public PlayerWalkRefusal MoveToUse(TargetingSpec effectiveSpec, TargetSelection selection, bool isForceMove = false)
    {
        if (_walk is null ||
            selection.HasMarkedEntity ||
            _walk.CreatureToFollow(_world.PlayerEntityId, effectiveSpec, selection.AimedTile) is not { } entityId ||
            !_transformPool.TryGetReadonly(entityId, out var followed))
        {
            return StartWalk(PlayerWalkTarget.ToAim(effectiveSpec, selection, isForceMove: isForceMove));
        }

        var offset = new Vector2Byte(
            (byte)System.Math.Clamp(selection.AimedTile.X - followed.Position.X, 0, followed.Size.X - 1),
            (byte)System.Math.Clamp(selection.AimedTile.Y - followed.Position.Y, 0, followed.Size.Y - 1));
        return StartWalk(PlayerWalkTarget.ToAim(effectiveSpec, selection, _walk.KeyOf(entityId), offset, isForceMove));
    }

    /// <summary>Points the player's walk at <paramref name="tile"/> as a held button does every frame, starting one if none is under way -- without searching until the next step, and never while a move waits, so a held button resumes after it. A use changes nothing: the walk goes on after it.</summary>
    /// <remarks>Refusals are quiet here: a held button refused every frame says nothing (PlayerWalk.Retarget).</remarks>
    public void HoldWalkTo(Vector3Int tile, bool isForceMove)
    {
        var playerEntityId = _world.PlayerEntityId;
        if (_walk is null || _waitingMove is not null)
        {
            return;
        }

        if (_walk.Retarget(playerEntityId, tile, isForceMove, _pendingWindups.Has(playerEntityId)) == PlayerWalkRefusal.None)
        {
            TryWriteWalkStep(playerEntityId);
        }
    }

    private PlayerWalkRefusal StartWalk(PlayerWalkTarget target)
    {
        if (_walk is null)
        {
            return PlayerWalkRefusal.NoWayCloser;
        }

        var playerEntityId = _world.PlayerEntityId;
        var refusal = _walk.Start(playerEntityId, target, _pendingWindups.Has(playerEntityId));
        if (refusal == PlayerWalkRefusal.None)
        {
            _waitingMove = null;
            _writtenMove = null;
            TryWriteWalkStep(playerEntityId);
        }

        return refusal;
    }

    /// <summary>Stops the player's walk on purpose (Escape). Returns whether the player was walking.</summary>
    public bool StopWalking()
    {
        var wasWalking = _walk is { IsWalking: true };
        StopWalk(PlayerWalkStop.Stopped);
        return wasWalking;
    }

    private void StopWalk(PlayerWalkStop reason) => _walk?.Stop(_world.PlayerEntityId, reason);

    /// <summary>Drops the waiting use and move. Returns whether there was either.</summary>
    /// <remarks>A step waiting on an activation already written is not buffered input, so it is kept.</remarks>
    public bool Clear()
    {
        var hadCommand = _useKind != UseKind.None || _waitingMove is not null;
        ClearUse();
        _waitingMove = null;
        _writtenMove = null;
        return hadCommand;
    }

    private void ClearUse()
    {
        _useKind = UseKind.None;
        _selection = default;
        _stepDirectionOnActivation = null;
    }

    /// <summary>Cancels the player's windup and releases the action lock and movement cooldown it held. Returns whether the player was winding up.</summary>
    public bool TryCancelWindup(long now) =>
        WindupCancel.TryCancelAndRelease(_pendingWindups, _actionLocks, _movementPool, _world.PlayerEntityId, now);

    /// <summary>The frame anything written now goes on: the next one. During a windup, the current one, so nothing is written until it has resolved: movement runs before it, and a step would be taken first and the windup land from the wrong tile.</summary>
    private long NextWritableFrame(int playerEntityId)
    {
        var now = _simulationClock.CurrentFrame;
        return _pendingWindups.Has(playerEntityId) ? now : now + 1;
    }

    /// <summary>Whether a step written now would be taken as soon as it could be, with no use going ahead of it.</summary>
    private bool MayWriteStep(int playerEntityId) =>
        MovementCooldown.MayStep(_movementPool, _actionLocks, playerEntityId, NextWritableFrame(playerEntityId)) &&
        (_isPendingUseBesideMovement || !HasPendingUse(playerEntityId));

    private bool HasPendingUse(int playerEntityId) =>
        _pendingActions.Has(playerEntityId) || _pendingItemActivations.Has(playerEntityId);

    /// <summary>Whether the player has no step written that the game hasn't taken yet.</summary>
    private bool IsAtRest(int playerEntityId) =>
        _transformPool.TryGetReadonly(playerEntityId, out var transform) &&
        _movementPool.TryGetReadonly(playerEntityId, out var movement) &&
        (movement.NextMapPosition is null || movement.NextMapPosition.Value == transform.Position);

    /// <summary>Writes the waiting use once it is ready, then a step beside or after it once the player may take one: the waiting move, else the held direction, else the walk's next step.</summary>
    public void Flush(Vector3Int heldDirection)
    {
        var playerEntityId = _world.PlayerEntityId;
        if (_pendingActivationStep is not null && !_pendingActions.Has(playerEntityId))
        {
            _pendingActivationStep = null;
        }

        _walk?.StopIfArrived(playerEntityId);
        TryWriteUse();
        if (TryWriteMove() || _waitingMove is not null)
        {
            return;
        }

        if (heldDirection == new Vector3Int())
        {
            TryWriteWalkStep(playerEntityId);
        }
        else if (MayWriteStep(playerEntityId) && IsAtRest(playerEntityId))
        {
            _writtenMove = null;
            WriteMove(playerEntityId, heldDirection);
        }
    }

    private void OnActivationUsed(ActivationUsedEvent used)
    {
        if (used.EntityId != _world.PlayerEntityId ||
            used.Kind != ActivatableKind.Action ||
            _pendingActivationStep is not { } step ||
            step.ActionId != used.DefinitionId)
        {
            return;
        }

        _pendingActivationStep = null;
        if (!ActionLockGate.IsHeldInPlace(_actionLocks, used.EntityId, _simulationClock.CurrentFrame) && _transformPool.TryGetReadonly(used.EntityId, out var transform))
        {
            var isPaid = _entityActions.TryGetEffectiveAction(used.EntityId, step.ActionId, out var action) && action.Activator.Timing.UsesMovementCooldown;
            _intents.StepFromActivation(used.EntityId, transform.Position + step.Direction, isPaid);
        }
    }

    private void OnEntityInterrupted(EntityInterruptedEvent interrupted)
    {
        if (interrupted.EntityId == _world.PlayerEntityId)
        {
            Clear();
        }
    }

    private void OnEntityTeleported(EntityTeleportedEvent teleported)
    {
        if (teleported.EntityId == _world.PlayerEntityId)
        {
            Clear();
            StopWalk(PlayerWalkStop.Stopped);
        }
    }

    private void OnEntityDied(EntityDiedEvent died)
    {
        if (died.EntityId == _world.PlayerEntityId)
        {
            StopWalk(PlayerWalkStop.Interrupted);
        }
    }

    /// <summary>Writes the walk's next step, when the player is walking, may step (MayWriteStep) and is at rest.</summary>
    private void TryWriteWalkStep(int playerEntityId)
    {
        if (_walk is not { IsWalking: true } walk || !MayWriteStep(playerEntityId) || !IsAtRest(playerEntityId))
        {
            return;
        }

        var mayUse = _useKind == UseKind.None &&
            !HasPendingUse(playerEntityId) &&
            !ActionLockGate.IsBlocked(_actionLocks, playerEntityId, NextWritableFrame(playerEntityId));
        if (walk.NextStep(playerEntityId, _simulationClock.CurrentFrame, mayUse) is { } step)
        {
            _writtenMove = null;
            _intents.Step(playerEntityId, step, keepsPendingUse: true);
        }
    }

    private void BufferUse(UseKind kind, TargetSelection selection)
    {
        ClearUse();
        _useKind = kind;
        _selection = selection;
        _useExpiresAtFrame = FrameDeadline.After(_simulationClock.CurrentFrame, ExpiryFrames);
        _useConfirmedFrom = PlayerPosition();
    }

    /// <summary>Writes the waiting move once the player may step, or drops it once it has expired; returns whether it was written.</summary>
    private bool TryWriteMove()
    {
        if (_waitingMove is not { } move)
        {
            return false;
        }

        if (FrameDeadline.IsReached(move.ExpiresAtFrame, _simulationClock.CurrentFrame))
        {
            _waitingMove = null;
            return false;
        }

        var playerEntityId = _world.PlayerEntityId;
        if (!MayWriteStep(playerEntityId))
        {
            return false;
        }

        _waitingMove = null;
        _writtenMove = move;
        WriteMove(playerEntityId, move.Direction);
        return true;
    }

    /// <summary>Writes the waiting use once it is ready, or drops it once it has expired with no step to wait for.</summary>
    private void TryWriteUse()
    {
        if (_useKind == UseKind.None)
        {
            return;
        }

        var playerEntityId = _world.PlayerEntityId;
        var writableFrame = NextWritableFrame(playerEntityId);
        var wait = _useKind == UseKind.Item ? WaitOfItem(_stackInstanceId, writableFrame) : WaitOfAction(_actionId, writableFrame);
        if (wait is { IsReady: false } notReady)
        {
            if (FrameDeadline.IsReached(_useExpiresAtFrame, _simulationClock.CurrentFrame) && !notReady.IsWaitingForAStep)
            {
                ClearUse();
            }

            return;
        }

        var (kind, selection, stepDirectionOnActivation) = (_useKind, _selection, _stepDirectionOnActivation);
        ClearUse();
        if (PlayerPosition() != _useConfirmedFrom && !WouldLand(playerEntityId, kind, selection))
        {
            WaitingUseRefused?.Invoke(selection.AimedTile);
            return;
        }

        _isPendingUseBesideMovement = wait is { IsBesideMovement: true } && stepDirectionOnActivation is null;
        if (!_isPendingUseBesideMovement && !IsAtRest(playerEntityId))
        {
            _walk?.ReturnStep(playerEntityId);
            if (stepDirectionOnActivation is null)
            {
                _waitingMove ??= _writtenMove;
            }
        }

        if (!_isPendingUseBesideMovement)
        {
            _writtenMove = null;
        }

        if (kind == UseKind.Item)
        {
            _intents.QueueItemActivation(playerEntityId, _stackInstanceId, selection, _activatedFromSlot, keepsStep: _isPendingUseBesideMovement);
            _pendingActivationStep = null;
        }
        else
        {
            _intents.QueueAction(playerEntityId, _actionId, selection, keepsStep: _isPendingUseBesideMovement);
            _pendingActivationStep = stepDirectionOnActivation is { } direction ? (_actionId, direction) : null;
        }
    }

    private Vector3Int PlayerPosition() =>
        _transformPool.TryGetReadonly(_world.PlayerEntityId, out var transform) ? transform.Position : default;

    /// <summary>Whether the use about to be written would land on anything from where the player stands (TargetResolution.WouldLand); a toggle always does, being its holder's own.</summary>
    private bool WouldLand(int playerEntityId, UseKind kind, TargetSelection selection)
    {
        ActivatableDefinition? definition = null;
        if (kind == UseKind.Action && _entityActions.TryGetEffectiveAction(playerEntityId, _actionId, out var action))
        {
            definition = action;
        }
        else if (kind == UseKind.Item &&
            InventoryQueries.TryFindByStackInstanceId(_inventoryStacks, playerEntityId, _stackInstanceId, out var stack) &&
            InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var item))
        {
            definition = item;
        }

        return definition is not { Toggle: null, ActivatorOrNone: { } activator } || _targetResolution.WouldLand(playerEntityId, activator.Targeting, selection);
    }

    private void WriteMove(int playerEntityId, Vector3Int direction)
    {
        if (!_transformPool.TryGetReadonly(playerEntityId, out var transform))
        {
            return;
        }

        Vector3Int? target = transform.Position + direction;
        if (!MovementCandidates.CanStep(_world, transform.Position, target.Value, transform.Size, playerEntityId, _world.IsBlocking(playerEntityId)))
        {
            target = null;
        }

        _intents.Step(playerEntityId, target, keepsPendingUse: true);
    }

    /// <summary>Whether the player could step one tile in <paramref name="direction"/> from where it stands now, by the rule MovementSystem takes a step by (MovementCandidates.CanStep); never while it is held in place (ActionLockGate.IsHeldInPlace: Paralysis).</summary>
    public bool CanStepToward(Vector3Int direction)
    {
        var playerEntityId = _world.PlayerEntityId;
        return !ActionLockGate.IsHeldInPlace(_actionLocks, playerEntityId, _simulationClock.CurrentFrame) &&
            _transformPool.TryGetReadonly(playerEntityId, out var transform) &&
            MovementCandidates.CanStep(_world, transform.Position, transform.Position + direction, transform.Size, playerEntityId, _world.IsBlocking(playerEntityId));
    }

    /// <summary>The step a dodge aimed in <paramref name="direction"/> would take from where the player stands: that way, or one direction to either side when it is blocked, off hazardous terrain where it can (Dodges.TryChooseStep over CanStepToward); false when it can only dodge in place.</summary>
    public bool TryGetDodgeStep(Vector3Int direction, bool triesClockwiseFirst, out Vector3Int step) =>
        Dodges.TryChooseStep(direction, triesClockwiseFirst, CanStepToward, EntersHazardousTerrain, out step);

    private bool EntersHazardousTerrain(Vector3Int direction) =>
        _transformPool.TryGetReadonly(_world.PlayerEntityId, out var transform) &&
        Dodges.EntersHazardousTerrain(_world, transform.Position, transform.Size, direction);
}
