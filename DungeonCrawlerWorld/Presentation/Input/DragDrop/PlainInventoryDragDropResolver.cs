using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.World;
using Presentation.UI.Inventory;

namespace Presentation.Input.DragDrop;

/// <summary>
/// The input layer's own default drag-drop resolution -- always registered last in
/// InventoryTransferDropHandler's resolver list and always claims, so it only ever runs once every
/// feature-specific resolver (Trade, Shop) has already declined the drag. Not itself a "feature"
/// opting in, unlike ShopDragDropResolver/TradeDragDropResolver.
/// </summary>
/// <remarks>With trades and shops already claimed, an item drag is a Give or a Take: one move (InventoryActions.MoveStacks), joining equal stacks where it lands.</remarks>
internal sealed class PlainInventoryDragDropResolver(StackMoves stackMoves, CurrencyMoves currencyMoves, IPlayerQuery playerQuery) : IDragDropResolver
{
    public bool TryResolveStacks(in DragDropContext context, ItemStackInstanceIds stackInstanceIds, out StackMove? move)
    {
        move = stackMoves.Transfer(VerbFor(context), context.OriginEntityId, context.DestinationEntityId, stackInstanceIds);
        return true;
    }

    /// <remarks>
    /// A Give to a shop is announced as one by CurrencyMoves.Transfer's own command, which is a plain transfer to anything else.
    /// ShopDragDropResolver has already claimed and refused any drag of a shop's own currency.
    /// </remarks>
    public bool TryResolveCurrency(in DragDropContext context, CurrencyType currencyType, out StackMove? move)
    {
        move = currencyMoves.Transfer(VerbFor(context), context.OriginEntityId, context.DestinationEntityId, currencyType);
        return true;
    }

    private string VerbFor(in DragDropContext context) =>
        context.OriginEntityId == playerQuery.PlayerEntityId ? StackMove.GiveText : context.DestinationEntityId == playerQuery.PlayerEntityId ? StackMove.TakeText : "Move";
}
