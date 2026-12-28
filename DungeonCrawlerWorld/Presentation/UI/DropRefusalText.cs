using Game.Modules.Containers;
using Game.Modules.ItemPiles;
using Game.Modules.Shops;
using Presentation.Input.DragDrop;

namespace Presentation.UI;

/// <summary>What the cursor says when something can't be dropped, moved or selected: every reason, in a few words.</summary>
/// <remarks>Whatever refuses gives the reason (StackMove, HotbarContent, IPlayerItemDrops); these are only the words.</remarks>
public static class DropRefusalText
{
    public const string PlayerLocked = "Player locked";

    public const string ShopWontTakeThis = "Shop won't take this";

    public const string ShopWantsNoMore = "Shop wants no more";

    public const string ShopLacksTheGold = "Shop lacks the Gold";

    public const string NotEnoughGold = "Not enough Gold";

    public const string NotForSale = "Not for sale";

    public const string NoRoom = "No room";

    public const string StackIsFull = "Stack is full";

    public const string InUse = "In use";

    public const string NothingToMove = "Nothing to move";

    public const string SlotLocked = "Slot locked";

    public const string HotbarOnly = "Hotbar only";

    public const string WrongTradeColumn = "Wrong trade column";

    public const string BuyItFirst = "Buy it first";

    public const string TakeItFirst = "Take it first";

    public const string CloseTheShopFirst = "Close the shop first";

    public const string UseTheShopWindow = "Use the shop window";

    public const string TooFarAway = "Too far away";

    public const string WrongLayer = "Wrong layer";

    public const string LootReserved = "Loot reserved";

    public const string CantGoHere = "Can't go here";

    public const string CantBeBound = "Can't be bound";

    public const string AttacksOnly = "Attacks only";

    public const string OneStackAtATime = "One stack at a time";

    /// <summary>Why a drop on the map can't go ahead; null for None.</summary>
    public static string? Of(ItemDropRefusal refusal) => refusal switch
    {
        ItemDropRefusal.None => null,
        ItemDropRefusal.DropperDead => "You're dead",
        ItemDropRefusal.NothingToDrop => NothingToMove,
        ItemDropRefusal.CannotTrade => PlayerLocked,
        ItemDropRefusal.StackInUse => InUse,
        ItemDropRefusal.OutOfReach => TooFarAway,
        ItemDropRefusal.IntoShop => UseTheShopWindow,
        ItemDropRefusal.LootReserved => LootReserved,
        ItemDropRefusal.NoRoom => NoRoom,
        ItemDropRefusal.NothingToLandOn => "Wall below",
        ItemDropRefusal.ActionLocked => "Not ready yet",
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, null),
    };

    /// <summary>Why a container's items can't be reached; null for None.</summary>
    public static string? Of(ContainerAccessRefusal refusal) => refusal switch
    {
        ContainerAccessRefusal.None => null,
        ContainerAccessRefusal.OutOfReach => TooFarAway,
        ContainerAccessRefusal.LootReserved => LootReserved,
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, null),
    };

    /// <summary>Why a stack can't leave its inventory, so can't be picked up or selected with others; null for None.</summary>
    public static string? Of(MoveAwayRefusal refusal) => refusal switch
    {
        MoveAwayRefusal.None => null,
        MoveAwayRefusal.CannotLeaveOwner => PlayerLocked,
        MoveAwayRefusal.ShopDoesNotTrade => ShopWontTakeThis,
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, null),
    };

    /// <summary>Why a shop deal can't go ahead; null for None.</summary>
    /// <param name="goldMissing">Which side lacks the Gold: NotEnoughGold for the player, ShopLacksTheGold for the shop.</param>
    public static string? Of(ShopDealRefusal refusal, string goldMissing) => refusal switch
    {
        ShopDealRefusal.None => null,
        ShopDealRefusal.NotAShop => CantGoHere,
        ShopDealRefusal.StackMissing => NothingToMove,
        ShopDealRefusal.NotAccepted => ShopWontTakeThis,
        ShopDealRefusal.StackInUse => InUse,
        ShopDealRefusal.ShopStockFull => ShopWantsNoMore,
        ShopDealRefusal.NoRoom => NoRoom,
        ShopDealRefusal.GoldMissing or ShopDealRefusal.OfferTooLow => goldMissing,
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal, null),
    };
}
