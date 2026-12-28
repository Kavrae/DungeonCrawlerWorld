using Game.Views;
using Presentation.UI;

namespace Presentation.Input.DragDrop;

/// <summary>Which things on screen are a shop's, for the player to buy before doing anything else with them.</summary>
internal static class ShopGoods
{
    /// <summary>Whether what holderEntityId holds is a shop's: it is a standing shop, or the shop's trade column.</summary>
    public static bool AreHeldBy(int holderEntityId, ShopView shopView, MapViewState mapViewState) =>
        shopView.IsTradingShop(holderEntityId) || mapViewState.ReservedEntityIds?.TradeOfferShopEntityId == holderEntityId;
}
