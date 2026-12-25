using Engine.ECS.Components;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;

namespace Game.Modules.Currency;

/// <summary>Moves currency from one entity to another: an amount of one, or every currency whole.</summary>
/// <remarks>
/// Currency has no capacity, so nothing is refused for room. Each side's whole component is read, then written: CurrencyModule's
/// merge policy overwrites, so merging a partial one would zero the other currency.
/// </remarks>
public static class CurrencyActions
{
    /// <summary>Moves amount of one currency, as much of it as sourceEntityId holds.</summary>
    /// <returns>How much moved.</returns>
    public static int MoveCurrency(ComponentManager componentManager, int sourceEntityId, int destinationEntityId, CurrencyType type, TransferAmount amount)
    {
        componentManager.GetPackedPool<CurrencyComponent>().TryGetReadonly(sourceEntityId, out var source);
        var movedAmount = amount.UnitsOf(source.AmountOf(type));
        return movedAmount > 0 && TryTransfer(componentManager, sourceEntityId, destinationEntityId, type, movedAmount) ? movedAmount : 0;
    }

    /// <summary>
    /// Transfers exactly amount of one currency -- the Shops chokepoint (a trade's Gold side is
    /// never the payer's whole balance). amount &lt;= 0 is a no-op that returns true (a 0-Value item
    /// trades for free, not a failed trade); otherwise fails with no state changed if the source
    /// can't cover amount. MoveCurrency moves what there is instead.
    /// </summary>
    public static bool TryTransfer(ComponentManager componentManager, int sourceEntityId, int destinationEntityId, CurrencyType type, int amount)
    {
        if (amount <= 0)
        {
            return true;
        }

        if (sourceEntityId == destinationEntityId)
        {
            return false;
        }

        var pool = componentManager.GetPackedPool<CurrencyComponent>();
        pool.TryGetReadonly(sourceEntityId, out var source);
        if (source.AmountOf(type) < amount)
        {
            return false;
        }

        SetAmount(ref source, type, source.AmountOf(type) - amount);
        componentManager.Merge(sourceEntityId, source);

        pool.TryGetReadonly(destinationEntityId, out var destination);
        SetAmount(ref destination, type, destination.AmountOf(type) + amount);
        componentManager.Merge(destinationEntityId, destination);

        return true;
    }

    /// <summary>Every currency at once, whole: looting. Iterates CurrencyType's own values rather than naming Gold/Credits individually, so a future third currency is picked up automatically.</summary>
    public static bool TryTransferAll(ComponentManager componentManager, int sourceEntityId, int destinationEntityId)
    {
        var transferredAny = false;
        foreach (var type in Enum.GetValues<CurrencyType>())
        {
            transferredAny |= MoveCurrency(componentManager, sourceEntityId, destinationEntityId, type, TransferAmount.Whole) > 0;
        }

        return transferredAny;
    }

    private static void SetAmount(ref CurrencyComponent currency, CurrencyType type, int amount)
    {
        switch (type)
        {
            case CurrencyType.Gold:
                currency.Gold = amount;
                break;
            case CurrencyType.Credits:
                currency.Credits = amount;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
    }
}
