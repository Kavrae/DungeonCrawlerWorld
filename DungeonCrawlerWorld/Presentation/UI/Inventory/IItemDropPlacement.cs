using Engine.Math;
using Game.Modules.ItemPiles;

namespace Presentation.UI.Inventory;

/// <summary>Putting the player's goods down on a tile in reach at once: what a confirmed armed drop, a drag released on the map and a walk that carried either there all end with.</summary>
public interface IItemDropPlacement
{
    /// <summary>Why drop can't be put down on tile now, or None: into a container there, or onto the ground in reach.</summary>
    ItemDropRefusal RefusalAt(ItemDrop drop, Vector3Int tile);

    /// <summary>Whether drop can be put down on tile now.</summary>
    bool CanDropAt(ItemDrop drop, Vector3Int tile) => RefusalAt(drop, tile) == ItemDropRefusal.None;

    /// <summary>Whether drop could land on tile as part of a use with its own timing: CanDropAt, less the action lock a drop from the air waits for.</summary>
    bool CanLandAt(ItemDrop drop, Vector3Int tile);

    /// <summary>Puts drop down on tile at once. Returns None, or why it can't go there, changing nothing.</summary>
    ItemDropRefusal TryDropAt(ItemDrop drop, Vector3Int tile);
}
