namespace Game.Floors;

/// <summary>Published by FloorProgress as the player enters a floor: the first once they are spawned, each later one after its FloorCompletedEvent.</summary>
public readonly record struct FloorEnteredEvent(int FloorNumber);
