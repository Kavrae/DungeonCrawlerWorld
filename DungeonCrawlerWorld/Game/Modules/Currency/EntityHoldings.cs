using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;

namespace Game.Modules.Currency;

/// <summary>What an entity holds that can be taken from it: its item stacks and its currency.</summary>
public sealed class EntityHoldings(MultiComponentPool<InventoryItemStackComponent> inventoryStacks, PackedComponentPool<CurrencyComponent> currencies)
{
    public static EntityHoldings For(ComponentManager componentManager) =>
        new(componentManager.GetMultiPool<InventoryItemStackComponent>(), componentManager.GetPackedPool<CurrencyComponent>());

    /// <summary>Whether entityId holds any item stack or any currency.</summary>
    public bool HoldsAnything(int entityId) => inventoryStacks.Has(entityId) || HoldsCurrency(entityId);

    /// <summary>Whether entityId holds any currency, of whichever type.</summary>
    public bool HoldsCurrency(int entityId) => currencies.TryGetReadonly(entityId, out var currency) && !currency.IsEmpty();

    /// <summary>Everything entityId holds, exactly as it is now: the stacks are the components themselves, so each keeps its StackInstanceId, Override and lit state.</summary>
    public (IReadOnlyList<InventoryItemStackComponent> Stacks, CurrencyComponent Currency) Copy(int entityId)
    {
        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(inventoryStacks, entityId, stacks);
        currencies.TryGetReadonly(entityId, out var currency);
        return (stacks, currency);
    }
}
