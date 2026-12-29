using Engine.ECS.Components;
using Game.Effects;
using Game.Effects.Entries;
using Game.Modules.Actions;
using Game.Modules.Auras;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Inventory;

[TestClass]
public sealed class InventoryActionsTests
{
    private static ComponentManager CreateRegisteredManager()
    {
        var manager = new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 4);
        return BuiltInTestComponents.RegisterAll(manager);
    }

    private static ItemDefinition CreateDefinition(Guid id, ushort charges) =>
        new(id, $"Test Wand ({charges})", SpriteId: null, Glyph: "?", Color.White, Tags: [], Effects: []);

    [TestMethod]
    public void AddItem_SameItemDefinitionTwice_StacksIntoOneEntryWithSummedQuantity()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 5);
        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 3);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(8, pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).Quantity);
    }

    [TestMethod]
    public void AddItem_DifferentItemDefinitions_CreatesTwoDistinctStacks()
    {
        var manager = CreateRegisteredManager();

        InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);
        InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);

        Assert.AreEqual(2, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void AddItem_NoOverrideGiven_CapsAtDefaultMaxStackSizeOf999()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 1500);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(2, pool.CountForEntity(0));

        var quantities = new List<ushort>();
        for (var denseIndex = pool.GetFirstDenseIndex(0); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            quantities.Add(pool.GetReadonlyByDenseIndex(denseIndex).Quantity);
        }
        quantities.Sort();

        CollectionAssert.AreEqual(new ushort[] { 501, 999 }, quantities);
    }

    [TestMethod]
    public void GetEffectiveMaxStackSize_EntityWithNoOverride_ReturnsDefault()
    {
        var manager = CreateRegisteredManager();

        Assert.AreEqual(InventoryActions.DefaultMaxStackSize, InventoryActions.GetEffectiveMaxStackSize(manager, entityId: 0));
    }

    [TestMethod]
    public void GetEffectiveMaxStackSize_EntityWithOverride_ReturnsOverride()
    {
        var manager = CreateRegisteredManager();
        manager.Merge(entityId: 0, new MaxStackSizeComponent(500));

        Assert.AreEqual((ushort)500, InventoryActions.GetEffectiveMaxStackSize(manager, entityId: 0));
    }

    [TestMethod]
    public void AddItem_QuantityExceedsEntitysMaxStackSize_SpillsOverflowIntoANewStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        manager.Merge(entityId: 0, new MaxStackSizeComponent(5));

        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 7);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(2, pool.CountForEntity(0));

        var quantities = new List<ushort>();
        for (var denseIndex = pool.GetFirstDenseIndex(0); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            quantities.Add(pool.GetReadonlyByDenseIndex(denseIndex).Quantity);
        }
        quantities.Sort();

        CollectionAssert.AreEqual(new ushort[] { 2, 5 }, quantities);
    }

    [TestMethod]
    public void AddItem_MergingWouldExceedEntitysMaxStackSize_ToppedUpStackPlusNewOverflowStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        manager.Merge(entityId: 0, new MaxStackSizeComponent(5));

        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 4);
        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 4);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(2, pool.CountForEntity(0));

        var quantities = new List<ushort>();
        for (var denseIndex = pool.GetFirstDenseIndex(0); denseIndex != -1; denseIndex = pool.GetNextDenseIndex(denseIndex))
        {
            quantities.Add(pool.GetReadonlyByDenseIndex(denseIndex).Quantity);
        }
        quantities.Sort();

        CollectionAssert.AreEqual(new ushort[] { 3, 5 }, quantities);
    }

    [TestMethod]
    public void AddItem_OntoAnOverriddenStackOfTheSameItem_MakesItsOwnPlainStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10), quantity: 4);
        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 2);

        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(manager.GetMultiPool<InventoryItemStackComponent>(), 0, stacks);
        Assert.HasCount(2, stacks);
        Assert.AreEqual(4, stacks.Single(stack => stack.Override is not null).Quantity);
        Assert.AreEqual(2, stacks.Single(stack => stack.Override is null).Quantity);
    }

    [TestMethod]
    public void AddItem_OntoACoolingStackOfTheSameItem_MakesItsOwnReadyStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        pool.Add(0, new InventoryItemStackComponent(itemId, quantity: 2, cooldownReadyAtFrame: 100));

        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 1);

        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(pool, 0, stacks);
        Assert.HasCount(2, stacks);
        Assert.AreEqual(2, stacks.Single(stack => stack.CooldownReadyAtFrame == 100).Quantity);
        Assert.AreEqual(1, stacks.Single(stack => stack.CooldownReadyAtFrame == Engine.ECS.Systems.FrameDeadline.Never).Quantity);
    }

    [TestMethod]
    public void AddItem_FirstMatchingStackFull_FillsALaterStackWithRoom()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        manager.Merge(entityId: 0, new MaxStackSizeComponent(10));
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        pool.Add(0, new InventoryItemStackComponent(itemId, quantity: 10));
        var partlyFullStack = new InventoryItemStackComponent(itemId, quantity: 4);
        pool.Add(0, partlyFullStack);

        var landedStackInstanceId = InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 3);

        Assert.AreEqual(2, pool.CountForEntity(0));
        Assert.AreEqual(partlyFullStack.StackInstanceId, landedStackInstanceId);
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 0, partlyFullStack.StackInstanceId, out var filledStack));
        Assert.AreEqual(7, filledStack.Quantity);
    }

    [TestMethod]
    public void AddItemWithOverride_TwoEquivalentOverrides_MergesIntoOneStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10), quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10), quantity: 6);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(10, pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).Quantity);
    }

    [TestMethod]
    public void AddItemWithOverride_EqualEffectsBuiltSeparately_MergesIntoOneStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Effects = [new Effect([new DirectHeal(0.1f)])], ActivationEffects = [new Effect([new ChainedEffect(0.5f, [new Effect([new ManaDrain(2)])])])] }, quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Effects = [new Effect([new DirectHeal(0.1f)])], ActivationEffects = [new Effect([new ChainedEffect(0.5f, [new Effect([new ManaDrain(2)])])])] }, quantity: 6);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(10, pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).Quantity);
    }

    [TestMethod]
    public void AddItemWithOverride_EqualAuraGrantsBuiltSeparately_MergesIntoOneStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var auraId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Effects = [new Effect([new AuraSourceGrant(new AuraDefinition(auraId, "Glow", Color.Gold, [new Effect([new DirectHeal(0f, FlatAmount: 1f)])]), Power: 3, Size: 2)])] }, quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Effects = [new Effect([new AuraSourceGrant(new AuraDefinition(auraId, "Glow", Color.Gold, [new Effect([new DirectHeal(0f, FlatAmount: 1f)])]), Power: 3, Size: 2)])] }, quantity: 6);

        Assert.AreEqual(1, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void AddItemWithOverride_EqualTogglePeriodicEffectsBuiltSeparately_MergesIntoOneStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Toggle = new ToggleSpec(new TogglePeriodicEffects([new Effect([new ManaDrain(1)])], IntervalFrames: 60)) }, quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Toggle = new ToggleSpec(new TogglePeriodicEffects([new Effect([new ManaDrain(1)])], IntervalFrames: 60)) }, quantity: 6);

        Assert.AreEqual(1, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void AddItemWithOverride_TogglePeriodicEffectsDifferingOnlyInInterval_KeepSeparateStacks()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Toggle = new ToggleSpec(new TogglePeriodicEffects([new Effect([new ManaDrain(1)])], IntervalFrames: 60)) }, quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Toggle = new ToggleSpec(new TogglePeriodicEffects([new Effect([new ManaDrain(1)])], IntervalFrames: 30)) }, quantity: 6);

        Assert.AreEqual(2, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void AddItemWithOverride_OverridesDifferingOnlyInActivationEffects_KeepSeparateStacks()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { ActivationEffects = [new Effect([new ManaDrain(2)])] }, quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { ActivationEffects = [new Effect([new ManaDrain(3)])] }, quantity: 6);

        Assert.AreEqual(2, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void AddItemWithOverride_OverridesDifferingOnlyInMapSprite_KeepSeparateStacks()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { MapSpriteId = Guid.NewGuid() }, quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { MapSpriteId = Guid.NewGuid() }, quantity: 6);

        Assert.AreEqual(2, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void AddItemWithOverride_OverridesDifferingOnlyInGoldValue_KeepSeparateStacks()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { GoldValue = 5 }, quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { GoldValue = 9 }, quantity: 6);

        Assert.AreEqual(2, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void AddItemWithOverride_OverridesDifferingOnlyInRarity_KeepSeparateStacks()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var rarities = Enum.GetValues<Game.Modules.Rarity.ItemRarity>();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Rarity = rarities[0] }, quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { Rarity = rarities[1] }, quantity: 6);

        Assert.AreEqual(2, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void AddItemWithOverride_OverridesDifferingOnlyInMaximumShopStock_KeepSeparateStacks()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10) with { MaximumShopStock = 5 }, quantity: 4);
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10), quantity: 6);

        Assert.AreEqual(2, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void AddItemWithOverride_QuantityExceedsEntitysMaxStackSize_SpillsIntoASecondStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        manager.Merge(entityId: 0, new MaxStackSizeComponent(10));

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10), quantity: 15);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(pool, 0, stacks);

        Assert.HasCount(2, stacks);
        Assert.AreEqual(15, stacks.Sum(stack => stack.Quantity));
        Assert.IsTrue(stacks.Any(stack => stack.Quantity == 10));
        Assert.IsTrue(stacks.Any(stack => stack.Quantity == 5));
    }

    [TestMethod]
    public void AddItemWithOverride_FirstCall_ReturnsTheNewStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        var stackInstanceId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 5), quantity: 1);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 0, stackInstanceId, out var stack));
        Assert.AreEqual(1, stack.Quantity);
        Assert.AreEqual("Test Wand (5)", stack.Override!.Name);
    }

    [TestMethod]
    public void AddItemWithOverride_TwoStructurallyEqualOverrides_ReturnTheSameStack()
    {
        // Mirrors "two swords independently enchanted to the exact same +1 damage bonus" --
        // separately-constructed but structurally-identical Overrides must still share one stack.
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        var firstId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 5), quantity: 1);
        var secondId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 5), quantity: 1);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(firstId, secondId);
        Assert.AreEqual(2, pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).Quantity);
    }

    [TestMethod]
    public void MoveOneUnit_ToTheOverrideOfAnExistingStack_JoinsIt()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var batchStackInstanceId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 4), quantity: 3);
        var usedStackInstanceId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 5), quantity: 1);

        var landedStackInstanceId = InventoryActions.MoveOneUnit(manager, entityId: 0, usedStackInstanceId, CreateDefinition(itemId, charges: 4));

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(batchStackInstanceId, landedStackInstanceId);
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(4, pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).Quantity);
    }

    [TestMethod]
    public void MoveOneUnit_FromAStackOfSeveral_DecrementsItAndCreatesAStackForTheUnit()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10), quantity: 3);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        var plainStackInstanceId = pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).StackInstanceId;

        InventoryActions.MoveOneUnit(manager, entityId: 0, plainStackInstanceId, CreateDefinition(itemId, charges: 9));

        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(pool, 0, stacks);
        Assert.HasCount(2, stacks);
        Assert.AreEqual(2, stacks.Single(stack => stack.Override!.Name == "Test Wand (10)").Quantity);
        Assert.AreEqual(1, stacks.Single(stack => stack.Override!.Name == "Test Wand (9)").Quantity);
    }

    [TestMethod]
    public void MoveOneUnit_ThenGrantAnotherStandardWand_LeavesNoOrphanedStack()
    {
        // Give the player a single standard wand, fire it (moving it to a stack of its own),
        // then give them another standard wand -- exactly two stacks should exist at the end (one
        // fired, one full), and the original single-unit stack must not linger as an
        // orphaned Quantity: 0 entry once it's fully consumed.
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10), quantity: 1);
        var originalStackInstanceId = pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).StackInstanceId;

        InventoryActions.MoveOneUnit(manager, entityId: 0, originalStackInstanceId, CreateDefinition(itemId, charges: 9));

        // The original plain stack must be gone entirely, not left behind at Quantity: 0.
        Assert.IsFalse(InventoryQueries.TryFindByStackInstanceId(pool, 0, originalStackInstanceId, out _));
        Assert.AreEqual(1, pool.CountForEntity(0));

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 10), quantity: 1);

        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(pool, 0, stacks);
        Assert.HasCount(2, stacks);
        Assert.AreEqual(1, stacks.Single(stack => stack.Override!.Name == "Test Wand (9)").Quantity);
        Assert.AreEqual(1, stacks.Single(stack => stack.Override!.Name == "Test Wand (10)").Quantity);
    }

    [TestMethod]
    public void MoveOneUnit_NoOverride_ReturnsTheUnitToTheExistingPlainStack()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var plainStackInstanceId = InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 2);
        var overriddenStackInstanceId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 5), quantity: 1);

        var landedStackInstanceId = InventoryActions.MoveOneUnit(manager, entityId: 0, overriddenStackInstanceId, newOverrideDefinition: null);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(plainStackInstanceId, landedStackInstanceId);
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(3, pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).Quantity);
    }

    [TestMethod]
    public void MoveOneUnit_FromACoolingStack_KeepsItsCooldown()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        var coolingStack = new InventoryItemStackComponent(itemId, quantity: 2, overrideDefinition: CreateDefinition(itemId, charges: 10), cooldownReadyAtFrame: 100);
        pool.Add(0, coolingStack);

        var landedStackInstanceId = InventoryActions.MoveOneUnit(manager, entityId: 0, coolingStack.StackInstanceId, CreateDefinition(itemId, charges: 9));

        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 0, landedStackInstanceId, out var landedStack));
        Assert.AreEqual(100u, landedStack.CooldownReadyAtFrame);
        Assert.AreEqual("Test Wand (9)", landedStack.Override!.Name);
    }

    [TestMethod]
    public void MoveOneUnit_UnknownStackInstanceId_ReturnsZeroAndChangesNothing()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 2);

        var landedStackInstanceId = InventoryActions.MoveOneUnit(manager, entityId: 0, stackInstanceId: uint.MaxValue, CreateDefinition(itemId, charges: 9));

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(0u, landedStackInstanceId);
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(2, pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).Quantity);
    }

    [TestMethod]
    public void RemoveOneUnit_StackAboveOne_DecrementsQuantityWithoutRemovingStack()
    {
        var manager = CreateRegisteredManager();
        var stackInstanceId = InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 3);

        InventoryActions.RemoveOneUnit(manager, entityId: 0, stackInstanceId);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(2, pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).Quantity);
    }

    [TestMethod]
    public void RemoveOneUnit_LastUnit_RemovesTheStackEntirely()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 1);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        var stackInstanceId = pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).StackInstanceId;

        InventoryActions.RemoveOneUnit(manager, entityId: 0, stackInstanceId);

        Assert.AreEqual(0, pool.CountForEntity(0));
    }

    [TestMethod]
    public void RemoveOneUnit_UnknownStackInstanceId_DoesNotThrow()
    {
        var manager = CreateRegisteredManager();

        InventoryActions.RemoveOneUnit(manager, entityId: 0, stackInstanceId: 9999);
    }

    [TestMethod]
    public void SetInventoryDisabled_ThenQueried_RoundTrips()
    {
        var manager = CreateRegisteredManager();

        InventoryActions.SetInventoryDisabled(manager, entityId: 0, disabled: true);
        Assert.IsTrue(InventoryQueries.IsInventoryDisabled(manager.GetPackedPool<InventoryDisabledComponent>(), 0));

        InventoryActions.SetInventoryDisabled(manager, entityId: 0, disabled: false);
        Assert.IsFalse(InventoryQueries.IsInventoryDisabled(manager.GetPackedPool<InventoryDisabledComponent>(), 0));
    }

    [TestMethod]
    public void MoveUnits_SameSourceAndDestination_MovesNothing()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var stackInstanceId = InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 1);

        var movedQuantity = InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 0, stackInstanceId, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(0, movedQuantity);
        Assert.AreEqual(1, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void MoveUnits_UnknownStackInstanceId_MovesNothing()
    {
        var manager = CreateRegisteredManager();

        var movedQuantity = InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, stackInstanceId: 9999, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(0, movedQuantity);
    }

    [TestMethod]
    public void MoveUnits_BesideAStackOfTheItemWithoutTheOverride_KeepsItsIdentity()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        InventoryActions.AddItem(manager, entityId: 1, itemId, quantity: 2);

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 7), quantity: 3);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        var sourceStack = pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0));

        var movedQuantity = InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, sourceStack.StackInstanceId, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(3, movedQuantity);
        Assert.AreEqual(0, pool.CountForEntity(0));
        Assert.AreEqual(2, pool.CountForEntity(1));

        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 1, sourceStack.StackInstanceId, out var movedStack));
        Assert.AreEqual(sourceStack.Quantity, movedStack.Quantity);
        Assert.AreEqual(sourceStack.Override, movedStack.Override);
    }

    [TestMethod]
    public void MoveUnits_DestinationNonPlayerAtCap_MovesNothing()
    {
        var manager = CreateRegisteredManager();
        for (var i = 0; i < InventoryCapacity.MaxNonPlayerStackCount; i++)
        {
            InventoryActions.AddItem(manager, entityId: 1, Guid.NewGuid(), quantity: 1);
        }

        var sourceItemId = Guid.NewGuid();
        var stackInstanceId = InventoryActions.AddItem(manager, entityId: 0, sourceItemId, quantity: 1);

        var movedQuantity = InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, stackInstanceId, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(0, movedQuantity);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(InventoryCapacity.MaxNonPlayerStackCount, pool.CountForEntity(1));
    }

    [TestMethod]
    public void MoveUnits_DestinationIsThePlayerAtWhatWouldOtherwiseBeTheCap_StillSucceeds()
    {
        var manager = CreateRegisteredManager();
        var playerQuery = new TestPlayerQuery(playerEntityId: 1);
        for (var i = 0; i < InventoryCapacity.MaxNonPlayerStackCount; i++)
        {
            InventoryActions.AddItem(manager, entityId: 1, Guid.NewGuid(), quantity: 1);
        }

        var stackInstanceId = InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);

        var movedQuantity = InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, stackInstanceId, TransferAmount.Whole, playerQuery);

        Assert.AreEqual(1, movedQuantity);
        Assert.AreEqual(InventoryCapacity.MaxNonPlayerStackCount + 1, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(1));
    }

    [TestMethod]
    public void MoveUnits_DestinationWithUnlimitedStackCount_TakesAStackPastTheCap()
    {
        var manager = CreateRegisteredManager();
        manager.Merge(1, new UnlimitedStackCountComponent());
        for (var i = 0; i < InventoryCapacity.MaxNonPlayerStackCount; i++)
        {
            InventoryActions.AddItem(manager, entityId: 1, Guid.NewGuid(), quantity: 1);
        }

        var stackInstanceId = InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);

        var movedQuantity = InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, stackInstanceId, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(1, movedQuantity);
        Assert.AreEqual(InventoryCapacity.MaxNonPlayerStackCount + 1, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(1));
    }

    [TestMethod]
    public void AddItem_NewStack_StampsAFreshAcquiredSequence()
    {
        var manager = CreateRegisteredManager();
        var before = InventoryItemStackComponent.NextAcquiredSequence();

        InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);

        var after = InventoryItemStackComponent.NextAcquiredSequence();
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        var stamped = pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).AcquiredSequence;
        Assert.IsGreaterThan(before, stamped);
        Assert.IsLessThan(after, stamped);
    }

    [TestMethod]
    public void AddItem_MergeIntoExistingStack_PreservesOriginalFirstAcquired()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 5);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        var originalFirstAcquired = pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).AcquiredSequence;

        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 3);

        Assert.AreEqual(originalFirstAcquired, pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).AcquiredSequence);
    }

    [TestMethod]
    public void AddItemWithOverride_DifferentOverrides_SecondStackGetsALaterFirstAcquired()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();

        var firstId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 5), quantity: 1);
        var secondId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 4), quantity: 1);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 0, firstId, out var firstStack));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 0, secondId, out var secondStack));
        Assert.IsGreaterThan(firstStack.AcquiredSequence, secondStack.AcquiredSequence);
    }

    [TestMethod]
    public void AddItemWithOverride_JoiningAnExistingStack_PreservesOriginalFirstAcquired()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var stackInstanceId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 5), quantity: 1);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 0, stackInstanceId, out var originalStack));

        InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 5), quantity: 1);

        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 0, stackInstanceId, out var mergedStack));
        Assert.AreEqual(originalStack.AcquiredSequence, mergedStack.AcquiredSequence);
    }

    [TestMethod]
    public void MoveUnits_DestinationIsNotThePlayer_PreservesFirstAcquiredAcrossTheMove()
    {
        var manager = CreateRegisteredManager();
        var stackInstanceId = InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        var originalFirstAcquired = pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).AcquiredSequence;

        InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, stackInstanceId, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 1, stackInstanceId, out var movedStack));
        Assert.AreEqual(originalFirstAcquired, movedStack.AcquiredSequence);
    }

    [TestMethod]
    public void MoveUnits_DestinationIsThePlayer_ResetsFirstAcquiredToNow()
    {
        // Simulates "Take" from a corpse/loot window into the player's own inventory -- the item
        // may have sat in the source's inventory for a long time, but landing in the player's own
        // inventory should read as freshly acquired.
        var manager = CreateRegisteredManager();
        var playerQuery = new TestPlayerQuery(playerEntityId: 1);
        var stackInstanceId = InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        var originalFirstAcquired = pool.GetReadonlyByDenseIndex(pool.GetFirstDenseIndex(0)).AcquiredSequence;

        var beforeTransfer = InventoryItemStackComponent.NextAcquiredSequence();
        InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: playerQuery.PlayerEntityId, stackInstanceId, TransferAmount.Whole, playerQuery);
        var afterTransfer = InventoryItemStackComponent.NextAcquiredSequence();

        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, playerQuery.PlayerEntityId, stackInstanceId, out var movedStack));
        Assert.IsGreaterThan(originalFirstAcquired, movedStack.AcquiredSequence);
        Assert.IsGreaterThan(beforeTransfer, movedStack.AcquiredSequence);
        Assert.IsLessThan(afterTransfer, movedStack.AcquiredSequence);
    }

    private static ItemCatalog CatalogWithUntradeable(Guid itemId)
    {
        var catalog = new ItemCatalog();
        catalog.Register(new ItemDefinition(itemId, "Untradeable", SpriteId: null, Glyph: "u", Color.White, Tags: [], Effects: [], CanTrade: false));
        return catalog;
    }

    [TestMethod]
    public void MoveUnits_UntradeableItem_MovesNothing()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var stackInstanceId = InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 3);

        var movedQuantity = InventoryActions.MoveUnits(manager, CatalogWithUntradeable(itemId), sourceEntityId: 0, destinationEntityId: 1, stackInstanceId, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(0, movedQuantity);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(0, pool.CountForEntity(1));
    }

    [TestMethod]
    public void LootEveryStack_ToThePlayer_MovesEveryTradeableStackAndLeavesUntradeableOnes()
    {
        var manager = CreateRegisteredManager();
        var playerQuery = new TestPlayerQuery(playerEntityId: 1);
        var untradeableItemId = Guid.NewGuid();
        InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 3);
        InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);
        InventoryActions.AddItem(manager, entityId: 0, untradeableItemId, quantity: 1);

        var lootedStackCount = InventoryActions.LootEveryStack(manager, CatalogWithUntradeable(untradeableItemId), sourceEntityId: 0, destinationEntityId: playerQuery.PlayerEntityId, playerQuery);

        Assert.AreEqual(2, lootedStackCount);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(2, pool.CountForEntity(playerQuery.PlayerEntityId));
    }

    [TestMethod]
    public void LootEveryStack_NonPlayerDestinationFillsUp_MovesOnlyWhatFits()
    {
        var manager = CreateRegisteredManager();
        for (var i = 0; i < InventoryCapacity.MaxNonPlayerStackCount - 1; i++)
        {
            InventoryActions.AddItem(manager, entityId: 1, Guid.NewGuid(), quantity: 1);
        }

        InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);
        InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);

        var lootedStackCount = InventoryActions.LootEveryStack(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(1, lootedStackCount);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(1, pool.CountForEntity(0));
        Assert.AreEqual(InventoryCapacity.MaxNonPlayerStackCount, pool.CountForEntity(1));
    }

    [TestMethod]
    public void LootEveryStack_SameSourceAndDestination_MovesNothing()
    {
        var manager = CreateRegisteredManager();
        InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 1);

        var lootedStackCount = InventoryActions.LootEveryStack(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 0, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(0, lootedStackCount);
        Assert.AreEqual(1, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    private static uint AddSeparateStack(ComponentManager manager, Guid itemId, ushort quantity)
    {
        var stack = new InventoryItemStackComponent(itemId, quantity);
        manager.GetMultiPool<InventoryItemStackComponent>().Add(0, stack);
        return stack.StackInstanceId;
    }

    [TestMethod]
    public void MergeIntoEquivalentStack_EquivalentStack_MovesEveryUnitIntoTheExistingStackAndRemovesTheSource()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        var existingStackId = InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 2);
        var arrivingStackId = AddSeparateStack(manager, itemId, quantity: 3);

        var holdingStackId = InventoryActions.MergeIntoEquivalentStack(manager, entityId: 0, arrivingStackId);

        var stacks = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(existingStackId, holdingStackId);
        Assert.AreEqual(1, stacks.CountForEntity(0));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(stacks, 0, existingStackId, out var merged));
        Assert.AreEqual(5, merged.Quantity);
    }

    [TestMethod]
    public void MergeIntoEquivalentStack_ExistingStackNearItsCap_LeavesTheRemainderInTheSource()
    {
        var manager = CreateRegisteredManager();
        manager.Merge(0, new MaxStackSizeComponent(4));
        var itemId = Guid.NewGuid();
        var existingStackId = InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 3);
        var arrivingStackId = AddSeparateStack(manager, itemId, quantity: 3);

        var holdingStackId = InventoryActions.MergeIntoEquivalentStack(manager, entityId: 0, arrivingStackId);

        var stacks = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(arrivingStackId, holdingStackId);
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(stacks, 0, existingStackId, out var existing));
        Assert.AreEqual(4, existing.Quantity);
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(stacks, 0, arrivingStackId, out var remainder));
        Assert.AreEqual(2, remainder.Quantity);
    }

    [TestMethod]
    public void MergeIntoEquivalentStack_DifferentOverride_LeavesBothStacksAlone()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 2);
        var arrivingStackId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 3), quantity: 1);

        var holdingStackId = InventoryActions.MergeIntoEquivalentStack(manager, entityId: 0, arrivingStackId);

        Assert.AreEqual(arrivingStackId, holdingStackId);
        Assert.AreEqual(2, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    [TestMethod]
    public void MergeIntoEquivalentStack_CoolingAgainstReady_LeavesBothStacksAlone()
    {
        var manager = CreateRegisteredManager();
        var itemId = Guid.NewGuid();
        InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 2);
        var coolingStack = new InventoryItemStackComponent(itemId, 1, cooldownReadyAtFrame: 100);
        manager.GetMultiPool<InventoryItemStackComponent>().Add(0, coolingStack);

        InventoryActions.MergeIntoEquivalentStack(manager, entityId: 0, coolingStack.StackInstanceId);

        Assert.AreEqual(2, manager.GetMultiPool<InventoryItemStackComponent>().CountForEntity(0));
    }

    private static uint OnlyStackInstanceIdOf(ComponentManager manager, int entityId) =>
        manager.GetMultiPool<InventoryItemStackComponent>().GetReadonlyByDenseIndex(manager.GetMultiPool<InventoryItemStackComponent>().GetFirstDenseIndex(entityId)).StackInstanceId;

    [TestMethod]
    public void MoveUnits_TopsUpTheLootersInterchangeableStack_KeepingItsIdentity()
    {
        var manager = CreateRegisteredManager();
        var playerQuery = new TestPlayerQuery(playerEntityId: 1);
        var itemId = Guid.NewGuid();
        var playerStackInstanceId = InventoryActions.AddItem(manager, entityId: 1, itemId, quantity: 3);
        var lootedStackInstanceId = InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 2);

        var movedQuantity = InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, lootedStackInstanceId, TransferAmount.Whole, playerQuery);

        Assert.AreEqual(2, movedQuantity);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(0, pool.CountForEntity(0));
        Assert.AreEqual(1, pool.CountForEntity(1));
        Assert.AreEqual(playerStackInstanceId, OnlyStackInstanceIdOf(manager, 1));
        Assert.IsTrue(InventoryQueries.TryGetStack(pool, 1, itemId, out var mergedStack));
        Assert.AreEqual(5, mergedStack.Quantity);
    }

    [TestMethod]
    public void MoveUnits_DifferentOverride_MovesAsItsOwnStack()
    {
        var manager = CreateRegisteredManager();
        var playerQuery = new TestPlayerQuery(playerEntityId: 1);
        var itemId = Guid.NewGuid();
        InventoryActions.AddItem(manager, entityId: 1, itemId, quantity: 3);
        var lootedStackInstanceId = InventoryActions.AddItemWithOverride(manager, entityId: 0, CreateDefinition(itemId, charges: 4), quantity: 1);

        InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, lootedStackInstanceId, TransferAmount.Whole, playerQuery);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(2, pool.CountForEntity(1));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 1, lootedStackInstanceId, out _));
    }

    [TestMethod]
    public void MoveUnits_PastTheStackSizeCap_TheRestBecomesItsOwnStack()
    {
        var manager = CreateRegisteredManager();
        var playerQuery = new TestPlayerQuery(playerEntityId: 1);
        manager.Merge(1, new MaxStackSizeComponent(5));
        var itemId = Guid.NewGuid();
        InventoryActions.AddItem(manager, entityId: 1, itemId, quantity: 4);
        var lootedStackInstanceId = InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 3);

        InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, lootedStackInstanceId, TransferAmount.Whole, playerQuery);

        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(0, pool.CountForEntity(0));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 1, lootedStackInstanceId, out var remainder));
        Assert.AreEqual(2, remainder.Quantity);
    }

    [TestMethod]
    public void MoveUnits_FullNonPlayerLooter_TopsUpWhatItCarriesAndLeavesTheRest()
    {
        var manager = CreateRegisteredManager();
        manager.Merge(1, new MaxStackSizeComponent(5));
        var itemId = Guid.NewGuid();
        InventoryActions.AddItem(manager, entityId: 1, itemId, quantity: 4);
        for (var i = 1; i < InventoryCapacity.MaxNonPlayerStackCount; i++)
        {
            InventoryActions.AddItem(manager, entityId: 1, Guid.NewGuid(), quantity: 1);
        }

        var lootedStackInstanceId = InventoryActions.AddItem(manager, entityId: 0, itemId, quantity: 3);

        var movedQuantity = InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, lootedStackInstanceId, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(1, movedQuantity);
        var pool = manager.GetMultiPool<InventoryItemStackComponent>();
        Assert.AreEqual(InventoryCapacity.MaxNonPlayerStackCount, pool.CountForEntity(1));
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(pool, 0, lootedStackInstanceId, out var leftBehind));
        Assert.AreEqual(2, leftBehind.Quantity);
    }

    [TestMethod]
    public void MoveUnits_FullNonPlayerLooterWithNothingInterchangeable_MovesNothing()
    {
        var manager = CreateRegisteredManager();
        for (var i = 0; i < InventoryCapacity.MaxNonPlayerStackCount; i++)
        {
            InventoryActions.AddItem(manager, entityId: 1, Guid.NewGuid(), quantity: 1);
        }

        var lootedStackInstanceId = InventoryActions.AddItem(manager, entityId: 0, Guid.NewGuid(), quantity: 3);

        var movedQuantity = InventoryActions.MoveUnits(manager, new ItemCatalog(), sourceEntityId: 0, destinationEntityId: 1, lootedStackInstanceId, TransferAmount.Whole, TestPlayerQuery.NoPlayer);

        Assert.AreEqual(0, movedQuantity);
        Assert.IsTrue(InventoryQueries.TryFindByStackInstanceId(manager.GetMultiPool<InventoryItemStackComponent>(), 0, lootedStackInstanceId, out var untouched));
        Assert.AreEqual(3, untouched.Quantity);
    }
}
