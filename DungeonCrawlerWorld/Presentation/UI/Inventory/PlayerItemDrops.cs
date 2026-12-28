using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.ItemPiles;

namespace Presentation.UI.Inventory;

/// <summary>The player putting items and currency down, armed or dragged, through ActionTargetingController.</summary>
/// <remarks>
/// One rule (Game's ItemDrops) for every way to put something down, so a menu Drop confirmed on a tile and a drag released
/// there do the same thing: into a corpse or a container on any of its footprint tiles, onto the ground otherwise. A drop
/// takes no action lock and lands at once, even with the simulation held behind an open inventory: putting things down is
/// inventory management, which a lock would only make tedious. Only a drop from the air takes the lock, as it can hit someone. A confirmed armed drop and a drag
/// onto the map (PutDown) both land through the same placement (IItemDropPlacement), and both land while the game is paused.
/// Out of reach, both walk there first, as an attack out of range does, and so are refused while paused. On a standing shop both open its trade with what was dropped (IShopDrops). Nothing else is dropped while a shop is open: a trade decides
/// where items go until it closes.
/// </remarks>
public sealed class PlayerItemDrops(ActionTargetingController actionTargeting) : IPlayerItemDrops
{
    public bool CanArmDrop(ItemDrop drop) => actionTargeting.CanArmDrop(drop);

    public void ArmDrop(ItemDrop drop, HotkeySlot? slot = null) => actionTargeting.ArmDrop(drop, slot);

    public string? WhyNotPutDown(ItemDrop drop, Vector3Int tile) => actionTargeting.WhyNotPutDown(drop, tile);

    public void PutDown(ItemDrop drop, Vector3Int tile) => actionTargeting.PutDown(drop, tile);
}
