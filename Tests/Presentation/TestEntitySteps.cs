using Engine.Math;
using Game.Views;
using Game.World;

namespace Tests.Presentation;

/// <summary>Moves a test hands to a MapEntityMotion, a frame at a time.</summary>
internal sealed class TestEntitySteps : IEntityStepView
{
    private EntityMovedEvent[] _moves = [];

    public long CurrentFrame { get; private set; }

    public ReadOnlySpan<EntityMovedEvent> LastFrameMoves => _moves;

    /// <summary>What every mover waits before its next step.</summary>
    public int StepFrames { get; set; } = 10;

    public HashSet<int> Dodging { get; } = [];

    /// <summary>The frame each mover's step ends on, set as it moves; a test may change one on the way.</summary>
    public Dictionary<int, long> StepEndsAtFrame { get; } = [];

    public int StepFramesRemaining(int entityId) => (int)Math.Max(0, StepEndsAtFrame.GetValueOrDefault(entityId) - CurrentFrame);

    public int StepFramesOf(in EntityMovedEvent move) => StepFrames;

    public bool IsDodgeStep(int entityId) => Dodging.Contains(entityId);

    /// <summary>Runs one frame in which moves were made.</summary>
    public void Advance(params EntityMovedEvent[] moves)
    {
        CurrentFrame++;
        _moves = moves;
        foreach (var move in moves)
        {
            StepEndsAtFrame[move.EntityId] = CurrentFrame + StepFrames;
        }
    }

    public static EntityMovedEvent Move(int entityId, int fromX, int fromY, int toX, int toY, int layer = 0, byte size = 1) =>
        new(entityId, new Vector3Int(fromX, fromY, layer), new Vector3Int(toX, toY, layer), new Vector2Byte(size, size));
}
