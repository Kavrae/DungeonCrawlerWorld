using Engine.ECS.Components;
using Engine.Events;
using Engine.Tags;
using Game.Floors;
using Game.Modules.Currency;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Game.Tags;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.Inventory;
using UIEngine.Input;
using UIEngine.UI.Content;

namespace Tests.Presentation;

/// <summary>What can be picked up at all, and that what the open shop doesn't trade in never reaches the trade window once it is.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ItemPickupRuleTests
{
    private const int PlayerEntityId = 1;
    private const int ShopEntityId = 2;
    private const int TradePlayerEntityId = 3;
    private const int TradeShopEntityId = 4;
    private const int ChestEntityId = 5;
    private const int OtherShopEntityId = 6;

    private static readonly ItemDefinition Traded = Define("Traded", [GameTags.ItemConsumablePotion]);
    private static readonly ItemDefinition Untraded = Define("Not this shop's", []);
    private static readonly ItemDefinition Keepsake = Define("Never leaves its owner", [GameTags.ItemConsumablePotion]) with { CanTrade = false };
    private static readonly ItemDefinition Lootbox = Define("Never leaves or binds", [GameTags.ItemLootbox]) with { CanTrade = false };

    private readonly ComponentManager _components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
    private readonly MapViewState _mapViewState = new() { ReservedEntityIds = new ReservedEntityIds(TradePlayerEntityId, TradeShopEntityId) };
    private readonly ItemPickupRule _rule;
    private readonly StackMoves _stackMoves;
    private readonly InventoryTransferDropHandler _transfer;

    public ItemPickupRuleTests()
    {
        var itemCatalog = new ItemCatalog();
        foreach (var item in new[] { Traded, Untraded, Keepsake, Lootbox })
        {
            itemCatalog.Register(item);
        }

        foreach (var shopEntityId in new[] { ShopEntityId, OtherShopEntityId })
        {
            _components.Merge(shopEntityId, new ShopComponent(acceptedItems: GameplayTagQuery.Any([GameTags.ItemConsumablePotion]), buyMultiplier: 1f, sellMultiplier: 1f));
        }

        var player = new TestPlayerQuery(PlayerEntityId);
        var inventoryView = new InventoryView(_components, itemCatalog, player);
        var shopView = new ShopView(_components);
        var currencyView = new CurrencyView(_components);
        var shopCommands = new ShopCommands(_components, itemCatalog, new EventBus(), player);
        _rule = new ItemPickupRule(_mapViewState, itemCatalog, inventoryView, shopView, player);
        _stackMoves = new StackMoves(itemCatalog, inventoryView, shopView, new InventoryCommands(_components, itemCatalog, player), shopCommands);
        _transfer = new InventoryTransferDropHandler(_mapViewState, shopView, currencyView, inventoryView, _stackMoves, new CurrencyMoves(currencyView, new CurrencyCommands(_components), shopCommands), player, new TestAmountPrompt());
    }

    private static ItemDefinition Define(string name, GameplayTag[] tags) => new(Guid.NewGuid(), name, null, "i", Color.White, Tags: [.. tags], Effects: [], GoldValue: 10);

    private uint Give(int entityId, ItemDefinition item) => InventoryActions.AddItem(_components, entityId, item.Id, quantity: 2);

    private static DragPayload One(int entityId, uint stackInstanceId) => new(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: stackInstanceId, OriginEntityId: entityId, Amount: TransferAmount.Whole);

    private static DragPayload Several(int entityId, params uint[] stackInstanceIds) =>
        new(DragPayloadOrigin.InventoryCell, SeveralStacks: new DraggedStacks(new ItemStackInstanceIds(stackInstanceIds), stackInstanceIds[0]), OriginEntityId: entityId, Amount: TransferAmount.Whole);

    private bool CanPickUp(int entityId, ItemDefinition item) => _rule.AllowsDragStart(One(entityId, Give(entityId, item)));

    [TestMethod]
    public void WithNoShopOpen_AnythingWithSomewhereToGo_IsPickedUp()
    {
        foreach (var item in new[] { Traded, Untraded })
        {
            Assert.IsTrue(CanPickUp(PlayerEntityId, item), item.Name);
            Assert.IsTrue(CanPickUp(ChestEntityId, item), item.Name);
        }

        Assert.IsTrue(CanPickUp(PlayerEntityId, Keepsake), "To bind it.");
        Assert.IsFalse(CanPickUp(ChestEntityId, Keepsake));
    }

    [TestMethod]
    public void WithAShopOpen_WhatItDoesNotTradeIn_IsPickedUpOnlyFromThePlayer()
    {
        _mapViewState.OpenShopEntityId = ShopEntityId;

        Assert.IsTrue(CanPickUp(PlayerEntityId, Traded));
        Assert.IsTrue(CanPickUp(ShopEntityId, Traded));
        Assert.IsTrue(CanPickUp(PlayerEntityId, Untraded));
        Assert.IsFalse(CanPickUp(ShopEntityId, Untraded));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ALootbox_IsNeverPickedUp_AloneOrWithOthers(bool isShopOpen)
    {
        _mapViewState.OpenShopEntityId = isShopOpen ? ShopEntityId : null;
        var lootbox = Give(PlayerEntityId, Lootbox);

        Assert.IsFalse(_rule.AllowsDragStart(One(PlayerEntityId, lootbox)));
        Assert.IsFalse(_rule.AllowsDragStart(Several(PlayerEntityId, Give(PlayerEntityId, Traded), lootbox)));
    }

    [TestMethod]
    public void SeveralStacks_ArePickedUpOnlyWhenEveryOneCanMoveAway()
    {
        var traded = Give(PlayerEntityId, Traded);
        var untraded = Give(PlayerEntityId, Untraded);

        Assert.IsTrue(_rule.AllowsDragStart(Several(PlayerEntityId, traded, untraded)));
        _mapViewState.OpenShopEntityId = ShopEntityId;
        Assert.IsFalse(_rule.AllowsDragStart(Several(PlayerEntityId, traded, untraded)));
    }

    [TestMethod]
    public void AStackInATradeColumn_CanAlwaysBeTakenBack()
    {
        _mapViewState.OpenShopEntityId = ShopEntityId;

        Assert.IsTrue(CanPickUp(TradePlayerEntityId, Untraded));
        Assert.IsTrue(CanPickUp(TradeShopEntityId, Untraded));
    }

    [TestMethod]
    public void TryingToDragWhatIsNotPickedUp_SaysWhyAtTheCursor()
    {
        var cursorText = new CursorTextContent(new PointerState(), TestFonts.Shared);
        var refusalText = new PickupRefusalCursorText(_rule, cursorText);
        var lootbox = Give(PlayerEntityId, Lootbox);

        refusalText.OnDragStartRefused(One(PlayerEntityId, Give(PlayerEntityId, Traded)));
        Assert.AreEqual(string.Empty, cursorText.ShownText);
        refusalText.OnDragStartRefused(One(PlayerEntityId, lootbox));
        Assert.AreEqual(DropRefusalText.PlayerLocked, cursorText.ShownText);

        _mapViewState.OpenShopEntityId = ShopEntityId;
        refusalText.OnDragStartRefused(Several(PlayerEntityId, Give(PlayerEntityId, Traded), Give(PlayerEntityId, Untraded)));
        Assert.AreEqual(DropRefusalText.ShopWontTakeThis, cursorText.ShownText);
    }

    [TestMethod]
    public void AStandingShopsCurrency_IsPickedUpOnlyWhileThatShopIsOpen()
    {
        static DragPayload GoldOf(int entityId) => new(DragPayloadOrigin.Currency, CurrencyType: CurrencyType.Gold, OriginEntityId: entityId);

        Assert.IsFalse(_rule.AllowsDragStart(GoldOf(ShopEntityId)));
        _mapViewState.OpenShopEntityId = ShopEntityId;
        Assert.IsTrue(_rule.AllowsDragStart(GoldOf(ShopEntityId)));
        Assert.IsFalse(_rule.AllowsDragStart(GoldOf(OtherShopEntityId)));
        Assert.IsTrue(_rule.AllowsDragStart(GoldOf(PlayerEntityId)));
    }

    [TestMethod]
    [DataRow(ShopEntityId)]
    [DataRow(TradePlayerEntityId)]
    [DataRow(TradeShopEntityId)]
    public void WhatTheShopDoesNotTradeIn_IsRefusedByItAndBothTradeColumns(int destinationEntityId)
    {
        _mapViewState.OpenShopEntityId = ShopEntityId;
        foreach (var item in new[] { Untraded, Keepsake })
        {
            var stackInstanceId = Give(PlayerEntityId, item);
            var drag = One(PlayerEntityId, stackInstanceId);
            var target = new InventoryDropTarget(destinationEntityId);

            Assert.IsTrue(_rule.AllowsDragStart(drag), item.Name);
            Assert.IsTrue(_transfer.IsDropRefusedAt(drag, target, Point.Zero), item.Name);
            _transfer.TryDrop(drag, target, Point.Zero);
            Assert.IsTrue(Holds(PlayerEntityId, stackInstanceId), item.Name);
        }
    }

    [TestMethod]
    public void AddToTrade_MovesNothing_UnlessTheOpenShopTradesInEveryStack()
    {
        var traded = Give(PlayerEntityId, Traded);
        var untraded = Give(PlayerEntityId, Untraded);

        foreach (var (shopEntityId, stacks) in new (int?, uint[])[] { (ShopEntityId, [untraded]), (ShopEntityId, [traded, untraded]), (null, [traded]) })
        {
            var refused = _stackMoves.AddToTrade(PlayerEntityId, TradePlayerEntityId, shopEntityId, stacks);
            Assert.AreEqual(0, refused.MostQuantity);
            refused.Move(TransferAmount.Whole);
            Assert.IsTrue(Holds(PlayerEntityId, traded));
            Assert.IsTrue(Holds(PlayerEntityId, untraded));
        }

        var allowed = _stackMoves.AddToTrade(PlayerEntityId, TradePlayerEntityId, ShopEntityId, [traded]);
        Assert.AreEqual(2, allowed.MostQuantity);
        allowed.Move(TransferAmount.Whole);
        Assert.IsTrue(Holds(TradePlayerEntityId, traded));
    }

    private bool Holds(int entityId, uint stackInstanceId) =>
        InventoryQueries.TryFindByStackInstanceId(_components.GetMultiPool<InventoryItemStackComponent>(), entityId, stackInstanceId, out _);
}
