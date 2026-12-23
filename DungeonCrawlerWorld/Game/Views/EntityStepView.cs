using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Game.Modules.AbilityScores.Components;
using Game.Modules.Actions.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Game.Modules.StatModifiers.Components;
using Game.World;

namespace Game.Views;

/// <summary>The last simulated frame's moves, for drawing a step as it happens.</summary>
public interface IEntityStepView
{
    /// <summary>The simulation frame last run: it stands still while the game is paused.</summary>
    long CurrentFrame { get; }

    /// <summary>Every move the frame recorded, spawns (from a tile to the same tile) and teleports included; valid until the next frame.</summary>
    ReadOnlySpan<EntityMovedEvent> LastFrameMoves { get; }

    /// <summary>How many frames from CurrentFrame until the ordinary step entityId is taking ends; 0 when it is taking none. What a dodge makes it wait is not counted.</summary>
    int StepFramesRemaining(int entityId);

    /// <summary>How long move takes its entity as a step of its own, leaving out whatever a dodge still owes from the step before it.</summary>
    int StepFramesOf(in EntityMovedEvent move);

    /// <summary>Whether the step entityId took in the last frame was a dodge's own, rather than an ordinary step inside the dodge's window.</summary>
    bool IsDodgeStep(int entityId);
}

/// <summary>The live <see cref="IEntityStepView"/> over the frame's moves and the movement cooldowns.</summary>
public sealed class EntityStepView(ComponentManager componentManager, FrameEventBuffer<EntityMovedEvent> movedEntities, SimulationClock simulationClock) : IEntityStepView
{
    /// <summary>A dodge's step is taken by the movement system's next pass, which may be the frame after the dodge.</summary>
    private const int DodgeStepDelayFrames = 1;

    private readonly PackedComponentPool<MovementComponent> _movements = componentManager.GetPackedPool<MovementComponent>();
    private readonly PackedComponentPool<DodgingComponent> _dodging = componentManager.GetPackedPool<DodgingComponent>();

    private readonly PackedComponentPool<AbilityScoresComponent> _abilityScores = componentManager.GetPackedPool<AbilityScoresComponent>();
    private readonly MultiComponentPool<StatModifierComponent> _statModifiers = componentManager.GetMultiPool<StatModifierComponent>();

    public long CurrentFrame => simulationClock.CurrentFrame;

    public ReadOnlySpan<EntityMovedEvent> LastFrameMoves => movedEntities.LastFrameItemSpan;

    public int StepFramesRemaining(int entityId) =>
        _movements.TryGetReadonly(entityId, out var movement) && movement.CooldownCause == MovementCooldownCause.Step
            ? FrameDeadline.Remaining(movement.CooldownEndsAtFrame, CurrentFrame)
            : 0;

    public int StepFramesOf(in EntityMovedEvent move) =>
        MovementCooldown.ResolveStepFrames(_abilityScores, _statModifiers, move.EntityId, isDiagonal: move.OldPosition.X != move.NewPosition.X && move.OldPosition.Y != move.NewPosition.Y);

    public bool IsDodgeStep(int entityId) =>
        _dodging.TryGetReadonly(entityId, out var dodging) && CurrentFrame - dodging.StartedAtFrame <= DodgeStepDelayFrames;
}
