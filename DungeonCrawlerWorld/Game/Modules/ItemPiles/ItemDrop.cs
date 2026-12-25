using Game.Modules.Currency;
using Game.Modules.Inventory;

namespace Game.Modules.ItemPiles;

/// <summary>What a drop puts down.</summary>
public enum ItemDropKind : byte
{
    /// <summary>Units of a stack.</summary>
    Stack,

    /// <summary>An amount of one currency.</summary>
    Currency,

    /// <summary>Units of each of several stacks.</summary>
    Stacks,
}

/// <summary>What a drop puts down: an amount of a stack, of each of several stacks, or of a currency.</summary>
/// <param name="StackInstanceId">The stack a Stack drop takes from; 0 otherwise.</param>
/// <param name="Amount">How much of the stack, of each stack or of the currency it takes.</param>
/// <param name="CurrencyType">The currency a Currency drop puts down; ignored otherwise.</param>
/// <param name="StackInstanceIds">The stacks a Stacks drop takes from; null otherwise.</param>
public readonly record struct ItemDrop(ItemDropKind Kind, uint StackInstanceId, TransferAmount Amount, CurrencyType CurrencyType, ItemStackInstanceIds? StackInstanceIds = null)
{
    public static ItemDrop OfStack(uint stackInstanceId, TransferAmount amount) => new(ItemDropKind.Stack, stackInstanceId, amount, default);

    /// <summary>amount of each of the stacks, put down together; the same drop as OfStack for one.</summary>
    /// <param name="stackInstanceIds">At least one.</param>
    public static ItemDrop OfStacks(ItemStackInstanceIds stackInstanceIds, TransferAmount amount)
    {
        ArgumentOutOfRangeException.ThrowIfZero(stackInstanceIds.Count);
        return stackInstanceIds.Count == 1
            ? OfStack(stackInstanceIds[0], amount)
            : new(ItemDropKind.Stacks, 0, amount, default, stackInstanceIds);
    }

    public static ItemDrop OneUnitOf(uint stackInstanceId) => OfStack(stackInstanceId, TransferAmount.Exactly(1));

    public static ItemDrop WholeStackOf(uint stackInstanceId) => OfStack(stackInstanceId, TransferAmount.Whole);

    public static ItemDrop OfCurrency(CurrencyType currencyType, TransferAmount amount) => new(ItemDropKind.Currency, 0, amount, currencyType);
}
