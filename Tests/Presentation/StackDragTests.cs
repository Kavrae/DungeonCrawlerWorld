using Engine.ECS.Components;
using Engine.Events;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Currency;
using Game.Modules.Currency.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Shops;
using Game.Modules.Shops.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Game.Floors;
using Presentation.UI.Inventory;
using UIEngine.Input;

namespace Tests.Presentation;

[TestClass]
public sealed class StackDragTests
{
    private const int PlayerEntityId = 1;
    private const int ShopEntityId = 2;
    private const int TradePlayerEntityId = 3;
    private const int TradeShopEntityId = 4;
    private const int ChestEntityId = 5;
    private const int StackQuantity = 20;
    private static readonly Guid PotionItemId = Guid.NewGuid();
    private static readonly Guid LoneItemId = Guid.NewGuid();
    private static readonly Guid OtherItemId = Guid.NewGuid();

    private readonly TestAmountPrompt _prompt = new();
    private readonly ComponentManager _components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
    private readonly InventoryTransferDropHandler _handler;

    public StackDragTests()
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [], Effects: [], GoldValue: 10));
        itemCatalog.Register(new ItemDefinition(LoneItemId, "Lone", null, "l", Color.White, Tags: [], Effects: [], GoldValue: 10));
        itemCatalog.Register(new ItemDefinition(OtherItemId, "Other", null, "o", Color.White, Tags: [], Effects: [], GoldValue: 10));
        _components.Merge(ShopEntityId, new ShopComponent(acceptedItems: null, buyMultiplier: 1f, sellMultiplier: 1f));
        _components.Merge(ShopEntityId, new CurrencyComponent(gold: 100000, credits: 0));
        _components.Merge(PlayerEntityId, new CurrencyComponent(gold: 100000, credits: 0));

        var player = new TestPlayerQuery(PlayerEntityId);
        var mapViewState = new MapViewState { OpenShopEntityId = ShopEntityId, ReservedEntityIds = new ReservedEntityIds(TradePlayerEntityId, TradeShopEntityId) };
        var inventoryView = new InventoryView(_components, itemCatalog, player);
        var shopCommands = new ShopCommands(_components, itemCatalog, new EventBus(), player);
        var stackMoves = new StackMoves(itemCatalog, inventoryView, new ShopView(_components), new InventoryCommands(_components, itemCatalog, player), shopCommands);
        _handler = new InventoryTransferDropHandler(mapViewState, new ShopView(_components), new CurrencyView(_components), inventoryView, stackMoves, new CurrencyMoves(new CurrencyView(_components), new CurrencyCommands(_components), shopCommands), player, _prompt);
    }

    private int HeldBy(int entityId)
    {
        List<InventoryItemStackComponent> stacks = [];
        InventoryQueries.CopyStacksForEntity(_components.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
        return stacks.Sum(stack => stack.Quantity);
    }

    private void Drag(int originEntityId, int destinationEntityId, uint stackInstanceId, KeyModifiers modifiers, int heldQuantity = StackQuantity)
    {
        var payload = new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: stackInstanceId, OriginEntityId: originEntityId).WithAmountFor(modifiers, heldQuantity);
        Assert.IsTrue(_handler.TryDrop(payload, new InventoryDropTarget(destinationEntityId), Point.Zero));
    }

    [TestMethod]
    [DataRow(PlayerEntityId, ChestEntityId, "Give")]
    [DataRow(ChestEntityId, PlayerEntityId, "Take")]
    [DataRow(PlayerEntityId, ShopEntityId, "Sell")]
    [DataRow(ShopEntityId, PlayerEntityId, "Buy")]
    [DataRow(PlayerEntityId, TradePlayerEntityId, "Trade")]
    [DataRow(TradePlayerEntityId, PlayerEntityId, "Remove")]
    [DataRow(ShopEntityId, TradeShopEntityId, "Trade")]
    [DataRow(TradeShopEntityId, ShopEntityId, "Remove")]
    [DataRow(TradePlayerEntityId, ShopEntityId, "Sell")]
    [DataRow(TradeShopEntityId, PlayerEntityId, "Buy")]
    public void BetweenAnyTwoInventories_CtrlMovesHalf_ShiftWhatIsAnswered_AndAPlainDragTheRest(int originEntityId, int destinationEntityId, string expectedButton)
    {
        var stackInstanceId = InventoryActions.AddItem(_components, originEntityId, PotionItemId, quantity: StackQuantity);

        Drag(originEntityId, destinationEntityId, stackInstanceId, KeyModifiers.Control);
        Assert.AreEqual((10, 10), (HeldBy(originEntityId), HeldBy(destinationEntityId)));
        Assert.IsEmpty(_prompt.Requests);

        Drag(originEntityId, destinationEntityId, stackInstanceId, KeyModifiers.Shift, heldQuantity: 10);
        Assert.AreEqual((10, 10), (HeldBy(originEntityId), HeldBy(destinationEntityId)), "Cancelled.");
        _prompt.Answer = 3;
        Drag(originEntityId, destinationEntityId, stackInstanceId, KeyModifiers.Shift, heldQuantity: 10);
        Assert.AreEqual((7, 13), (HeldBy(originEntityId), HeldBy(destinationEntityId)));
        var request = _prompt.Requests[0];
        Assert.AreEqual(("Test Potion", expectedButton, 10), (request.Title.Text, request.AcceptLabel.Text, request.Maximum));

        Drag(originEntityId, destinationEntityId, stackInstanceId, KeyModifiers.None, heldQuantity: 7);
        Assert.AreEqual((0, StackQuantity), (HeldBy(originEntityId), HeldBy(destinationEntityId)));
    }

    private static IEnumerable<object[]> EveryPairOfInventoriesByEveryAmount() =>
        from origin in new[] { PlayerEntityId, ShopEntityId, TradePlayerEntityId, TradeShopEntityId, ChestEntityId }
        from destination in new[] { PlayerEntityId, ShopEntityId, TradePlayerEntityId, TradeShopEntityId, ChestEntityId }
        from modifiers in new[] { KeyModifiers.None, KeyModifiers.Control, KeyModifiers.Shift }
        where origin != destination
        select new object[] { origin, destination, modifiers };

    [TestMethod]
    [DynamicData(nameof(EveryPairOfInventoriesByEveryAmount))]
    public void Several_MoveWhereOneMay_EachByTheAmount_AndTheCursorRefusesWhereNothingMoves(int originEntityId, int destinationEntityId, KeyModifiers modifiers)
    {
        _prompt.Answer = 3;
        var alone = InventoryActions.AddItem(_components, originEntityId, LoneItemId, quantity: 5);
        var target = new InventoryDropTarget(destinationEntityId);
        var one = new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: alone, OriginEntityId: originEntityId).WithAmountFor(modifiers, 5);
        var isOneRefused = _handler.IsDropRefusedAt(one, target, Point.Zero);

        var first = InventoryActions.AddItem(_components, originEntityId, PotionItemId, quantity: 5);
        var second = InventoryActions.AddItem(_components, originEntityId, OtherItemId, quantity: 2);
        var several = new DragPayload(DragPayloadOrigin.InventoryCell, SeveralStacks: new DraggedStacks(new ItemStackInstanceIds([first, second]), first), OriginEntityId: originEntityId).WithAmountFor(modifiers, 5);
        var isRefused = _handler.IsDropRefusedAt(several, target, Point.Zero);
        Assert.IsTrue(_handler.TryDrop(several, target, Point.Zero));

        var expectedMoved = isRefused ? 0 : modifiers switch
        {
            KeyModifiers.Control => 2 + 1,
            KeyModifiers.Shift => 3 + 2,
            _ => 5 + 2,
        };
        Assert.AreEqual(isOneRefused, isRefused);
        Assert.AreEqual((12 - expectedMoved, expectedMoved), (HeldBy(originEntityId), HeldBy(destinationEntityId)));
        Assert.HasCount(modifiers == KeyModifiers.Shift && !isRefused ? 1 : 0, _prompt.Requests);
    }

    [TestMethod]
    public void SeveralBackOnThePlayersOwnInventory_DoNothing_AndAreNotRefused()
    {
        var first = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: 6);
        var second = InventoryActions.SplitStack(_components, PlayerEntityId, first, TransferAmount.Exactly(2), new TestPlayerQuery(PlayerEntityId));
        var target = new InventoryDropTarget(PlayerEntityId, second);
        var several = new DragPayload(DragPayloadOrigin.InventoryCell, SeveralStacks: new DraggedStacks(new ItemStackInstanceIds([first, second]), first), OriginEntityId: PlayerEntityId).WithAmountFor(KeyModifiers.Control, 4);

        Assert.IsFalse(_handler.IsDropRefusedAt(several, target, Point.Zero));
        Assert.IsTrue(_handler.TryDrop(several, target, Point.Zero));

        CollectionAssert.AreEqual(new[] { 2, 4 }, PlayerStackQuantities());
    }

    private int GoldOf(int entityId) => _components.GetPackedPool<CurrencyComponent>().TryGetReadonly(entityId, out var currency) ? currency.Gold : 0;

    [TestMethod]
    [DataRow(PlayerEntityId, ChestEntityId, "Give")]
    [DataRow(ChestEntityId, PlayerEntityId, "Take")]
    [DataRow(PlayerEntityId, ShopEntityId, "Give")]
    [DataRow(PlayerEntityId, TradePlayerEntityId, "Trade")]
    [DataRow(TradePlayerEntityId, PlayerEntityId, "Remove")]
    [DataRow(ShopEntityId, TradeShopEntityId, "Trade")]
    [DataRow(TradeShopEntityId, ShopEntityId, "Remove")]
    public void Gold_CtrlMovesHalf_ShiftWhatIsAnswered_AndAPlainDragTheRest(int originEntityId, int destinationEntityId, string expectedButton)
    {
        const int heldGold = 200001;
        _components.Merge(originEntityId, new CurrencyComponent(gold: heldGold, credits: 9));
        _components.Merge(destinationEntityId, new CurrencyComponent(gold: 0, credits: 0));

        void DragGold(KeyModifiers modifiers)
        {
            var payload = new DragPayload(DragPayloadOrigin.Currency, CurrencyType: CurrencyType.Gold, OriginEntityId: originEntityId).WithAmountFor(modifiers, GoldOf(originEntityId));
            Assert.IsTrue(_handler.TryDrop(payload, new InventoryDropTarget(destinationEntityId), Point.Zero));
        }

        DragGold(KeyModifiers.Control);
        Assert.AreEqual((100001, 100000), (GoldOf(originEntityId), GoldOf(destinationEntityId)));

        DragGold(KeyModifiers.Shift);
        Assert.AreEqual((100001, 100000), (GoldOf(originEntityId), GoldOf(destinationEntityId)), "Cancelled.");
        _prompt.Answer = 70000;
        DragGold(KeyModifiers.Shift);
        Assert.AreEqual((30001, 170000), (GoldOf(originEntityId), GoldOf(destinationEntityId)));
        Assert.AreEqual(("Gold", expectedButton, 100001), (_prompt.Requests[0].Title.Text, _prompt.Requests[0].AcceptLabel.Text, _prompt.Requests[0].Maximum));

        DragGold(KeyModifiers.None);
        Assert.AreEqual((0, heldGold), (GoldOf(originEntityId), GoldOf(destinationEntityId)));
        Assert.AreEqual(9, _components.GetPackedPool<CurrencyComponent>().GetReadonly(originEntityId).Credits);
    }

    [TestMethod]
    [DataRow(KeyModifiers.Shift)]
    [DataRow(KeyModifiers.Control)]
    public void AStackOfOne_IgnoresTheKeys(KeyModifiers modifiers)
    {
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: 1);

        Drag(PlayerEntityId, ChestEntityId, stackInstanceId, modifiers, heldQuantity: 1);

        Assert.AreEqual((0, 1), (HeldBy(PlayerEntityId), HeldBy(ChestEntityId)));
        Assert.IsEmpty(_prompt.Requests);
    }

    [TestMethod]
    public void AWholeStackBackOnItsOwnInventory_NothingMoves()
    {
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: StackQuantity);

        Drag(PlayerEntityId, PlayerEntityId, stackInstanceId, KeyModifiers.None);

        Assert.AreEqual(1, _components.GetMultiPool<InventoryItemStackComponent>().CountForEntity(PlayerEntityId));
        Assert.IsEmpty(_prompt.Requests);
    }

    private bool DragOnto(uint stackInstanceId, uint? targetStackInstanceId, KeyModifiers modifiers)
    {
        var payload = new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: stackInstanceId, OriginEntityId: PlayerEntityId).WithAmountFor(modifiers, QuantityOf(stackInstanceId));
        var target = new InventoryDropTarget(PlayerEntityId, targetStackInstanceId);
        if (_handler.IsDropRefusedAt(payload, target, Point.Zero))
        {
            return false;
        }

        Assert.IsTrue(_handler.TryDrop(payload, target, Point.Zero));
        return true;
    }

    private int QuantityOf(uint stackInstanceId) =>
        InventoryQueries.TryFindByStackInstanceId(_components.GetMultiPool<InventoryItemStackComponent>(), PlayerEntityId, stackInstanceId, out var stack) ? stack.Quantity : 0;

    private int[] PlayerStackQuantities()
    {
        List<InventoryItemStackComponent> stacks = [];
        InventoryQueries.CopyStacksForEntity(_components.GetMultiPool<InventoryItemStackComponent>(), PlayerEntityId, stacks);
        return stacks.Select(stack => (int)stack.Quantity).Order().ToArray();
    }

    [TestMethod]
    public void APartDroppedElsewhereOnThePlayersInventory_SplitsOff()
    {
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: StackQuantity);

        Assert.IsTrue(DragOnto(stackInstanceId, null, KeyModifiers.Control));
        CollectionAssert.AreEqual(new[] { 10, 10 }, PlayerStackQuantities());

        Assert.IsTrue(DragOnto(stackInstanceId, null, KeyModifiers.Shift));
        CollectionAssert.AreEqual(new[] { 10, 10 }, PlayerStackQuantities(), "Cancelled.");
        _prompt.Answer = 3;
        Assert.IsTrue(DragOnto(stackInstanceId, null, KeyModifiers.Shift));
        CollectionAssert.AreEqual(new[] { 3, 7, 10 }, PlayerStackQuantities());
        Assert.AreEqual(("Split", 9), (_prompt.Requests[0].AcceptLabel.Text, _prompt.Requests[0].Maximum));
        Assert.IsNull(_prompt.Requests[0].Note);
    }

    [TestMethod]
    public void AStackDroppedOnAnEqualOne_JoinsItByTheAmountDragged()
    {
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: StackQuantity);
        var target = InventoryActions.SplitStack(_components, PlayerEntityId, stackInstanceId, TransferAmount.Exactly(4), new TestPlayerQuery(PlayerEntityId));

        DragOnto(stackInstanceId, target, KeyModifiers.Control);
        Assert.AreEqual((8, 12), (QuantityOf(stackInstanceId), QuantityOf(target)));

        _prompt.Answer = 3;
        DragOnto(stackInstanceId, target, KeyModifiers.Shift);
        Assert.AreEqual((5, 15), (QuantityOf(stackInstanceId), QuantityOf(target)));
        Assert.AreEqual("Combine", _prompt.Requests.Single().AcceptLabel.Text);

        DragOnto(stackInstanceId, target, KeyModifiers.None);
        CollectionAssert.AreEqual(new[] { StackQuantity }, PlayerStackQuantities());
    }

    [TestMethod]
    public void OnItsOwnCell_OrAWholeStackOnAnotherItem_NothingIsRearranged()
    {
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: StackQuantity);
        InventoryActions.SplitStack(_components, PlayerEntityId, stackInstanceId, TransferAmount.Exactly(4), new TestPlayerQuery(PlayerEntityId));
        var other = InventoryActions.AddItem(_components, PlayerEntityId, Guid.NewGuid(), quantity: 2);

        DragOnto(stackInstanceId, stackInstanceId, KeyModifiers.Control);
        DragOnto(stackInstanceId, stackInstanceId, KeyModifiers.Shift);
        DragOnto(stackInstanceId, other, KeyModifiers.None);

        CollectionAssert.AreEqual(new[] { 2, 4, 16 }, PlayerStackQuantities());
        Assert.IsEmpty(_prompt.Requests);
    }

    [TestMethod]
    [DataRow(PlayerEntityId)]
    [DataRow(ChestEntityId)]
    [DataRow(ShopEntityId)]
    [DataRow(TradePlayerEntityId)]
    [DataRow(TradeShopEntityId)]
    public void AnItemOffAHotbarSlot_IsNeitherRefusedNorMoved(int destinationEntityId)
    {
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: StackQuantity);
        var payload = new DragPayload(DragPayloadOrigin.HotbarSlot, ItemStackInstanceId: stackInstanceId, OriginSlot: HotkeySlot.Slot2);
        var target = new InventoryDropTarget(destinationEntityId);

        Assert.IsFalse(_handler.IsDropRefusedAt(payload, target, Point.Zero));
        Assert.IsFalse(_handler.TryDrop(payload, target, Point.Zero));
        Assert.AreEqual(StackQuantity, QuantityOf(stackInstanceId));
    }

    [TestMethod]
    public void AStackInUse_OrAFullTarget_RefusesTheDrop()
    {
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: InventoryActions.DefaultMaxStackSize);
        var second = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: 5);

        Assert.IsFalse(DragOnto(second, stackInstanceId, KeyModifiers.None));
        Assert.IsTrue(DragOnto(second, null, KeyModifiers.None), "A plain drag over empty space is no drop at all, not a refusal.");
        _components.Merge(PlayerEntityId, new PendingItemActivationComponent(second, default));
        Assert.IsFalse(DragOnto(second, null, KeyModifiers.Control));
    }

    [TestMethod]
    public void AChestsStackDroppedBackOnTheChest_IsNeverSplit()
    {
        var stackInstanceId = InventoryActions.AddItem(_components, ChestEntityId, PotionItemId, quantity: StackQuantity);

        Drag(ChestEntityId, ChestEntityId, stackInstanceId, KeyModifiers.Control);

        Assert.AreEqual(1, _components.GetMultiPool<InventoryItemStackComponent>().CountForEntity(ChestEntityId));
    }

    [TestMethod]
    public void AShiftDragThatCouldMoveNothing_AsksNothing()
    {
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: StackQuantity);

        Drag(PlayerEntityId, TradeShopEntityId, stackInstanceId, KeyModifiers.Shift);

        Assert.IsEmpty(_prompt.Requests);
        Assert.AreEqual(StackQuantity, HeldBy(PlayerEntityId));
    }

    [TestMethod]
    public void AStackGoneByTheTimeTheAmountIsAnswered_MovesNothing()
    {
        var stackInstanceId = InventoryActions.AddItem(_components, PlayerEntityId, PotionItemId, quantity: StackQuantity);
        var asked = new DeferredPrompt();
        var payload = new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: stackInstanceId, OriginEntityId: PlayerEntityId).WithAmountFor(KeyModifiers.Shift, StackQuantity);
        payload.Carry(MovesOverTheseComponents().Transfer("Give", PlayerEntityId, ChestEntityId, [stackInstanceId]), asked);
        Drag(PlayerEntityId, TradePlayerEntityId, stackInstanceId, KeyModifiers.None);

        asked.Accepted!(5);

        Assert.AreEqual((0, StackQuantity), (HeldBy(ChestEntityId), HeldBy(TradePlayerEntityId)));
    }

    private StackMoves MovesOverTheseComponents()
    {
        var itemCatalog = new ItemCatalog();
        var player = new TestPlayerQuery(PlayerEntityId);
        return new StackMoves(itemCatalog, new InventoryView(_components, itemCatalog, player), new ShopView(_components), new InventoryCommands(_components, itemCatalog, player), new ShopCommands(_components, itemCatalog, new EventBus(), player));
    }

    private sealed class DeferredPrompt : IAmountPrompt
    {
        public Action<int>? Accepted { get; private set; }

        public void Ask(global::UIEngine.UI.NumberEntryRequest request, Action<int> accepted) => Accepted = accepted;
    }
}
