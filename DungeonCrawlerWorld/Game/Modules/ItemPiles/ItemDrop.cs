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
}

/// <summary>What a drop puts down: an amount of a stack or of a currency.</summary>
/// <param name="StackInstanceId">The stack a Stack drop takes from; 0 otherwise.</param>
/// <param name="Amount">How much of the stack or the currency it takes.</param>
/// <param name="CurrencyType">The currency a Currency drop puts down; ignored otherwise.</param>
public readonly record struct ItemDrop(ItemDropKind Kind, uint StackInstanceId, TransferAmount Amount, CurrencyType CurrencyType)
{
    public static ItemDrop OfStack(uint stackInstanceId, TransferAmount amount) => new(ItemDropKind.Stack, stackInstanceId, amount, default);

    public static ItemDrop OneUnitOf(uint stackInstanceId) => OfStack(stackInstanceId, TransferAmount.Exactly(1));

    public static ItemDrop WholeStackOf(uint stackInstanceId) => OfStack(stackInstanceId, TransferAmount.Whole);

    public static ItemDrop OfCurrency(CurrencyType currencyType, TransferAmount amount) => new(ItemDropKind.Currency, 0, amount, currencyType);
}
