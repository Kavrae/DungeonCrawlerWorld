using Engine.ECS.Components;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Inventory;

[TestClass]
public sealed class MoveUnitsTests
{
    private const int PlayerEntityId = 1;
    private const int OtherEntityId = 0;
    private const int TradeColumnEntityId = 2;
    private const ushort MaximumStackSize = 10;

    private static readonly Guid ItemId = Guid.NewGuid();
    private static readonly TestPlayerQuery PlayerQuery = new(PlayerEntityId);

    private static ComponentManager CreateRegisteredManager()
    {
        var manager = new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 4);
        new InventoryModule().RegisterComponents(manager);
        return manager;
    }

    private static TransferAmount AmountOf(int units) => units == 0 ? TransferAmount.Whole : TransferAmount.Exactly(units);

    private static int Move(ComponentManager manager, int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount) =>
        InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId, destinationEntityId, stackInstanceId, amount, PlayerQuery);

    private static int MoveTradeOffer(ComponentManager manager, int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount) =>
        InventoryActions.MoveTradeOfferUnits(manager, new ItemCatalog(), sourceEntityId, destinationEntityId, stackInstanceId, amount, PlayerQuery);

    private static List<InventoryItemStackComponent> StacksOf(ComponentManager manager, int entityId)
    {
        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(manager.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
        return stacks;
    }

    private static int CountUnits(ComponentManager manager, int entityId) =>
        StacksOf(manager, entityId).Where(stack => stack.ItemDefinitionId == ItemId).Sum(stack => stack.Quantity);

    private static void FillOtherSlots(ComponentManager manager, int entityId)
    {
        while (StacksOf(manager, entityId).Count < InventoryCapacity.MaxNonPlayerStackCount)
        {
            InventoryActions.AddItem(manager, entityId, Guid.NewGuid(), quantity: 1);
        }
    }

    private static void Bind(ComponentManager manager, HotkeySlot slot, uint stackInstanceId) =>
        manager.GetMultiPool<ItemHotkeyBindingComponent>().Add(PlayerEntityId, new ItemHotkeyBindingComponent(slot, stackInstanceId));

    private static uint BoundTo(ComponentManager manager, HotkeySlot slot) =>
        ItemHotkeyBindingQueries.TryGet(manager.GetMultiPool<ItemHotkeyBindingComponent>(), PlayerEntityId, slot, out var stackInstanceId) ? stackInstanceId : 0;

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(4)]
    [DataRow(8)]
    [DataRow(500)]
    public void AnyAmount_IntoAnyDestination_NeverMakesOrLosesAUnit_AndMovesWhatFits(int units)
    {
        foreach (var heldAtDestination in new ushort[] { 0, 3, 9, MaximumStackSize })
        {
            foreach (var isDestinationFull in new[] { false, true })
            {
                var manager = CreateRegisteredManager();
                manager.Merge(OtherEntityId, new MaxStackSizeComponent(MaximumStackSize));
                var stackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 8);
                InventoryActions.AddItem(manager, OtherEntityId, ItemId, heldAtDestination);
                if (isDestinationFull)
                {
                    FillOtherSlots(manager, OtherEntityId);
                }

                var fits = InventoryActions.QuantityThatFits(manager, new ItemCatalog(), PlayerEntityId, OtherEntityId, stackInstanceId, PlayerQuery);
                var moved = Move(manager, PlayerEntityId, OtherEntityId, stackInstanceId, AmountOf(units));

                var scenario = $"{units} units onto {heldAtDestination}, full: {isDestinationFull}";
                var requested = units == 0 ? 8 : Math.Min(units, 8);
                Assert.AreEqual(Math.Min(requested, fits), moved, scenario);
                Assert.AreEqual(8 - moved, CountUnits(manager, PlayerEntityId), scenario);
                Assert.AreEqual(heldAtDestination + moved, CountUnits(manager, OtherEntityId), scenario);
                Assert.IsLessThanOrEqualTo(InventoryCapacity.MaxNonPlayerStackCount, StacksOf(manager, OtherEntityId).Count, scenario);
            }
        }
    }

    [TestMethod]
    public void APart_LeavesTheRestItsIdentity_AndStartsAStackOfItsOwn()
    {
        var manager = CreateRegisteredManager();
        var stackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 20);

        Assert.AreEqual(5, Move(manager, PlayerEntityId, OtherEntityId, stackInstanceId, TransferAmount.Exactly(5)));

        var kept = StacksOf(manager, PlayerEntityId).Single();
        var moved = StacksOf(manager, OtherEntityId).Single();
        Assert.AreEqual((stackInstanceId, (ushort)15), (kept.StackInstanceId, kept.Quantity));
        Assert.AreEqual((ushort)5, moved.Quantity);
        Assert.AreNotEqual(stackInstanceId, moved.StackInstanceId);
    }

    [TestMethod]
    public void APart_KeepsItsOverrideAndCooldown()
    {
        var manager = CreateRegisteredManager();
        var overrideDefinition = new ItemDefinition(ItemId, "Changed", SpriteId: null, Glyph: "?", Color.White, Tags: [], Effects: []);
        var stack = new InventoryItemStackComponent(ItemId, 6, overrideDefinition, cooldownReadyAtFrame: 300);
        manager.GetMultiPool<InventoryItemStackComponent>().Add(PlayerEntityId, stack);

        Move(manager, PlayerEntityId, OtherEntityId, stack.StackInstanceId, TransferAmount.Exactly(2));

        var moved = StacksOf(manager, OtherEntityId).Single();
        Assert.AreSame(overrideDefinition, moved.Override);
        Assert.AreEqual(300u, moved.CooldownReadyAtFrame);
    }

    [TestMethod]
    public void GivingOneUnitAtATime_FillsOneSlot()
    {
        var manager = CreateRegisteredManager();
        var stackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 30);

        for (var given = 0; given < 25; given++)
        {
            Assert.AreEqual(1, Move(manager, PlayerEntityId, OtherEntityId, stackInstanceId, TransferAmount.Exactly(1)));
        }

        Assert.AreEqual((ushort)25, StacksOf(manager, OtherEntityId).Single().Quantity);
    }

    [TestMethod]
    public void QuantityThatFits_AnUntradeableItemOrTheSameInventory_IsNone()
    {
        var manager = CreateRegisteredManager();
        var catalog = new ItemCatalog();
        catalog.Register(new ItemDefinition(ItemId, "Untradeable", SpriteId: null, Glyph: "u", Color.White, Tags: [], Effects: [], CanTrade: false));
        var stackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 4);

        Assert.AreEqual(0, InventoryActions.QuantityThatFits(manager, catalog, PlayerEntityId, OtherEntityId, stackInstanceId, PlayerQuery));
        Assert.AreEqual(0, InventoryActions.QuantityThatFits(manager, new ItemCatalog(), PlayerEntityId, PlayerEntityId, stackInstanceId, PlayerQuery));
    }

    [TestMethod]
    public void TransferAmount_ExactlyNone_IsRefused() =>
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => TransferAmount.Exactly(0));

    [TestMethod]
    public void TwoBoundStacksStagedAndReturned_ComeBackAsOne_WithBothSlotsOnIt()
    {
        var manager = CreateRegisteredManager();
        var first = new InventoryItemStackComponent(ItemId, 10);
        var second = new InventoryItemStackComponent(ItemId, 7);
        var stacks = manager.GetMultiPool<InventoryItemStackComponent>();
        stacks.Add(PlayerEntityId, first);
        stacks.Add(PlayerEntityId, second);
        Bind(manager, HotkeySlot.Slot1, first.StackInstanceId);
        Bind(manager, HotkeySlot.Slot2, second.StackInstanceId);

        MoveTradeOffer(manager, PlayerEntityId, TradeColumnEntityId, first.StackInstanceId, TransferAmount.Whole);
        MoveTradeOffer(manager, PlayerEntityId, TradeColumnEntityId, second.StackInstanceId, TransferAmount.Whole);
        MoveTradeOffer(manager, TradeColumnEntityId, PlayerEntityId, StacksOf(manager, TradeColumnEntityId).Single().StackInstanceId, TransferAmount.Whole);

        var returned = StacksOf(manager, PlayerEntityId).Single();
        Assert.AreEqual((ushort)17, returned.Quantity);
        Assert.AreEqual(returned.StackInstanceId, BoundTo(manager, HotkeySlot.Slot1));
        Assert.AreEqual(returned.StackInstanceId, BoundTo(manager, HotkeySlot.Slot2));
    }

    [TestMethod]
    public void AStagedStackReturningIntoAnother_BringsItsSlotAlong()
    {
        var manager = CreateRegisteredManager();
        var stagedStackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 10);
        Bind(manager, HotkeySlot.Slot1, stagedStackInstanceId);

        MoveTradeOffer(manager, PlayerEntityId, TradeColumnEntityId, stagedStackInstanceId, TransferAmount.Whole);
        Assert.AreEqual(stagedStackInstanceId, BoundTo(manager, HotkeySlot.Slot1));
        var newerStackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 2);
        MoveTradeOffer(manager, TradeColumnEntityId, PlayerEntityId, stagedStackInstanceId, TransferAmount.Whole);

        Assert.AreEqual(newerStackInstanceId, BoundTo(manager, HotkeySlot.Slot1));
        Assert.AreEqual((ushort)12, StacksOf(manager, PlayerEntityId).Single().Quantity);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TakingBackPartOfAStagedStack_BringsItsSlotAlong(bool holdsAnEqualStack)
    {
        var manager = CreateRegisteredManager();
        var stagedStackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 20);
        Bind(manager, HotkeySlot.Slot1, stagedStackInstanceId);
        MoveTradeOffer(manager, PlayerEntityId, TradeColumnEntityId, stagedStackInstanceId, TransferAmount.Whole);
        if (holdsAnEqualStack)
        {
            InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 2);
        }

        MoveTradeOffer(manager, TradeColumnEntityId, PlayerEntityId, stagedStackInstanceId, TransferAmount.Exactly(10));

        var takenBack = StacksOf(manager, PlayerEntityId).Single();
        Assert.AreEqual((ushort)(holdsAnEqualStack ? 12 : 10), takenBack.Quantity);
        Assert.AreEqual(takenBack.StackInstanceId, BoundTo(manager, HotkeySlot.Slot1));

        Move(manager, TradeColumnEntityId, OtherEntityId, stagedStackInstanceId, TransferAmount.Whole);
        Assert.AreEqual(takenBack.StackInstanceId, BoundTo(manager, HotkeySlot.Slot1));
    }

    [TestMethod]
    public void AStagedPart_LeavesTheSlotOnTheRest()
    {
        var manager = CreateRegisteredManager();
        var stackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 10);
        InventoryActions.AddItem(manager, TradeColumnEntityId, ItemId, quantity: 1);
        Bind(manager, HotkeySlot.Slot1, stackInstanceId);

        MoveTradeOffer(manager, PlayerEntityId, TradeColumnEntityId, stackInstanceId, TransferAmount.Exactly(4));

        Assert.AreEqual(stackInstanceId, BoundTo(manager, HotkeySlot.Slot1));
    }
}
