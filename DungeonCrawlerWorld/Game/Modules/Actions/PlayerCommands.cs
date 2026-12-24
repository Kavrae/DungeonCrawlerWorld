using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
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
/// item waits until it is ready (ActivationQueries.FramesUntilReady: its cooldown and, unless FreeCast, the action
/// lock; never the step under way or a dodge's cooldown). A buffered command expires ExpiryFrames after it was queued, measured on the simulation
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
/// The movement cooldown and the action lock are independent: a use goes in the middle of a step or straight after a dodge, and
/// steps and dodges go while the lock runs. A use that takes a turn waits only for a dodge's own step to be taken (HasPaidStep). Only a windup holds both. Steps go on while a use waits for the lock, so one the player has walked out of reach of its aim is refused when it comes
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
///
/// The default attack (Attack) is one more thing to do, never in the use slot: it uses its action on its target each time the
/// action is ready, however long that takes, and walks into range of the target and follows it. A waiting use goes ahead of
/// it. Any walk under way meanwhile is its own. It goes on until its target is dead, gone or out of sight, a use comes due that
/// can't be paid for or is blocked, no way leads to the target, the DefaultAttack slot holds something else, or another use, a
/// move, a walk, Escape, cancelling its own windup, a teleport or the player's death ends it; a Dodge and an interruption don't.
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
    private readonly PlayerAttackRules? _attackRules;
    private readonly Toggles? _toggles;

    /// <summary>The default attack under way: on whom, with what, and whether the player stands where they are instead of walking into range.</summary>
    private readonly record struct RepeatingAttack(EntityKey Target, Guid ActionId, string ActionName, bool StandsInPlace);

    private RepeatingAttack? _attack;

    /// <summary>Whether the attack's target has been in range since it was asked for: one made standing in place ends when such a target leaves, and is used once toward one that never was.</summary>
    private bool _hasAttackTargetBeenInRange;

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
        PlayerWalk? walk = null,
        PlayerAttackRules? attackRules = null,
        Toggles? toggles = null)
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
        _attackRules = attackRules;
        _toggles = toggles;
        if (walk is not null)
        {
            walk.Stopped += OnWalkStopped;
        }

        eventBus.Subscribe<ActivationUsedEvent>(OnActivationUsed);
        eventBus.Subscribe<EntityInterruptedEvent>(OnEntityInterrupted);
        eventBus.Subscribe<EntityTeleportedEvent>(OnEntityTeleported);
        eventBus.Subscribe<EntityDiedEvent>(OnEntityDied);
    }

    /// <summary>Raised with the aimed tile when a waiting use came due but would land on nothing from where the player has moved to since; it is dropped, spending nothing.</summary>
    public event Action<Vector3Int>? WaitingUseRefused;

    /// <summary>Raised with the target's tile when a default attack that had started can't go on, for a reason the player didn't choose.</summary>
    public event Action<Vector3Int, PlayerAttackResult>? AttackRefused;

    /// <summary>The name of the action the player is attacking with, from the click until the attack ends; null while they aren't.</summary>
    public string? AttackName => _attack?.ActionName;

    /// <summary>What stops the player using the action in the DefaultAttack slot now; null when the slot holds none.</summary>
    public ActivationBlocker? DefaultAttackBlocker =>
        _attackRules is { } rules && rules.TryGetAction(_world.PlayerEntityId, out var action) ? rules.BlockerOf(_world.PlayerEntityId, action) : null;

    /// <summary>The name of the action in the DefaultAttack slot, as the player has it; null when the slot holds none.</summary>
    public string? DefaultAttackName =>
        _attackRules is { } rules && rules.TryGetAction(_world.PlayerEntityId, out var action) ? action.Name : null;

    /// <summary>Buffers a one-tile move in <paramref name="direction"/>, replacing a waiting one and ending any walk; a waiting use stays.</summary>
    /// <remarks>A zero direction is a request to stand still: it clears any step already written once it is written itself.</remarks>
    public void QueueMove(Vector3Int direction)
    {
        _attack = null;
        StopWalk(PlayerWalkStop.Replaced);
        _waitingMove = (direction, FrameDeadline.After(_simulationClock.CurrentFrame, ExpiryFrames));
        TryWriteUse();
        TryWriteMove();
    }

    /// <summary>Buffers an activation of <paramref name="actionId"/> against <paramref name="selection"/>, replacing a waiting use and, unless it is a dodge, ending the default attack; a walk goes on after it. Returns false, buffering nothing, when <see cref="CanQueueAction"/> is false.</summary>
    /// <remarks>An action that is ready now is written immediately. <paramref name="stepDirectionOnActivation"/> is a one-tile step, taken from wherever the player stands once the action activates.</remarks>
    public bool QueueAction(Guid actionId, TargetSelection selection, Vector3Int? stepDirectionOnActivation = null)
    {
        if (!CanQueueAction(actionId))
        {
            return false;
        }

        if (!_entityActions.TryGetEffectiveAction(_world.PlayerEntityId, actionId, out var action) || !Dodges.IsDodge(action))
        {
            EndAttack();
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

    /// <summary>Whether the player has <paramref name="actionId"/> and it will be ready before a command buffered now would expire.</summary>
    public bool CanQueueAction(Guid actionId) => WaitOfAction(actionId, _simulationClock.CurrentFrame) is { IsAccepted: true };

    /// <summary>Buffers an activation of the stack <paramref name="stackInstanceId"/> against <paramref name="selection"/>, replacing a waiting use and ending the default attack; a walk goes on after it. Returns false, buffering nothing, when <see cref="CanQueueItemActivation"/> is false.</summary>
    /// <param name="activatedFromSlot">The hotkey slot the activation came from, if any: the slot that follows the unit when activating it moves it to another stack.</param>
    public bool QueueItemActivation(uint stackInstanceId, TargetSelection selection, HotkeySlot? activatedFromSlot = null)
    {
        if (!CanQueueItemActivation(stackInstanceId))
        {
            return false;
        }

        EndAttack();
        BufferUse(UseKind.Item, selection);
        _stackInstanceId = stackInstanceId;
        _activatedFromSlot = activatedFromSlot;
        TryWriteUse();
        return true;
    }

    /// <summary>Whether the player holds the stack <paramref name="stackInstanceId"/> and its item will be ready before a command buffered now would expire.</summary>
    public bool CanQueueItemActivation(uint stackInstanceId) => WaitOfItem(stackInstanceId, _simulationClock.CurrentFrame) is { IsAccepted: true };

    /// <summary>Turns off the player's <paramref name="toggle"/> now rather than on the next frame, replacing a waiting use and ending the default attack as any use does. Returns false, changing nothing, when it isn't on or its cooldown still holds.</summary>
    /// <remarks>For a toggle turned off while an open menu holds the simulation, where a queued use would only happen once the menu closed. It neither waits for the action lock nor sets it, as a drop doesn't.</remarks>
    /// <param name="activatedFromSlot">The hotkey slot it came from, if any: the slot that follows an item's unit to the stack it moves to.</param>
    public bool TryTurnOffAtOnce(ActivatableReference toggle, HotkeySlot? activatedFromSlot = null)
    {
        if (_toggles is null || !_toggles.TryTurnOffAtOnce(_world.PlayerEntityId, in toggle, activatedFromSlot, _simulationClock.CurrentFrame))
        {
            return false;
        }

        EndAttack();
        ClearUse();
        _intents.WithdrawUse(_world.PlayerEntityId);
        return true;
    }

    /// <summary>How long a use has to wait.</summary>
    /// <param name="FramesUntilReady">ActivationQueries.FramesUntilReady.</param>
    /// <param name="IsBesideMovement">Whether the use is FreeCast and costs no movement, so steps go on beside it.</param>
    private readonly record struct UseWait(int FramesUntilReady, bool IsBesideMovement)
    {
        public bool IsReady => FramesUntilReady == 0;

        /// <summary>Whether it is ready soon enough to buffer.</summary>
        public bool IsAccepted => FramesUntilReady < ExpiryFrames;
    }

    /// <summary>The wait of the player's use of <paramref name="actionId"/>; null when the player doesn't have it.</summary>
    private UseWait? WaitOfAction(Guid actionId, long now)
    {
        var playerEntityId = _world.PlayerEntityId;
        return _entityActions.TryGetEffectiveAction(playerEntityId, actionId, out var action)
            ? new UseWait(ActivationQueries.FramesUntilReady(playerEntityId, action, _entityActions, _actionLocks, _movementPool, now), IsBesideMovement(action.Activator.Timing))
            : null;
    }

    /// <summary>The wait of the player's use of the item in its stack <paramref name="stackInstanceId"/>; null when the player doesn't hold the stack.</summary>
    private UseWait? WaitOfItem(uint stackInstanceId, long now)
    {
        var playerEntityId = _world.PlayerEntityId;
        return InventoryQueries.TryFindByStackInstanceId(_inventoryStacks, playerEntityId, stackInstanceId, out var stack) &&
            InventoryQueries.TryResolveEffectiveItem(_itemCatalog, in stack, out var item)
                ? new UseWait(InventoryQueries.FramesUntilReady(playerEntityId, in stack, item, _actionLocks, _movementPool, now), item.Activator is { } timed && IsBesideMovement(timed.Timing))
                : null;
    }

    private static bool IsBesideMovement(ActionTiming timing) =>
        timing is { Category: ActionTimingCategory.FreeCast, UsesMovementCooldown: false };

    /// <summary>Starts walking the player to <paramref name="tile"/> by the cheapest path it knows, replacing a waiting move or any walk; returns why not, starting nothing, when it can't.</summary>
    /// <remarks>Refused while the player winds up (only a Dodge moves them then), and when no tile nearer <paramref name="tile"/> can be reached. The first step is written at once when the player may step. Force Move walks every tile as neutral, whatever it costs.</remarks>
    public PlayerWalkRefusal MoveTo(Vector3Int tile, bool isForceMove = false) =>
        StartWalkInsteadOfAttack(PlayerWalkTarget.ToTile(tile, isForceMove));

    /// <summary>Starts walking the player until its footprint touches <paramref name="entityId"/>'s, following it as it moves, as MoveTo does.</summary>
    public PlayerWalkRefusal MoveToEntity(int entityId)
    {
        if (_walk is null)
        {
            return PlayerWalkRefusal.NoWayCloser;
        }

        var key = _walk.KeyOf(entityId);
        return key.IsNone ? PlayerWalkRefusal.TargetGone : StartWalkInsteadOfAttack(PlayerWalkTarget.ToEntity(key));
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
            return StartWalkInsteadOfAttack(PlayerWalkTarget.ToAim(effectiveSpec, selection, isForceMove: isForceMove));
        }

        var offset = new Vector2Byte(
            (byte)System.Math.Clamp(selection.AimedTile.X - followed.Position.X, 0, followed.Size.X - 1),
            (byte)System.Math.Clamp(selection.AimedTile.Y - followed.Position.Y, 0, followed.Size.Y - 1));
        return StartWalkInsteadOfAttack(PlayerWalkTarget.ToAim(effectiveSpec, selection, _walk.KeyOf(entityId), offset, isForceMove));
    }

    /// <summary>Uses the action in the DefaultAttack slot on <paramref name="targetEntityId"/> every time it is ready until something ends it, walking into range first and following the target. Ends any walk and drops a waiting move. Returns why not, starting nothing, when it can't.</summary>
    /// <remarks>Asked for again on the same target while it goes on, it changes nothing.</remarks>
    /// <param name="standsInPlace">Never walks: ends when the target leaves range, and with it out of range from the start is used once, as far as its reach goes toward it.</param>
    public PlayerAttackResult Attack(int targetEntityId, bool standsInPlace = false)
    {
        var playerEntityId = _world.PlayerEntityId;
        if (_attackRules is not { } rules || !rules.TryGetAction(playerEntityId, out var action))
        {
            return new PlayerAttackResult(PlayerAttackRefusal.NoAttackBound);
        }

        if (!rules.CanAttack(playerEntityId, targetEntityId))
        {
            return new PlayerAttackResult(PlayerAttackRefusal.TargetGone);
        }

        var attack = new RepeatingAttack(rules.KeyOf(targetEntityId), action.Id, action.Name, standsInPlace);
        if (_attack == attack)
        {
            return default;
        }

        if (rules.BlockerOf(playerEntityId, action) is var blocker && blocker != ActivationBlocker.None)
        {
            return new PlayerAttackResult(PlayerAttackRefusal.Blocked, blocker);
        }

        var isInRange = rules.TrySelect(playerEntityId, action, targetEntityId, out _);
        if (!standsInPlace && !isInRange)
        {
            var refusal = StartAttackWalk(rules, playerEntityId, action, targetEntityId);
            if (refusal != PlayerAttackRefusal.None)
            {
                return new PlayerAttackResult(refusal);
            }
        }
        else
        {
            StopWalk(PlayerWalkStop.Replaced);
        }

        _attack = attack;
        _hasAttackTargetBeenInRange = isInRange;
        _waitingMove = null;
        TryWriteAttack();
        return default;
    }

    /// <summary>Walks the player into range of targetEntityId, aiming at the nearest tile of its footprint that can be reached.</summary>
    private PlayerAttackRefusal StartAttackWalk(PlayerAttackRules rules, int playerEntityId, ActionDefinition action, int targetEntityId)
    {
        if (!_transformPool.TryGetReadonly(targetEntityId, out var target))
        {
            return PlayerAttackRefusal.TargetGone;
        }

        var spec = rules.EffectiveSpec(playerEntityId, action);
        foreach (var tile in rules.FootprintNearestFirst(playerEntityId, targetEntityId))
        {
            var offset = new Vector2Byte((byte)(tile.X - target.Position.X), (byte)(tile.Y - target.Position.Y));
            switch (StartWalk(PlayerWalkTarget.ToAim(spec, TargetSelection.Ground(tile, spec), rules.KeyOf(targetEntityId), offset)))
            {
                case PlayerWalkRefusal.None:
                    return PlayerAttackRefusal.None;
                case PlayerWalkRefusal.DuringWindup:
                    return PlayerAttackRefusal.DuringWindup;
                case PlayerWalkRefusal.TargetGone:
                    return PlayerAttackRefusal.TargetGone;
            }
        }

        return PlayerAttackRefusal.OutOfReach;
    }

    /// <summary>Writes the default attack's next use once its target is in range and the action is ready; until then walks into range, or stands and waits.</summary>
    /// <remarks>What blocks the action is asked only when a use is due, so mana regained while the lock ran counts.</remarks>
    private void TryWriteAttack()
    {
        var playerEntityId = _world.PlayerEntityId;
        if (_attack is not { } attack || _attackRules is not { } rules || _useKind != UseKind.None || HasPendingUse(playerEntityId) || HasPaidStep(playerEntityId))
        {
            return;
        }

        if (!rules.TryGetAction(playerEntityId, out var action) || action.Id != attack.ActionId ||
            !rules.TryGetEntityId(attack.Target, out var targetEntityId) || !rules.CanAttack(playerEntityId, targetEntityId))
        {
            EndAttack();
            return;
        }

        if (_pendingWindups.Has(playerEntityId))
        {
            return;
        }

        var isInRange = rules.TrySelect(playerEntityId, action, targetEntityId, out var selection);
        _hasAttackTargetBeenInRange |= isInRange;
        if (!isInRange && attack.StandsInPlace && _hasAttackTargetBeenInRange)
        {
            EndAttack();
            return;
        }

        var isReady = WaitOfAction(action.Id, NextWritableFrame(playerEntityId)) is { IsReady: true };
        if (isReady && rules.BlockerOf(playerEntityId, action) is var blocker && blocker != ActivationBlocker.None)
        {
            RefuseAttack(new PlayerAttackResult(PlayerAttackRefusal.Blocked, blocker));
            return;
        }

        if (!isInRange && !attack.StandsInPlace)
        {
            if (_walk is not { IsWalking: true } && StartAttackWalk(rules, playerEntityId, action, targetEntityId) is var refusal && refusal != PlayerAttackRefusal.None)
            {
                RefuseAttack(new PlayerAttackResult(refusal));
            }

            return;
        }

        if (!isInRange && !rules.TrySelectToward(playerEntityId, action, targetEntityId, out selection))
        {
            RefuseAttack(new PlayerAttackResult(PlayerAttackRefusal.OutOfReach));
            return;
        }

        StopWalk(PlayerWalkStop.Replaced);
        WithdrawStep(playerEntityId);
        if (!isReady)
        {
            return;
        }

        if (!isInRange)
        {
            _attack = null;
        }

        BufferUse(UseKind.Action, selection);
        _actionId = action.Id;
        TryWriteUse();
    }

    /// <summary>Takes back a step written but not taken yet.</summary>
    private void WithdrawStep(int playerEntityId)
    {
        _writtenMove = null;
        if (_movementPool.TryGetReadonly(playerEntityId, out var movement) && movement.NextMapPosition is not null)
        {
            _intents.Step(playerEntityId, null, keepsPendingUse: true);
        }
    }

    /// <summary>Ends the default attack and the walk it was making, if any. Returns whether there was one.</summary>
    private bool EndAttack()
    {
        if (_attack is null)
        {
            return false;
        }

        _attack = null;
        StopWalk(PlayerWalkStop.Stopped);
        return true;
    }

    private void RefuseAttack(PlayerAttackResult result)
    {
        var tile = _attack is { } attack && _attackRules is { } rules && rules.TryGetEntityId(attack.Target, out var targetEntityId) && _transformPool.TryGetReadonly(targetEntityId, out var target)
            ? target.Position
            : PlayerPosition();
        EndAttack();
        AttackRefused?.Invoke(tile, result);
    }

    private void OnWalkStopped(PlayerWalkStop reason)
    {
        if (_attack is null)
        {
            return;
        }

        switch (reason)
        {
            case PlayerWalkStop.ArrivedShort:
                RefuseAttack(new PlayerAttackResult(PlayerAttackRefusal.OutOfReach));
                break;
            case PlayerWalkStop.Blocked:
                RefuseAttack(new PlayerAttackResult(PlayerAttackRefusal.WayBlocked));
                break;
            case PlayerWalkStop.TargetGone:
                _attack = null;
                break;
        }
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

        EndAttack();
        if (_walk.Retarget(playerEntityId, tile, isForceMove, _pendingWindups.Has(playerEntityId)) == PlayerWalkRefusal.None)
        {
            TryWriteWalkStep(playerEntityId);
        }
    }

    /// <summary>StartWalk for a walk the player asked for, which ends the default attack unless it is refused.</summary>
    private PlayerWalkRefusal StartWalkInsteadOfAttack(PlayerWalkTarget target)
    {
        var refusal = StartWalk(target);
        if (refusal is PlayerWalkRefusal.None or PlayerWalkRefusal.AlreadyThere)
        {
            _attack = null;
        }

        return refusal;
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

    /// <summary>Stops the player's walk and ends the default attack, on purpose (Escape). Returns whether there was either.</summary>
    public bool StopWalking()
    {
        var wasWalking = _walk is { IsWalking: true };
        var wasAttacking = EndAttack();
        StopWalk(PlayerWalkStop.Stopped);
        return wasWalking || wasAttacking;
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

    /// <summary>Cancels the player's windup and releases the action lock and movement it held, ending the default attack when the windup was its own. Returns whether the player was winding up.</summary>
    public bool TryCancelWindup(long now)
    {
        var playerEntityId = _world.PlayerEntityId;
        if (_attack is { } attack && _pendingWindups.TryGetReadonly(playerEntityId, out var windup) && windup.Activatable == ActivatableReference.Action(attack.ActionId))
        {
            EndAttack();
        }

        return WindupCancel.TryCancelAndRelease(_pendingWindups, _actionLocks, _movementPool, playerEntityId, now);
    }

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

    /// <summary>Whether a dodge's own step is written but not taken yet: it goes before any use that takes a turn, which would clear it.</summary>
    private bool HasPaidStep(int playerEntityId) =>
        _movementPool.TryGetReadonly(playerEntityId, out var movement) && movement is { NextMapPosition: not null, IsNextStepPaid: true };

    /// <summary>Whether the player has no step written that the game hasn't taken yet.</summary>
    private bool IsAtRest(int playerEntityId) =>
        _transformPool.TryGetReadonly(playerEntityId, out var transform) &&
        _movementPool.TryGetReadonly(playerEntityId, out var movement) &&
        (movement.NextMapPosition is null || movement.NextMapPosition.Value == transform.Position);

    /// <summary>Writes the waiting use once it is ready, else the default attack's next use, then a step beside or after it once the player may take one: the waiting move, else the held direction, else the walk's next step.</summary>
    public void Flush(Vector3Int heldDirection)
    {
        var playerEntityId = _world.PlayerEntityId;
        if (_pendingActivationStep is not null && !_pendingActions.Has(playerEntityId))
        {
            _pendingActivationStep = null;
        }

        _walk?.StopIfArrived(playerEntityId, MayUse(playerEntityId));
        TryWriteUse();
        TryWriteAttack();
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
            EndAttack();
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
            _attack = null;
            StopWalk(PlayerWalkStop.Stopped);
        }
    }

    private void OnEntityDied(EntityDiedEvent died)
    {
        if (died.EntityId == _world.PlayerEntityId)
        {
            _attack = null;
            StopWalk(PlayerWalkStop.Interrupted);
        }
    }

    /// <summary>Whether a use of the player's written now would go: none is waiting or written, and the action lock is clear.</summary>
    private bool MayUse(int playerEntityId) =>
        _useKind == UseKind.None &&
        !HasPendingUse(playerEntityId) &&
        !ActionLockGate.IsBlocked(_actionLocks, playerEntityId, NextWritableFrame(playerEntityId));

    /// <summary>Writes the walk's next step, when the player is walking, may step (MayWriteStep) and is at rest.</summary>
    private void TryWriteWalkStep(int playerEntityId)
    {
        if (_walk is not { IsWalking: true } walk || !MayWriteStep(playerEntityId) || !IsAtRest(playerEntityId))
        {
            return;
        }

        if (walk.NextStep(playerEntityId, _simulationClock.CurrentFrame) is { } step)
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

    /// <summary>Writes the waiting use once it is ready, or drops it once it has expired.</summary>
    private void TryWriteUse()
    {
        if (_useKind == UseKind.None)
        {
            return;
        }

        var playerEntityId = _world.PlayerEntityId;
        var writableFrame = NextWritableFrame(playerEntityId);
        var wait = _useKind == UseKind.Item ? WaitOfItem(_stackInstanceId, writableFrame) : WaitOfAction(_actionId, writableFrame);
        if (wait is { IsReady: false } || (wait is { IsBesideMovement: false } && HasPaidStep(playerEntityId)))
        {
            if (FrameDeadline.IsReached(_useExpiresAtFrame, _simulationClock.CurrentFrame))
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
