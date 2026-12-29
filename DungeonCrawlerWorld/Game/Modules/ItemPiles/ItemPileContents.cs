using System.Diagnostics.CodeAnalysis;
using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;

namespace Game.Modules.ItemPiles;

/// <summary>What an item pile holds, for a pile that looks like its contents.</summary>
/// <remarks>Read from the pile's stacks and currency each time, never stored, so it can't fall out of step with them. Pools are fetched on first use, so a build without the Inventory and Currency modules, which has no piles, never asks for them.</remarks>
public sealed class ItemPileContents(ComponentManager componentManager, ItemCatalog items)
{
    private MultiComponentPool<InventoryItemStackComponent>? _inventoryStacks;
    private PackedComponentPool<CurrencyComponent>? _currencies;

    /// <summary>The one item every stack entityId holds is of; false when it holds none, two different ones, or any Gold or Credits.</summary>
    /// <remarks>What sets units of one item apart (a lit idol, a wand's charges) doesn't make them different items: the answer is the catalog's definition, and a stack's own Override only for an item the catalog never holds (a tome).</remarks>
    public bool TryGetOnlyItem(int entityId, [MaybeNullWhen(false)] out ItemDefinition item)
    {
        item = null;
        var inventoryStacks = _inventoryStacks ??= componentManager.GetMultiPool<InventoryItemStackComponent>();
        var currencies = _currencies ??= componentManager.GetPackedPool<CurrencyComponent>();
        var denseIndex = inventoryStacks.GetFirstDenseIndex(entityId);
        if (denseIndex == -1 || (currencies.TryGetReadonly(entityId, out var currency) && !currency.IsEmpty()))
        {
            return false;
        }

        ref readonly var firstStack = ref inventoryStacks.GetReadonlyByDenseIndex(denseIndex);
        var itemId = firstStack.ItemId;
        var overrideDefinition = firstStack.Override;
        for (denseIndex = inventoryStacks.GetNextDenseIndex(denseIndex); denseIndex != -1; denseIndex = inventoryStacks.GetNextDenseIndex(denseIndex))
        {
            if (inventoryStacks.GetReadonlyByDenseIndex(denseIndex).ItemId != itemId)
            {
                return false;
            }
        }

        if (!items.TryGet(ItemIds.DefinitionIdOf(itemId), out item))
        {
            item = overrideDefinition;
        }

        return item is not null;
    }
}
