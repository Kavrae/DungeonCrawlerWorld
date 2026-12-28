using Engine.ECS.Components;
using Engine.Tags;
using Game.Modules.Inventory.Components;
using Game.Tags;

namespace Game.Modules.Inventory;

/// <summary>Item-category queries over an entity's inventory -- backs the Inventory window's per-category tabs (see Presentation/UI/Inventory/InventoryManagementWindow.cs).</summary>
public static class InventoryTagQueries
{
    /// <summary>Whether stack, whose effective item is definition, is in category: a tag of its item's, or Item.Junk for a stack the player marked.</summary>
    public static bool IsInCategory(in InventoryItemStackComponent stack, ItemDefinition definition, GameplayTag category) =>
        category == GameTags.ItemJunk ? stack.IsJunk : definition.Tags.Has(category);

    /// <summary>For every item category entityId's stacks fall in, how many distinct stacks are in it, most populated first.</summary>
    /// <remarks>
    /// A category is an Item category tag (GameTagDomains.ItemCategory) below the domain's root, Item. Each stack counts
    /// once under each of its category tags and under every ancestor of those below Item itself -- a Health Potion
    /// (Item.Consumable.Potion) counts under Potion and Consumable -- and one marked as junk under Junk too (IsInCategory). Every other tag (Self, Healing, Fire, Magic) is not a
    /// category. Ties are broken by display
    /// name, then full name, for a stable tab order. A category no stack falls in produces no entry, so it never
    /// gets a tab.
    /// </remarks>
    public static List<(GameplayTag Tag, int Count)> GetItemCategoryCounts(ComponentManager componentManager, ItemCatalog itemCatalog, GameplayTagRegistry gameplayTags, int entityId)
    {
        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var reusableStacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(stacks, entityId, reusableStacks);

        var categories = new TagCategoryCounter(gameplayTags, static (registry, tag) => registry.AcceptsBelowItsRoots(GameTagDomains.ItemCategory, tag));
        foreach (var stack in reusableStacks)
        {
            if (!InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var definition))
            {
                continue;
            }

            categories.Count(definition.Tags, stack.IsJunk ? GameTags.ItemJunk : GameplayTag.None);
        }

        return categories.MostPopulatedFirst();
    }
}
