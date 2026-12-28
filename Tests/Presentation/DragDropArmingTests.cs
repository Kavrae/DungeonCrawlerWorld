using Game.Views;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Containers.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Modules.Shops.Components;
using Microsoft.Xna.Framework;
using Presentation.UI.Content;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.Inventory;
using UIEngine.Input;
using UIEngine.UI.Content;

namespace Tests.Presentation;

/// <summary>A drag out of the inventory held over the map arms its drop, and the cursor says what a held drag or an armed drop would do.</summary>
[TestClass]
[DoNotParallelize]
public sealed class DragDropArmingTests
{
    private const int PlayerEntityId = TestMapWindows.PlayerEntityId;
    private const int ChestEntityId = 10;
    private static readonly Vector3Int PlayerPosition = new(20, 20, 0);
    private static readonly Vector3Int AdjacentTile = new(21, 20, 0);
    private static readonly Guid PotionItemId = Guid.NewGuid();

    /// <summary>Refuses whatever its Reason says, wherever it is held.</summary>
    private sealed class SettableRefusal : IDropRefusalReason
    {
        public string? Reason { get; set; }

        public string? DropRefusalReasonAt(object payload, object? dropTarget, Point position) => Reason;
    }

    /// <summary>Arms and checks drops through the real ActionTargetingController, as PlayerItemDrops does; places nothing.</summary>
    private sealed class ControllerArming(ActionTargetingController actionTargeting) : IPlayerItemDrops
    {
        public bool CanArmDrop(ItemDrop drop) => actionTargeting.CanArmDrop(drop);

        public void ArmDrop(ItemDrop drop, HotkeySlot? slot = null) => actionTargeting.ArmDrop(drop, slot);

        public string? WhyNotPutDown(ItemDrop drop, Vector3Int tile) => null;

        public void PutDown(ItemDrop drop, Vector3Int tile)
        {
        }
    }

    private sealed record Fixture(TestMapWindows.MapWindowHarness Map, DragDropArming Handler, CursorTextContent CursorText, DropCursorText DropCursorText, uint StackInstanceId, SettableRefusal FirstRefusal, SettableRefusal SecondRefusal)
    {
        public MapViewState State => Map.MapViewState;

        public DragPayload FromInventory => new(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: StackInstanceId, OriginEntityId: PlayerEntityId);

        public void HoldOverMap(object payload, int frames, MapPointerHit hit)
        {
            for (var frame = 0; frame < frames; frame++)
            {
                Handler.OnDragOver(payload, hit, Point.Zero);
            }
        }
    }

    private static Fixture Build()
    {
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(PotionItemId, "Test Potion", null, "p", Color.White, Tags: [], Effects: []));
        var map = TestMapWindows.Create(60, 60, 1, PlayerPosition, itemCatalog: itemCatalog);
        var stackInstanceId = InventoryActions.AddItem(map.ComponentManager, PlayerEntityId, PotionItemId, quantity: 3);
        var cursorText = new CursorTextContent(new PointerState(), TestFonts.Shared);
        var dropCursorText = new DropCursorText(cursorText, map.ActionTargetingController);
        var firstRefusal = new SettableRefusal();
        var secondRefusal = new SettableRefusal();
        var handler = new DragDropArming(map.MapView, map.MapViewState, new ControllerArming(map.ActionTargetingController), map.ActionTargetingController, dropCursorText, new InventoryView(map.ComponentManager, itemCatalog, map.World), [firstRefusal, secondRefusal]);
        return new Fixture(map, handler, cursorText, dropCursorText, stackInstanceId, firstRefusal, secondRefusal);
    }

    private static MapPointerHit EmptyHit(Vector3Int tile) => new(tile, []);

    private static int GraceFrames => ItemDetailsWindowController.PointerAwayGraceFrames;

    [TestMethod]
    public void AnInventoryDragHeldOverTheMapPastTheGrace_ArmsItsDrop_AndTheCursorSaysDrop()
    {
        var fixture = Build();

        fixture.HoldOverMap(fixture.FromInventory, GraceFrames, EmptyHit(AdjacentTile));
        Assert.IsNull(fixture.State.ArmedDrop, "Not yet: the drag has only just left.");

        fixture.HoldOverMap(fixture.FromInventory, 1, EmptyHit(AdjacentTile));

        Assert.AreEqual(ItemDrop.WholeStackOf(fixture.StackInstanceId), fixture.State.ArmedDrop);
        Assert.HasCount(9, fixture.State.TargetableTiles!);
        Assert.AreEqual(DropCursorText.DropText, fixture.CursorText.ShownText);
    }

    [TestMethod]
    public void ComingBackOffTheMapBeforeTheGrace_StartsTheCountAgain()
    {
        var fixture = Build();

        fixture.HoldOverMap(fixture.FromInventory, GraceFrames, EmptyHit(AdjacentTile));
        fixture.Handler.OnDragOver(fixture.FromInventory, null, Point.Zero);
        fixture.HoldOverMap(fixture.FromInventory, GraceFrames, EmptyHit(AdjacentTile));

        Assert.IsNull(fixture.State.ArmedDrop);
    }

    [TestMethod]
    public void AnArmedDropOverAContainer_SaysAdd_AndLightsIt_AndOverAShopSaysTrade()
    {
        var fixture = Build();
        _ = new ArmedDropHover(fixture.Map.MapView, fixture.State, fixture.DropCursorText, fixture.Map.ActionTargetingController);
        PlaceChest(fixture, AdjacentTile);
        fixture.Map.ActionTargetingController.ArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId));

        HoverOver(fixture, AdjacentTile);
        Assert.AreEqual(DropCursorText.AddText, fixture.CursorText.ShownText);
        Assert.AreEqual((ChestEntityId, true), fixture.State.ContainerDropHighlight);

        fixture.Map.ComponentManager.Merge(ChestEntityId, new ShopComponent(acceptedItems: null, buyMultiplier: 1.2f, sellMultiplier: 0.8f));
        HoverOver(fixture, AdjacentTile);
        Assert.AreEqual(DropCursorText.TradeText, fixture.CursorText.ShownText);
        Assert.AreEqual((ChestEntityId, true), fixture.State.ContainerDropHighlight);

        fixture.Map.ActionTargetingController.CancelArmedOrPendingAction();
        Assert.IsNull(fixture.State.ContainerDropHighlight);
        Assert.AreEqual(string.Empty, fixture.CursorText.ShownText);
    }

    private static void PlaceChest(Fixture fixture, Vector3Int position)
    {
        var transform = new TransformComponent(position, new Vector2Byte(1, 1));
        fixture.Map.ComponentManager.Merge(ChestEntityId, transform);
        fixture.Map.World.PlaceEntityOnMap(ChestEntityId, position, ref transform);
        fixture.Map.ComponentManager.Merge(ChestEntityId, new ContainerComponent());
    }

    private static void HoverOver(Fixture fixture, Vector3Int tile)
    {
        var mapWindow = fixture.Map.MapWindow;
        for (var screenY = (int)mapWindow.ContentAbsolutePosition.Y; screenY < mapWindow.Rectangle.Bottom; screenY++)
        {
            for (var screenX = (int)mapWindow.ContentAbsolutePosition.X; screenX < mapWindow.Rectangle.Right; screenX++)
            {
                if (mapWindow.TryGetPointerHit(new Point(screenX, screenY), out var hit) && hit.Tile == tile)
                {
                    fixture.Map.ActionTargetingController.UpdateHoveredTile(new Point(screenX, screenY), mapWindow.ContentAbsolutePosition);
                    return;
                }
            }
        }

        Assert.Fail($"{tile} is not in the map window's view.");
    }

    [TestMethod]
    public void EndingTheDrag_DisarmsTheDropItArmed_AndClearsTheCursor()
    {
        var fixture = Build();
        fixture.HoldOverMap(fixture.FromInventory, GraceFrames + 1, EmptyHit(AdjacentTile));

        fixture.Handler.OnDragEnded(fixture.FromInventory);

        Assert.IsFalse(fixture.State.IsAnythingArmed);
        Assert.AreEqual(string.Empty, fixture.CursorText.ShownText);
    }

    [TestMethod]
    public void AHotbarDrag_SaysUnbindOffTheSlots_AndNeverArmsADrop()
    {
        var fixture = Build();
        var fromSlot = new DragPayload(DragPayloadOrigin.HotbarSlot, ItemStackInstanceId: fixture.StackInstanceId, OriginSlot: HotkeySlot.Slot1);

        fixture.HoldOverMap(fromSlot, GraceFrames + 1, EmptyHit(AdjacentTile));

        Assert.IsNull(fixture.State.ArmedDrop);
        Assert.AreEqual(DropCursorText.UnbindText, fixture.CursorText.ShownText);

        fixture.Handler.OnDragEnded(fromSlot);
        Assert.AreEqual(string.Empty, fixture.CursorText.ShownText);
    }

    [TestMethod]
    public void OverAHotbarSlot_AnythingASlotCanHoldSaysBind()
    {
        var fixture = Build();
        var overSlot = new HotbarSlotDropTarget(null!, HotkeySlot.Slot2);
        var fromSlot = new DragPayload(DragPayloadOrigin.HotbarSlot, ActionId: Guid.NewGuid(), OriginSlot: HotkeySlot.Slot1);
        var currency = new DragPayload(DragPayloadOrigin.Currency, CurrencyType: Game.Modules.Currency.CurrencyType.Gold, OriginEntityId: PlayerEntityId);

        fixture.Handler.OnDragOver(fixture.FromInventory, overSlot, Point.Zero);
        Assert.AreEqual(DropCursorText.BindText, fixture.CursorText.ShownText, "An item from the inventory.");

        fixture.Handler.OnDragOver(fromSlot, overSlot, Point.Zero);
        Assert.AreEqual(DropCursorText.BindText, fixture.CursorText.ShownText, "An action from another slot.");

        fixture.Handler.OnDragOver(new DragPayload(DragPayloadOrigin.ActionCell, ActionId: Guid.NewGuid()), overSlot, Point.Zero);
        Assert.AreEqual(DropCursorText.BindText, fixture.CursorText.ShownText, "An action from the Actions window.");

        fixture.Handler.OnDragOver(currency, overSlot, Point.Zero);
        Assert.AreEqual(string.Empty, fixture.CursorText.ShownText, "Currency never binds.");

        fixture.Handler.OnDragOver(new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: 99, OriginEntityId: ChestEntityId), overSlot, Point.Zero);
        Assert.AreEqual(DropCursorText.TakeAndBindText, fixture.CursorText.ShownText, "An item out of a chest.");
        Assert.IsFalse(fixture.DropCursorText.IsDragForHotbar, "How much is taken is still shown.");
    }

    [TestMethod]
    public void LeavingAHotbarSlot_StopsSayingBind_WhateverIsDragged()
    {
        var fixture = Build();
        var overSlot = new HotbarSlotDropTarget(null!, HotkeySlot.Slot2);
        var drags = new[]
        {
            (Drag: fixture.FromInventory, TextOffTheSlot: string.Empty),
            (Drag: new DragPayload(DragPayloadOrigin.ActionCell, ActionId: Guid.NewGuid()), TextOffTheSlot: string.Empty),
            (Drag: new DragPayload(DragPayloadOrigin.ActionCell, MenuCommandId: Guid.NewGuid()), TextOffTheSlot: string.Empty),
            (Drag: new DragPayload(DragPayloadOrigin.HotbarSlot, ActionId: Guid.NewGuid(), OriginSlot: HotkeySlot.Slot1), TextOffTheSlot: DropCursorText.UnbindText),
        };

        foreach (var (drag, textOffTheSlot) in drags)
        {
            foreach (var offTheSlot in new object?[] { null, EmptyHit(AdjacentTile) })
            {
                fixture.Handler.OnDragOver(drag, overSlot, Point.Zero);
                Assert.AreEqual(DropCursorText.BindText, fixture.CursorText.ShownText);

                fixture.Handler.OnDragOver(drag, offTheSlot, Point.Zero);
                Assert.AreEqual(textOffTheSlot, fixture.CursorText.ShownText, $"{drag.Origin}");
            }

            fixture.Handler.OnDragEnded(drag);
        }
    }

    [TestMethod]
    public void WhateverRefusesFirst_SaysWhy_InPlaceOfAnyOtherText_UntilNothingDoes()
    {
        var fixture = Build();
        var overSlot = new HotbarSlotDropTarget(null!, HotkeySlot.Slot2);
        var currency = new DragPayload(DragPayloadOrigin.Currency, CurrencyType: Game.Modules.Currency.CurrencyType.Gold, OriginEntityId: 99);

        fixture.SecondRefusal.Reason = "second";
        fixture.Handler.OnDragOver(fixture.FromInventory, overSlot, Point.Zero);
        Assert.AreEqual("second", fixture.CursorText.ShownText);

        fixture.FirstRefusal.Reason = "first";
        fixture.Handler.OnDragOver(fixture.FromInventory, overSlot, Point.Zero);
        Assert.AreEqual("first", fixture.CursorText.ShownText);
        fixture.Handler.OnDragOver(currency, null, Point.Zero);
        Assert.AreEqual("first", fixture.CursorText.ShownText, "A drag with no text of its own.");

        fixture.FirstRefusal.Reason = null;
        fixture.SecondRefusal.Reason = null;
        fixture.Handler.OnDragOver(currency, null, Point.Zero);
        Assert.AreEqual(string.Empty, fixture.CursorText.ShownText);
        fixture.Handler.OnDragOver(fixture.FromInventory, overSlot, Point.Zero);
        Assert.AreEqual(DropCursorText.BindText, fixture.CursorText.ShownText);
    }

    [TestMethod]
    public void ARefusedDragOverTheMap_StillArmsItsDrop_AndTheEndOfTheDragClearsTheReason()
    {
        var fixture = Build();
        fixture.FirstRefusal.Reason = "refused";

        fixture.HoldOverMap(fixture.FromInventory, GraceFrames + 1, EmptyHit(AdjacentTile));
        Assert.IsNotNull(fixture.State.ArmedDrop);
        Assert.AreEqual("refused", fixture.CursorText.ShownText);

        fixture.Handler.OnDragEnded(fixture.FromInventory);
        Assert.AreEqual(string.Empty, fixture.CursorText.ShownText);
    }

    [TestMethod]
    public void AMenuArmedDrop_SaysDrop_UntilItIsDisarmed()
    {
        var fixture = Build();

        fixture.Map.ActionTargetingController.ArmDrop(ItemDrop.OneUnitOf(fixture.StackInstanceId));
        Assert.AreEqual(DropCursorText.DropText, fixture.CursorText.ShownText);

        fixture.Map.ActionTargetingController.CancelArmedOrPendingAction();
        Assert.AreEqual(string.Empty, fixture.CursorText.ShownText);
    }

    [TestMethod]
    public void AnotherPersistentMessage_IsNeverHiddenByTheDropText()
    {
        var fixture = Build();
        fixture.CursorText.ShowPersistent(new object(), "Select next item...");

        fixture.Handler.OnDragEnded(fixture.FromInventory);

        Assert.AreEqual("Select next item...", fixture.CursorText.ShownText);
    }

    [TestMethod]
    public void ACtrlDragOverTheMap_ArmsHalf()
    {
        var fixture = Build();
        fixture.HoldOverMap(fixture.FromInventory.WithAmountFor(KeyModifiers.Control, 3), GraceFrames + 1, EmptyHit(AdjacentTile));
        Assert.AreEqual(ItemDrop.OfStack(fixture.StackInstanceId, TransferAmount.Half), fixture.State.ArmedDrop);
    }

    [TestMethod]
    public void ADragOfSeveralStacksOverTheMap_ArmsThemAsOneDrop_AndTheEndOfTheDragDisarmsIt()
    {
        var fixture = Build();
        var other = InventoryActions.AddItem(fixture.Map.ComponentManager, PlayerEntityId, Guid.NewGuid(), quantity: 1);
        var stacks = new ItemStackInstanceIds([fixture.StackInstanceId, other]);
        var several = new DragPayload(DragPayloadOrigin.InventoryCell, SeveralStacks: new DraggedStacks(stacks, other), OriginEntityId: PlayerEntityId);

        fixture.HoldOverMap(several, GraceFrames + 1, EmptyHit(AdjacentTile));
        Assert.AreEqual(ItemDrop.OfStacks(stacks, TransferAmount.Whole), fixture.State.ArmedDrop);

        fixture.Handler.OnDragEnded(several);
        Assert.IsNull(fixture.State.ArmedDrop);
    }

    [TestMethod]
    public void TheGhostOfSeveralStacks_NumbersTheUnitsTheyGiveTogether_AndNothingForAllOfThem()
    {
        var components = BuiltInTestComponents.RegisterAll(new Engine.ECS.Components.ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: 1);
        var stacks = new ItemStackInstanceIds([InventoryActions.AddItem(components, 1, Guid.NewGuid(), 5), InventoryActions.AddItem(components, 1, Guid.NewGuid(), 2)]);
        var ghost = new DragGhostContent(new PointerState(), null!, world, null!, null!, new Game.Views.InventoryView(components, new ItemCatalog(), world), null!, TestFonts.Shared, null!, null!, null!);

        Assert.AreEqual("5", ghost.AmountTextOf(new DragPayload(DragPayloadOrigin.InventoryCell, OriginEntityId: 1, Amount: TransferAmount.Exactly(3)), 1, stacks));
        Assert.IsNull(ghost.AmountTextOf(new DragPayload(DragPayloadOrigin.InventoryCell, OriginEntityId: 1, Amount: TransferAmount.Whole), 1, stacks));
        Assert.AreEqual("?", ghost.AmountTextOf(new DragPayload(DragPayloadOrigin.InventoryCell, OriginEntityId: 1, AsksForAmount: true), 1, stacks));
    }

    [TestMethod]
    public void TheGhost_NumbersAPart_AsksForAnAmountStillToCome_AndNumbersNothingOverASlot()
    {
        var fixture = Build();
        var ghost = new DragGhostContent(new PointerState(), fixture.Map.ActionTargetingController, fixture.Map.World, null!, null!, null!, null!, TestFonts.Shared, null!, null!, fixture.DropCursorText);
        var drag = fixture.FromInventory;

        Assert.IsNull(ghost.AmountTextOf(drag, 20));
        Assert.AreEqual("10", ghost.AmountTextOf(drag.WithAmountFor(KeyModifiers.Control, 20), 20));
        Assert.AreEqual("?", ghost.AmountTextOf(drag.WithAmountFor(KeyModifiers.Shift, 20), 20));
        Assert.AreEqual("?", ghost.AmountTextOf(drag.WithAmountFor(KeyModifiers.Shift | KeyModifiers.Control, 20), 20));
        Assert.IsNull(ghost.AmountTextOf(drag.WithAmountFor(KeyModifiers.Shift, 1), 1));

        fixture.DropCursorText.SetDragText(DropCursorText.BindText);
        Assert.IsNull(ghost.AmountTextOf(drag.WithAmountFor(KeyModifiers.Control, 20), 20));
    }

    [TestMethod]
    public void OverThePlayersOwnInventory_TheCursorSaysSplitOrCombine_OnlyWhereAReleaseWouldDoIt()
    {
        var fixture = Build();
        var equalStackInstanceId = InventoryActions.SplitStack(fixture.Map.ComponentManager, PlayerEntityId, fixture.StackInstanceId, TransferAmount.Exactly(1), fixture.Map.World);
        var otherStackInstanceId = InventoryActions.AddItem(fixture.Map.ComponentManager, PlayerEntityId, Guid.NewGuid(), quantity: 1);
        var whole = fixture.FromInventory;
        var half = whole.WithAmountFor(KeyModifiers.Control, 2);

        string TextOver(DragPayload drag, int entityId, uint? stackInstanceId)
        {
            fixture.Handler.OnDragOver(drag, new InventoryDropTarget(entityId, stackInstanceId), Point.Zero);
            return fixture.CursorText.ShownText;
        }

        Assert.AreEqual(DropCursorText.CombineText, TextOver(whole, PlayerEntityId, equalStackInstanceId));
        Assert.AreEqual(DropCursorText.CombineText, TextOver(half, PlayerEntityId, equalStackInstanceId));
        Assert.AreEqual(DropCursorText.SplitText, TextOver(half, PlayerEntityId, null));
        Assert.AreEqual(DropCursorText.SplitText, TextOver(half, PlayerEntityId, otherStackInstanceId));
        Assert.AreEqual(string.Empty, TextOver(half, PlayerEntityId, fixture.StackInstanceId));
        Assert.AreEqual(string.Empty, TextOver(whole, PlayerEntityId, null));
        Assert.AreEqual(string.Empty, TextOver(whole, PlayerEntityId, otherStackInstanceId));
        Assert.AreEqual(string.Empty, TextOver(half, ChestEntityId, null));

        fixture.Handler.OnDragOver(whole with { OriginSlot = HotkeySlot.Slot2, OriginEntityId = null }, new InventoryDropTarget(PlayerEntityId, equalStackInstanceId), Point.Zero);
        Assert.AreEqual(DropCursorText.UnbindText, fixture.CursorText.ShownText);
    }
}
