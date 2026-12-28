using Engine.Math;
using Game.Modules.Containers;
using Game.Modules.ItemPiles;
using Game.Views;
using Presentation.UI.Inventory;

namespace Presentation.UI.Shops;

/// <summary>Opens a shop with what was put down on it already in the player's trade column.</summary>
/// <remarks>
/// The shop opens as a click on it opens it (MapWindow.OpenOrWalkToContainer), and what was put down is added as a drag into the
/// trade column adds it (StackMoves.AddToTrade, CurrencyMoves.AddToTrade), so nothing is sold until the player completes the trade.
/// What is dropped on the shop already open joins the trade under way.
/// </remarks>
public sealed class ShopDrops(IMapViewQuery mapView, MapViewState mapViewState, ActionStateView actionStateView, StackMoves stackMoves, CurrencyMoves currencyMoves, MapWindow mapWindow, PlayerMovementController playerMovement) : IShopDrops
{
    public bool TryFindShopAt(Vector3Int tile, out int shopEntityId) => mapView.FindDropReceiverAt(tile, out shopEntityId) == DropReceiverKind.Shop;

    public bool IsInReach(int shopEntityId) =>
        mapViewState.OpenShopEntityId == shopEntityId || mapView.GetInteraction(shopEntityId).AccessRefusal != ContainerAccessRefusal.OutOfReach;

    public string? WhyNotTaken(ItemDrop drop, int shopEntityId) =>
        mapViewState.OpenShopEntityId is { } openShopEntityId && openShopEntityId != shopEntityId
            ? DropRefusalText.CloseTheShopFirst
            : AddToTrade(drop, shopEntityId).WhyNot(drop.Amount);

    public bool Trade(ItemDrop drop, int shopEntityId, Vector3Int shopTile)
    {
        if (mapViewState.OpenShopEntityId == shopEntityId)
        {
            AddToOpenTrade(drop, shopEntityId, shopTile);
            return true;
        }

        var isOpened = false;
        var isOpenedOrWalkedTo = mapWindow.OpenOrWalkToContainer(shopEntityId, shopTile, onOpened: () =>
        {
            isOpened = true;
            AddToOpenTrade(drop, shopEntityId, shopTile);
        });
        return isOpenedOrWalkedTo || isOpened;
    }

    /// <summary>Adds drop to the open trade, or says why not: what was dropped may have been used, or come into use, on the way.</summary>
    private void AddToOpenTrade(ItemDrop drop, int shopEntityId, Vector3Int shopTile)
    {
        if (mapViewState.OpenShopEntityId != shopEntityId)
        {
            return;
        }

        if ((DropRefusalText.Of(actionStateView.GetDropRefusal(mapView.PlayerEntityId, in drop)) ?? WhyNotTaken(drop, shopEntityId)) is { } refusal)
        {
            playerMovement.Refuse(shopTile, refusal);
            return;
        }

        AddToTrade(drop, shopEntityId).Move(drop.Amount);
    }

    private StackMove AddToTrade(ItemDrop drop, int shopEntityId)
    {
        if (mapViewState.ReservedEntityIds is not { TradeOfferPlayerEntityId: var tradeColumnEntityId })
        {
            return StackMove.Refused(DropRefusalText.CantGoHere);
        }

        return drop.Kind == ItemDropKind.Currency
            ? currencyMoves.AddToTrade(mapView.PlayerEntityId, tradeColumnEntityId, drop.CurrencyType)
            : stackMoves.AddToTrade(mapView.PlayerEntityId, tradeColumnEntityId, shopEntityId, drop.StackInstanceIds ?? new([drop.StackInstanceId]));
    }
}
