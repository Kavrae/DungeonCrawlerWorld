using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.ItemPiles;
using Presentation.UI.Inventory;

namespace Tests.Fixtures;

/// <summary>Records the drops an item window arms or puts down, accepting them all unless told not to.</summary>
internal sealed class TestPlayerItemDrops : IPlayerItemDrops, IItemDropPlacement
{
    public List<(ItemDrop Drop, HotkeySlot? Slot)> ArmedDrops { get; } = [];

    public List<(ItemDrop Drop, Vector3Int Tile)> PlacedDrops { get; } = [];

    /// <summary>Whether a drop may be armed and put down anywhere; true by default.</summary>
    public bool AcceptsDrops { get; set; } = true;

    public const string RefusalReason = "Test refusal";

    public bool CanArmDrop(ItemDrop drop) => AcceptsDrops;

    public void ArmDrop(ItemDrop drop, HotkeySlot? slot = null) => ArmedDrops.Add((drop, slot));

    public string? WhyNotPutDown(ItemDrop drop, Vector3Int tile) => AcceptsDrops ? null : RefusalReason;

    public void PutDown(ItemDrop drop, Vector3Int tile) => TryDropAt(drop, tile);

    public ItemDropRefusal RefusalAt(ItemDrop drop, Vector3Int tile) => AcceptsDrops ? ItemDropRefusal.None : ItemDropRefusal.IntoShop;

    public bool CanLandAt(ItemDrop drop, Vector3Int tile) => AcceptsDrops;

    public ItemDropRefusal TryDropAt(ItemDrop drop, Vector3Int tile)
    {
        var refusal = RefusalAt(drop, tile);
        if (refusal == ItemDropRefusal.None)
        {
            PlacedDrops.Add((drop, tile));
        }

        return refusal;
    }
}
