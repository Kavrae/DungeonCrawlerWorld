namespace Game.Floors;

/// <summary>Published by FloorProgress as the player finishes a floor, before the next one is entered.</summary>
public readonly record struct FloorCompletedEvent(int FloorNumber);
