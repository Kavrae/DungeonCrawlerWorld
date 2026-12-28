using Engine.Math;
using Game.Modules.ItemPiles;

namespace Presentation.UI.Shops;

/// <summary>What the player puts down on a standing shop: it opens the shop with it in their trade column.</summary>
public interface IShopDrops
{
    /// <summary>The shop a drop on tile would open a trade with, among those the player can see.</summary>
    bool TryFindShopAt(Vector3Int tile, out int shopEntityId);

    /// <summary>Whether the player can trade with the shop from where they stand.</summary>
    bool IsInReach(int shopEntityId);

    /// <summary>Why the trade with the shop wouldn't take drop, whatever the distance (DropRefusalText); null when it would.</summary>
    string? WhyNotTaken(ItemDrop drop, int shopEntityId);

    /// <summary>Opens the shop, walking to it first when it is out of reach, and adds drop to the trade -- or, once there, says at the cursor why it can't be.</summary>
    /// <returns>Whether the shop is open or being walked to; false when the walk was refused, which says why itself.</returns>
    bool Trade(ItemDrop drop, int shopEntityId, Vector3Int shopTile);
}
