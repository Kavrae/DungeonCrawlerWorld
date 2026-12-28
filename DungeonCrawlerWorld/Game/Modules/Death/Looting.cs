using Engine.ECS.Components;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.World;

namespace Game.Modules.Death;

/// <summary>Taking what a corpse, a chest or an item pile holds, the player and creatures alike.</summary>
public static class Looting
{
    /// <summary>Moves every item stack lootedEntityId holds, merging into the looter's interchangeable ones, and all its currency to looterEntityId; what doesn't fit stays.</summary>
    /// <returns>Whether any stack or currency moved.</returns>
    public static bool TakeEverything(ComponentManager componentManager, ItemCatalog itemCatalog, int lootedEntityId, int looterEntityId, IPlayerQuery playerQuery)
    {
        var lootedStackCount = InventoryActions.LootEveryStack(componentManager, itemCatalog, lootedEntityId, looterEntityId, playerQuery);
        var tookCurrency = CurrencyActions.TryTransferAll(componentManager, lootedEntityId, looterEntityId);
        return lootedStackCount > 0 || tookCurrency;
    }
}
