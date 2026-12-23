using Engine.ECS.Components;
using Engine.Math;

namespace Game.Modules.Movement.Components;

/// <summary>Sets the map node the entity attempts to move to next; null stops it.</summary>
/// <param name="isPaid">Whether a dodge has already paid for the step (MovementComponent.IsNextStepPaid).</param>
internal readonly struct SetNextMapPositionUpdate(Vector3Int? nextMapPosition, bool isPaid = false) : IComponentUpdater<MovementComponent>
{
    public void Update(ref MovementComponent movement)
    {
        movement.NextMapPosition = nextMapPosition;
        movement.IsNextStepPaid = isPaid;
    }
}
