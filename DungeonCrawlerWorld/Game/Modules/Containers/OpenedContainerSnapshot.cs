using Engine.Math;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory.Components;

namespace Game.Modules.Containers;

/// <summary>A container that had been opened, as it was when its neighborhood unloaded: where it stood, what it was built from, and what was left in it.</summary>
/// <remarks>The stacks are the components themselves, so each keeps its StackInstanceId, Override and lit state. Kept in the neighborhood's record (NeighborhoodRecord.KeptOpenedContainers) until it loads again.</remarks>
/// <param name="BlueprintId">The session's id of the blueprint it was spawned from, which the container put back in its place must share.</param>
public sealed record OpenedContainerSnapshot(Vector3Int Position, ushort BlueprintId, IReadOnlyList<InventoryItemStackComponent> Stacks, CurrencyComponent Currency);
