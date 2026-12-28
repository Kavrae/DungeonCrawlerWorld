using System.Diagnostics.CodeAnalysis;
using Engine.ECS.Components;
using Engine.ECS.Components.Stores;
using Game.Modules.Currency;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops.Components;
using Game.World;

namespace Game.Modules.Shops;

/// <summary>An amount of one stack that a side of a shop deal puts in.</summary>
public readonly record struct ShopDealStack(uint StackInstanceId, TransferAmount Amount);

/// <summary>What one side of a shop deal puts in: stacks and Gold its holder has.</summary>
/// <param name="HolderEntityId">Who holds them until the deal completes: the player or the shop itself, or a trade offer entity.</param>
/// <param name="StagedGoldEntityId">Whose Gold pays what the holder's own can't: the holder's trade column, whose Gold is still theirs. Null when there is none.</param>
public readonly record struct ShopDealSide(int HolderEntityId, IReadOnlyList<ShopDealStack> Stacks, int Gold, int? StagedGoldEntityId = null);

/// <summary>A swap between the player and a shop: the player's offer goes to the shop, the shop's offer to the player.</summary>
public readonly record struct ShopDeal(int PlayerEntityId, int ShopEntityId, ShopDealSide PlayerOffer, ShopDealSide ShopOffer);

/// <summary>Why a shop deal can't complete now.</summary>
public enum ShopDealRefusal : byte
{
    None,

    /// <summary>The shop isn't one (or is destroyed).</summary>
    NotAShop,

    /// <summary>A stack isn't where its side says it is.</summary>
    StackMissing,

    /// <summary>An item the shop doesn't trade in, or that can't change hands at all.</summary>
    NotAccepted,

    /// <summary>A stack its holder is using (InventoryQueries.IsStackInUse).</summary>
    StackInUse,

    /// <summary>The shop already holds as many of an item the player offers as it will (ItemDefinition.MaximumShopStock).</summary>
    ShopStockFull,

    /// <summary>The player or the shop has no room for the stacks it would receive.</summary>
    NoRoom,

    /// <summary>A side's holder hasn't the Gold its side offers.</summary>
    GoldMissing,

    /// <summary>The player's offer is worth less than the shop's.</summary>
    OfferTooLow,
}

/// <summary>What a deal's two offers are worth at the shop's prices now, and why it can't complete, if it can't.</summary>
public readonly record struct ShopDealValuation(int PlayerOfferValue, int ShopOfferValue, ShopDealRefusal Refusal);

/// <summary>The most units a deal takes now from each of its stacks, and why it takes no more; None when it takes them all.</summary>
public readonly record struct ShopDealLimit(int Quantity, ShopDealRefusal Refusal);

/// <summary>The sale of the player's junk that a shop takes now; of no stacks when it takes none.</summary>
public readonly record struct JunkSale(ShopDeal Deal)
{
    public int StackCount => Deal.PlayerOffer.Stacks?.Count ?? 0;

    /// <summary>What the shop pays for it.</summary>
    public int Gold => Deal.ShopOffer.Gold;
}

/// <summary>The one rule for trading with a shop: a direct buy or sale and a completed trade are all shop deals, valued, refused and completed here.</summary>
/// <remarks>
/// Each side is worth its stacks at the shop's stock-aware bulk price (ShopStockPricing -- what the shop pays for the
/// player's, what it charges for its own; same-item stacks priced together, against the shop's stock including any of its
/// own stacks staged in a trade) plus its Gold. A deal completes only when nothing refuses it, all at once.
/// </remarks>
public static class ShopDeals
{
    /// <summary>The player buys amount of each stack from the shop for what they are worth together.</summary>
    /// <param name="holderEntityId">Who has the stacks: the shop itself, or its trade column.</param>
    /// <param name="stagedGoldEntityId">The player's trade column, whose Gold pays what the player's own can't (ShopDealSide).</param>
    public static ShopDeal Purchase(ComponentManager componentManager, ItemCatalog itemCatalog, int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount, IPlayerQuery playerQuery, int? stagedGoldEntityId = null)
    {
        var deal = UnpaidPurchase(playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount, stagedGoldEntityId);
        var price = Evaluate(componentManager, itemCatalog, deal, playerQuery).ShopOfferValue;
        return deal with { PlayerOffer = deal.PlayerOffer with { Gold = price } };
    }

    /// <summary>The player sells amount of each stack to the shop for what they are worth together.</summary>
    /// <param name="holderEntityId">Who has the stacks: the player, or their trade column.</param>
    /// <param name="stagedGoldEntityId">The shop's trade column, whose Gold pays what the shop's own can't (ShopDealSide).</param>
    public static ShopDeal Sale(ComponentManager componentManager, ItemCatalog itemCatalog, int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount, IPlayerQuery playerQuery, int? stagedGoldEntityId = null)
    {
        return Paid(componentManager, itemCatalog, UnpaidSale(playerEntityId, shopEntityId, holderEntityId, StacksOf(stackInstanceIds, amount), stagedGoldEntityId), playerQuery);
    }

    /// <summary>The player sells the shop every stack they hold marked as junk that it takes now, for what they are worth together.</summary>
    /// <remarks>
    /// Junk the shop doesn't trade in, or already holds its limit of, or that the player is using, is left out. When the shop can't take all the rest -- its
    /// Gold runs out, or its room -- it takes the longest-held first: each stack that fits whole, passing over any it can't take one
    /// unit of, up to the first it takes only a part of. Junk staged in the trade column isn't held by the player, so it stays there.
    /// </remarks>
    /// <param name="stagedGoldEntityId">The shop's trade column, whose Gold pays what the shop's own can't (ShopDealSide).</param>
    public static JunkSale SaleOfJunk(ComponentManager componentManager, ItemCatalog itemCatalog, int playerEntityId, int shopEntityId, IPlayerQuery playerQuery, int? stagedGoldEntityId = null)
    {
        var junk = JunkOf(componentManager, playerEntityId);
        junk.RemoveAll(stack => RefusalOf([Whole(stack)]) is ShopDealRefusal.NotAShop or ShopDealRefusal.StackMissing or ShopDealRefusal.NotAccepted or ShopDealRefusal.StackInUse or ShopDealRefusal.ShopStockFull);

        var sold = junk.ConvertAll(Whole);
        if (sold.Count > 0 && RefusalOf(sold) != ShopDealRefusal.None)
        {
            sold = MostTaken(componentManager, itemCatalog, SaleOf([]), junk, playerQuery);
        }

        return new JunkSale(Paid(componentManager, itemCatalog, SaleOf(sold), playerQuery));

        static ShopDealStack Whole(InventoryItemStackComponent stack) => new(stack.StackInstanceId, TransferAmount.Whole);

        ShopDeal SaleOf(IReadOnlyList<ShopDealStack> stacks) => UnpaidSale(playerEntityId, shopEntityId, playerEntityId, stacks, stagedGoldEntityId);

        ShopDealRefusal RefusalOf(IReadOnlyList<ShopDealStack> stacks) => SaleRefusal(componentManager, itemCatalog, SaleOf(stacks), playerQuery);
    }

    /// <summary>What unpaidSale's shop has the Gold and the room to take of stacks, each of which it takes alone, in order: each whole while it can, and a part of the first that only fits in part, which ends it.</summary>
    /// <remarks>
    /// Keeps what each item sold so far comes to instead of valuing the whole deal again for each stack, which took 16 ms for 200 stacks.
    /// It prices as ValueSide does -- same-item units together, by the first of them -- so the deal rule accepts exactly what this takes.
    /// </remarks>
    private static List<ShopDealStack> MostTaken(ComponentManager componentManager, ItemCatalog itemCatalog, ShopDeal unpaidSale, List<InventoryItemStackComponent> stacks, IPlayerQuery playerQuery)
    {
        var taken = new List<ShopDealStack>();
        if (!TryGetShop(componentManager, in unpaidSale, out var shop))
        {
            return taken;
        }

        var goldLeft = GoldOf(componentManager, unpaidSale.ShopEntityId, unpaidSale.ShopOffer.StagedGoldEntityId);
        var soldItems = new Dictionary<Guid, SoldItem>();
        foreach (var stack in stacks)
        {
            if (!InventoryCapacity.HasRoomForNewStacks(componentManager, unpaidSale.ShopEntityId, playerQuery, taken.Count + 1))
            {
                break;
            }

            if (!InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out var item))
            {
                continue;
            }

            if (!soldItems.TryGetValue(item.Id, out var sold))
            {
                sold = new SoldItem(item, ShopStockOf(componentManager, in unpaidSale, item.Id), ShopStockPricing.GetPreferredStockLevel(componentManager, unpaidSale.ShopEntityId, item.Id), Quantity: 0, Price: 0);
            }

            var limit = FindLimit(stack.Quantity, amount => PriceWith(amount.UnitsOf(stack.Quantity)) - sold.Price <= goldLeft ? ShopDealRefusal.None : ShopDealRefusal.GoldMissing);
            if (limit.Quantity == 0)
            {
                continue;
            }

            var price = PriceWith(limit.Quantity);
            goldLeft -= price - sold.Price;
            soldItems[item.Id] = sold with { Quantity = sold.Quantity + limit.Quantity, Price = price };
            taken.Add(new ShopDealStack(stack.StackInstanceId, TransferAmount.Exactly(limit.Quantity)));
            if (limit.Quantity < stack.Quantity)
            {
                break;
            }

            int PriceWith(int moreUnits) => ShopStockPricing.ComputeBulkSellPrice(sold.ShopStock, sold.PreferredStockLevel, shop, sold.Item, sold.Quantity + moreUnits);
        }

        return taken;
    }

    /// <summary>The units of one item MostTaken has sold so far, and what they come to together.</summary>
    private readonly record struct SoldItem(ItemDefinition Item, int ShopStock, byte PreferredStockLevel, int Quantity, int Price);

    /// <summary>The stacks entityId holds marked as junk, the longest-held first.</summary>
    private static List<InventoryItemStackComponent> JunkOf(ComponentManager componentManager, int entityId)
    {
        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(componentManager.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
        stacks.RemoveAll(static stack => !stack.IsJunk);
        stacks.Sort(static (first, second) => (first.AcquiredSequence, first.StackInstanceId).CompareTo((second.AcquiredSequence, second.StackInstanceId)));
        return stacks;
    }

    /// <summary>unpaidSale with the shop putting in the Gold the player's stacks are worth.</summary>
    private static ShopDeal Paid(ComponentManager componentManager, ItemCatalog itemCatalog, ShopDeal unpaidSale, IPlayerQuery playerQuery)
    {
        var price = Evaluate(componentManager, itemCatalog, unpaidSale, playerQuery).PlayerOfferValue;
        return unpaidSale with { ShopOffer = unpaidSale.ShopOffer with { Gold = price } };
    }

    /// <summary>Why Purchase's deal can't complete now, or None: what Evaluate answers for it, valuing the stacks once instead of once for the price and again for the refusal.</summary>
    public static ShopDealRefusal PurchaseRefusal(ComponentManager componentManager, ItemCatalog itemCatalog, int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount, IPlayerQuery playerQuery, int? stagedGoldEntityId = null)
    {
        var valuation = Evaluate(componentManager, itemCatalog, UnpaidPurchase(playerEntityId, shopEntityId, holderEntityId, stackInstanceIds, amount, stagedGoldEntityId), playerQuery);
        return RefusalOncePaid(componentManager, valuation.Refusal, playerEntityId, stagedGoldEntityId, valuation.ShopOfferValue);
    }

    /// <summary>Why Sale's deal can't complete now, or None; see PurchaseRefusal.</summary>
    public static ShopDealRefusal SaleRefusal(ComponentManager componentManager, ItemCatalog itemCatalog, int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount, IPlayerQuery playerQuery, int? stagedGoldEntityId = null)
    {
        return SaleRefusal(componentManager, itemCatalog, UnpaidSale(playerEntityId, shopEntityId, holderEntityId, StacksOf(stackInstanceIds, amount), stagedGoldEntityId), playerQuery);
    }

    private static ShopDealRefusal SaleRefusal(ComponentManager componentManager, ItemCatalog itemCatalog, in ShopDeal unpaidSale, IPlayerQuery playerQuery)
    {
        var valuation = Evaluate(componentManager, itemCatalog, in unpaidSale, playerQuery);
        return RefusalOncePaid(componentManager, valuation.Refusal, unpaidSale.ShopEntityId, unpaidSale.ShopOffer.StagedGoldEntityId, valuation.PlayerOfferValue);
    }

    /// <summary>An unpaid deal's refusal with its price put in: the payer must have it, and paying it is what answers OfferTooLow.</summary>
    private static ShopDealRefusal RefusalOncePaid(ComponentManager componentManager, ShopDealRefusal unpaidRefusal, int payerEntityId, int? stagedGoldEntityId, int price)
    {
        if (unpaidRefusal is not (ShopDealRefusal.None or ShopDealRefusal.OfferTooLow))
        {
            return unpaidRefusal;
        }

        return GoldOf(componentManager, payerEntityId, stagedGoldEntityId) < price ? ShopDealRefusal.GoldMissing : ShopDealRefusal.None;
    }

    private static ShopDeal UnpaidPurchase(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<uint> stackInstanceIds, TransferAmount amount, int? stagedGoldEntityId) =>
        new(playerEntityId, shopEntityId, new ShopDealSide(playerEntityId, [], 0, stagedGoldEntityId), new ShopDealSide(holderEntityId, StacksOf(stackInstanceIds, amount), 0));

    private static ShopDeal UnpaidSale(int playerEntityId, int shopEntityId, int holderEntityId, IReadOnlyList<ShopDealStack> stacks, int? stagedGoldEntityId) =>
        new(playerEntityId, shopEntityId, new ShopDealSide(holderEntityId, stacks, 0), new ShopDealSide(shopEntityId, [], 0, stagedGoldEntityId));

    private static ShopDealStack[] StacksOf(IReadOnlyList<uint> stackInstanceIds, TransferAmount amount)
    {
        var stacks = new ShopDealStack[stackInstanceIds.Count];
        for (var index = 0; index < stacks.Length; index++)
        {
            stacks[index] = new ShopDealStack(stackInstanceIds[index], amount);
        }

        return stacks;
    }

    /// <summary>The most units a deal takes from each of its stacks, the largest holding largestHeldQuantity, found by asking refusalOf (the deal rule) -- never by dividing by a price, since each unit has its own.</summary>
    /// <remarks>Relies on a deal that is refused at one amount being refused at every larger one: a larger one only costs its payer more.</remarks>
    public static ShopDealLimit FindLimit(int largestHeldQuantity, Func<TransferAmount, ShopDealRefusal> refusalOf)
    {
        var accepted = 0;
        var refused = largestHeldQuantity + 1;
        var refusal = ShopDealRefusal.None;
        while (refused - accepted > 1)
        {
            var tried = accepted + (refused - accepted) / 2;
            var triedRefusal = refusalOf(TransferAmount.Exactly(tried));
            if (triedRefusal == ShopDealRefusal.None)
            {
                accepted = tried;
            }
            else
            {
                refused = tried;
                refusal = triedRefusal;
            }
        }

        return new ShopDealLimit(accepted, refusal);
    }

    /// <summary>What each offer is worth now, and why the deal can't complete, or None.</summary>
    public static ShopDealValuation Evaluate(ComponentManager componentManager, ItemCatalog itemCatalog, in ShopDeal deal, IPlayerQuery playerQuery)
    {
        if (!TryGetShop(componentManager, in deal, out var shop))
        {
            return new ShopDealValuation(0, 0, ShopDealRefusal.NotAShop);
        }

        var playerItems = ValueSide(componentManager, itemCatalog, in deal, shop, deal.PlayerOffer, isShopSide: false, out var refusal);
        var shopItems = ValueSide(componentManager, itemCatalog, in deal, shop, deal.ShopOffer, isShopSide: true, out var shopSideRefusal);
        var valuation = new ShopDealValuation(playerItems + deal.PlayerOffer.Gold, shopItems + deal.ShopOffer.Gold, ShopDealRefusal.None);

        if (refusal == ShopDealRefusal.None)
        {
            refusal = shopSideRefusal;
        }

        if (refusal == ShopDealRefusal.None &&
            (!InventoryCapacity.HasRoomForNewStacks(componentManager, deal.ShopEntityId, playerQuery, deal.PlayerOffer.Stacks.Count) ||
             !InventoryCapacity.HasRoomForNewStacks(componentManager, deal.PlayerEntityId, playerQuery, deal.ShopOffer.Stacks.Count)))
        {
            refusal = ShopDealRefusal.NoRoom;
        }

        if (refusal == ShopDealRefusal.None && (GoldOf(componentManager, deal.PlayerOffer.HolderEntityId, deal.PlayerOffer.StagedGoldEntityId) < deal.PlayerOffer.Gold || GoldOf(componentManager, deal.ShopOffer.HolderEntityId, deal.ShopOffer.StagedGoldEntityId) < deal.ShopOffer.Gold))
        {
            refusal = ShopDealRefusal.GoldMissing;
        }

        if (refusal == ShopDealRefusal.None && valuation.PlayerOfferValue < valuation.ShopOfferValue)
        {
            refusal = ShopDealRefusal.OfferTooLow;
        }

        return valuation with { Refusal = refusal };
    }

    /// <summary>deal's shop at the multipliers its player trades at, Charisma included.</summary>
    private static bool TryGetShop(ComponentManager componentManager, in ShopDeal deal, out ShopComponent shop)
    {
        if (!TradingShops.TryGetTrading(componentManager, deal.ShopEntityId, out shop))
        {
            return false;
        }

        shop = ShopMarginPricing.ResolveEffectiveShop(componentManager, shop, deal.PlayerEntityId);
        return true;
    }

    /// <summary>Completes deal: the stacks, each as much of it as its side offers, and the Gold of each side move to the other, or, when anything refuses it, nothing does.</summary>
    /// <returns>What each offer was worth as it completed, with Refusal None; otherwise why not.</returns>
    public static ShopDealValuation TryComplete(ComponentManager componentManager, ItemCatalog itemCatalog, in ShopDeal deal, IPlayerQuery playerQuery)
    {
        var valuation = Evaluate(componentManager, itemCatalog, in deal, playerQuery);
        if (valuation.Refusal != ShopDealRefusal.None)
        {
            return valuation;
        }

        foreach (var offered in deal.PlayerOffer.Stacks)
        {
            InventoryActions.MoveUnits(componentManager, itemCatalog, deal.PlayerOffer.HolderEntityId, deal.ShopEntityId, offered.StackInstanceId, offered.Amount, playerQuery);
        }

        foreach (var offered in deal.ShopOffer.Stacks)
        {
            InventoryActions.MoveUnits(componentManager, itemCatalog, deal.ShopOffer.HolderEntityId, deal.PlayerEntityId, offered.StackInstanceId, offered.Amount, playerQuery);
        }

        Pay(componentManager, deal.PlayerOffer, deal.ShopEntityId);
        Pay(componentManager, deal.ShopOffer, deal.PlayerEntityId);
        return valuation;
    }

    /// <summary>Moves a side's Gold to receiverEntityId: the holder's own first, then what is still owed from its trade column.</summary>
    private static void Pay(ComponentManager componentManager, in ShopDealSide side, int receiverEntityId)
    {
        var paidByHolder = Math.Min(side.Gold, GoldOf(componentManager, side.HolderEntityId, stagedGoldEntityId: null));
        CurrencyActions.TryTransfer(componentManager, side.HolderEntityId, receiverEntityId, CurrencyType.Gold, paidByHolder);
        if (side.StagedGoldEntityId is { } stagedGoldEntityId)
        {
            CurrencyActions.TryTransfer(componentManager, stagedGoldEntityId, receiverEntityId, CurrencyType.Gold, side.Gold - paidByHolder);
        }
    }

    /// <summary>What side's stacks are worth at the shop's price -- what it charges for its own (isShopSide), else what it pays -- and the first thing about them that refuses the deal.</summary>
    /// <remarks>
    /// Every stack that is there is priced, refused or not, so what an offer is worth shows even while the deal can't go
    /// ahead. Same-item stacks are priced together, once, at the first of them: bulk prices cross bands, so pricing each
    /// alone would price every one against the same starting stock.
    /// </remarks>
    private static int ValueSide(ComponentManager componentManager, ItemCatalog itemCatalog, in ShopDeal deal, ShopComponent shop, ShopDealSide side, bool isShopSide, out ShopDealRefusal refusal)
    {
        refusal = ShopDealRefusal.None;
        if (side.Stacks.Count == 0)
        {
            return 0;
        }

        var stacks = componentManager.GetMultiPool<InventoryItemStackComponent>();
        var items = new ItemDefinition?[side.Stacks.Count];
        var unpricedQuantities = new Dictionary<Guid, int>();
        for (var index = 0; index < items.Length; index++)
        {
            var offered = side.Stacks[index];
            if (TryResolve(stacks, itemCatalog, side.HolderEntityId, offered.StackInstanceId, out var stack, out var resolvedItem))
            {
                items[index] = resolvedItem;
                unpricedQuantities[resolvedItem.Id] = unpricedQuantities.GetValueOrDefault(resolvedItem.Id) + offered.Amount.UnitsOf(stack.Quantity);
            }
        }

        var total = 0;
        var stacksInUse = InventoryQueries.StacksInUseBy(componentManager, side.HolderEntityId);
        for (var index = 0; index < items.Length; index++)
        {
            if (items[index] is not { } item)
            {
                RefuseFirst(ref refusal, ShopDealRefusal.StackMissing);
                continue;
            }

            if (!ShopActions.CanTrade(shop, item))
            {
                RefuseFirst(ref refusal, ShopDealRefusal.NotAccepted);
            }

            if (stacksInUse.Contains(side.Stacks[index].StackInstanceId))
            {
                RefuseFirst(ref refusal, ShopDealRefusal.StackInUse);
            }

            if (!unpricedQuantities.Remove(item.Id, out var quantity))
            {
                continue;
            }

            var stock = ShopStockOf(componentManager, in deal, item.Id);
            if (!isShopSide)
            {
                RefuseFirst(ref refusal, SaleRefusalOf(shop, item, stock));
            }

            var preferredStockLevel = ShopStockPricing.GetPreferredStockLevel(componentManager, deal.ShopEntityId, item.Id);
            total += isShopSide
                ? ShopStockPricing.ComputeBulkBuyPrice(stock, preferredStockLevel, shop, item, quantity)
                : ShopStockPricing.ComputeBulkSellPrice(stock, preferredStockLevel, shop, item, quantity);
        }

        return total;
    }

    private static void RefuseFirst(ref ShopDealRefusal refusal, ShopDealRefusal reason)
    {
        if (refusal == ShopDealRefusal.None)
        {
            refusal = reason;
        }
    }

    private static int ShopStockOf(ComponentManager componentManager, in ShopDeal deal, Guid itemDefinitionId) =>
        ShopStockOf(componentManager, deal.ShopEntityId, deal.ShopOffer.HolderEntityId, itemDefinitionId);

    /// <summary>How many of itemDefinitionId the shop has: its own stacks, and those staged in its trade column, which are still its own until the trade completes.</summary>
    /// <param name="shopOfferEntityId">The shop's trade column; the shop itself, or null, when nothing is traded through one.</param>
    public static int ShopStockOf(ComponentManager componentManager, int shopEntityId, int? shopOfferEntityId, Guid itemDefinitionId)
    {
        var stock = ShopStockPricing.GetTotalStock(componentManager, shopEntityId, itemDefinitionId);
        if (shopOfferEntityId is { } offerEntityId && offerEntityId != shopEntityId)
        {
            stock += ShopStockPricing.GetTotalStock(componentManager, offerEntityId, itemDefinitionId);
        }

        return stock;
    }

    /// <summary>Why a shop holding shopStock of item takes no more of it whatever the price, or None.</summary>
    public static ShopDealRefusal SaleRefusalOf(ShopComponent shop, ItemDefinition item, int shopStock)
    {
        if (!ShopActions.CanTrade(shop, item))
        {
            return ShopDealRefusal.NotAccepted;
        }

        return shopStock >= (item.MaximumShopStock ?? ShopStockPricing.DefaultMaximumShopStock) ? ShopDealRefusal.ShopStockFull : ShopDealRefusal.None;
    }

    private static bool TryResolve(MultiComponentPool<InventoryItemStackComponent> stacks, ItemCatalog itemCatalog, int holderEntityId, uint stackInstanceId, out InventoryItemStackComponent stack, [MaybeNullWhen(false)] out ItemDefinition item)
    {
        item = null;
        return InventoryQueries.TryFindByStackInstanceId(stacks, holderEntityId, stackInstanceId, out stack) &&
               InventoryQueries.TryResolveEffectiveItem(itemCatalog, in stack, out item);
    }

    /// <summary>The Gold entityId can pay with: its own, and what it has staged in its trade column, if it has one.</summary>
    private static int GoldOf(ComponentManager componentManager, int entityId, int? stagedGoldEntityId)
    {
        var currencies = componentManager.GetPackedPool<CurrencyComponent>();
        var gold = currencies.TryGetReadonly(entityId, out var own) ? own.Gold : 0;
        return stagedGoldEntityId is { } columnEntityId && currencies.TryGetReadonly(columnEntityId, out var staged) ? gold + staged.Gold : gold;
    }
}
