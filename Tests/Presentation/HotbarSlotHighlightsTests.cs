using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Views;
using Microsoft.Xna.Framework;
using Presentation.Input.DragDrop;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Menus;
using Tests.UIEngine;
using UIEngine.Input;
using UIEngine.Rendering;
using UIEngine.UI;
using UIEngine.UI.ColorPalettes;

namespace Tests.Presentation;

/// <summary>What a hotbar slot hands to Element.Draw's steps for each state it can be in.</summary>
[TestClass]
[DoNotParallelize]
public sealed class HotbarSlotHighlightsTests
{
    private const int PlayerEntityId = 1;
    private const HotkeySlot BoundSlot = HotkeySlot.Slot2;
    private static readonly Guid AppleId = Guid.NewGuid();

    private sealed record Fixture(HotbarContent Hotbar, MapViewState MapViewState, ContextMenuController ContextMenus, uint BoundStack)
    {
        public HotbarSlotElement Slot(HotkeySlot slot = BoundSlot) => Hotbar.FindSlotElement(slot)!;
    }

    private static Fixture Build()
    {
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: PlayerEntityId);
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(20, 10));
        componentManager.Merge(PlayerEntityId, new Game.Modules.Actions.Components.HotkeyExpansionUnlockComponent(3));
        var itemCatalog = new ItemCatalog();
        itemCatalog.Register(new ItemDefinition(AppleId, "Apple", null, "a", Color.White, Tags: [], Effects: []));
        var boundStack = InventoryActions.AddItem(componentManager, PlayerEntityId, AppleId, quantity: 5);
        componentManager.Merge(PlayerEntityId, new ItemHotkeyBindingComponent(BoundSlot, boundStack));

        var fontService = TestFonts.Shared;
        var pool = TestElementPoolServiceFactory.Create(fontService);
        var contextMenus = TestElementPoolServiceFactory.CreateContextMenuController(pool, new UiLayerStack());
        var mapViewState = new MapViewState();
        var hotbar = new HotbarContent(world, mapViewState, new HotkeyBindingView(componentManager), new InventoryView(componentManager, itemCatalog, world), TestActionStateViews.Over(componentManager, new ActionCatalog(), itemCatalog), new HotkeyBindingCommands(componentManager, itemCatalog, new EventBus(), TestActionStateViews.EntityActions(componentManager)), itemCatalog, fontService, new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver), new Vector2(1920, 1080), simulationClock: new SimulationClock(), menuCommands: new MenuCommandCatalog(), inputActions: TestFrameKeys.DefaultGameActions, contextMenus: contextMenus);

        var hostWindow = pool.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = hotbar.Size, DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.SetContent(hotbar);
        hostWindow.Initialize();
        hotbar.Update(new GameTime());
        return new Fixture(hotbar, mapViewState, contextMenus, boundStack);
    }

    private static ElementHighlight Vignette(float strength) => ElementHighlight.Glow(WindowPalette.Hover, GlowMode.InteriorFade, strength);

    private static ElementHighlight[] HighlightsOverContentOf(Element element)
    {
        var highlights = new List<ElementHighlight>();
        element.AddHighlightsOverContent(highlights);
        return [.. highlights];
    }

    [TestMethod]
    public void ASlotWithNothingGoingOn_HasOnlyItsVignette()
    {
        var fixture = Build();

        CollectionAssert.AreEqual(new[] { Vignette(1f) }, HighlightsOverContentOf(fixture.Slot(HotkeySlot.Slot3)));
        Assert.AreEqual(1f, ((Element)fixture.Slot(HotkeySlot.Slot3)).BorderOpacity);
    }

    [TestMethod]
    public void ADrag_InvitesTheDropOnAnUnlockedSlot_ButNotOnALockedOne()
    {
        var fixture = Build();

        fixture.Hotbar.BeginAcceptingDrag(new DragPayload(DragPayloadOrigin.HotbarSlot, ItemStackInstanceId: fixture.BoundStack, OriginSlot: BoundSlot));

        CollectionAssert.Contains(HighlightsOverContentOf(fixture.Slot(HotkeySlot.Slot3)), HotbarContent.AcceptingDrag);
        CollectionAssert.DoesNotContain(HighlightsOverContentOf(fixture.Slot(HotkeySlot.Slot5)), HotbarContent.AcceptingDrag);
    }

    [TestMethod]
    public void ALockedSlot_IsDimmed()
    {
        var locked = Build().Slot(HotkeySlot.Slot5);

        Assert.IsFalse(locked.IsActive);
        CollectionAssert.AreEqual(new[] { Vignette(0.5f) }, HighlightsOverContentOf(locked));
        Assert.AreEqual(0.5f, ((Element)locked).BorderOpacity);
    }

    [TestMethod]
    public void ASlotHoldingTheSelectedItem_ArmedWithItsMenuOpenAndADragHeld_GlowsForEach_TheDragLast()
    {
        var fixture = Build();
        var slot = fixture.Slot();
        var vignette = HighlightsOverContentOf(slot).Single();

        fixture.MapViewState.ItemSelection.SelectAll(PlayerEntityId, [fixture.BoundStack]);
        CollectionAssert.AreEqual(new[] { GridCellHighlights.Selected, vignette }, HighlightsOverContentOf(slot));

        fixture.MapViewState.ArmedSlot = BoundSlot;
        CollectionAssert.AreEqual(new[] { GridCellHighlights.Selected, vignette, GridCellHighlights.Selected }, HighlightsOverContentOf(slot));

        fixture.ContextMenus.Open(Vector2.Zero, [new DropdownOption("Drop", null, true, static () => { })], slot);
        fixture.Hotbar.BeginAcceptingDrag(new DragPayload(DragPayloadOrigin.InventoryCell, ItemStackInstanceId: fixture.BoundStack));
        CollectionAssert.AreEqual(new[] { GridCellHighlights.Selected, vignette, GridCellHighlights.Selected, GridCellHighlights.ContextMenuTarget, HotbarContent.AcceptingDrag }, HighlightsOverContentOf(slot));
    }

    [TestMethod]
    public void ASlotsText_IsDrawnAsLabels_OverItsGlows()
    {
        Assert.IsTrue(((Element)Build().Slot()).HasLabels);
    }

    [TestMethod]
    public void ASlotsBorder_IsPartOfTheSlot_AndTakesClicks()
    {
        var fixture = Build();
        var clicked = new List<HotkeySlot>();
        fixture.Hotbar.SlotClicked += clicked.Add;
        var bounds = fixture.Slot().Rectangle;

        Assert.IsTrue(fixture.Slot().HandleClick(bounds.Location));
        Assert.IsTrue(fixture.Slot().HandleClick(new Point(bounds.Right - 1, bounds.Bottom - 1)));

        CollectionAssert.AreEqual(new[] { BoundSlot, BoundSlot }, clicked);
    }
}
