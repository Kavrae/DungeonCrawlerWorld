using Engine.ECS.Components;
using Engine.Events;
using Engine.Tags;
using Game.Floors;
using Game.Modules.Currency;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Game.Tags;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.Inventory;

namespace Tests.Presentation;

/// <summary>Why a drag between two inventories is refused, in the words the cursor shows.</summary>
[TestClass]
public sealed class TransferRefusalReasonTests
{
    private const int PlayerEntityId = 1;
    private const int ShopEntityId = 2;
    private const int TradePlayerEntityId = 3;
    private const int TradeShopEntityId = 4;
    private const int ChestEntityId = 5;

    private readonly ComponentManager _componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
    private readonly MapViewState _mapViewState = new() { OpenShopEntityId = ShopEntityId, ReservedEntityIds = new ReservedEntityIds(TradePlayerEntityId, TradeShopEntityId) };
    private readonly Guid _tradedItemId = Guid.NewGuid();
    private readonly Guid _untradedItemId = Guid.NewGuid();
    private readonly Guid _playerLockedItemId = Guid.NewGuid();
    private readonly InventoryTransferDropHandler _handler;

    public TransferRefusalReasonTests()
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(_tradedItemId, "Traded", null, "t", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10));
        itemCatalog.Register(new ItemDefinition(_untradedItemId, "Untraded", null, "u", Color.White, Tags: [], Effects: [], GoldValue: 10));
        itemCatalog.Register(new ItemDefinition(_playerLockedItemId, "Locked", null, "l", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10, CanTrade: false));
        _componentManager.Merge(ShopEntityId, new ShopComponent(acceptedItems: GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1f, sellMultiplier: 1f));
        SetGold(PlayerEntityId, 1000);
        SetGold(ShopEntityId, 1000);

        var playerQuery = new TestPlayerQuery(PlayerEntityId);
        var inventoryView = new InventoryView(_componentManager, itemCatalog, playerQuery);
        var shopView = new ShopView(_componentManager);
        var currencyView = new CurrencyView(_componentManager);
        var shopCommands = new ShopCommands(_componentManager, itemCatalog, new EventBus(), playerQuery);
        _handler = new InventoryTransferDropHandler(
            _mapViewState, shopView, currencyView, inventoryView,
            new StackMoves(itemCatalog, inventoryView, shopView, new InventoryCommands(_componentManager, itemCatalog, playerQuery), shopCommands),
            new CurrencyMoves(currencyView, new CurrencyCommands(_componentManager), shopCommands), playerQuery, new TestAmountPrompt());
    }

    private void SetGold(int entityId, int gold)
    {
        var currencies = _componentManager.GetPackedPool<CurrencyComponent>();
        if (!currencies.Has(entityId))
        {
            _componentManager.Merge(entityId, new CurrencyComponent(gold: gold, credits: 0));
            return;
        }

        using var currency = currencies.Write(entityId);
        currency.Value.Gold = gold;
    }

    private DragPayload Stack(int holderEntityId, Guid itemId, ushort quantity = 1) =>
        new(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: InventoryActions.AddItem(_componentManager, holderEntityId, itemId, quantity), OriginEntityId: holderEntityId);

    private string? ReasonOver(int destinationEntityId, DragPayload drag) => _handler.DropRefusalReasonAt(drag, new InventoryDropTarget(destinationEntityId), Point.Zero);

    [TestMethod]
    [DataRow(ShopEntityId)]
    [DataRow(TradePlayerEntityId)]
    [DataRow(ChestEntityId)]
    public void WhatNeverLeavesThePlayer_IsPlayerLocked_WhereverItIsHeld(int destinationEntityId) =>
        Assert.AreEqual(DropRefusalText.PlayerLocked, ReasonOver(destinationEntityId, Stack(PlayerEntityId, _playerLockedItemId)));

    [TestMethod]
    [DataRow(ShopEntityId)]
    [DataRow(TradePlayerEntityId)]
    public void WhatTheShopDoesNotTradeIn_ItWontTake(int destinationEntityId)
    {
        Assert.AreEqual(DropRefusalText.ShopWontTakeThis, ReasonOver(destinationEntityId, Stack(PlayerEntityId, _untradedItemId)));
        Assert.IsNull(ReasonOver(destinationEntityId, Stack(PlayerEntityId, _tradedItemId)));
    }

    [TestMethod]
    public void TheSideShortOfGold_IsNamed_AndTheReasonFollowsTheGoldMidDrag()
    {
        var purchase = Stack(ShopEntityId, _tradedItemId);
        Assert.IsNull(ReasonOver(PlayerEntityId, purchase));
        SetGold(PlayerEntityId, 0);
        Assert.AreEqual(DropRefusalText.NotEnoughGold, ReasonOver(PlayerEntityId, purchase));

        var sale = Stack(PlayerEntityId, _tradedItemId);
        SetGold(ShopEntityId, 0);
        Assert.AreEqual(DropRefusalText.ShopLacksTheGold, ReasonOver(ShopEntityId, sale));
    }

    [TestMethod]
    public void AFullChest_HasNoRoom()
    {
        var drag = Stack(PlayerEntityId, _tradedItemId);
        Assert.IsNull(ReasonOver(ChestEntityId, drag));
        for (var added = 0; added < InventoryCapacity.MaxNonPlayerStackCount; added++)
        {
            InventoryActions.AddItem(_componentManager, ChestEntityId, Guid.NewGuid(), quantity: 1);
        }

        Assert.AreEqual(DropRefusalText.NoRoom, ReasonOver(ChestEntityId, drag));
    }

    [TestMethod]
    public void TheOtherSidesTradeColumn_IsTheWrongOne()
    {
        var gold = new DragPayload(DragPayloadOrigin.Currency, CurrencyType: CurrencyType.Gold, OriginEntityId: PlayerEntityId);

        Assert.AreEqual(DropRefusalText.WrongTradeColumn, ReasonOver(TradeShopEntityId, Stack(PlayerEntityId, _tradedItemId)));
        Assert.AreEqual(DropRefusalText.WrongTradeColumn, ReasonOver(TradeShopEntityId, gold));
        Assert.AreEqual(DropRefusalText.WrongTradeColumn, ReasonOver(TradePlayerEntityId, Stack(ShopEntityId, _tradedItemId)));
    }

    [TestMethod]
    public void WhereNothingTakesADrop_ItemsAndCurrencyCantGo_ButABindingIsLetGoOf()
    {
        var stack = Stack(PlayerEntityId, _tradedItemId);
        Assert.AreEqual(DropRefusalText.CantGoHere, _handler.DropRefusalReasonAt(stack, null, Point.Zero));
        Assert.AreEqual(DropRefusalText.CantGoHere, _handler.DropRefusalReasonAt(new DragPayload(DragPayloadOrigin.Currency, CurrencyType: CurrencyType.Gold, OriginEntityId: PlayerEntityId), null, Point.Zero));
        Assert.IsNull(_handler.DropRefusalReasonAt(new DragPayload(DragPayloadOrigin.HotbarSlot, ItemStackInstanceId: stack.ItemStackInstanceId, OriginSlot: Game.Modules.Actions.HotkeySlot.Slot1), null, Point.Zero));
    }

    [TestMethod]
    [DataRow(ShopEntityId)]
    [DataRow(TradePlayerEntityId)]
    [DataRow(ChestEntityId)]
    public void AStackThatComesIntoUseMidDrag_IsInUse_WhereverItIsHeld(int destinationEntityId)
    {
        var drag = Stack(PlayerEntityId, _tradedItemId, quantity: 3);
        Assert.IsNull(ReasonOver(destinationEntityId, drag));

        _componentManager.Merge(PlayerEntityId, new Game.Modules.Inventory.Components.PendingItemActivationComponent(drag.ItemStackInstanceId!.Value, default));
        Assert.AreEqual(DropRefusalText.InUse, ReasonOver(destinationEntityId, drag));

        _componentManager.GetPackedPool<Game.Modules.Inventory.Components.PendingItemActivationComponent>().Remove(PlayerEntityId);
        Assert.IsNull(ReasonOver(destinationEntityId, drag));
    }

    [TestMethod]
    [DataRow(ChestEntityId, DropRefusalText.TakeItFirst)]
    [DataRow(TradePlayerEntityId, DropRefusalText.TakeItFirst)]
    [DataRow(ShopEntityId, DropRefusalText.BuyItFirst)]
    [DataRow(TradeShopEntityId, DropRefusalText.BuyItFirst)]
    public void APartHeldOverTheInventoryItCameFrom_IsNotSplitOffThere_UnlessItIsThePlayers(int holderEntityId, string reason)
    {
        var whole = Stack(holderEntityId, _tradedItemId, quantity: 4);
        var half = whole with { Amount = TransferAmount.Half };

        Assert.IsNull(ReasonOver(holderEntityId, whole));
        Assert.AreEqual(reason, ReasonOver(holderEntityId, half));
        Assert.AreEqual(reason, ReasonOver(holderEntityId, whole with { AsksForAmount = true }));
        Assert.IsNull(_handler.DropRefusalReasonAt(half, new InventoryDropTarget(holderEntityId, half.ItemStackInstanceId), Point.Zero), "Back on its own cell it is only let go of.");
        Assert.IsNull(ReasonOver(PlayerEntityId, Stack(PlayerEntityId, _tradedItemId, quantity: 4) with { Amount = TransferAmount.Half }));
    }

    [TestMethod]
    public void PartsOfSeveralStacks_AreSplitOneStackAtATime()
    {
        var first = Stack(PlayerEntityId, _tradedItemId, quantity: 4).ItemStackInstanceId!.Value;
        var second = Stack(PlayerEntityId, _untradedItemId, quantity: 4).ItemStackInstanceId!.Value;
        var several = new DragPayload(DragPayloadOrigin.InventoryCell, OriginEntityId: PlayerEntityId, SeveralStacks: new DraggedStacks(new ItemStackInstanceIds([first, second]), first));

        Assert.IsNull(ReasonOver(PlayerEntityId, several));
        Assert.AreEqual(DropRefusalText.OneStackAtATime, ReasonOver(PlayerEntityId, several with { Amount = TransferAmount.Half }));
        Assert.IsNull(_handler.DropRefusalReasonAt(several with { Amount = TransferAmount.Half }, new InventoryDropTarget(PlayerEntityId, second), Point.Zero));
    }

    [TestMethod]
    public void TheShopsOwnCurrency_IsNotForSale() =>
        Assert.AreEqual(DropRefusalText.NotForSale, ReasonOver(PlayerEntityId, new DragPayload(DragPayloadOrigin.Currency, CurrencyType: CurrencyType.Gold, OriginEntityId: ShopEntityId)));

    [TestMethod]
    public void EveryRefusalOfTheGame_HasWords()
    {
        foreach (var refusal in Enum.GetValues<Game.Modules.ItemPiles.ItemDropRefusal>())
        {
            Assert.AreEqual(refusal == Game.Modules.ItemPiles.ItemDropRefusal.None, string.IsNullOrEmpty(DropRefusalText.Of(refusal)), $"{refusal}");
        }

        foreach (var refusal in Enum.GetValues<MoveAwayRefusal>())
        {
            Assert.AreEqual(refusal == MoveAwayRefusal.None, string.IsNullOrEmpty(DropRefusalText.Of(refusal)), $"{refusal}");
        }

        foreach (var refusal in Enum.GetValues<ShopDealRefusal>())
        {
            Assert.AreEqual(refusal == ShopDealRefusal.None, string.IsNullOrEmpty(DropRefusalText.Of(refusal, DropRefusalText.NotEnoughGold)), $"{refusal}");
        }

        foreach (var refusal in Enum.GetValues<Game.Modules.Containers.ContainerAccessRefusal>())
        {
            Assert.AreEqual(refusal == Game.Modules.Containers.ContainerAccessRefusal.None, string.IsNullOrEmpty(DropRefusalText.Of(refusal)), $"{refusal}");
        }
    }
}
