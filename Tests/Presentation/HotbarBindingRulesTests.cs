using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Tags;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Menus;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>What a hotbar slot refuses, and that the refusal cursor, the glow, the drop and the bind command all answer alike.</summary>
[TestClass]
[DoNotParallelize]
public sealed class HotbarBindingRulesTests
{
    private const int PlayerEntityId = 1;
    private const int OtherEntityId = 2;
    private const int ShopEntityId = 3;
    private const int TradePlayerEntityId = 4;
    private const int TradeShopEntityId = 5;
    private const byte UnlockedExpansionSlots = 7;

    private static readonly Guid ActionId = Guid.NewGuid();
    private static readonly Guid MenuCommandId = Guid.NewGuid();

    private sealed record Fixture(HotbarContent Hotbar, HotbarBindingDropHandler Handler, HotkeyBindingCommands Commands, HotkeyBindingView Bindings, uint BindableStack, uint UnbindableStack, ComponentManager Components, MapViewState MapViewState, TestAmountPrompt Prompt, Guid BindableItemId, Guid UnbindableItemId)
    {
        public HotbarSlotDropTarget Over(HotkeySlot slot) => new(Hotbar, slot);

        public DragPayload FromInventory(uint stackInstanceId, int ownerEntityId = PlayerEntityId) =>
            new(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: stackInstanceId, OriginEntityId: ownerEntityId);

        public (Guid? ActionId, uint? StackInstanceId, Guid? MenuCommandId) BindingOf(HotkeySlot slot) => (
            Bindings.TryGetBoundAction(PlayerEntityId, slot, out var actionId) ? actionId : null,
            Bindings.TryGetBoundItem(PlayerEntityId, slot, out var stackInstanceId) ? stackInstanceId : null,
            Bindings.TryGetBoundMenuCommand(PlayerEntityId, slot, out var menuCommandId) ? menuCommandId : null);
    }

    private static Fixture Build()
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
        componentManager.Merge(PlayerEntityId, new HotkeyExpansionUnlockComponent(UnlockedExpansionSlots));

        var bindable = new ItemDefinition(Guid.NewGuid(), "Bindable", null, "b", Color.White, Tags: [], Effects: []);
        var unbindable = new ItemDefinition(Guid.NewGuid(), "Tradable but unbindable", null, "u", Color.White, Tags: [GameTags.ItemLootbox], Effects: []);
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(bindable);
        itemCatalog.Register(unbindable);
        var bindableStack = InventoryActions.AddItem(componentManager, PlayerEntityId, bindable.Id, quantity: 1);
        var unbindableStack = InventoryActions.AddItem(componentManager, PlayerEntityId, unbindable.Id, quantity: 1);

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var fontService = TestFonts.Shared;
        var elementPoolService = TestElementPoolServiceFactory.Create(fontService);
        var bindings = new HotkeyBindingView(componentManager);
        var commands = new HotkeyBindingCommands(componentManager, itemCatalog, new EventBus(), TestActionStateViews.EntityActions(componentManager));
        var mapViewState = new MapViewState { ReservedEntityIds = new Game.Floors.ReservedEntityIds(TradePlayerEntityId, TradeShopEntityId) };
        var prompt = new TestAmountPrompt();
        var hotbar = new HotbarContent(
            world, mapViewState, bindings, new InventoryView(componentManager, itemCatalog, world), TestActionStateViews.Over(componentManager, itemCatalog: itemCatalog), commands, itemCatalog,
            fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), new Vector2(1920, 1080), simulationClock: new SimulationClock(), menuCommands: new MenuCommandCatalog(), inputActions: TestFrameKeys.DefaultGameActions);
        var hostWindow = elementPoolService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = hotbar.Size, DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.SetContent(hotbar);
        hostWindow.Initialize();
        hotbar.Update(new GameTime());

        return new Fixture(hotbar, TestHotbarDropHandlers.For(hotbar, componentManager, new TestPlayerQuery(PlayerEntityId), itemCatalog, mapViewState, prompt), commands, bindings, bindableStack, unbindableStack, componentManager, mapViewState, prompt, bindable.Id, unbindable.Id);
    }

    [TestMethod]
    [DataRow("item")]
    [DataRow("action")]
    [DataRow("menu command")]
    public void ABindingDraggedOntoALockedSlot_StaysWhereItWas(string kind)
    {
        const HotkeySlot origin = HotkeySlot.Slot1;
        const HotkeySlot locked = HotkeySlot.Slot8;
        var fixture = Build();
        var drag = new DragPayload(DragPayloadOrigin.HotbarSlot, OriginSlot: origin);
        drag = kind switch
        {
            "item" => drag with { ItemStackInstanceId = fixture.BindableStack },
            "action" => drag with { ActionId = ActionId },
            _ => drag with { MenuCommandId = MenuCommandId },
        };
        fixture.Hotbar.ResolveDroppedBinding(originSlot: null, origin, drag.ActionId, drag.ItemStackInstanceId, drag.MenuCommandId);
        var before = fixture.BindingOf(origin);
        Assert.AreEqual((drag.ActionId, drag.ItemStackInstanceId, drag.MenuCommandId), before);

        fixture.Handler.OnDragGhostShown(drag);
        Assert.IsFalse(fixture.Hotbar.IsSlotAcceptingDrag(locked));
        Assert.IsTrue(fixture.Hotbar.IsSlotAcceptingDrag(HotkeySlot.Slot7));
        Assert.IsTrue(fixture.Handler.IsDropRefusedAt(drag, fixture.Over(locked), Point.Zero));
        fixture.Handler.TryDrop(drag, fixture.Over(locked), Point.Zero);

        Assert.AreEqual(before, fixture.BindingOf(origin));
        Assert.AreEqual((null, null, null), fixture.BindingOf(locked));
    }

    [TestMethod]
    public void AnItemThatIsNeverBound_IsRefusedByEverySlot_AndTheSlotsBindingSurvives()
    {
        var fixture = Build();
        var drag = fixture.FromInventory(fixture.UnbindableStack);
        fixture.Commands.TryBindMenuCommand(PlayerEntityId, HotkeySlot.Slot3, MenuCommandId);

        fixture.Handler.OnDragGhostShown(drag);

        foreach (var slot in Enum.GetValues<HotkeySlot>())
        {
            Assert.IsFalse(fixture.Hotbar.IsSlotAcceptingDrag(slot), $"{slot}");
            Assert.IsTrue(fixture.Handler.IsDropRefusedAt(drag, fixture.Over(slot), Point.Zero), $"{slot}");
        }

        fixture.Handler.TryDrop(drag, fixture.Over(HotkeySlot.Slot3), Point.Zero);
        Assert.AreEqual((null, null, MenuCommandId), fixture.BindingOf(HotkeySlot.Slot3));
    }

    [TestMethod]
    public void WhetherASlotCanHoldSomething_IsWhatBindingItThereAnswers_OnEverySlot()
    {
        var fixture = Build();
        foreach (var slot in Enum.GetValues<HotkeySlot>())
        {
            foreach (var stackInstanceId in new[] { fixture.BindableStack, fixture.UnbindableStack })
            {
                Assert.AreEqual(fixture.Commands.CanBindItem(PlayerEntityId, slot, stackInstanceId), fixture.Commands.TryBindItem(PlayerEntityId, slot, stackInstanceId), $"{slot}");
            }

            Assert.AreEqual(fixture.Commands.CanBindAction(PlayerEntityId, slot, ActionId), fixture.Commands.TryBindAction(PlayerEntityId, slot, ActionId), $"{slot}");
            Assert.AreEqual(HotkeyBindingCommands.CanBindMenuCommand(slot), fixture.Commands.TryBindMenuCommand(PlayerEntityId, slot, MenuCommandId), $"{slot}");
        }
    }

    [TestMethod]
    public void OnlyThePlayersOwnSingleThings_AreBindable()
    {
        var fixture = Build();
        var own = fixture.FromInventory(fixture.BindableStack);
        var fromACorpse = fixture.FromInventory(fixture.BindableStack, OtherEntityId);
        var several = own with { ItemStackInstanceId = null, SeveralStacks = new DraggedStacks(new ItemStackInstanceIds([fixture.BindableStack, fixture.UnbindableStack]), fixture.BindableStack) };
        var currency = new DragPayload(DragPayloadOrigin.Currency, CurrencyType: Game.Modules.Currency.CurrencyType.Gold, OriginEntityId: PlayerEntityId);

        Assert.IsTrue(own.IsBindableBy(PlayerEntityId));
        Assert.IsTrue(new DragPayload(DragPayloadOrigin.ActionCell, ActionId: ActionId).IsBindableBy(PlayerEntityId));
        Assert.IsTrue(new DragPayload(DragPayloadOrigin.HotbarSlot, ActionId: ActionId, OriginSlot: HotkeySlot.Slot1).IsBindableBy(PlayerEntityId));
        foreach (var refused in new[] { fromACorpse, several, currency })
        {
            Assert.IsFalse(refused.IsBindableBy(PlayerEntityId));
            Assert.IsTrue(fixture.Handler.IsDropRefusedAt(refused, fixture.Over(HotkeySlot.Slot3), Point.Zero));
        }
    }

    [TestMethod]
    public void EverythingASlotRefuses_SaysWhy()
    {
        const HotkeySlot open = HotkeySlot.Slot1;
        var fixture = Build();
        string? ReasonOver(HotkeySlot slot, DragPayload drag) => fixture.Handler.DropRefusalReasonAt(drag, fixture.Over(slot), Point.Zero);

        Assert.AreEqual(DropRefusalText.SlotLocked, ReasonOver(HotkeySlot.Slot8, fixture.FromInventory(fixture.BindableStack)));
        Assert.AreEqual(DropRefusalText.CantBeBound, ReasonOver(open, fixture.FromInventory(fixture.UnbindableStack)));
        Assert.AreEqual(DropRefusalText.AttacksOnly, ReasonOver(HotkeySlot.DefaultAttack, fixture.FromInventory(fixture.BindableStack)));
        Assert.AreEqual(DropRefusalText.OneStackAtATime, ReasonOver(open, fixture.FromInventory(fixture.BindableStack) with { ItemStackInstanceId = null, SeveralStacks = new DraggedStacks(new ItemStackInstanceIds([fixture.BindableStack, fixture.UnbindableStack]), fixture.BindableStack) }));
        Assert.AreEqual(DropRefusalText.CantBeBound, ReasonOver(open, new DragPayload(DragPayloadOrigin.Currency, CurrencyType: Game.Modules.Currency.CurrencyType.Gold, OriginEntityId: PlayerEntityId)));
        fixture.Components.Merge(ShopEntityId, new Game.Modules.Shops.Components.ShopComponent(acceptedItems: null, buyMultiplier: 1f, sellMultiplier: 1f));
        Assert.AreEqual(DropRefusalText.BuyItFirst, ReasonOver(open, HeldBy(fixture, ShopEntityId, fixture.BindableItemId)));
        Assert.AreEqual(DropRefusalText.BuyItFirst, ReasonOver(open, HeldBy(fixture, TradeShopEntityId, fixture.BindableItemId)));
        Assert.AreEqual(DropRefusalText.TakeItFirst, ReasonOver(open, HeldBy(fixture, TradePlayerEntityId, fixture.BindableItemId)));
        Assert.AreEqual(DropRefusalText.SlotLocked, ReasonOver(HotkeySlot.Slot8, HeldBy(fixture, OtherEntityId, fixture.BindableItemId)));
        Assert.AreEqual(DropRefusalText.CantBeBound, ReasonOver(open, HeldBy(fixture, OtherEntityId, fixture.UnbindableItemId)));
        Assert.IsNull(ReasonOver(open, fixture.FromInventory(fixture.BindableStack)));
        Assert.AreEqual(DropRefusalText.HotbarOnly, new ActionCellDropRefusal().DropRefusalReasonAt(new DragPayload(DragPayloadOrigin.ActionCell, ActionId: ActionId), null, Point.Zero));
    }

    private static DragPayload HeldBy(Fixture fixture, int holderEntityId, Guid itemId, ushort quantity = 1) =>
        fixture.FromInventory(InventoryActions.AddItem(fixture.Components, holderEntityId, itemId, quantity), holderEntityId);

    private static List<InventoryItemStackComponent> StacksOf(Fixture fixture, int entityId)
    {
        var stacks = new List<InventoryItemStackComponent>();
        InventoryQueries.CopyStacksForEntity(fixture.Components.GetMultiPool<InventoryItemStackComponent>(), entityId, stacks);
        return stacks;
    }

    private static Fixture BuildWithoutAnyStack()
    {
        var fixture = Build();
        fixture.Components.GetMultiPool<InventoryItemStackComponent>().Remove(PlayerEntityId);
        return fixture;
    }

    [TestMethod]
    public void AStackFromAChest_IsTakenAndBound()
    {
        var fixture = BuildWithoutAnyStack();
        var drag = HeldBy(fixture, OtherEntityId, fixture.BindableItemId, quantity: 4);
        fixture.Handler.OnDragGhostShown(drag);
        Assert.IsTrue(fixture.Hotbar.IsSlotAcceptingDrag(HotkeySlot.Slot2));
        Assert.IsFalse(fixture.Hotbar.IsSlotAcceptingDrag(HotkeySlot.Slot8));

        Assert.IsTrue(fixture.Handler.TryDrop(drag, fixture.Over(HotkeySlot.Slot2), Point.Zero));

        Assert.IsEmpty(StacksOf(fixture, OtherEntityId));
        var taken = StacksOf(fixture, PlayerEntityId).Single();
        Assert.AreEqual(4, taken.Quantity);
        Assert.AreEqual(taken.StackInstanceId, fixture.BindingOf(HotkeySlot.Slot2).StackInstanceId);
    }

    [TestMethod]
    public void ATakenStackThatJoinsOneAlreadyHeld_BindsThatOne()
    {
        var fixture = Build();
        var drag = HeldBy(fixture, OtherEntityId, fixture.BindableItemId, quantity: 2);

        fixture.Handler.TryDrop(drag, fixture.Over(HotkeySlot.Slot2), Point.Zero);

        Assert.AreEqual(fixture.BindableStack, fixture.BindingOf(HotkeySlot.Slot2).StackInstanceId);
        Assert.IsEmpty(StacksOf(fixture, OtherEntityId));
    }

    [TestMethod]
    public void HalfAStackFromAChest_LeavesTheRest_AndBindsTheHalf()
    {
        var fixture = BuildWithoutAnyStack();
        var drag = HeldBy(fixture, OtherEntityId, fixture.BindableItemId, quantity: 4).WithAmountFor(global::UIEngine.Input.KeyModifiers.Control, 4);

        fixture.Handler.TryDrop(drag, fixture.Over(HotkeySlot.Slot2), Point.Zero);

        Assert.AreEqual(2, StacksOf(fixture, OtherEntityId).Single().Quantity);
        var taken = StacksOf(fixture, PlayerEntityId).Single();
        Assert.AreEqual(2, taken.Quantity);
        Assert.AreEqual(taken.StackInstanceId, fixture.BindingOf(HotkeySlot.Slot2).StackInstanceId);
    }

    [TestMethod]
    [DataRow(HotkeySlot.Slot8, false)]
    [DataRow(HotkeySlot.Slot2, true)]
    public void WhatTheSlotRefuses_IsNotTakenEither(HotkeySlot slot, bool isUnbindable)
    {
        var fixture = BuildWithoutAnyStack();
        var drag = HeldBy(fixture, OtherEntityId, isUnbindable ? fixture.UnbindableItemId : fixture.BindableItemId);

        Assert.IsFalse(fixture.Handler.TryDrop(drag, fixture.Over(slot), Point.Zero));

        Assert.HasCount(1, StacksOf(fixture, OtherEntityId));
        Assert.IsEmpty(StacksOf(fixture, PlayerEntityId));
    }
}
