using Game.Tags;

namespace Game.Modules.Inventory;

/// <summary>Something an item can't have done to it.</summary>
public enum ItemRestriction : byte
{
    /// <summary>It never leaves its owner: it can't be traded, looted, sold, bought, dropped or destroyed (ItemRestrictions.CanLeaveOwner false).</summary>
    Untradable,
}

/// <summary>What an item may never have done to it, whoever holds it and wherever it is -- the one place a new restriction (unsellable, undroppable, indestructible) is added.</summary>
/// <remarks>Every rule that moves, drops, trades or binds an item asks here. What depends on more than the item (room, Gold, a slot) is asked of the move or command itself.</remarks>
public static class ItemRestrictions
{
    private static readonly ItemRestriction[] UntradableOnly = [ItemRestriction.Untradable];

    /// <summary>The restrictions Item Details lists, in the order they are shown.</summary>
    public static IReadOnlyList<ItemRestriction> Of(ItemDefinition item) => CanLeaveOwner(item) ? [] : UntradableOnly;

    /// <summary>Whether an item may leave its owner's inventory at all.</summary>
    public static bool CanLeaveOwner(ItemDefinition item) => item.CanTrade;

    /// <summary>Whether an item can be bound to a hotbar slot at all; false for a loot box, since activating one opens every loot box held rather than that one.</summary>
    public static bool CanBindToHotbar(ItemDefinition item) => !item.Tags.Has(GameTags.ItemLootbox);
}
