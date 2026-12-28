using Engine.ECS.Components;
using Game.Modules.Actions;
using Game.Modules.Death.Components;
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
        return BuiltInTestComponents.RegisterAll(manager);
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

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void AStackInUse_GivesUpNoUnits_UntilItsHolderHasUsedItOrDied(bool isHolderDead)
    {
        var manager = CreateRegisteredManager();
        var stackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, ItemId, quantity: 5);
        var otherStackInstanceId = InventoryActions.AddItem(manager, PlayerEntityId, Guid.NewGuid(), quantity: 1);
        manager.Merge(PlayerEntityId, new PendingItemActivationComponent(stackInstanceId, default));
        Assert.AreEqual(0, InventoryActions.QuantityThatFits(manager, new ItemCatalog(), PlayerEntityId, OtherEntityId, stackInstanceId, PlayerQuery));
        Assert.AreEqual(0, Move(manager, PlayerEntityId, OtherEntityId, stackInstanceId, TransferAmount.Whole));
        Assert.AreEqual(0, MoveTradeOffer(manager, PlayerEntityId, TradeColumnEntityId, stackInstanceId, TransferAmount.Exactly(1)));
        Assert.AreEqual(1, Move(manager, PlayerEntityId, OtherEntityId, otherStackInstanceId, TransferAmount.Whole));
        Assert.IsFalse(InventoryActions.CanLootAny(manager, new ItemCatalog(), PlayerEntityId, OtherEntityId, PlayerQuery));

        if (isHolderDead)
        {
            manager.Merge(PlayerEntityId, new DeadComponent());
        }
        else
        {
            manager.GetPackedPool<PendingItemActivationComponent>().Remove(PlayerEntityId);
        }

        Assert.IsTrue(InventoryActions.CanLootAny(manager, new ItemCatalog(), PlayerEntityId, OtherEntityId, PlayerQuery));
        Assert.AreEqual(5, Move(manager, PlayerEntityId, OtherEntityId, stackInstanceId, TransferAmount.Whole));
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

    [TestMethod]
    [DataRow(1, 1)]
    [DataRow(2, 1)]
    [DataRow(5, 2)]
    [DataRow(8, 4)]
    public void Half_IsRoundedDown_AndTakesASingleUnitWhole(int held, int taken)
    {
        Assert.AreEqual(taken, TransferAmount.Half.UnitsOf(held));
        Assert.AreEqual((ushort)taken, TransferAmount.Half.UnitsOf((ushort)held));
    }

    private static readonly Dictionary<string, TransferAmount> AmountsByName = new()
    {
        ["Whole"] = TransferAmount.Whole,
        ["Half"] = TransferAmount.Half,
        ["One"] = TransferAmount.Exactly(1),
        ["Three"] = TransferAmount.Exactly(3),
    };

    private static uint[] GiveStacksOfFiveAndTwo(ComponentManager manager, int entityId)
    {
        manager.Merge(entityId, new MaxStackSizeComponent(5));
        InventoryActions.AddItem(manager, entityId, ItemId, quantity: 7);
        return [.. StacksOf(manager, entityId).OrderByDescending(stack => stack.Quantity).Select(stack => stack.StackInstanceId)];
    }

    private static int MoveSeveral(ComponentManager manager, bool isTradeOffer, uint[] stackInstanceIds, TransferAmount amount) => isTradeOffer
        ? InventoryActions.MoveTradeOfferStacks(manager, new ItemCatalog(), PlayerEntityId, OtherEntityId, stackInstanceIds, amount, PlayerQuery)
        : InventoryActions.MoveStacks(manager, new ItemCatalog(), PlayerEntityId, OtherEntityId, stackInstanceIds, amount, PlayerQuery);

    [TestMethod]
    [DataRow("Whole", 0, 0)]
    [DataRow("Half", 3, 1)]
    [DataRow("One", 4, 1)]
    [DataRow("Three", 2, 0)]
    public void AnAmountOfSeveralStacks_IsTakenFromEachOnItsOwn(string amountName, int leftOfFive, int leftOfTwo)
    {
        foreach (var isTradeOffer in new[] { false, true })
        {
            var manager = CreateRegisteredManager();
            var stackInstanceIds = GiveStacksOfFiveAndTwo(manager, PlayerEntityId);

            Assert.AreEqual(2, MoveSeveral(manager, isTradeOffer, stackInstanceIds, AmountsByName[amountName]));

            var left = StacksOf(manager, PlayerEntityId).ToDictionary(stack => stack.StackInstanceId, stack => (int)stack.Quantity);
            Assert.AreEqual(leftOfFive, left.GetValueOrDefault(stackInstanceIds[0]));
            Assert.AreEqual(leftOfTwo, left.GetValueOrDefault(stackInstanceIds[1]));
            Assert.AreEqual(7 - leftOfFive - leftOfTwo, CountUnits(manager, OtherEntityId));
        }
    }

    [TestMethod]
    public void SeveralStacks_MoveAsTheyWouldOneAtATime_WhateverRoomThereIs()
    {
        foreach (var (amountName, amount) in AmountsByName)
        {
            foreach (var isTradeOffer in new[] { false, true })
            {
                foreach (var otherStackCount in new[] { 0, InventoryCapacity.MaxNonPlayerStackCount - 1, InventoryCapacity.MaxNonPlayerStackCount })
                {
                    var together = CreateRegisteredManager();
                    var oneAtATime = CreateRegisteredManager();
                    var idsTogether = PrepareMove(together, otherStackCount);
                    var idsOneAtATime = PrepareMove(oneAtATime, otherStackCount);

                    MoveSeveral(together, isTradeOffer, idsTogether, amount);
                    foreach (var stackInstanceId in idsOneAtATime)
                    {
                        MoveSeveral(oneAtATime, isTradeOffer, [stackInstanceId], amount);
                    }

                    var scenario = $"{amountName}, trade offer: {isTradeOffer}, {otherStackCount} other stacks";
                    foreach (var entityId in new[] { PlayerEntityId, OtherEntityId })
                    {
                        CollectionAssert.AreEqual(QuantitiesOf(oneAtATime, entityId), QuantitiesOf(together, entityId), scenario);
                    }

                    Assert.AreEqual(8, CountUnits(together, PlayerEntityId) + CountUnits(together, OtherEntityId), scenario);
                }
            }
        }

        static uint[] PrepareMove(ComponentManager manager, int otherStackCount)
        {
            manager.Merge(OtherEntityId, new MaxStackSizeComponent(4));
            if (otherStackCount > 0)
            {
                InventoryActions.AddItem(manager, OtherEntityId, ItemId, quantity: 1);
            }

            for (var index = 1; index < otherStackCount; index++)
            {
                InventoryActions.AddItem(manager, OtherEntityId, Guid.NewGuid(), quantity: 1);
            }

            var stackInstanceIds = GiveStacksOfFiveAndTwo(manager, PlayerEntityId);
            if (otherStackCount == 0)
            {
                InventoryActions.AddItem(manager, OtherEntityId, ItemId, quantity: 1);
            }

            return stackInstanceIds;
        }

        static List<int> QuantitiesOf(ComponentManager manager, int entityId) =>
            [.. StacksOf(manager, entityId).Where(stack => stack.ItemDefinitionId == ItemId).Select(stack => (int)stack.Quantity).Order()];
    }

    [TestMethod]
    public void AStackThatIsGone_IsPassedOver()
    {
        var manager = CreateRegisteredManager();
        var stackInstanceIds = GiveStacksOfFiveAndTwo(manager, PlayerEntityId);

        Assert.AreEqual(1, MoveSeveral(manager, isTradeOffer: false, [uint.MaxValue, stackInstanceIds[1]], TransferAmount.Whole));
        Assert.AreEqual(2, CountUnits(manager, OtherEntityId));
    }

    [TestMethod]
    public void NamedStacks_AreEqualByValueAndOrder_AndHoldEachOnce()
    {
        var stackInstanceIds = new ItemStackInstanceIds([3, 1, 3]);

        CollectionAssert.AreEqual(new uint[] { 3, 1 }, stackInstanceIds.ToArray());
        Assert.AreEqual(new ItemStackInstanceIds([3, 1]), stackInstanceIds);
        Assert.AreEqual(new ItemStackInstanceIds([3, 1]).GetHashCode(), stackInstanceIds.GetHashCode());
        Assert.AreNotEqual(new ItemStackInstanceIds([1, 3]), stackInstanceIds);
    }
}
