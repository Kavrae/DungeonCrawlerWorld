using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.ItemPiles;

namespace Presentation.UI.Inventory;

/// <summary>The player putting items and currency down: armed from an item window's or a hotbar slot's "Drop", or dragged straight onto a tile.</summary>
public interface IPlayerItemDrops
{
    /// <summary>Whether drop can be armed now.</summary>
    bool CanArmDrop(ItemDrop drop);

    /// <summary>Arms drop, awaiting the tile it lands on.</summary>
    /// <param name="slot">The hotbar slot it came from, if any.</param>
    void ArmDrop(ItemDrop drop, HotkeySlot? slot = null);

    /// <summary>Why PutDown wouldn't put drop on tile (DropRefusalText); null when it would: into a container there or onto the ground, at once or after walking there.</summary>
    string? WhyNotPutDown(ItemDrop drop, Vector3Int tile);

    /// <summary>Puts drop down on tile: at once in reach, else by walking until it is and dropping it then. Does nothing where it can't go.</summary>
    void PutDown(ItemDrop drop, Vector3Int tile);
}
