using Game.Modules.Currency;
using Game.Modules.Inventory;
using Presentation.UI.Inventory;

namespace Presentation.Input.DragDrop;

/// <summary>
/// One feature's self-contained drag-drop resolution strategy -- InventoryTransferDropHandler.TryDrop
/// tries each registered resolver in a fixed priority order and stops at the first one that claims
/// the drag, instead of accumulating every feature's eligibility rules inline. See
/// InventoryTransferDropHandler's constructor for registration order.
/// </summary>
/// <remarks>
/// A resolver claims a drag by who the origin and destination entities are, whether or not anything can move (an
/// unaffordable purchase is still claimed). One that isn't the right owner for the drag returns false, so the next one in
/// priority order gets a chance.
/// </remarks>
internal interface IDragDropResolver
{
    /// <summary>Whether this resolver claims the drag of context's stacks, and the one move they make there together -- the handler carries it out by the amount dragged.</summary>
    /// <param name="move">Null only when the drag isn't claimed; one that may not move anything is StackMove.Refused.</param>
    bool TryResolveStacks(in DragDropContext context, ItemStackInstanceIds stackInstanceIds, out StackMove? move);

    /// <summary>TryResolveStacks for a drag of context's currency.</summary>
    bool TryResolveCurrency(in DragDropContext context, CurrencyType currencyType, out StackMove? move);
}
