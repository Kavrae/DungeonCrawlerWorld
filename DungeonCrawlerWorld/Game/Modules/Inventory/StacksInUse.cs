namespace Game.Modules.Inventory;

/// <summary>The stacks an entity is using now, whose units may not leave it until it has (InventoryQueries.IsStackInUse).</summary>
/// <remarks>Read with an inventory's version by whoever keeps what a move would answer, since a stack comes into use without its inventory changing.</remarks>
/// <param name="WindingUpStackInstanceId">The stack whose use is winding up; 0 for none.</param>
/// <param name="QueuedStackInstanceId">The stack a use is queued for; 0 for none.</param>
public readonly record struct StacksInUse(uint WindingUpStackInstanceId, uint QueuedStackInstanceId)
{
    public bool Contains(uint stackInstanceId) =>
        stackInstanceId != 0 && (stackInstanceId == WindingUpStackInstanceId || stackInstanceId == QueuedStackInstanceId);
}
