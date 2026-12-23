using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Engine.ECS.Systems;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.World;

namespace Game.Views;

/// <summary>The last simulated frame's moves, for drawing a step as it happens.</summary>
public interface IEntityStepView
{
    /// <summary>The simulation frame last run: it stands still while the game is paused.</summary>
    long CurrentFrame { get; }

    /// <summary>Every move the frame recorded, spawns (from a tile to the same tile) and teleports included; valid until the next frame.</summary>
    ReadOnlySpan<EntityMovedEvent> LastFrameMoves { get; }

    /// <summary>How many frames from CurrentFrame until entityId may step again; 0 when it already may.</summary>
    int FramesUntilNextStep(int entityId);

    /// <summary>Whether the step entityId took in the last frame was a dodge's own, rather than an ordinary step inside the dodge's window.</summary>
    bool IsDodgeStep(int entityId);
}

/// <summary>The live <see cref="IEntityStepView"/> over the frame's moves and the action locks.</summary>
public sealed class EntityStepView(ComponentManager componentManager, FrameEventBuffer<EntityMovedEvent> movedEntities, SimulationClock simulationClock) : IEntityStepView
{
    /// <summary>A dodge's step is taken by the movement system's next pass, which may be the frame after the dodge.</summary>
    private const int DodgeStepDelayFrames = 1;

    private readonly PackedComponentPool<ActionLockComponent> _actionLocks = componentManager.GetPackedPool<ActionLockComponent>();
    private readonly PackedComponentPool<DodgingComponent> _dodging = componentManager.GetPackedPool<DodgingComponent>();

    public long CurrentFrame => simulationClock.CurrentFrame;

    public ReadOnlySpan<EntityMovedEvent> LastFrameMoves => movedEntities.LastFrameItemSpan;

    public int FramesUntilNextStep(int entityId) =>
        _actionLocks.TryGetReadonly(entityId, out var actionLock) ? FrameDeadline.Remaining(actionLock.UnlockedAtFrame, CurrentFrame) : 0;

    public bool IsDodgeStep(int entityId) =>
        _dodging.TryGetReadonly(entityId, out var dodging) && CurrentFrame - dodging.StartedAtFrame <= DodgeStepDelayFrames;
}
