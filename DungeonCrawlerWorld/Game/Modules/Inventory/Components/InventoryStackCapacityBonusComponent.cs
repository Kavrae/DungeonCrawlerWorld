using Engine.ECS.Properties;

namespace Game.Modules.Inventory.Components;

/// <summary>How many stacks past InventoryCapacity.MaxNonPlayerStackCount an entity's inventory holds.</summary>
/// <remarks>Raised by InventoryCapacity.AddStackCapacity (a Hotkey Expansion Potion on anything with an inventory but the player) and never lowered. An unlimited inventory never holds one.</remarks>
[DescribedComponent]
public partial struct InventoryStackCapacityBonusComponent(int extraStackCount)
{
    public int ExtraStackCount { get; set; } = extraStackCount;
}
