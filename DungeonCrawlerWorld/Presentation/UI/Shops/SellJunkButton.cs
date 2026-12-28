using Game.World;
using Presentation.UI.Content;
using Presentation.UI.Inventory;

namespace Presentation.UI.Shops;

/// <summary>The Inventory window's "Sell junk" button, shown while a shop is open: sells it every junk stack it takes, from every tab, in one deal.</summary>
/// <remarks>
/// Its label, whether it is enabled and its press are all the shop's own answer (ShopCommands.GetJunkSale), kept until the
/// ShopDealInputs it came from change and asked for again by the press.
/// </remarks>
public sealed class SellJunkButton(InventoryServices inventoryServices, MapViewState mapViewState, World world)
{
    private const float Width = 220f;

    internal const string NothingToSellLabel = "Sell junk";

    private ShopDealInputs _inputs;
    private CurrencyRowButtonState _state = new(NothingToSellLabel, IsEnabled: false, IsShown: false);

    public CurrencyRowButton Definition => new(Width, GetState, Press, StacksLargeAmounts: false);

    private CurrencyRowButtonState GetState()
    {
        var inputs = ShopDealInputs.Read(mapViewState, inventoryServices.ShopView, inventoryServices.InventoryView, inventoryServices.CurrencyView, world.PlayerEntityId);
        if (inputs != _inputs)
        {
            _inputs = inputs;
            _state = StateFor(inputs.OpenShopEntityId);
        }

        return _state;
    }

    private CurrencyRowButtonState StateFor(int? openShopEntityId)
    {
        if (openShopEntityId is not { } shopEntityId)
        {
            return new CurrencyRowButtonState(NothingToSellLabel, IsEnabled: false, IsShown: false);
        }

        var sale = inventoryServices.ShopCommands.GetJunkSale(world.PlayerEntityId, shopEntityId);
        return sale.StackCount == 0
            ? new CurrencyRowButtonState(NothingToSellLabel, IsEnabled: false)
            : new CurrencyRowButtonState($"{NothingToSellLabel}: {sale.StackCount} {(sale.StackCount == 1 ? "stack" : "stacks")}, {sale.Gold}G", IsEnabled: true);
    }

    private void Press()
    {
        if (mapViewState.OpenShopEntityId is { } shopEntityId)
        {
            inventoryServices.ShopCommands.TrySellJunkToShop(world.PlayerEntityId, shopEntityId);
        }
    }
}
