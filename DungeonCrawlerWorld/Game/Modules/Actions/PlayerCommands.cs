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

/// <summary>Holds the player's one pending command until it can be carried out, and is the only writer of the player's step and activation requests.</summary>
/// <remarks>
/// A single slot: queueing a move, action or item activation replaces whatever was there, so the command that resolves
/// is always the newest one. A move waits for the action lock to clear, and so does an item activation unless its item is
/// FreeCast (a toggle item can be); an action waits until it is
/// ready (ActivationQueries.FramesUntilReady: its cooldown and, unless FreeCast, the lock). A buffered command
/// expires ExpiryFrames after it was queued, measured on the simulation clock so a pause does not age it. A command
/// queued while it is already ready is written the same frame.
///
/// An action or item activation that couldn't be ready before it expired is refused rather than buffered: nothing is
/// queued, whatever was buffered stays, and the caller is told, so a confirm is never silently dropped.
///
/// Every write goes through IntentWriter, so writing a command also withdraws whatever the player had asked for earlier
/// and the game hasn't taken yet: an action or item activation clears a step still in NextMapPosition and the other
/// kind's pending request, and a move removes a pending activation request.
///
/// A move is buffered as a direction, not a tile, and resolved against the player's position when it is written. A
/// move whose tile can't be occupied clears NextMapPosition rather than leaving an older step in place.
///
/// An action can carry a step to take once it activates (Dodge's direction). The step is resolved against the
/// player's position and written to NextMapPosition only when the player's ActivationUsedEvent for that action
/// arrives, so an activation that fails (on cooldown, say) never moves the player, and a move taken while it waited
/// never turns it into a longer one. A request the game consumed without that event drops its step.
///
/// An interruption (EntityInterruptedEvent on the player: a Stagger or Paralysis) drops the buffered command. A Dodge's step waiting on its activation
/// is kept: a Staggering hit can't land on a dodging player, and the step is taken at once (or, held in place, dropped then).
///
/// With nothing buffered, the held direction is written instead, but only while the player is at rest and has no
/// activation request pending -- holding a key is not a new command, so it never replaces one.
///
/// A walk (MoveTo, PlayerWalk) is followed the same way: with nothing buffered and no key held, its next step is written
/// whenever the player could take a held step. Any new command ends it -- a move, an action, an item activation, another
/// walk -- and so do a teleport, the player's death and StopWalking (Escape). An interruption only pauses it: a Stagger
/// or a hold in place keeps the player still until it ends, and the walk goes on.
/// </remarks>
public sealed class PlayerCommands
{
    public static readonly ushort ExpiryFrames = GameTiming.FramesForSeconds(0.25f);

    private enum CommandKind : byte
    {
        None,
        Move,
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
    private readonly PlayerWalk? _walk;

    private CommandKind _kind;
    private Vector3Int _moveDirection;
    private Guid _actionId;
    private uint _stackInstanceId;
    private HotkeySlot? _activatedFromSlot;
    private TargetSelection _selection;
    private Vector3Int? _stepDirectionOnActivation;
    private uint _expiresAtFrame;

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
        _walk = walk;

        eventBus.Subscribe<ActivationUsedEvent>(OnActivationUsed);
        eventBus.Subscribe<EntityInterruptedEvent>(OnEntityInterrupted);
        eventBus.Subscribe<EntityTeleportedEvent>(OnEntityTeleported);
        eventBus.Subscribe<EntityDiedEvent>(OnEntityDied);
    }

    /// <summary>Buffers a one-tile move in <paramref name="direction"/>, replacing any buffered command.</summary>
    /// <remarks>A zero direction is a request to stand still: it clears any step already written once it is written itself.</remarks>
    public void QueueMove(Vector3Int direction)
    {
        StopWalk(PlayerWalkStop.Replaced);
        Buffer(CommandKind.Move);
        _moveDirection = direction;
        TryWriteBuffered();
    }

    /// <summary>Buffers an activation of <paramref name="actionId"/> against <paramref name="selection"/>, replacing any buffered command. Returns false, buffering nothing, when <see cref="CanQueueAction"/> is false.</summary>
    /// <remarks>An action that is ready now is written immediately. <paramref name="stepDirectionOnActivation"/> is a one-tile step, taken from wherever the player stands once the action activates.</remarks>
    public bool QueueAction(Guid actionId, TargetSelection selection, Vector3Int? stepDirectionOnActivation = null)
    {
        if (!CanQueueAction(actionId))
        {
            return false;
        }

        StopWalk(PlayerWalkStop.Replaced);
        Buffer(CommandKind.Action);
        _actionId = actionId;
        _selection = selection;
        _stepDirectionOnActivation = stepDirectionOnActivation;
        TryWriteBuffered();
        return true;
    }

    /// <summary>Whether the player has <paramref name="actionId"/> and it will be ready (cooldown and, unless FreeCast, the action lock) before a command buffered now would expire.</summary>
    public bool CanQueueAction(Guid actionId) =>
        _entityActions.TryGetEffectiveAction(_world.PlayerEntityId, actionId, out var action) &&
        ActivationQueries.FramesUntilReady(_world.PlayerEntityId, action, _entityActions, _actionLocks, _simulationClock.CurrentFrame) < ExpiryFrames;

    /// <summary>Buffers an activation of the stack <paramref name="stackInstanceId"/> against <paramref name="selection"/>, replacing any buffered command. Returns false, buffering nothing, when <see cref="CanQueueItemActivation"/> is false.</summary>
    /// <param name="activatedFromSlot">The hotkey slot the activation came from, if any: the slot that follows the unit when activating it moves it to another stack.</param>
    public bool QueueItemActivation(uint stackInstanceId, TargetSelection selection, HotkeySlot? activatedFromSlot = null)
    {
        if (!CanQueueItemActivation(stackInstanceId))
        {
            return false;
        }

        StopWalk(PlayerWalkStop.Replaced);
        Buffer(CommandKind.Item);
        _stackInstanceId = stackInstanceId;
        _activatedFromSlot = activatedFromSlot;
        _selection = selection;
        TryWriteBuffered();
        return true;
    }

    /// <summary>Whether the player holds the stack <paramref name="stackInstanceId"/> and its item will be ready (its unit's cooldown and, unless FreeCast, the action lock) before a command buffered now would expire.</summary>
    public bool CanQueueItemActivation(uint stackInstanceId) =>
        FramesUntilItemReady(stackInstanceId, _simulationClock.CurrentFrame) < ExpiryFrames;

    /// <summary>Frames until the player could use the item in its stack <paramref name="stackInstanceId"/> (InventoryQueries.FramesUntilReady); int.MaxValue when it doesn't hold the stack.</summary>
    private int FramesUntilItemReady(uint stackInstanceId, long now) =>
        InventoryQueries.TryFindByStackInstanceId(_inventoryStacks, _world.PlayerEntityId, stackInstanceId, out var stack) &&
        InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var item)
            ? InventoryQueries.FramesUntilReady(_world.PlayerEntityId, in stack, item, _actionLocks, now)
            : int.MaxValue;

    /// <summary>Starts walking the player to <paramref name="tile"/> by the cheapest path it knows, replacing any buffered command or walk; returns why not, starting nothing, when it can't.</summary>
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

    /// <summary>Points the player's walk at <paramref name="tile"/> as a held button does every frame, starting one if none is under way -- without searching until the next step, and never while a command is buffered or an activation pending, so a held button resumes after them.</summary>
    /// <remarks>Refusals are quiet here: a held button refused every frame says nothing (PlayerWalk.Retarget).</remarks>
    public void HoldWalkTo(Vector3Int tile, bool isForceMove)
    {
        var playerEntityId = _world.PlayerEntityId;
        if (_walk is null || _kind != CommandKind.None || _pendingActions.Has(playerEntityId) || _pendingItemActivations.Has(playerEntityId))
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
            Clear();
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

    /// <summary>Drops the buffered command. Returns whether there was one.</summary>
    /// <remarks>A step waiting on an activation already written is not buffered input, so it is kept.</remarks>
    public bool Clear()
    {
        var hadCommand = _kind != CommandKind.None;
        _kind = CommandKind.None;
        _selection = default;
        _stepDirectionOnActivation = null;
        return hadCommand;
    }

    /// <summary>Cancels the player's windup and releases the action lock it held. Returns whether the player was winding up.</summary>
    public bool TryCancelWindup(long now) =>
        WindupCancel.TryCancel(_pendingWindups, _actionLocks, _world.PlayerEntityId, now, releaseLock: true);

    /// <summary>Writes the buffered command once it is ready, or else, with nothing buffered, the held direction once the player's action lock has cleared.</summary>
    public void Flush(Vector3Int heldDirection)
    {
        var playerEntityId = _world.PlayerEntityId;
        if (_pendingActivationStep is not null && !_pendingActions.Has(playerEntityId))
        {
            _pendingActivationStep = null;
        }

        _walk?.StopIfArrived(playerEntityId);
        if (TryWriteBuffered() || _kind != CommandKind.None)
        {
            return;
        }

        if (heldDirection == new Vector3Int())
        {
            TryWriteWalkStep(playerEntityId);
            return;
        }

        if (ActionLockGate.IsBlocked(_actionLocks, playerEntityId, _simulationClock.CurrentFrame) ||
            _pendingActions.Has(playerEntityId) ||
            _pendingItemActivations.Has(playerEntityId) ||
            !_transformPool.TryGetReadonly(playerEntityId, out var transform) ||
            !_movementPool.TryGetReadonly(playerEntityId, out var movement))
        {
            return;
        }

        var isAtRest = movement.NextMapPosition is null || movement.NextMapPosition.Value == transform.Position;
        if (isAtRest)
        {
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
            _intents.StepFromActivation(used.EntityId, transform.Position + step.Direction);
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

    /// <summary>Writes the walk's next step, when the player is walking, may step (its action lock clear, no activation pending) and is at rest.</summary>
    private void TryWriteWalkStep(int playerEntityId)
    {
        if (_walk is not { IsWalking: true } walk)
        {
            return;
        }

        var now = _simulationClock.CurrentFrame;
        if (ActionLockGate.IsBlocked(_actionLocks, playerEntityId, now) ||
            _pendingActions.Has(playerEntityId) ||
            _pendingItemActivations.Has(playerEntityId) ||
            !_transformPool.TryGetReadonly(playerEntityId, out var transform) ||
            !_movementPool.TryGetReadonly(playerEntityId, out var movement) ||
            !(movement.NextMapPosition is null || movement.NextMapPosition.Value == transform.Position))
        {
            return;
        }

        if (walk.NextStep(playerEntityId, now) is { } step)
        {
            _pendingActivationStep = null;
            _intents.Step(playerEntityId, step);
        }
    }

    private void Buffer(CommandKind kind)
    {
        Clear();
        _kind = kind;
        _expiresAtFrame = FrameDeadline.After(_simulationClock.CurrentFrame, ExpiryFrames);
    }

    private bool TryWriteBuffered()
    {
        if (_kind == CommandKind.None)
        {
            return false;
        }

        var now = _simulationClock.CurrentFrame;
        if (FrameDeadline.IsReached(_expiresAtFrame, now))
        {
            Clear();
            return false;
        }

        var playerEntityId = _world.PlayerEntityId;
        if (!IsBufferedCommandReady(playerEntityId, now))
        {
            return false;
        }

        var kind = _kind;
        var selection = _selection;
        var stepDirectionOnActivation = _stepDirectionOnActivation;
        Clear();

        switch (kind)
        {
            case CommandKind.Move:
                WriteMove(playerEntityId, _moveDirection);
                break;
            case CommandKind.Action:
                WriteAction(playerEntityId, _actionId, selection, stepDirectionOnActivation);
                break;
            case CommandKind.Item:
                WriteItemActivation(playerEntityId, _stackInstanceId, selection);
                break;
        }

        return true;
    }

    private bool IsBufferedCommandReady(int playerEntityId, long now)
    {
        if (_kind == CommandKind.Move)
        {
            return !ActionLockGate.IsBlocked(_actionLocks, playerEntityId, now);
        }

        if (_kind == CommandKind.Item)
        {
            return !InventoryQueries.TryFindByStackInstanceId(_inventoryStacks, playerEntityId, _stackInstanceId, out var stack) ||
                !InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var item) ||
                InventoryQueries.FramesUntilReady(playerEntityId, in stack, item, _actionLocks, now) == 0;
        }

        return !_entityActions.TryGetEffectiveAction(playerEntityId, _actionId, out var action) ||
            ActivationQueries.FramesUntilReady(playerEntityId, action, _entityActions, _actionLocks, now) == 0;
    }

    private void WriteMove(int playerEntityId, Vector3Int direction)
    {
        if (!_transformPool.TryGetReadonly(playerEntityId, out var transform))
        {
            return;
        }

        _pendingActivationStep = null;

        Vector3Int? target = transform.Position + direction;
        if (!MovementCandidates.CanStep(_world, transform.Position, target.Value, transform.Size, playerEntityId, _world.IsBlocking(playerEntityId)))
        {
            target = null;
        }

        _intents.Step(playerEntityId, target);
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

    private void WriteAction(int playerEntityId, Guid actionId, TargetSelection selection, Vector3Int? stepDirectionOnActivation)
    {
        _intents.QueueAction(playerEntityId, actionId, selection);
        _pendingActivationStep = stepDirectionOnActivation is { } direction ? (actionId, direction) : null;
    }

    private void WriteItemActivation(int playerEntityId, uint stackInstanceId, TargetSelection selection)
    {
        _intents.QueueItemActivation(playerEntityId, stackInstanceId, selection, _activatedFromSlot);
        _pendingActivationStep = null;
    }
}
