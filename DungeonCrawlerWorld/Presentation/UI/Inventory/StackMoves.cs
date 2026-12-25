using Engine.Math;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Modules.Shops;
using Game.Views;

namespace Presentation.UI.Inventory;

/// <summary>Makes the StackMove for each way a stack changes hands: given or taken, staged in a trade, sold, bought, or put down on a tile -- and for splitting and combining stacks in one inventory.</summary>
/// <remarks>A window's menu and a drag onto the same place both build theirs here, so they move, limit, price and ask alike.</remarks>
public sealed class StackMoves(ItemCatalog itemCatalog, InventoryView inventoryView, InventoryCommands inventoryCommands, ShopCommands shopCommands)
{
    internal const string AddToTradeVerb = "Add to trade";
    internal const string AddToTradeAcceptLabel = "Trade";
    internal const string RemoveFromTradeVerb = "Remove from trade";
    internal const string RemoveFromTradeAcceptLabel = "Remove";

    /// <summary>One inventory to another, nothing paid.</summary>
    public StackMove Transfer(string verb, int sourceEntityId, int destinationEntityId, uint stackInstanceId) =>
        new(ItemNameOf(sourceEntityId, stackInstanceId), verb, QuantityOf(sourceEntityId, stackInstanceId), inventoryView.QuantityThatFits(sourceEntityId, destinationEntityId, stackInstanceId),
            amount => inventoryCommands.MoveUnits(sourceEntityId, destinationEntityId, stackInstanceId, amount));

    /// <summary>From its owner into their trade column.</summary>
    public StackMove AddToTrade(int sourceEntityId, int destinationEntityId, uint stackInstanceId) =>
        TradeOfferMove(AddToTradeVerb, AddToTradeAcceptLabel, sourceEntityId, destinationEntityId, stackInstanceId);

    /// <summary>From a trade column back to its owner.</summary>
    public StackMove RemoveFromTrade(int sourceEntityId, int destinationEntityId, uint stackInstanceId) =>
        TradeOfferMove(RemoveFromTradeVerb, RemoveFromTradeAcceptLabel, sourceEntityId, destinationEntityId, stackInstanceId);

    /// <summary>Sold to a shop by sellerEntityId, out of holderEntityId's inventory: the seller's own, or their trade column.</summary>
    public StackMove Sale(int sellerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId) =>
        new(ItemNameOf(holderEntityId, stackInstanceId), "Sell", QuantityOf(holderEntityId, stackInstanceId), shopCommands.GetSaleLimit(sellerEntityId, shopEntityId, holderEntityId, stackInstanceId).Quantity,
            amount => shopCommands.TrySellToShop(sellerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount))
        {
            LimitReason = "the shop can't afford more",
            PriceOf = quantity => shopCommands.GetSalePrice(sellerEntityId, shopEntityId, holderEntityId, stackInstanceId, TransferAmount.Exactly(quantity)),
        };

    /// <summary>Bought from a shop by buyerEntityId, out of holderEntityId's inventory: the shop's own, or its trade column.</summary>
    public StackMove Purchase(int buyerEntityId, int shopEntityId, int holderEntityId, uint stackInstanceId) =>
        new(ItemNameOf(holderEntityId, stackInstanceId), "Buy", QuantityOf(holderEntityId, stackInstanceId), shopCommands.GetPurchaseLimit(buyerEntityId, shopEntityId, holderEntityId, stackInstanceId).Quantity,
            amount => shopCommands.TryBuyFromShop(buyerEntityId, shopEntityId, holderEntityId, stackInstanceId, amount))
        {
            LimitReason = "you can't afford more",
            PriceOf = quantity => shopCommands.GetPurchasePrice(buyerEntityId, shopEntityId, holderEntityId, stackInstanceId, TransferAmount.Exactly(quantity)),
        };

    /// <summary>The player's own stack put down on tile (IPlayerItemDrops.PutDown): onto the ground, or into the container there.</summary>
    /// <param name="containerEntityId">The container on the tile, or null for the ground.</param>
    /// <param name="isContainerInReach">Whether the player reaches the container now. What it has room for is known only then; from farther, it is found out on arrival.</param>
    public StackMove PutDown(IPlayerItemDrops playerItemDrops, int playerEntityId, uint stackInstanceId, Vector3Int tile, int? containerEntityId, bool isContainerInReach)
    {
        var heldQuantity = QuantityOf(playerEntityId, stackInstanceId);
        var mostQuantity = containerEntityId is { } receiverEntityId && isContainerInReach
            ? inventoryView.QuantityThatFits(playerEntityId, receiverEntityId, stackInstanceId)
            : heldQuantity;
        return new StackMove(ItemNameOf(playerEntityId, stackInstanceId), containerEntityId is null ? DropCursorText.DropText : DropCursorText.AddText, heldQuantity, mostQuantity,
            amount => playerItemDrops.PutDown(ItemDrop.OfStack(stackInstanceId, amount), tile));
    }

    /// <summary>A part of a stack made a stack of its own in the same inventory.</summary>
    public StackMove Split(int entityId, uint stackInstanceId) =>
        new(ItemNameOf(entityId, stackInstanceId), DropCursorText.SplitText, QuantityOf(entityId, stackInstanceId), inventoryView.QuantityThatSplits(entityId, stackInstanceId),
            amount => inventoryCommands.SplitStack(entityId, stackInstanceId, amount))
        {
            OffersWhole = false,
            LimitReason = null,
        };

    /// <summary>One stack into an equal one in the same inventory.</summary>
    public StackMove Combine(int entityId, uint sourceStackInstanceId, uint targetStackInstanceId) =>
        new(ItemNameOf(entityId, sourceStackInstanceId), DropCursorText.CombineText, QuantityOf(entityId, sourceStackInstanceId), inventoryView.QuantityThatCombines(entityId, sourceStackInstanceId, targetStackInstanceId),
            amount => inventoryCommands.CombineStacks(entityId, sourceStackInstanceId, targetStackInstanceId, amount));

    private StackMove TradeOfferMove(string verb, string acceptLabel, int sourceEntityId, int destinationEntityId, uint stackInstanceId) =>
        new(ItemNameOf(sourceEntityId, stackInstanceId), verb, QuantityOf(sourceEntityId, stackInstanceId), inventoryView.QuantityThatFits(sourceEntityId, destinationEntityId, stackInstanceId),
            amount => inventoryCommands.MoveTradeOfferUnits(sourceEntityId, destinationEntityId, stackInstanceId, amount)) { AcceptLabel = acceptLabel };

    /// <summary>What a stack's item is called; empty when entityId doesn't hold it.</summary>
    public string ItemNameOf(int entityId, uint stackInstanceId) =>
        inventoryView.TryGetStack(entityId, stackInstanceId, out var stack) && InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item) ? item.Name : string.Empty;

    /// <summary>How many units a stack holds; 0 when entityId doesn't hold it.</summary>
    public int QuantityOf(int entityId, uint stackInstanceId) =>
        inventoryView.TryGetStack(entityId, stackInstanceId, out var stack) ? stack.Quantity : 0;
}
