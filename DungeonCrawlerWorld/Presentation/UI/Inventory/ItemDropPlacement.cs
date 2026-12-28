using Engine.Math;
using Game.Modules.ItemPiles;

namespace Presentation.UI.Inventory;

/// <summary>Puts the player's goods down through Game's ItemDropCommands, at once and by its rules for the action lock, and nothing while a shop is open: a trade decides where items go until it closes.</summary>
public sealed class ItemDropPlacement(ItemDropCommands itemDropCommands, MapViewState mapViewState) : IItemDropPlacement
{
    public ItemDropRefusal RefusalAt(ItemDrop drop, Vector3Int tile) =>
        mapViewState.OpenShopEntityId is null ? itemDropCommands.GetRefusal(drop, tile) : RefusalWithAShopOpen(drop);

    public bool CanLandAt(ItemDrop drop, Vector3Int tile) =>
        mapViewState.OpenShopEntityId is null && itemDropCommands.CanLandAt(drop, tile);

    public ItemDropRefusal TryDropAt(ItemDrop drop, Vector3Int tile) =>
        mapViewState.OpenShopEntityId is null ? itemDropCommands.TryDrop(drop, tile) : RefusalWithAShopOpen(drop);

    /// <summary>What stops drop anywhere, or else the open shop.</summary>
    private ItemDropRefusal RefusalWithAShopOpen(ItemDrop drop) =>
        itemDropCommands.GetRefusal(drop) is var refusal and not ItemDropRefusal.None ? refusal : ItemDropRefusal.IntoShop;
}
