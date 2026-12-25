using Engine.ECS.Components;
using Game.Modules.Inventory;

namespace Game.Modules.Currency;

/// <summary>A session's currency moves, for code outside a system: CurrencyActions with the session's pools bound.</summary>
public sealed class CurrencyCommands(ComponentManager componentManager)
{
    /// <inheritdoc cref="CurrencyActions.MoveCurrency"/>
    public int MoveCurrency(int sourceEntityId, int destinationEntityId, CurrencyType type, TransferAmount amount) =>
        CurrencyActions.MoveCurrency(componentManager, sourceEntityId, destinationEntityId, type, amount);

    /// <inheritdoc cref="CurrencyActions.TryTransfer"/>
    public bool TryTransfer(int sourceEntityId, int destinationEntityId, CurrencyType type, int amount) =>
        CurrencyActions.TryTransfer(componentManager, sourceEntityId, destinationEntityId, type, amount);

    /// <inheritdoc cref="CurrencyActions.TryTransferAll"/>
    public bool TryTransferAll(int sourceEntityId, int destinationEntityId) =>
        CurrencyActions.TryTransferAll(componentManager, sourceEntityId, destinationEntityId);
}
