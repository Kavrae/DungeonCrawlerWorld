using Microsoft.Xna.Framework;
using Presentation.UI.Actions;
using Presentation.UI.Chrome;
using Presentation.UI.Content;
using Presentation.UI.Trade;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>Where the item windows open beside each other, from their sizes alone.</summary>
[TestClass]
public sealed class ItemWindowPlacementTests
{
    private static readonly Vector2 Inventory = new(968, 455);
    private static readonly Vector2 Trade = new(180, 500);
    private static readonly Vector2 Shop = new(467, 500);

    [TestMethod]
    [DataRow(1600)]
    [DataRow(1920)]
    [DataRow(2560)]
    public void ATradesWindows_SitSideBySide_OnScreen_WithTheirTopsAligned(int screenWidth)
    {
        var row = TradeWindowRow.Plan(new Vector2(screenWidth, 900), Inventory, Trade, Shop);

        Assert.IsGreaterThanOrEqualTo(0f, row.Inventory.X);
        Assert.IsLessThanOrEqualTo(Inventory.X, row.InventoryWidth);
        Assert.AreEqual(row.Inventory.X + row.InventoryWidth + WindowCascadePlacement.Gap, row.Trade.X, 0.01f);
        Assert.AreEqual(row.Trade.X + Trade.X + WindowCascadePlacement.Gap, row.Shop.X, 0.01f);
        Assert.IsLessThanOrEqualTo((float)screenWidth, row.Shop.X + Shop.X);
        Assert.AreEqual(row.Trade.Y, row.Inventory.Y);
        Assert.AreEqual(row.Trade.Y, row.Shop.Y);
    }

    [TestMethod]
    public void ATradeWindow_IsCentred_WhenTheOthersFitAtItsSides()
    {
        var row = TradeWindowRow.Plan(new Vector2(2560, 900), Inventory, Trade, Shop);

        Assert.AreEqual((2560 - Trade.X) / 2f, row.Trade.X);
    }

    [TestMethod]
    public void OnAScreenTooNarrowForAll_TheTradeAndTheShopStayClearOfEachOther()
    {
        var row = TradeWindowRow.Plan(new Vector2(1280, 720), Inventory, Trade, Shop);

        Assert.AreEqual(0f, row.Inventory.X);
        Assert.IsLessThanOrEqualTo(row.Shop.X, row.Trade.X + Trade.X);
        Assert.IsLessThanOrEqualTo(1280f, row.Shop.X + Shop.X);
    }

    [TestMethod]
    public void TheInventory_OpensClearOfTheSidebar()
    {
        Assert.IsGreaterThanOrEqualTo(MenuSidebarChrome.Position.X + HotbarContent.MenuSidebarSize.X, InventoryChrome.WindowPosition.X);
    }

    [TestMethod]
    [DataRow(1000, true)]
    [DataRow(0, false)]
    public void TheActionsWindow_OpensOnTheSideOfTheInventoryWithRoom(int inventoryLeft, bool opensOnTheLeft)
    {
        var inventory = new Rectangle(inventoryLeft, 150, 920, 455);
        var size = new Vector2(920, 455);

        var position = ActionsWindowController.PositionBeside(inventory, size, new Vector2(1920, 1080));

        var expectedLeft = opensOnTheLeft ? inventory.Left - WindowCascadePlacement.Gap - size.X : inventory.Right + WindowCascadePlacement.Gap;
        Assert.AreEqual(new Vector2(expectedLeft, inventory.Top), position);
    }
}
