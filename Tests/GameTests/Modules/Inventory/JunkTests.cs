using Engine.ECS.Components;
using Engine.Tags;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Tags;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Inventory;

/// <summary>The player's junk mark: who can set it, which units join a marked stack, when it ends, and the tag it gives a stack.</summary>
[TestClass]
public sealed class JunkTests
{
    private const int PlayerEntityId = 1;
    private const int OtherEntityId = 0;
    private const int TradeColumnEntityId = 2;
    private const uint CooldownEnd = 500;

    private static readonly TestPlayerQuery PlayerQuery = new(PlayerEntityId);
    private static readonly ItemDefinition Pelt = ItemNamed("Pelt");
    private static readonly ItemDefinition Keepsake = ItemNamed("Keepsake") with { CanTrade = false };

    private readonly ComponentManager _components = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 10, initialComponentCapacity: 4));
    private readonly ItemCatalog _catalog = new();

    public JunkTests()
    {
        _catalog.Register(Pelt);
        _catalog.Register(Keepsake);
    }

    private static ItemDefinition ItemNamed(string name) =>
        new(Guid.NewGuid(), name, null, "p", Color.White, Tags: [GameTags.ItemConsumablePotion], Effects: [], GoldValue: 10);

    private uint Add(ushort quantity, int entityId = PlayerEntityId) => InventoryActions.AddItem(_components, entityId, Pelt.Id, quantity);

    private uint AddJunk(ushort quantity)
    {
        var stackInstanceId = Add(quantity);
        Assert.AreEqual(1, SetJunk(true, stackInstanceId));
        return stackInstanceId;
    }

    private (uint Junk, uint Kept) AddJunkAndKept(ushort quantity)
    {
        var junk = AddJunk((ushort)(quantity * 2));
        var kept = InventoryActions.SplitStack(_components, PlayerEntityId, junk, TransferAmount.Exactly(quantity), PlayerQuery);
        Assert.AreEqual(1, SetJunk(false, kept));
        return (junk, kept);
    }

    private int SetJunk(bool isJunk, params uint[] stackInstanceIds) =>
        InventoryActions.SetJunk(_components, _catalog, PlayerEntityId, stackInstanceIds, isJunk, PlayerQuery);

    private int Move(int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount) =>
        InventoryActions.MoveUnits(_components, _catalog, sourceEntityId, destinationEntityId, stackInstanceId, amount, PlayerQuery);

    private int Stage(int sourceEntityId, int destinationEntityId, uint stackInstanceId, TransferAmount amount) =>
        InventoryActions.MoveTradeOfferUnits(_components, _catalog, sourceEntityId, destinationEntityId, stackInstanceId, amount, PlayerQuery);

    private List<InventoryItemStackComponent> StacksOf(int entityId = PlayerEntityId)
    {
        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(_components.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
        return stacks;
    }

    private InventoryItemStackComponent Stack(uint stackInstanceId) => StacksOf().Single(stack => stack.StackInstanceId == stackInstanceId);

    private void AssertUnits(int junk, int kept, int entityId = PlayerEntityId)
    {
        var stacks = StacksOf(entityId);
        Assert.AreEqual((junk, kept), (stacks.Where(static stack => stack.IsJunk).Sum(static stack => stack.Quantity), stacks.Where(static stack => !stack.IsJunk).Sum(static stack => stack.Quantity)));
    }

    [TestMethod]
    public void Marking_CountsOnlyTheStacksThatChanged_AndUnmarkingUndoesIt()
    {
        var pelts = Add(3);

        Assert.AreEqual(1, SetJunk(true, pelts));
        Assert.AreEqual(0, SetJunk(true, pelts));
        AssertUnits(junk: 3, kept: 0);
        Assert.AreEqual(1, SetJunk(false, pelts));
        AssertUnits(junk: 0, kept: 3);
    }

    [TestMethod]
    public void AnItemThatCantBeTraded_AStackNotHeld_AndAnyoneButThePlayer_AreRefused()
    {
        var keepsake = InventoryActions.AddItem(_components, PlayerEntityId, Keepsake.Id, quantity: 1);
        var others = Add(2, OtherEntityId);

        Assert.AreEqual(0, SetJunk(true, keepsake, others, 9999));
        Assert.AreEqual(0, InventoryActions.SetJunk(_components, _catalog, OtherEntityId, [others], isJunk: true, PlayerQuery));

        AssertUnits(junk: 0, kept: 1);
        AssertUnits(junk: 0, kept: 2, OtherEntityId);
    }

    [TestMethod]
    public void Arrivals_JoinTheJunkStack_WhenNoKeptOneIsHeld()
    {
        var junk = AddJunk(2);

        Add(1);
        InventoryActions.AddItemWithOverride(_components, PlayerEntityId, Pelt with { Description = "Different" }, quantity: 1);
        Move(OtherEntityId, PlayerEntityId, Add(4, OtherEntityId), TransferAmount.Whole);

        Assert.AreEqual(7, Stack(junk).Quantity);
        AssertUnits(junk: 7, kept: 1);
    }

    [TestMethod]
    public void Arrivals_JoinTheKeptStack_WhenBothAreHeld()
    {
        var (junk, kept) = AddJunkAndKept(2);

        Add(1);
        Move(OtherEntityId, PlayerEntityId, Add(4, OtherEntityId), TransferAmount.Exactly(3));

        Assert.AreEqual((2, 6), (Stack(junk).Quantity, Stack(kept).Quantity));
    }

    [TestMethod]
    public void Arrivals_PastAFullStack_KeepTheMarkOfTheStackTheyFilled()
    {
        _components.Merge(PlayerEntityId, new MaxStackSizeComponent(3));
        var fullStack = AddJunk(3);

        Add(2);
        AssertUnits(junk: 5, kept: 0);

        SetJunk(false, fullStack);
        Add(2);
        AssertUnits(junk: 2, kept: 5);
    }

    [TestMethod]
    public void ArrivalsOfAnItemWhoseOnlyKeptStackIsCoolingDown_AreKept()
    {
        var (_, kept) = AddJunkAndKept(1);
        InventoryActions.MoveOneUnitIntoCooldown(_components, PlayerEntityId, kept, CooldownEnd);

        Add(1);

        AssertUnits(junk: 1, kept: 2);
    }

    [TestMethod]
    public void ArrivalsOfAToggleItemWhoseOnlyKeptUnitIsLit_AreKept()
    {
        var charm = ItemNamed("Charm") with { Activator = new ToggleItemActivator(new ActionTiming(ActionTimingCategory.FreeCast)) };
        _catalog.Register(charm);
        var junk = InventoryActions.AddItem(_components, PlayerEntityId, charm.Id, quantity: 2);
        SetJunk(true, junk);
        var kept = InventoryActions.SplitStack(_components, PlayerEntityId, junk, TransferAmount.Exactly(1), PlayerQuery);
        SetJunk(false, kept);
        Assert.IsTrue(ToggleItemActions.TryToggle(_components, _catalog, PlayerEntityId, kept, out _));

        InventoryActions.AddItem(_components, PlayerEntityId, charm.Id, quantity: 1);

        AssertUnits(junk: 1, kept: 2);
    }

    [TestMethod]
    public void OneUnitOfAStack_ChangedOrCoolingDown_StaysOnItsSideOfTheMark()
    {
        var (junk, kept) = AddJunkAndKept(3);
        var worn = Pelt with { Description = "Worn" };

        var wornJunk = InventoryActions.MoveOneUnit(_components, PlayerEntityId, junk, worn);
        var wornKept = InventoryActions.MoveOneUnit(_components, PlayerEntityId, kept, worn);
        Assert.AreNotEqual(wornJunk, wornKept);
        AssertUnits(junk: 3, kept: 3);

        var coolingJunk = InventoryActions.MoveOneUnitIntoCooldown(_components, PlayerEntityId, junk, CooldownEnd);
        var coolingKept = InventoryActions.MoveOneUnitIntoCooldown(_components, PlayerEntityId, kept, CooldownEnd);
        Assert.AreNotEqual(coolingJunk, coolingKept);
        AssertUnits(junk: 3, kept: 3);

        InventoryActions.EndCooldown(_components, PlayerEntityId, coolingKept);
        InventoryActions.EndCooldown(_components, PlayerEntityId, coolingJunk);
        Assert.AreEqual((2, 2), (Stack(junk).Quantity, Stack(kept).Quantity));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void UnitsThatLeaveThePlayer_LoseTheMark(bool isWholeStack)
    {
        var junk = AddJunk(4);

        Assert.AreEqual(isWholeStack ? 4 : 1, Move(PlayerEntityId, OtherEntityId, junk, isWholeStack ? TransferAmount.Whole : TransferAmount.Exactly(1)));

        AssertUnits(junk: 0, kept: isWholeStack ? 4 : 1, OtherEntityId);
    }

    [TestMethod]
    public void AStagedStack_KeepsTheMark_ThereAndBack_ApartFromKeptUnits()
    {
        var (junk, kept) = AddJunkAndKept(4);

        Stage(PlayerEntityId, TradeColumnEntityId, junk, TransferAmount.Exactly(3));
        Stage(PlayerEntityId, TradeColumnEntityId, kept, TransferAmount.Exactly(1));
        AssertUnits(junk: 3, kept: 1, TradeColumnEntityId);

        foreach (var staged in StacksOf(TradeColumnEntityId))
        {
            Stage(TradeColumnEntityId, PlayerEntityId, staged.StackInstanceId, TransferAmount.Whole);
        }

        Assert.AreEqual((4, 4), (Stack(junk).Quantity, Stack(kept).Quantity));
    }

    [TestMethod]
    public void AStagedStackThatIsTraded_LosesTheMark()
    {
        var junk = AddJunk(2);
        Stage(PlayerEntityId, TradeColumnEntityId, junk, TransferAmount.Whole);

        Move(TradeColumnEntityId, OtherEntityId, StacksOf(TradeColumnEntityId).Single().StackInstanceId, TransferAmount.Whole);

        AssertUnits(junk: 0, kept: 2, OtherEntityId);
    }

    [TestMethod]
    public void QuantityThatFits_IsWhatTheMoveMoves_WhereOnlyAStackOfTheOtherMarkHasRoom()
    {
        var junk = AddJunk(2);
        Add(1, TradeColumnEntityId);
        while (InventoryCapacity.HasRoomForNewStack(_components, TradeColumnEntityId, PlayerQuery))
        {
            InventoryActions.AddItem(_components, TradeColumnEntityId, Guid.NewGuid(), quantity: 1);
        }

        Assert.AreEqual(0, InventoryActions.QuantityThatFits(_components, _catalog, PlayerEntityId, TradeColumnEntityId, junk, PlayerQuery, keepsJunkMark: true));
        Assert.AreEqual(0, Stage(PlayerEntityId, TradeColumnEntityId, junk, TransferAmount.Whole));
        Assert.AreEqual(2, InventoryActions.QuantityThatFits(_components, _catalog, PlayerEntityId, TradeColumnEntityId, junk, PlayerQuery));
        Assert.AreEqual(2, Move(PlayerEntityId, TradeColumnEntityId, junk, TransferAmount.Whole));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Splitting_KeepsTheMark_AndCombining_TakesTheTargets(bool isTargetJunk)
    {
        var junk = AddJunk(4);
        var split = InventoryActions.SplitStack(_components, PlayerEntityId, junk, TransferAmount.Exactly(1), PlayerQuery);
        Assert.IsTrue(Stack(split).IsJunk);
        SetJunk(false, split);

        InventoryActions.CombineStacks(_components, PlayerEntityId, isTargetJunk ? split : junk, isTargetJunk ? junk : split, TransferAmount.Whole);

        AssertUnits(junk: isTargetJunk ? 4 : 0, kept: isTargetJunk ? 0 : 4);
    }

    [TestMethod]
    public void AMarkedStack_IsInTheJunkCategory_AndStaysInItsItems()
    {
        var (junk, kept) = AddJunkAndKept(1);

        var counts = InventoryTagQueries.GetItemCategoryCounts(_components, _catalog, TestGameplayTags.BuiltIn, PlayerEntityId);

        CollectionAssert.AreEquivalent(new[] { (GameTags.ItemJunk, 1), (GameTags.ItemConsumable, 2), (GameTags.ItemConsumablePotion, 2) }, counts.ToArray());
        Assert.IsTrue(InventoryTagQueries.IsInCategory(Stack(junk), Pelt, GameTags.ItemJunk));
        Assert.IsTrue(InventoryTagQueries.IsInCategory(Stack(junk), Pelt, GameTags.ItemConsumable));
        Assert.IsFalse(InventoryTagQueries.IsInCategory(Stack(kept), Pelt, GameTags.ItemJunk));
    }

    [TestMethod]
    public void ContentNamingTheJunkTag_IsRefused()
    {
        var problems = ContentTagValidation.ProblemsOf(TestGameplayTags.BuiltIn, Pelt with { Tags = [GameTags.ItemJunk] }, "Test");

        StringAssert.Contains(problems.Single(), "Item.Junk");
        Assert.IsFalse(ContentTagValidation.CanBeHeld(GameTags.ItemJunk));
        Assert.IsTrue(ContentTagValidation.CanBeHeld(GameTags.ItemConsumable));
    }
}
