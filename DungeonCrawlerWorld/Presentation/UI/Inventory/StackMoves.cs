using System.Diagnostics.CodeAnalysis;
using Engine.Math;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Modules.Shops;
using Game.Views;

namespace Presentation.UI.Inventory;

/// <summary>Makes the StackMove for each way stacks change hands, one or several at once: given or taken, staged in a trade, sold, bought, or put down on a tile -- and for splitting and combining stacks in one inventory.</summary>
/// <remarks>A window's menu and a drag onto the same place both build theirs here, so they move, limit, price and ask alike.</remarks>
public sealed class StackMoves(ItemCatalog itemCatalog, InventoryView inventoryView, ShopView shopView, InventoryCommands inventoryCommands, ShopCommands shopCommands)
{
    internal const string AddToTradeVerb = "Add to trade";
    internal const string AddToTradeAcceptLabel = "Trade";
    internal const string RemoveFromTradeVerb = "Remove from trade";
    internal const string RemoveFromTradeAcceptLabel = "Remove";

    /// <summary>One inventory to another, nothing paid.</summary>
    public StackMove Transfer(string verb, int sourceEntityId, int destinationEntityId, IReadOnlyList<uint> stackInstanceIds) =>
        new(NameOf(sourceEntityId, stackInstanceIds), verb, QuantitiesOf(sourceEntityId, stackInstanceIds), MostThatFits(sourceEntityId, destinationEntityId, stackInstanceIds),
            amount => inventoryCommands.MoveStacks(sourceEntityId, destinationEntityId, stackInstanceIds, amount))
        {
            NothingMovesReason = WhyNothingFits(sourceEntityId, stackInstanceIds),
        };

    /// <summary>One stack from another inventory into playerEntityId's, as Transfer moves it, then bind called with the player's stack it landed in: taking it straight onto a hotbar slot.</summary>
    public StackMove TakeAndBind(int sourceEntityId, int playerEntityId, uint stackInstanceId, Action<uint> bind) =>
        Transfer(StackMove.TakeText, sourceEntityId, playerEntityId, [stackInstanceId]) with
        {
            Move = amount =>
            {
                inventoryCommands.MoveUnits(sourceEntityId, playerEntityId, stackInstanceId, amount, out var landedStackInstanceId);
                if (landedStackInstanceId is { } boundStackInstanceId)
                {
                    bind(boundStackInstanceId);
                }
            },
        };

    /// <summary>From their owner into their trade column, of the trade with shopEntityId; nothing while the shop doesn't trade in every one of them, or none is open.</summary>
    public StackMove AddToTrade(int sourceEntityId, int destinationEntityId, int? shopEntityId, IReadOnlyList<uint> stackInstanceIds)
    {
        var move = TradeOfferMove(AddToTradeVerb, AddToTradeAcceptLabel, sourceEntityId, destinationEntityId, stackInstanceIds);
        var refusal = WhyNotAddToTrade(shopEntityId, sourceEntityId, stackInstanceIds);
        return move with
        {
            MostQuantity = refusal is null ? move.MostQuantity : 0,
            NothingMovesReason = refusal ?? move.NothingMovesReason,
            Move = amount =>
            {
                if (WhyNotAddToTrade(shopEntityId, sourceEntityId, stackInstanceIds) is null)
                {
                    move.Move(amount);
                }
            },
        };
    }

    /// <summary>From a trade column back to their owner.</summary>
    public StackMove RemoveFromTrade(int sourceEntityId, int destinationEntityId, IReadOnlyList<uint> stackInstanceIds) =>
        TradeOfferMove(RemoveFromTradeVerb, RemoveFromTradeAcceptLabel, sourceEntityId, destinationEntityId, stackInstanceIds);

    /// <summary>Sold to a shop by sellerEntityId in one deal, out of holderEntityId's inventory: the seller's own, or their trade column.</summary>
    public StackMove Sale(int sellerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds)
    {
        var limit = shopCommands.GetSaleLimit(sellerEntityId, shopEntityId, holderEntityId, stackInstanceIds);
        return new StackMove(NameOf(holderEntityId, stackInstanceIds), "Sell", QuantitiesOf(holderEntityId, stackInstanceIds), limit.Quantity,
            amount => shopCommands.TrySellToShop(sellerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount))
        {
            LimitReason = LimitReasonOf(limit.Refusal, "the shop can't afford more"),
            PriceOf = amount => shopCommands.GetSalePrice(sellerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount),
            RefusalOf = amount => DealRefusalText(shopCommands.GetSaleRefusal(sellerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount), DropRefusalText.ShopLacksTheGold, holderEntityId, stackInstanceIds),
            NothingMovesReason = DealRefusalText(limit.Refusal, DropRefusalText.ShopLacksTheGold, holderEntityId, stackInstanceIds) ?? DropRefusalText.NothingToMove,
        };
    }

    /// <summary>Bought from a shop by buyerEntityId in one deal, out of holderEntityId's inventory: the shop's own, or its trade column.</summary>
    public StackMove Purchase(int buyerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds)
    {
        var limit = shopCommands.GetPurchaseLimit(buyerEntityId, shopEntityId, holderEntityId, stackInstanceIds);
        return new StackMove(NameOf(holderEntityId, stackInstanceIds), "Buy", QuantitiesOf(holderEntityId, stackInstanceIds), limit.Quantity,
            amount => shopCommands.TryBuyFromShop(buyerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount))
        {
            LimitReason = LimitReasonOf(limit.Refusal, "you can't afford more"),
            PriceOf = amount => shopCommands.GetPurchasePrice(buyerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount),
            RefusalOf = amount => DealRefusalText(shopCommands.GetPurchaseRefusal(buyerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount), DropRefusalText.NotEnoughGold, holderEntityId, stackInstanceIds),
            NothingMovesReason = DealRefusalText(limit.Refusal, DropRefusalText.NotEnoughGold, holderEntityId, stackInstanceIds) ?? DropRefusalText.NothingToMove,
        };
    }

    /// <summary>The player's own stacks put down together on a tile still to be chosen (StackMove.Drop).</summary>
    public StackMove Drop(IPlayerItemDrops playerItemDrops, int playerEntityId, IReadOnlyList<uint> stackInstanceIds) =>
        StackMove.Drop(playerItemDrops, NameOf(playerEntityId, stackInstanceIds), new ItemStackInstanceIds(stackInstanceIds), QuantitiesOf(playerEntityId, stackInstanceIds));

    /// <summary>The player's own stacks put down together on tile (IPlayerItemDrops.PutDown): onto the ground, into the container there, or into a trade with the shop there.</summary>
    /// <param name="verb">What putting them there is called: "Drop", "Add", "Trade" (DropCursorText).</param>
    /// <param name="containerEntityId">The container on the tile, or null for the ground or a shop.</param>
    /// <param name="isContainerInReach">Whether the player reaches the container now. What it has room for is known only then; from farther, it is found out on arrival.</param>
    public StackMove PutDown(IPlayerItemDrops playerItemDrops, int playerEntityId, ItemStackInstanceIds stackInstanceIds, Vector3Int tile, string verb, int? containerEntityId, bool isContainerInReach)
    {
        var heldQuantities = QuantitiesOf(playerEntityId, stackInstanceIds);
        var mostQuantity = containerEntityId is { } receiverEntityId && isContainerInReach
            ? MostThatFits(playerEntityId, receiverEntityId, stackInstanceIds)
            : heldQuantities.Max();
        return new StackMove(NameOf(playerEntityId, stackInstanceIds), verb, heldQuantities, mostQuantity,
            amount => playerItemDrops.PutDown(ItemDrop.OfStacks(stackInstanceIds, amount), tile));
    }

    /// <summary>A part of a stack made a stack of its own in the same inventory.</summary>
    public StackMove Split(int entityId, uint stackInstanceId) =>
        new(ItemNameOf(entityId, stackInstanceId), DropCursorText.SplitText, [QuantityOf(entityId, stackInstanceId)], inventoryView.QuantityThatSplits(entityId, stackInstanceId),
            amount => inventoryCommands.SplitStack(entityId, stackInstanceId, amount))
        {
            OffersWhole = false,
            LimitReason = null,
            NothingMovesReason = inventoryView.IsStackInUse(entityId, stackInstanceId) ? DropRefusalText.InUse : DropRefusalText.NoRoom,
        };

    /// <summary>One stack into an equal one in the same inventory.</summary>
    public StackMove Combine(int entityId, uint sourceStackInstanceId, uint targetStackInstanceId) =>
        new(ItemNameOf(entityId, sourceStackInstanceId), DropCursorText.CombineText, [QuantityOf(entityId, sourceStackInstanceId)], inventoryView.QuantityThatCombines(entityId, sourceStackInstanceId, targetStackInstanceId),
            amount => inventoryCommands.CombineStacks(entityId, sourceStackInstanceId, targetStackInstanceId, amount))
        {
            NothingMovesReason = inventoryView.IsStackInUse(entityId, sourceStackInstanceId) ? DropRefusalText.InUse : DropRefusalText.StackIsFull,
        };

    private StackMove TradeOfferMove(string verb, string acceptLabel, int sourceEntityId, int destinationEntityId, IReadOnlyList<uint> stackInstanceIds) =>
        new(NameOf(sourceEntityId, stackInstanceIds), verb, QuantitiesOf(sourceEntityId, stackInstanceIds), MostThatFits(sourceEntityId, destinationEntityId, stackInstanceIds, keepsJunkMark: true),
            amount => inventoryCommands.MoveTradeOfferStacks(sourceEntityId, destinationEntityId, stackInstanceIds, amount)) { AcceptLabel = acceptLabel, NothingMovesReason = WhyNothingFits(sourceEntityId, stackInstanceIds) };

    /// <summary>Why the trade with shopEntityId doesn't take every one of the stacks; null when it does.</summary>
    private string? WhyNotAddToTrade(int? shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds)
    {
        if (shopEntityId is not { } shop)
        {
            return DropRefusalText.CantGoHere;
        }

        if (AnyNeverLeavesItsOwner(holderEntityId, stackInstanceIds))
        {
            return DropRefusalText.PlayerLocked;
        }

        return stackInstanceIds.All(stackInstanceId => TryGetItem(holderEntityId, stackInstanceId, out var item) && shopView.TradesIn(shop, item)) ? null : DropRefusalText.ShopWontTakeThis;
    }

    private string? DealRefusalText(ShopDealRefusal refusal, string goldMissing, int holderEntityId, IReadOnlyList<uint> stackInstanceIds) =>
        refusal == ShopDealRefusal.NotAccepted && AnyNeverLeavesItsOwner(holderEntityId, stackInstanceIds) ? DropRefusalText.PlayerLocked : DropRefusalText.Of(refusal, goldMissing);

    private string WhyNothingFits(int holderEntityId, IReadOnlyList<uint> stackInstanceIds)
    {
        if (AnyNeverLeavesItsOwner(holderEntityId, stackInstanceIds))
        {
            return DropRefusalText.PlayerLocked;
        }

        var heldStackInstanceIds = stackInstanceIds.Where(stackInstanceId => inventoryView.TryGetStack(holderEntityId, stackInstanceId, out _)).ToList();
        if (heldStackInstanceIds.Count == 0)
        {
            return DropRefusalText.NothingToMove;
        }

        return heldStackInstanceIds.All(inventoryView.StacksInUseBy(holderEntityId).Contains) ? DropRefusalText.InUse : DropRefusalText.NoRoom;
    }

    private bool AnyNeverLeavesItsOwner(int holderEntityId, IReadOnlyList<uint> stackInstanceIds) =>
        stackInstanceIds.Any(stackInstanceId => TryGetItem(holderEntityId, stackInstanceId, out var item) && !ItemRestrictions.CanLeaveOwner(item));

    private bool TryGetItem(int holderEntityId, uint stackInstanceId, [MaybeNullWhen(false)] out ItemDefinition item)
    {
        item = null;
        return inventoryView.TryGetStack(holderEntityId, stackInstanceId, out var stack) && InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out item);
    }

    private static string LimitReasonOf(ShopDealRefusal refusal, string goldMissingReason) => refusal switch
    {
        ShopDealRefusal.ShopStockFull => "the shop wants no more",
        ShopDealRefusal.NoRoom => "no more room",
        _ => goldMissingReason,
    };

    private string NameOf(int entityId, IReadOnlyList<uint> stackInstanceIds) =>
        stackInstanceIds.Count == 1 ? ItemNameOf(entityId, stackInstanceIds[0]) : $"{stackInstanceIds.Count} stacks";

    private int[] QuantitiesOf(int entityId, IReadOnlyList<uint> stackInstanceIds) =>
        [.. stackInstanceIds.Select(stackInstanceId => QuantityOf(entityId, stackInstanceId))];

    /// <summary>The most worth asking for from each stack: what fits of one; with several, the largest stack while any unit of any stack fits, since each moves what it can.</summary>
    private int MostThatFits(int sourceEntityId, int destinationEntityId, IReadOnlyList<uint> stackInstanceIds, bool keepsJunkMark = false)
    {
        if (stackInstanceIds.Count == 1)
        {
            return inventoryView.QuantityThatFits(sourceEntityId, destinationEntityId, stackInstanceIds[0], keepsJunkMark);
        }

        return stackInstanceIds.Any(stackInstanceId => inventoryView.QuantityThatFits(sourceEntityId, destinationEntityId, stackInstanceId, keepsJunkMark) > 0)
            ? QuantitiesOf(sourceEntityId, stackInstanceIds).Max()
            : 0;
    }

    /// <summary>What a stack's item is called; empty when entityId doesn't hold it.</summary>
    public string ItemNameOf(int entityId, uint stackInstanceId) =>
        inventoryView.TryGetStack(entityId, stackInstanceId, out var stack) && InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item) ? item.Name : string.Empty;

    /// <summary>How many units a stack holds; 0 when entityId doesn't hold it.</summary>
    public int QuantityOf(int entityId, uint stackInstanceId) =>
        inventoryView.TryGetStack(entityId, stackInstanceId, out var stack) ? stack.Quantity : 0;
}
