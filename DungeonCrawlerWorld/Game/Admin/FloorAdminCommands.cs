using Game.Floors;

namespace Game.Admin;

/// <summary>Admin Mode's floor command: finishing the floor the player is on.</summary>
public sealed class FloorAdminCommands(FloorProgress floorProgress)
{
    public int CurrentFloor => floorProgress.CurrentFloor;

    /// <inheritdoc cref="FloorProgress.Complete"/>
    public void FinishFloor() => floorProgress.Complete();
}
