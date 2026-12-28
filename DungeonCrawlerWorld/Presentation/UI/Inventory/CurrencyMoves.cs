using Engine.Math;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Modules.Shops;
using Game.Views;

namespace Presentation.UI.Inventory;

/// <summary>Makes the StackMove for each way one currency changes hands: given or taken, staged in a trade, or put down.</summary>
/// <remarks>What StackMoves is for items: the currency row's menu and a currency drag both build theirs here. Currency has no limit but what is held.</remarks>
public sealed class CurrencyMoves(CurrencyView currencyView, CurrencyCommands currencyCommands, ShopCommands shopCommands)
{
    /// <summary>Given or taken outright. Gold given to a shop is announced as a trade that got nothing back (ShopCommands.TryGiveCurrencyToShop).</summary>
    public StackMove Transfer(string verb, int sourceEntityId, int destinationEntityId, CurrencyType currencyType) =>
        MoveOf(verb, sourceEntityId, currencyType, amount => shopCommands.TryGiveCurrencyToShop(sourceEntityId, destinationEntityId, currencyType, amount));

    /// <summary>From its owner into their trade column.</summary>
    public StackMove AddToTrade(int sourceEntityId, int destinationEntityId, CurrencyType currencyType) =>
        MoveOf(StackMoves.AddToTradeVerb, sourceEntityId, currencyType, amount => currencyCommands.MoveCurrency(sourceEntityId, destinationEntityId, currencyType, amount)) with { AcceptLabel = StackMoves.AddToTradeAcceptLabel };

    /// <summary>From a trade column back to its owner.</summary>
    public StackMove RemoveFromTrade(int sourceEntityId, int destinationEntityId, CurrencyType currencyType) =>
        MoveOf(StackMoves.RemoveFromTradeVerb, sourceEntityId, currencyType, amount => currencyCommands.MoveCurrency(sourceEntityId, destinationEntityId, currencyType, amount)) with { AcceptLabel = StackMoves.RemoveFromTradeAcceptLabel };

    /// <summary>The player's own currency put down, armed as its own drag is (IPlayerItemDrops).</summary>
    public StackMove Drop(IPlayerItemDrops playerItemDrops, int playerEntityId, CurrencyType currencyType)
    {
        var move = MoveOf(DropCursorText.DropText, playerEntityId, currencyType, amount => playerItemDrops.ArmDrop(ItemDrop.OfCurrency(currencyType, amount)));
        return playerItemDrops.CanArmDrop(ItemDrop.OfCurrency(currencyType, TransferAmount.Whole)) ? move : move with { MostQuantity = 0 };
    }

    /// <summary>The player's own currency put down on tile (IPlayerItemDrops.PutDown): onto the ground, into the container there, or into a trade with the shop there.</summary>
    public StackMove PutDown(IPlayerItemDrops playerItemDrops, int playerEntityId, CurrencyType currencyType, Vector3Int tile, string verb) =>
        MoveOf(verb, playerEntityId, currencyType, amount => playerItemDrops.PutDown(ItemDrop.OfCurrency(currencyType, amount), tile));

    private StackMove MoveOf(string verb, int holderEntityId, CurrencyType currencyType, Action<TransferAmount> move)
    {
        var heldAmount = AmountHeldBy(holderEntityId, currencyType);
        return new StackMove(currencyType.ToString(), verb, [heldAmount], heldAmount, move) { NothingMovesReason = DropRefusalText.NothingToMove };
    }

    /// <summary>How much of a currency entityId holds.</summary>
    public int AmountHeldBy(int entityId, CurrencyType currencyType) =>
        currencyView.TryGetCurrency(entityId, out var currency) ? currency.AmountOf(currencyType) : 0;
}
