using Engine.Events;

namespace Game.Floors;

/// <summary>Which floor the player is on, and the one way it changes.</summary>
/// <remarks>
/// The number and its events only: the map stays as it is, since nothing builds another floor's yet (FloorBuilder). Whatever
/// ends a level will call Complete, as Admin Mode's "Finish floor" does. Between frames only.
/// </remarks>
public sealed class FloorProgress(EventBus eventBus)
{
    /// <summary>The floor the player is on, or 0 before they have entered one.</summary>
    public int CurrentFloor { get; private set; }

    /// <summary>Puts the player on floorNumber and publishes FloorEnteredEvent.</summary>
    public void Enter(int floorNumber)
    {
        CurrentFloor = floorNumber;
        eventBus.Publish(new FloorEnteredEvent(floorNumber));
    }

    /// <summary>Finishes the current floor, publishing FloorCompletedEvent, then enters the next.</summary>
    public void Complete()
    {
        eventBus.Publish(new FloorCompletedEvent(CurrentFloor));
        Enter(CurrentFloor + 1);
    }
}
