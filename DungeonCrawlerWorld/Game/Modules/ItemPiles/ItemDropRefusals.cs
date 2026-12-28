using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Modules.Currency.Components;
using Game.Modules.Death.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;

namespace Game.Modules.ItemPiles;

/// <summary>Why an entity can't drop something now, wherever it would land.</summary>
/// <remarks>Where it lands is ItemDrops' to check. Read by ItemDrops before every drop, and by ActionStateView for the menus and the armed drop.</remarks>
public sealed class ItemDropRefusals(ComponentManager componentManager, ItemCatalog itemCatalog)
{
    private readonly PackedComponentPool<DeadComponent> _deadEntities = componentManager.GetPackedPool<DeadComponent>();
    private readonly MultiComponentPool<InventoryItemStackComponent> _inventoryStacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
    private readonly PackedComponentPool<CurrencyComponent> _currencies = componentManager.GetPackedPool<CurrencyComponent>();

    /// <summary>Why dropperEntityId can't drop drop now, or None.</summary>
    public ItemDropRefusal GetRefusal(int dropperEntityId, in ItemDrop drop)
    {
        if (_deadEntities.Has(dropperEntityId))
        {
            return ItemDropRefusal.DropperDead;
        }

        return drop.Kind switch
        {
            ItemDropKind.Stack => RefusalForStack(dropperEntityId, drop.StackInstanceId),
            ItemDropKind.Stacks => RefusalForStacks(dropperEntityId, drop.StackInstanceIds!),
            _ => HoldsCurrency(dropperEntityId, in drop) ? ItemDropRefusal.None : ItemDropRefusal.NothingToDrop,
        };
    }

    private ItemDropRefusal RefusalForStack(int dropperEntityId, uint stackInstanceId) =>
        InventoryQueries.TryFindByStackInstanceId(_inventoryStacks, dropperEntityId, stackInstanceId, out var stack)
            ? RefusalFor(dropperEntityId, in stack)
            : ItemDropRefusal.NothingToDrop;

    /// <remarks>One stack that can't be dropped refuses them all, but one the dropper no longer holds is passed over while any is left.</remarks>
    private ItemDropRefusal RefusalForStacks(int dropperEntityId, ItemStackInstanceIds stackInstanceIds)
    {
        var holdsAny = false;
        foreach (var stackInstanceId in stackInstanceIds)
        {
            var refusal = RefusalForStack(dropperEntityId, stackInstanceId);
            if (refusal == ItemDropRefusal.NothingToDrop)
            {
                continue;
            }

            if (refusal != ItemDropRefusal.None)
            {
                return refusal;
            }

            holdsAny = true;
        }

        return holdsAny ? ItemDropRefusal.None : ItemDropRefusal.NothingToDrop;
    }

    private ItemDropRefusal RefusalFor(int dropperEntityId, in InventoryItemStackComponent stack)
    {
        if (InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item) && !ItemRestrictions.CanLeaveOwner(item))
        {
            return ItemDropRefusal.CannotTrade;
        }

        return InventoryQueries.IsStackInUse(componentManager, dropperEntityId, stack.StackInstanceId) ? ItemDropRefusal.StackInUse : ItemDropRefusal.None;
    }

    private bool HoldsCurrency(int entityId, in ItemDrop drop) =>
        _currencies.TryGetReadonly(entityId, out var currency) && currency.AmountOf(drop.CurrencyType) > 0;
}
