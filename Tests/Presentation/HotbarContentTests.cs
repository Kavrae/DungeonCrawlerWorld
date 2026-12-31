using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.Input;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Menus;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>
/// HotbarContent's Draw/Update logic needs a real GraphicsDevice to exercise (the sprite effect batch,
/// RadialFillRenderer) -- the same reason ActionLockContent/PlayerResourceBarContent/
/// PlayerStatusEffectsContent have no test coverage either; verified by running the game
/// instead (see CLAUDE.md's UI-change rule). Size is the one piece of this class that's pure
/// arithmetic with no rendering dependency, so it's worth covering directly. The bind/unbind/
/// hit-test query methods (added for UiInputController's content-drag path) touch only
/// component pools and geometry -- no batch involved -- so they're covered here too.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class HotbarContentTests
{
    private const int PlayerEntityId = 1;

    private static readonly Vector2 ScreenSize = new(1920, 1080);

    [TestMethod]
    public void Size_DefaultTenUnlockedExpansionSlots_AccountsForBaseUtilityAndTwoExpansionRows()
    {
        // Default 10 unlocked Expansion slots (no HotkeyExpansionUnlockComponent registered on
        // the player -- see HotbarContent.GetUnlockedExpansionSlots' fallback) -- 2 rows visible.
        // Width: Base (3 slots) + gap + Utility (1 slot) + gap + Expansion (5-wide, always
        // full width regardless of row count). Height: 2 Expansion rows. SlotGap (1) and
        // GroupGap (10) are HotbarContent's own private constants, duplicated here rather than
        // exposed publicly just for this test -- keep in sync if those ever change.
        const float slotGap = 1f;
        const float groupGap = 10f;

        var (hotbar, _) = Build();
        var slotSize = HotbarContent.SlotSize;

        var baseWidth = 3 * slotSize.X + 2 * slotGap;
        var expansionWidth = 5 * slotSize.X + 4 * slotGap;
        var expectedWidth = baseWidth + groupGap + slotSize.X + groupGap + expansionWidth;
        var expectedHeight = 2 * slotSize.Y + slotGap;

        Assert.AreEqual(expectedWidth, hotbar.Size.X, 0.01f);
        Assert.AreEqual(expectedHeight, hotbar.Size.Y, 0.01f);
    }

    private static (HotbarContent Hotbar, ComponentManager ComponentManager) Build(byte? unlockedExpansionSlots = null, ActionCatalog? actionCatalog = null)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 10));
        if (unlockedExpansionSlots is { } unlockedSlotCount)
        {
            componentManager.Merge(PlayerEntityId, new HotkeyExpansionUnlockComponent(unlockedSlotCount));
        }

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);

        var hotbar = new HotbarContent(
            world, new MapViewState(), new HotkeyBindingView(componentManager), new InventoryView(componentManager, new ItemCatalog(), world), TestActionStateViews.Over(componentManager), new HotkeyBindingCommands(componentManager, new ItemCatalog(), new EventBus(), TestActionStateViews.EntityActions(componentManager, actionCatalog)), new ItemCatalog(),
            fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), ScreenSize, simulationClock: new SimulationClock(), menuCommands: new MenuCommandCatalog(), inputActions: TestFrameKeys.DefaultGameActions);

        var hostWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = hotbar.Size, DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.SetContent(hotbar);
        hostWindow.Initialize();

        return (hotbar, componentManager);
    }

    [TestMethod]
    public void TheFirstSlotElement_IsBase1_AtTheLeftOfTheVerticallyCenteredBaseRow()
    {
        var (hotbar, _) = Build();

        // Base is vertically centered against Expansion's current (2-row) height, not flush at
        // the top -- the window's own vertical center always falls inside Base1's row.
        var bounds = hotbar.GetSlotBounds(HotkeySlot.Base1);

        Assert.IsTrue(bounds.Contains(new Point(1, (int)(hotbar.Size.Y / 2f))));
        Assert.AreEqual(HotkeySlot.Base1, hotbar.FindSlotElement(HotkeySlot.Base1)!.Slot);
    }

    [TestMethod]
    [DataRow((byte)5)]
    [DataRow((byte)10)]
    [DataRow((byte)20)]
    public void TheDefaultAttackSlot_IsDirectlyAboveF_BetweenBaseAndExpansion_WhateverIsUnlocked(byte unlockedExpansionSlots)
    {
        var (hotbar, _) = Build(unlockedExpansionSlots);

        var defaultAttack = hotbar.GetSlotBounds(HotkeySlot.DefaultAttack);
        var utility = hotbar.GetSlotBounds(HotkeySlot.Utility1);

        Assert.AreEqual(defaultAttack.X, utility.X);
        Assert.AreEqual(0, defaultAttack.Y);
        Assert.AreEqual(HotbarContent.SlotSize.Y + 1f, utility.Y, 1f);
        Assert.IsLessThan(defaultAttack.Left, hotbar.GetSlotBounds(HotkeySlot.Base3).Right);
        Assert.IsLessThan(hotbar.GetSlotBounds(HotkeySlot.Slot1).Left, defaultAttack.Right);
    }

    [TestMethod]
    public void TheBar_IsTwoRowsTallWithOneRowOfExpansionSlots_WhichIsCentredBesideBase()
    {
        var (oneRow, _) = Build(unlockedExpansionSlots: 5);
        var (twoRows, _) = Build(unlockedExpansionSlots: 10);

        Assert.AreEqual(twoRows.Size, oneRow.Size);
        Assert.AreEqual(oneRow.GetSlotBounds(HotkeySlot.Base1).Y, oneRow.GetSlotBounds(HotkeySlot.Slot1).Y);
        Assert.AreEqual(twoRows.GetSlotBounds(HotkeySlot.DefaultAttack).Y, twoRows.GetSlotBounds(HotkeySlot.Slot1).Y);
        Assert.AreEqual(twoRows.GetSlotBounds(HotkeySlot.Utility1).Y, twoRows.GetSlotBounds(HotkeySlot.Slot6).Y);
    }

    [TestMethod]
    public void OnlyTheDefaultAttackSlot_HasNoKey_AndShowsACursor()
    {
        Assert.AreEqual(HotkeySlot.DefaultAttack, HotkeySlotLayout.Entries.Single(entry => GameInputActions.ForSlot(entry.Slot) is null).Slot);
        Assert.AreEqual("⬉", HotkeySlotLayout.GetKeyLabel(HotkeySlot.DefaultAttack, TestFrameKeys.DefaultGameActions));
        Assert.AreEqual("F", HotkeySlotLayout.GetKeyLabel(HotkeySlot.Utility1, TestFrameKeys.DefaultGameActions));
        CollectionAssert.AreEquivalent(Enum.GetValues<HotkeySlot>(), HotkeySlotLayout.Entries.Select(entry => entry.Slot).ToArray());
    }

    [TestMethod]
    public void SeveralStacks_AreRefusedOnEverySlot_WhichInvitesNoDrop()
    {
        var (hotbar, componentManager) = Build();
        var handler = TestHotbarDropHandlers.For(hotbar, componentManager, new TestPlayerQuery(PlayerEntityId));
        var several = new DragPayload(DragPayloadOrigin.InventoryCell, SeveralStacks: new DraggedStacks(new ItemStackInstanceIds([7u, 8u]), 7u), OriginEntityId: PlayerEntityId);
        var slot = new HotbarSlotDropTarget(hotbar, HotkeySlot.Slot3);

        handler.OnDragGhostShown(several);

        Assert.IsFalse(hotbar.IsAcceptingDrag);
        Assert.IsTrue(handler.IsDropRefusedAt(several, slot, Point.Zero));
        Assert.IsFalse(handler.TryDrop(several, slot, Point.Zero));
        Assert.IsFalse(hotbar.TryGetBoundItemStackInstanceId(HotkeySlot.Slot3, out _));
    }

    [TestMethod]
    public void ADragTheDefaultAttackSlotCantHold_IsRefusedThereAlone_AndTheSlotItCameFromKeepsItsBinding()
    {
        var actionCatalog = new ActionCatalog();
        actionCatalog.Register(TestContent.Action(BuiltInActionIds.Heal));
        actionCatalog.Register(TestContent.Action(BuiltInActionIds.PowerAttack));
        var (hotbar, componentManager) = Build(actionCatalog: actionCatalog);
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(BuiltInActionIds.Heal, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(BuiltInActionIds.PowerAttack, overrideDefinition: null));
        var handler = TestHotbarDropHandlers.For(hotbar, componentManager, new TestPlayerQuery(PlayerEntityId));
        var defaultAttackSlot = new HotbarSlotDropTarget(hotbar, HotkeySlot.DefaultAttack);
        var otherSlot = new HotbarSlotDropTarget(hotbar, HotkeySlot.Slot3);
        hotbar.BindAction(HotkeySlot.Slot1, BuiltInActionIds.Heal);
        hotbar.BindItem(HotkeySlot.Slot2, 7u);

        var refused = new[]
        {
            new DragPayload(DragPayloadOrigin.HotbarSlot, ActionId: BuiltInActionIds.Heal, OriginSlot: HotkeySlot.Slot1),
            new DragPayload(DragPayloadOrigin.HotbarSlot, ItemStackInstanceId: 7u, OriginSlot: HotkeySlot.Slot2),
            new DragPayload(DragPayloadOrigin.ActionCell, MenuCommandId: BuiltInMenuCommandIds.Inventory),
        };
        foreach (var drag in refused)
        {
            handler.OnDragGhostShown(drag);
            Assert.IsFalse(hotbar.IsSlotAcceptingDrag(HotkeySlot.DefaultAttack));
            Assert.IsTrue(hotbar.IsSlotAcceptingDrag(HotkeySlot.Slot3));
            Assert.IsTrue(handler.IsDropRefusedAt(drag, defaultAttackSlot, Point.Zero));
            Assert.IsFalse(handler.IsDropRefusedAt(drag, otherSlot, Point.Zero));
            handler.TryDrop(drag, defaultAttackSlot, Point.Zero);
            handler.OnDragEnded(drag);
        }

        Assert.IsTrue(hotbar.TryGetBoundActionId(HotkeySlot.Slot1, out _));
        Assert.IsTrue(hotbar.TryGetBoundItemStackInstanceId(HotkeySlot.Slot2, out _));
        Assert.IsFalse(hotbar.TryGetBoundActionId(HotkeySlot.DefaultAttack, out _));

        var attack = new DragPayload(DragPayloadOrigin.ActionCell, ActionId: BuiltInActionIds.PowerAttack);
        handler.OnDragGhostShown(attack);
        Assert.IsTrue(hotbar.IsSlotAcceptingDrag(HotkeySlot.DefaultAttack));
        Assert.IsFalse(handler.IsDropRefusedAt(attack, defaultAttackSlot, Point.Zero));
        Assert.IsTrue(handler.TryDrop(attack, defaultAttackSlot, Point.Zero));
        Assert.IsTrue(hotbar.TryGetBoundActionId(HotkeySlot.DefaultAttack, out var bound));
        Assert.AreEqual(BuiltInActionIds.PowerAttack, bound);
    }

    [TestMethod]
    public void EverySlotElement_IsSlotSizeFromTheFirstLayout()
    {
        var (hotbar, _) = Build();

        foreach (var entry in HotkeySlotLayout.Entries)
        {
            if (hotbar.FindSlotElement(entry.Slot) is { } slotElement)
            {
                Assert.AreEqual(HotbarContent.SlotSize, slotElement.CurrentSize, $"{entry.Slot}");
            }
        }
    }

    [TestMethod]
    public void ASlotInAnUnrevealedPage_HasNoElement()
    {
        var (hotbar, _) = Build();

        Assert.IsNull(hotbar.FindSlotElement(HotkeySlot.Slot20));
        Assert.AreEqual(Rectangle.Empty, hotbar.GetSlotBounds(HotkeySlot.Slot20));
    }

    [TestMethod]
    public void BindItem_WritesTheBinding()
    {
        var (hotbar, componentManager) = Build();
        var itemId = 42u;

        hotbar.BindItem(HotkeySlot.Slot3, itemId);

        Assert.IsTrue(hotbar.TryGetBoundItemStackInstanceId(HotkeySlot.Slot3, out var boundItemId));
        Assert.AreEqual(itemId, boundItemId);
    }

    [TestMethod]
    public void BindItem_ClearsAnyExistingActionBindingOnTheSameSlot()
    {
        var (hotbar, componentManager) = Build();
        var actionId = Guid.NewGuid();
        componentManager.GetMultiPool<ActionHotkeyBindingComponent>().Add(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot3, actionId));

        hotbar.BindItem(HotkeySlot.Slot3, 7u);

        Assert.IsFalse(ActionHotkeyBindingQueries.TryGet(componentManager.GetMultiPool<ActionHotkeyBindingComponent>(), PlayerEntityId, HotkeySlot.Slot3, out _));
    }

    [TestMethod]
    public void BindItem_CalledTwiceOnTheSameSlot_ReplacesTheEarlierItem()
    {
        var (hotbar, componentManager) = Build();
        var firstItemId = 11u;
        var secondItemId = 12u;

        hotbar.BindItem(HotkeySlot.Slot3, firstItemId);
        hotbar.BindItem(HotkeySlot.Slot3, secondItemId);

        Assert.IsTrue(hotbar.TryGetBoundItemStackInstanceId(HotkeySlot.Slot3, out var boundItemId));
        Assert.AreEqual(secondItemId, boundItemId);
        Assert.AreEqual(1, componentManager.GetMultiPool<ItemHotkeyBindingComponent>().CountForEntity(PlayerEntityId));
    }

    [TestMethod]
    public void UnbindItemSlot_RemovesTheBinding()
    {
        var (hotbar, _) = Build();
        var itemId = 42u;
        hotbar.BindItem(HotkeySlot.Slot3, itemId);

        hotbar.UnbindItemSlot(HotkeySlot.Slot3);

        Assert.IsFalse(hotbar.TryGetBoundItemStackInstanceId(HotkeySlot.Slot3, out _));
    }

    [TestMethod]
    public void UnbindItemSlot_NoBindingPresent_DoesNotThrow()
    {
        var (hotbar, _) = Build();

        hotbar.UnbindItemSlot(HotkeySlot.Slot3);
    }

    [TestMethod]
    public void TryGetBoundItemStackInstanceId_NoBindingOnThatSlot_ReturnsFalse()
    {
        var (hotbar, _) = Build();

        Assert.IsFalse(hotbar.TryGetBoundItemStackInstanceId(HotkeySlot.Slot1, out _));
    }
}
