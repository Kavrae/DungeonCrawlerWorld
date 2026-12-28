namespace Game.Modules.ItemPiles;

/// <summary>Why a drop can't go ahead, or None.</summary>
public enum ItemDropRefusal : byte
{
    None,

    /// <summary>The dropper is dead.</summary>
    DropperDead,

    /// <summary>The dropper holds none of the stacks, or none of the currency.</summary>
    NothingToDrop,

    /// <summary>The item can never leave its owner (ItemRestrictions.CanLeaveOwner).</summary>
    CannotTrade,

    /// <summary>A stack is winding up or has an activation pending.</summary>
    StackInUse,

    /// <summary>The tile is a wall, off the map, or beyond the dropper's own footprint and the tiles around it (ItemDrops.Targeting).</summary>
    OutOfReach,

    /// <summary>A standing shop is on the tile: items reach a shop only through its window.</summary>
    IntoShop,

    /// <summary>The corpse on the tile is reserved for someone else for now (LootRights).</summary>
    LootReserved,

    /// <summary>The container on the tile has no room for any of it.</summary>
    NoRoom,

    /// <summary>The dropper is in the air and there is a wall straight below the tile.</summary>
    NothingToLandOn,

    /// <summary>The dropper is in the air and its action lock is running: a drop from there can hit someone, so it waits as an attack does.</summary>
    ActionLocked,
}
