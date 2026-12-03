using Engine.ECS.Components;
using Game.Modules.Actions;
using Game.World;

namespace Game.Modules.Inventory;

/// <summary>Grows an inventory by InventoryCapacity's rule, for InventoryStackExpansion.</summary>
public sealed class InventoryStackGrowth(ComponentManager componentManager, IPlayerQuery playerQuery) : IInventoryStackGrowth
{
    public bool TryAddStackCapacity(int entityId, int extraStackCount) =>
        InventoryCapacity.AddStackCapacity(componentManager, entityId, playerQuery, extraStackCount);
}
