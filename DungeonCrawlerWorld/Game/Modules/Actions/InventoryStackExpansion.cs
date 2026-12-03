namespace Game.Modules.Actions;

/// <summary>Makes room for more stacks in an entity's inventory.</summary>
/// <remarks>Registered with InventoryStackExpansion by the feature that owns inventories (Inventory), so an effect entry in Actions grows one without depending on it.</remarks>
public interface IInventoryStackGrowth
{
    /// <summary>Lets entityId's inventory hold extraStackCount more stacks; false, changing nothing, when it has no inventory or already holds any number (the player, a shop).</summary>
    bool TryAddStackCapacity(int entityId, int extraStackCount);
}

/// <summary>A Hotkey Expansion Potion reaching anything with an inventory but the player: its inventory grows instead.</summary>
/// <remarks>Without a registered growth (a build with no Inventory) nothing grows.</remarks>
public sealed class InventoryStackExpansion
{
    private IInventoryStackGrowth? _growth;

    /// <summary>Registers what grows an inventory. One growth.</summary>
    public void RegisterGrowth(IInventoryStackGrowth growth)
    {
        if (_growth is not null)
        {
            throw new InvalidOperationException("Inventories already have a stack growth.");
        }

        _growth = growth;
    }

    /// <inheritdoc cref="IInventoryStackGrowth.TryAddStackCapacity"/>
    public bool TryAddStackCapacity(int entityId, int extraStackCount) =>
        _growth is not null && _growth.TryAddStackCapacity(entityId, extraStackCount);
}
