using Engine.ECS.Components;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Inventory;

[TestClass]
public sealed class SplitAndCombineTests
{
    private const int PlayerEntityId = 1;
    private const int OtherEntityId = 2;
    private const ushort MaximumStackSize = 25;

    private static readonly Guid ItemId = Guid.NewGuid();
    private static readonly TestPlayerQuery PlayerQuery = new(PlayerEntityId);

    private readonly ComponentManager _components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 4));

    private uint Give(ushort quantity) => InventoryActions.AddItem(_components, PlayerEntityId, ItemId, quantity);

    private uint Split(uint stackInstanceId, int units) => InventoryActions.SplitStack(_components, PlayerEntityId, stackInstanceId, TransferAmount.Exactly(units), PlayerQuery);

    private int Combine(uint source, uint target, TransferAmount amount) => InventoryActions.CombineStacks(_components, PlayerEntityId, source, target, amount);

    private InventoryItemStackComponent StackOf(uint stackInstanceId)
    {
        InventoryQueries.TryFindByStackInstanceId(_components.GetMultiPool<InventoryItemStackComponent>(), PlayerEntityId, stackInstanceId, out var stack);
        return stack;
    }

    private int QuantityOf(uint stackInstanceId) => StackOf(stackInstanceId).Quantity;

    private int StackCount => _components.GetMultiPool<InventoryItemStackComponent>().CountForEntity(PlayerEntityId);

    private void Bind(HotkeySlot slot, uint stackInstanceId) =>
        _components.GetMultiPool<ItemHotkeyBindingComponent>().Add(PlayerEntityId, new ItemHotkeyBindingComponent(slot, stackInstanceId));

    private uint BoundTo(HotkeySlot slot) =>
        ItemHotkeyBindingQueries.TryGet(_components.GetMultiPool<ItemHotkeyBindingComponent>(), PlayerEntityId, slot, out var stackInstanceId) ? stackInstanceId : 0;

    [TestMethod]
    [DataRow(1)]
    [DataRow(10)]
    [DataRow(19)]
    public void Splitting_LeavesTheRestInTheStackSplit_AndItsHotkeyThere(int units)
    {
        var original = Give(20);
        Bind(HotkeySlot.Slot2, original);

        var part = Split(original, units);

        Assert.AreEqual((20 - units, units), (QuantityOf(original), QuantityOf(part)));
        Assert.AreEqual(original, BoundTo(HotkeySlot.Slot2));
        Assert.AreEqual(StackOf(original).AcquiredSequence, StackOf(part).AcquiredSequence);
    }

    [TestMethod]
    [DataRow(20)]
    [DataRow(500)]
    public void SplittingOffAllOfAStack_ChangesNothing(int units)
    {
        var original = Give(20);

        Assert.AreEqual(0u, Split(original, units));
        Assert.AreEqual(0u, InventoryActions.SplitStack(_components, PlayerEntityId, original, TransferAmount.Whole, PlayerQuery));

        Assert.AreEqual((1, 20), (StackCount, QuantityOf(original)));
    }

    [TestMethod]
    public void AStackOfOne_AMissingOne_AndOneWithNoFreeSlotBesideIt_CannotBeSplit()
    {
        Assert.AreEqual(0, InventoryActions.QuantityThatSplits(_components, PlayerEntityId, Give(1), PlayerQuery));
        Assert.AreEqual(0, InventoryActions.QuantityThatSplits(_components, PlayerEntityId, 999999, PlayerQuery));

        var held = InventoryActions.AddItem(_components, OtherEntityId, ItemId, 20);
        Assert.AreEqual(19, InventoryActions.QuantityThatSplits(_components, OtherEntityId, held, PlayerQuery));
        for (var added = 1; added < InventoryCapacity.MaxNonPlayerStackCount; added++)
        {
            InventoryActions.AddItem(_components, OtherEntityId, Guid.NewGuid(), 1);
        }

        Assert.AreEqual(0u, InventoryActions.SplitStack(_components, OtherEntityId, held, TransferAmount.Exactly(5), PlayerQuery));
    }

    [TestMethod]
    public void ASplitPart_KeepsItsOverrideAndCooldown_AndCombinesBack()
    {
        var renamed = new ItemDefinition(ItemId, "Renamed", null, "r", Color.White, Tags: [], Effects: []);
        var original = InventoryActions.AddItemWithOverride(_components, PlayerEntityId, renamed, 20);
        using (var write = _components.GetMultiPool<InventoryItemStackComponent>().TryWriteFirst(PlayerEntityId, new AnyStack()))
        {
            write.Value.CooldownReadyAtFrame = 500;
        }

        var part = Split(original, 5);

        Assert.AreEqual((renamed, 500u), (StackOf(part).Override, StackOf(part).CooldownReadyAtFrame));
        Assert.AreEqual(5, Combine(part, original, TransferAmount.Whole));
        Assert.AreEqual((1, 20), (StackCount, QuantityOf(original)));
    }

    [TestMethod]
    public void Combining_KeepsTheTarget_AndTakesTheUsedUpStacksHotkeysToIt()
    {
        var first = Give(20);
        var second = Split(first, 10);
        Bind(HotkeySlot.Slot2, first);
        Bind(HotkeySlot.Slot3, second);

        Assert.AreEqual(10, Combine(first, second, TransferAmount.Whole));

        Assert.AreEqual((1, 20), (StackCount, QuantityOf(second)));
        Assert.AreEqual((second, second), (BoundTo(HotkeySlot.Slot2), BoundTo(HotkeySlot.Slot3)));
    }

    [TestMethod]
    public void CombiningAPart_OrIntoAStackNearItsLimit_LeavesTheRest_AndItsHotkey()
    {
        _components.Merge(PlayerEntityId, new MaxStackSizeComponent(MaximumStackSize));
        var source = Give(20);
        var target = Split(source, 5);
        Bind(HotkeySlot.Slot2, source);

        Assert.AreEqual(4, Combine(source, target, TransferAmount.Exactly(4)));
        Give(14);
        var total = QuantityOf(source) + QuantityOf(target);
        var room = MaximumStackSize - QuantityOf(target);
        Assert.AreEqual(Math.Min(room, QuantityOf(source)), InventoryActions.QuantityThatCombines(_components, PlayerEntityId, source, target));
        Combine(source, target, TransferAmount.Whole);

        Assert.AreEqual(total, QuantityOf(source) + QuantityOf(target));
        Assert.AreEqual(MaximumStackSize, QuantityOf(target));
        Assert.AreEqual(source, BoundTo(HotkeySlot.Slot2));
        Assert.AreEqual(0, Combine(source, target, TransferAmount.Whole), "The target is full.");
    }

    [TestMethod]
    public void UnequalStacks_AndAStackWithItself_NeverCombine()
    {
        var plain = Give(5);
        var other = InventoryActions.AddItem(_components, PlayerEntityId, Guid.NewGuid(), 5);
        var changed = InventoryActions.AddItemWithOverride(_components, PlayerEntityId, new ItemDefinition(ItemId, "Changed", null, "c", Color.White, Tags: [], Effects: []), 5);

        foreach (var target in new[] { plain, other, changed })
        {
            Assert.AreEqual(0, Combine(plain, target, TransferAmount.Whole));
        }

        Assert.IsFalse(InventoryActions.HoldsEqualStack(_components, PlayerEntityId, plain, out _));
        Assert.AreEqual(3, StackCount);
    }

    [TestMethod]
    public void CombiningEveryEqualStack_LeavesOnlyTheOneChosen_AndOtherItemsAlone()
    {
        var first = Give(20);
        var second = Split(first, 5);
        Split(first, 5);
        InventoryActions.AddItem(_components, PlayerEntityId, Guid.NewGuid(), 5);
        Assert.IsTrue(InventoryActions.HoldsEqualStack(_components, PlayerEntityId, second, out var canCombine) && canCombine);

        Assert.AreEqual(15, InventoryActions.CombineEveryEqualStack(_components, PlayerEntityId, second));

        Assert.AreEqual((2, 20), (StackCount, QuantityOf(second)));
        Assert.IsFalse(InventoryActions.HoldsEqualStack(_components, PlayerEntityId, second, out _));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AStackInUse_IsNeitherSplitNorCombinedIntoAnother(bool isWindingUp)
    {
        var used = Give(20);
        var other = Split(used, 5);
        if (isWindingUp)
        {
            _components.Merge(PlayerEntityId, PendingWindupComponent.ForItem(used, TestContent.Item(BuiltInItemIds.HealthPotion), activatedFromSlot: null, default, readyAtFrame: 100));
        }
        else
        {
            _components.Merge(PlayerEntityId, new PendingItemActivationComponent(used, default));
        }

        Assert.AreEqual(0u, Split(used, 5));
        Assert.AreEqual(0, Combine(used, other, TransferAmount.Whole));
        Assert.IsTrue(InventoryActions.HoldsEqualStack(_components, PlayerEntityId, other, out var canCombine));
        Assert.IsFalse(canCombine);
        Assert.AreEqual((15, 5), (QuantityOf(used), QuantityOf(other)));
        Assert.AreEqual(5, Combine(other, used, TransferAmount.Whole), "Units may still join it.");
    }

    private readonly struct AnyStack : IComponentMatcher<InventoryItemStackComponent>
    {
        public bool Matches(in InventoryItemStackComponent stack) => true;
    }

    [TestMethod]
    public void AUnitChangedInItsHoldersHands_KeepsWhenItWasAcquired()
    {
        var older = Give(20);
        InventoryActions.AddItem(_components, PlayerEntityId, Guid.NewGuid(), 1);

        var cooling = InventoryActions.MoveOneUnitIntoCooldown(_components, PlayerEntityId, older, cooldownReadyAtFrame: 500);

        Assert.AreNotEqual(older, cooling);
        Assert.AreEqual(StackOf(older).AcquiredSequence, StackOf(cooling).AcquiredSequence);
    }
}
