using Engine.ECS.Components;
using Engine.ECS.Context;
using Engine.ECS.Systems;
using Engine.Math;
using Game.Blueprints.Composites;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Actions.Activators;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.ItemPiles;
using Game.Modules.Inventory.Components;
using Game.Spawning;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;
using Presentation.UI;
using Presentation.UI.Content;
using Presentation.UI.Menus;
using Tests.UIEngine;
using UIEngine.Rendering;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>A toggle item in the UI: pressed or activated it is queued at once and never armed, its menu option names what it will do, and a lit stack keeps a cell of its own.</summary>
[TestClass]
[DoNotParallelize]
public sealed class ToggleItemPresentationTests
{
    private const int GridPlayerEntityId = 1;
    private const uint LockedUntilFrame = 1000;

    private static readonly Vector3Int Start = new(10, 10, (int)MapLayer.Ground);

    private sealed class InputHarness
    {
        public required EcsContext Ecs { get; init; }
        public required ItemCatalog Items { get; init; }
        public required int PlayerEntityId { get; init; }
        public required ActionTargetingController ActionTargeting { get; init; }
        public required MapViewState MapViewState { get; init; }
        public required Game.World.World World { get; init; }
        public required UiLayerStack Layers { get; init; }

        public int ActiveToggleCount => Ecs.ComponentManager.GetMultiPool<ActiveToggleComponent>().CountForEntity(PlayerEntityId);

        /// <summary>Opens a menu window, as the Inventory and Actions windows are: from then on the game runs no frames.</summary>
        public void OpenMenuWindow()
        {
            var window = TestElementPoolServiceFactory.Create(TestFonts.Shared).CreateElement<Window>(null, new ElementOptions());
            Layers.Add(UiLayer.DynamicHud, window);
            Layers.OpenMenuWindow(window);
        }

        public Vector3Int PlayerPosition => Ecs.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId).Position;

        /// <summary>The item pile on tile, if any.</summary>
        public int? PileAt(Vector3Int tile) =>
            World.GetOccupantEntityIdSpanAt(tile).ToArray().Where(Ecs.ComponentManager.GetPackedPool<Game.Modules.ItemPiles.Components.ItemPileComponent>().Has).Cast<int?>().FirstOrDefault();

        private long _frame;

        public void Frame()
        {
            _frame++;
            Ecs.Update(new EngineTime(TimeSpan.Zero, TimeSpan.Zero, IsRunningSlowly: false, FrameCount: _frame));
        }

        public List<InventoryItemStackComponent> IdolStacks()
        {
            var stacks = new List<InventoryItemStackComponent>();
            InventoryQueries.CopyStacksForEntity(Ecs.ComponentManager.GetMultiPool<InventoryItemStackComponent>(), PlayerEntityId, stacks);
            return stacks.Where(stack => stack.ItemDefinitionId == BuiltInItemIds.ToxicIdol).ToList();
        }

        public bool IsIdolLit => IdolStacks().Any(stack => stack.Override?.Activator is ToggleItemActivator { IsToggledOn: true });

        public bool IsPlayerLocked => ActionLockGate.IsBlocked(Ecs.ComponentManager.GetPackedPool<ActionLockComponent>(), PlayerEntityId, _frame);

        public void FrameUntil(Func<bool> condition, int maximumFrames = 300)
        {
            for (var index = 0; index < maximumFrames && !condition(); index++)
            {
                Frame();
            }

            Assert.IsTrue(condition(), $"Not reached within {maximumFrames} frames.");
        }

        public void LockPlayer() =>
            Ecs.ComponentManager.GetPackedPool<ActionLockComponent>().TrySet(PlayerEntityId, Ecs.ComponentManager.GetPackedPool<ActionLockComponent>().GetReadonly(PlayerEntityId) with { UnlockedAtFrame = LockedUntilFrame });
    }

    private static InputHarness BuildInput()
    {
        var map = new Map(new Vector3Int(40, 40, 3));
        var session = GameBootstrapper.Build(ValidatedMods.None, map, TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 100, initialComponentCapacity: 50);
        var world = session.World;
        var ecs = session.EcsContext;
        var components = ecs.ComponentManager;
        session.Internals.ProcessingTierResolver.SetReferencePosition(Start);

        var playerEntityId = ecs.EntityManager.CreateEntity();
        session.Internals.ProcessingTierResolver.PinLocalAndNotify(playerEntityId);
        session.Internals.Factory.Spawn(SpawnRequest.At(session.Catalogs.Definitions.GetId(Player.Id), Start) with { Seed = 1, Size = new Vector2Byte(1, 1), ReservedEntityId = playerEntityId });
        world.PlayerEntityId = playerEntityId;
        components.Merge(playerEntityId, new HotkeyExpansionUnlockComponent(unlockedSlotCount: 10));

        var mapViewState = new MapViewState { TargetingMode = TargetingMode.Target };
        var layers = new UiLayerStack();

        var actionTargeting = new ActionTargetingController(
            world,
            mapViewState,
            TestMapCameras.Over(world),
            layers,
            session.Catalogs.ItemCatalog,
            new TransformView(components),
            new HotkeyBindingView(components),
            new InventoryView(components, session.Catalogs.ItemCatalog, world),
            session.Views.ActionStateView,
            session.Views.TargetingView,
            session.Commands.PlayerCommands,
            simulationClock: ecs.SystemManager.Clock, dropPlacement: new global::Presentation.UI.Inventory.ItemDropPlacement(session.Commands.ItemDropCommands, mapViewState), menuCommands: new MenuCommandCatalog());

        return new InputHarness { Ecs = ecs, Items = session.Catalogs.ItemCatalog, PlayerEntityId = playerEntityId, ActionTargeting = actionTargeting, MapViewState = mapViewState, World = world, Layers = layers };
    }

    [TestMethod]
    public void HotbarPressOnAToggleItem_WindsUpThenTurnsItOn_AndTheNextPressTurnsItOff_WithoutArming()
    {
        var harness = BuildInput();
        harness.FrameUntil(() => !harness.IsPlayerLocked);

        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        Assert.IsNull(harness.MapViewState.ArmedItemStackInstanceId);
        Assert.IsNull(harness.MapViewState.ArmedSlot);
        harness.Frame();

        Assert.IsFalse(harness.IsIdolLit, "The Toxic Idol is Delayed: it winds up first.");
        Assert.IsTrue(harness.Ecs.ComponentManager.GetPackedPool<PendingWindupComponent>().Has(harness.PlayerEntityId));

        harness.FrameUntil(() => harness.IsIdolLit);
        Assert.IsFalse(harness.IsPlayerLocked, "Lit the frame its windup's lock ends.");

        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        harness.Frame();

        Assert.IsFalse(harness.IsIdolLit, "The slot follows the unit it lit, and putting it out is at once.");
        Assert.AreEqual(1, harness.IdolStacks().Sum(stack => stack.Quantity));
        Assert.IsNull(harness.MapViewState.ArmedSlot);
    }

    [TestMethod]
    public void HotbarPressOnAToggleItemInGroundMode_ArmsItAsADrop_AndARepressOverATileBesideThePlayerPutsItDownThere()
    {
        var harness = BuildInput();
        harness.MapViewState.TargetingMode = TargetingMode.Ground;
        harness.FrameUntil(() => !harness.IsPlayerLocked);

        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        for (var frame = 0; frame < 60; frame++)
        {
            harness.Frame();
        }

        Assert.AreEqual(HotkeySlot.Slot6, harness.MapViewState.ArmedSlot, "Turning it on in Ground mode puts it down, so the first press only arms it.");
        Assert.IsFalse(harness.IsIdolLit);

        var besideThePlayer = harness.PlayerPosition + new Vector3Int(1, 0, 0);
        harness.MapViewState.HoveredTile = besideThePlayer;
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        Assert.IsNull(harness.MapViewState.ArmedItemStackInstanceId, "The re-press confirms and disarms.");

        harness.FrameUntil(() => harness.PileAt(besideThePlayer) is not null);
        Assert.IsEmpty(harness.IdolStacks(), "The lit idol was dropped beside the player, as a Drop there would.");
    }

    [TestMethod]
    public void AToggleArmedInGroundMode_SaysItIsNotReady_WhileItCantBeLit()
    {
        var harness = BuildInput();
        harness.MapViewState.TargetingMode = TargetingMode.Ground;
        harness.FrameUntil(() => !harness.IsPlayerLocked);
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        var besideThePlayer = harness.PlayerPosition + new Vector3Int(1, 0, 0);
        harness.MapViewState.HoveredTile = besideThePlayer;
        Assert.IsNull(harness.ActionTargeting.WhyNotPutAimedDropDown(besideThePlayer));

        harness.LockPlayer();

        Assert.IsTrue(harness.ActionTargeting.IsArmedConfirmRefused);
        Assert.AreEqual(ActionTargetingController.NotReadyText, harness.ActionTargeting.WhyNotPutAimedDropDown(besideThePlayer));
    }

    [TestMethod]
    public void ArmingAToggleItemInGroundMode_MakesItsOneUnitTheAimedDrop_SoItShowsAsADrop()
    {
        var harness = BuildInput();
        harness.FrameUntil(() => !harness.IsPlayerLocked);
        var announcements = 0;
        harness.ActionTargeting.ArmedDropChanged += () => announcements++;

        harness.MapViewState.TargetingMode = TargetingMode.Target;
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        Assert.IsNull(harness.ActionTargeting.AimedDrop, "In Target mode it lights at once, carried: nothing is dropped.");
        harness.FrameUntil(() => harness.IsIdolLit);
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        harness.FrameUntil(() => !harness.IsIdolLit && !harness.IsPlayerLocked);

        harness.MapViewState.TargetingMode = TargetingMode.Ground;
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);

        Assert.AreEqual(ItemDrop.OneUnitOf(harness.IdolStacks().Single().StackInstanceId), harness.ActionTargeting.AimedDrop);
        Assert.AreEqual(1, announcements);

        harness.ActionTargeting.CancelArmedOrPendingAction();
        Assert.IsNull(harness.ActionTargeting.AimedDrop);
        Assert.AreEqual(2, announcements);
    }

    /// <summary>Confirms what is armed on tile the way named: a double-tap or single re-press of slot, or a map click.</summary>
    private static void Confirm(InputHarness harness, HotkeySlot slot, Vector3Int tile, ConfirmGesture gesture)
    {
        harness.MapViewState.HoveredTile = tile;
        if (gesture == ConfirmGesture.Click)
        {
            harness.ActionTargeting.TryConfirmActivationAtTile(tile);
            return;
        }

        if (gesture == ConfirmGesture.Repress)
        {
            for (var frame = 0; frame <= global::UIEngine.Input.UiInputController.DoubleClickWindowFrames; frame++)
            {
                harness.ActionTargeting.AdvanceInputFrame();
            }
        }

        harness.ActionTargeting.HandleHotkeySlotPress(slot);
    }

    public enum ConfirmGesture
    {
        DoubleTap,
        Repress,
        Click,
    }

    [TestMethod]
    [DataRow(ConfirmGesture.Repress)]
    [DataRow(ConfirmGesture.Click)]
    public void AGroundModeToggleArmedOverATileOutOfDropReach_WalksThere_AndIsPutDownLitOnArrival(ConfirmGesture gesture)
    {
        var harness = BuildInput();
        harness.MapViewState.TargetingMode = TargetingMode.Ground;
        harness.FrameUntil(() => !harness.IsPlayerLocked);
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        ArmedWalk? requested = null;
        harness.ActionTargeting.WalkToUseRequested += (walk, _) => requested = walk;
        var farTile = harness.PlayerPosition + new Vector3Int(3, 0, 0);

        harness.MapViewState.HoveredTile = farTile;
        Assert.IsFalse(harness.ActionTargeting.IsArmedConfirmRefused);
        Confirm(harness, HotkeySlot.Slot6, farTile, gesture);

        Assert.AreEqual(farTile, requested?.Selection.AimedTile);
        Assert.IsFalse(harness.IsIdolLit);

        var transform = harness.Ecs.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(harness.PlayerEntityId);
        var besideIt = farTile + new Vector3Int(-1, 0, 0);
        harness.World.MoveEntity(harness.PlayerEntityId, besideIt, transform);
        TestTransforms.Set(harness.Ecs.ComponentManager, harness.PlayerEntityId, transform with { Position = besideIt });
        Assert.IsNull(harness.ActionTargeting.TryActivateAtTile(requested!.Value.Activation, farTile));
        harness.FrameUntil(() => harness.PileAt(farTile) is not null);
    }

    [TestMethod]
    public void AGroundModeToggleDoubleTappedOutOfDropReach_NeverWalks_AndStaysArmed()
    {
        var harness = BuildInput();
        harness.MapViewState.TargetingMode = TargetingMode.Ground;
        harness.FrameUntil(() => !harness.IsPlayerLocked);
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        var walks = 0;
        harness.ActionTargeting.WalkToUseRequested += (_, _) => walks++;

        Confirm(harness, HotkeySlot.Slot6, harness.PlayerPosition + new Vector3Int(3, 0, 0), ConfirmGesture.DoubleTap);

        Assert.AreEqual(0, walks);
        Assert.AreEqual(HotkeySlot.Slot6, harness.MapViewState.ArmedSlot);
    }

    [TestMethod]
    [DataRow(ConfirmGesture.DoubleTap)]
    [DataRow(ConfirmGesture.Repress)]
    [DataRow(ConfirmGesture.Click)]
    public void AGroundModeToggleArmedOverAWallBesideThePlayer_IsRefusedAsADropIs_AndNeverFallsBackToTheFloorNearIt(ConfirmGesture gesture)
    {
        var harness = BuildInput();
        harness.MapViewState.TargetingMode = TargetingMode.Ground;
        harness.FrameUntil(() => !harness.IsPlayerLocked);
        var wallTile = harness.PlayerPosition + new Vector3Int(1, 0, 0);
        harness.World.SetStructure(wallTile, new Game.Terrain.TerrainCell(harness.World.Terrain.GetId(Game.Terrain.BuiltInTerrainIds.StoneWall)));
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);

        harness.MapViewState.HoveredTile = wallTile;
        var walks = 0;
        harness.ActionTargeting.WalkToUseRequested += (_, _) => walks++;

        Assert.IsTrue(harness.ActionTargeting.IsArmedConfirmRefused);
        Confirm(harness, HotkeySlot.Slot6, wallTile, gesture);
        harness.Frame();
        Assert.AreEqual(0, walks);
        Assert.AreEqual(HotkeySlot.Slot6, harness.MapViewState.ArmedSlot);
        Assert.IsFalse(harness.IsIdolLit);
    }

    [TestMethod]
    public void HotbarPressOnAToggleItem_LeavesAnArmedActionArmed()
    {
        var harness = BuildInput();
        harness.FrameUntil(() => !harness.IsPlayerLocked);
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Base1);
        Assert.AreEqual(BuiltInActionIds.PowerAttack, harness.MapViewState.ArmedActionId);

        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        harness.FrameUntil(() => harness.IsIdolLit);

        Assert.AreEqual(BuiltInActionIds.PowerAttack, harness.MapViewState.ArmedActionId);
    }

    [TestMethod]
    public void HotbarPressOnAToggleAction_QueuesItWithoutArming_EvenWhileActionLocked()
    {
        var harness = BuildInput();
        var components = harness.Ecs.ComponentManager;
        components.GetMultiPool<ActionHotkeyBindingComponent>().Add(harness.PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Slot8, BuiltInActionIds.ToxicAura));
        var manaPool = components.GetPackedPool<Game.Modules.Mana.Components.ManaComponent>();
        manaPool.TrySet(harness.PlayerEntityId, manaPool.GetReadonly(harness.PlayerEntityId) with { BaseMaximumMana = 50, CurrentMana = 50 });
        harness.LockPlayer();

        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot8);
        Assert.IsNull(harness.MapViewState.ArmedActionId);
        Assert.IsNull(harness.MapViewState.ArmedSlot);
        harness.Frame();

        Assert.AreEqual(1, components.GetMultiPool<ActiveToggleComponent>().CountForEntity(harness.PlayerEntityId));
    }

    [TestMethod]
    public void ActivatingAToggleItemFromTheInventory_QueuesItWithoutArming()
    {
        var harness = BuildInput();
        harness.FrameUntil(() => !harness.IsPlayerLocked);

        harness.ActionTargeting.ArmItemFromStack(harness.IdolStacks().Single().StackInstanceId);
        Assert.IsNull(harness.MapViewState.ArmedItemStackInstanceId);
        harness.FrameUntil(() => harness.IsIdolLit);

        Assert.IsTrue(harness.IsIdolLit);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void TurningAnItemOffWithAMenuOpen_HappensAtOnce_WhateverTheActionLock(bool isActionLocked)
    {
        var harness = BuildInput();
        harness.FrameUntil(() => !harness.IsPlayerLocked);
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        harness.FrameUntil(() => harness.IsIdolLit);
        if (isActionLocked)
        {
            harness.LockPlayer();
        }

        harness.OpenMenuWindow();
        harness.ActionTargeting.ArmItemFromStack(harness.IdolStacks().Single().StackInstanceId);

        Assert.IsFalse(harness.IsIdolLit, "The open menu holds the simulation, so a queued use would leave it lit until the menu closed.");
        Assert.AreEqual(0, harness.ActiveToggleCount);
        Assert.IsTrue(harness.Layers.IsMenuModeActive, "Turning off closes nothing.");

        harness.Frame();
        Assert.IsFalse(harness.IsIdolLit, "Nothing was queued besides to flip it back.");
    }

    [TestMethod]
    public void TurningAnItemOffWithNoMenuOpen_StillWaitsForTheActionLock()
    {
        var harness = BuildInput();
        harness.FrameUntil(() => !harness.IsPlayerLocked);
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        harness.FrameUntil(() => harness.IsIdolLit);
        harness.LockPlayer();

        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);
        harness.Frame();

        Assert.IsTrue(harness.IsIdolLit);
    }

    [TestMethod]
    public void AHotbarPressWithAMenuOpen_TurnsOffOneOfTwoLitUnits_AndItsSlotFollowsThatUnit()
    {
        var harness = BuildInput();
        harness.FrameUntil(() => !harness.IsPlayerLocked);
        var components = harness.Ecs.ComponentManager;
        InventoryActions.AddItem(components, harness.PlayerEntityId, BuiltInItemIds.ToxicIdol, quantity: 1);
        var plainStackId = harness.IdolStacks().Single().StackInstanceId;
        Assert.IsTrue(ToggleItemActions.TryToggle(components, harness.Items, harness.PlayerEntityId, plainStackId, out _));
        Assert.IsTrue(ToggleItemActions.TryToggle(components, harness.Items, harness.PlayerEntityId, plainStackId, out _));
        Assert.AreEqual(2, harness.ActiveToggleCount);

        harness.OpenMenuWindow();
        harness.ActionTargeting.HandleHotkeySlotPress(HotkeySlot.Slot6);

        Assert.AreEqual(1, harness.ActiveToggleCount);
        var unlitStack = harness.IdolStacks().Single(stack => stack.Override is null);
        Assert.IsTrue(new HotkeyBindingView(components).TryGetBoundItem(harness.PlayerEntityId, HotkeySlot.Slot6, out var boundStackId));
        Assert.AreEqual(unlitStack.StackInstanceId, boundStackId);
    }

    [TestMethod]
    public void TurningAnActionOffWithAMenuOpen_HappensAtOnce_OnceItsCooldownIsOver()
    {
        var harness = BuildInput();
        var components = harness.Ecs.ComponentManager;
        var manaPool = components.GetPackedPool<Game.Modules.Mana.Components.ManaComponent>();
        manaPool.TrySet(harness.PlayerEntityId, manaPool.GetReadonly(harness.PlayerEntityId) with { BaseMaximumMana = 50, CurrentMana = 50 });
        harness.ActionTargeting.ArmActionFromWindow(BuiltInActionIds.ToxicAura);
        harness.FrameUntil(() => harness.ActiveToggleCount == 1);

        harness.OpenMenuWindow();
        harness.ActionTargeting.ArmActionFromWindow(BuiltInActionIds.ToxicAura);
        Assert.AreEqual(1, harness.ActiveToggleCount, "Its cooldown still holds.");

        for (var frame = 0; frame < 61; frame++)
        {
            harness.Frame();
        }

        Assert.AreEqual(1, harness.ActiveToggleCount);
        harness.ActionTargeting.ArmActionFromWindow(BuiltInActionIds.ToxicAura);

        Assert.AreEqual(0, harness.ActiveToggleCount);
    }

    private sealed record GridFixture(InventoryGridContent Grid, Window HostWindow, ComponentManager ComponentManager, ItemCatalog ItemCatalog, ContextMenuController ContextMenuController, List<uint> ActivateRequests)
    {
        public List<InventoryItemStackCell> Cells => HostWindow.ChildElements.OfType<InventoryItemStackCell>().ToList();

        public void Refresh() => Grid.Update(new GameTime());
    }

    private static GridFixture BuildGrid(uint unlockedAtFrame = 0, TargetingMode targetingMode = TargetingMode.Target)
    {
        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(initialEntityCapacity: 20, initialComponentCapacity: 20));
        componentManager.Merge(GridPlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: unlockedAtFrame));

        var fontService = TestFonts.Shared;
        var windowService = TestElementPoolServiceFactory.Create(fontService);
        var spriteSheetService = new SpriteSheetService(null, "Spritesheets", TestSprites.Resolver);
        windowService.RegisterFactory<InventoryItemStackCell>(() => new InventoryItemStackCell(TestElementServices.For(windowService, fontService), spriteSheetService));
        windowService.RegisterFactory<Tooltip>(() => new Tooltip(TestElementServices.For(windowService, fontService)));

        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(10, 10, 1)), playerEntityId: GridPlayerEntityId);
        var contextMenuController = TestElementPoolServiceFactory.CreateContextMenuController(windowService, new UiLayerStack());

        var itemCatalog = new ItemCatalog();
        // FreeCast, so the grid's lock rules for a FreeCast item can be tested; nothing else here depends on timing.
        itemCatalog.Register(TestContent.Item(BuiltInItemIds.ToxicIdol) with { Activator = new ToggleItemActivator(new ActionTiming(ActionTimingCategory.FreeCast)) });

        var tooltipController = new TooltipController();
        tooltipController.Initialize(windowService, new UiLayerStack());

        var activateRequests = new List<uint>();
        var grid = new InventoryGridContent(world, TestInventoryServices.Over(componentManager, itemCatalog, world), windowService, contextMenuController, GridPlayerEntityId, filterTag: Engine.Tags.GameplayTag.None, static () => null, new MapViewState { TargetingMode = targetingMode }, (_, stackInstanceId) => activateRequests.Add(stackInstanceId), static _ => { });

        var hostWindow = windowService.CreateElement<Window>(null, new ElementOptions
        {
            Hierarchy = new ElementHierarchyOptions { CanContainChildren = true },
            Layout = new ElementLayoutOptions { Size = new Vector2(400, 200), DisplayMode = ElementDisplayMode.Fixed },
        });
        hostWindow.ContentPadding = Vector2.Zero;
        hostWindow.Initialize();
        grid.Initialize(hostWindow);

        return new GridFixture(grid, hostWindow, componentManager, itemCatalog, contextMenuController, activateRequests);
    }

    private static Button MenuOption(GridFixture fixture, InventoryItemStackCell cell, string label)
    {
        cell.OnRightClicked!.Invoke(Point.Zero);
        return fixture.ContextMenuController.Menu.ChildElements.OfType<Button>().Single(button => MenuRows.LabelOf(button) == label);
    }

    [TestMethod]
    public void LitStack_HasACellOfItsOwn()
    {
        var fixture = BuildGrid();
        var plainStackId = InventoryActions.AddItem(fixture.ComponentManager, GridPlayerEntityId, BuiltInItemIds.ToxicIdol, quantity: 3);
        Assert.IsTrue(ToggleItemActions.TryToggle(fixture.ComponentManager, fixture.ItemCatalog, GridPlayerEntityId, plainStackId, out var litStackId));

        fixture.Refresh();

        var cells = fixture.Cells;
        Assert.HasCount(2, cells);
        CollectionAssert.AreEquivalent(new[] { plainStackId, litStackId }, cells.Select(cell => cell.StackInstanceId).ToArray());
    }

    [TestMethod]
    public void LitCell_CarriesTheToggleMarker_AndTheUnlitCellDoesNot()
    {
        var fixture = BuildGrid();
        var plainStackId = InventoryActions.AddItem(fixture.ComponentManager, GridPlayerEntityId, BuiltInItemIds.ToxicIdol, quantity: 2);
        Assert.IsTrue(ToggleItemActions.TryToggle(fixture.ComponentManager, fixture.ItemCatalog, GridPlayerEntityId, plainStackId, out var litStackId));

        fixture.Refresh();

        Assert.IsTrue(fixture.Cells.Single(cell => cell.StackInstanceId == litStackId).IsToggledOn);
        Assert.IsFalse(fixture.Cells.Single(cell => cell.StackInstanceId == plainStackId).IsToggledOn);

        Assert.IsTrue(ToggleItemActions.TryToggle(fixture.ComponentManager, fixture.ItemCatalog, GridPlayerEntityId, litStackId, out _));
        fixture.Refresh();

        Assert.IsFalse(fixture.Cells.Any(cell => cell.IsToggledOn), "A pooled cell that was lit is not left marked once it shows an unlit stack.");
        Assert.IsTrue(MenuOption(fixture, fixture.Cells.Single(), "Turn on").Enabled);
    }

    [TestMethod]
    public void MenuOption_ReadsTurnOnForAnUnlitUnit_AndTurnOffForALitOne()
    {
        var fixture = BuildGrid();
        var plainStackId = InventoryActions.AddItem(fixture.ComponentManager, GridPlayerEntityId, BuiltInItemIds.ToxicIdol, quantity: 2);
        Assert.IsTrue(ToggleItemActions.TryToggle(fixture.ComponentManager, fixture.ItemCatalog, GridPlayerEntityId, plainStackId, out var litStackId));
        fixture.Refresh();

        Assert.IsTrue(MenuOption(fixture, fixture.Cells.Single(cell => cell.StackInstanceId == plainStackId), "Turn on").Enabled);
        Assert.IsTrue(MenuOption(fixture, fixture.Cells.Single(cell => cell.StackInstanceId == litStackId), "Turn off").Enabled);
    }

    [TestMethod]
    public void InGroundMode_AnUnlitUnitsOptionReadsArm_AndALitOnesTurnOff()
    {
        var fixture = BuildGrid(targetingMode: TargetingMode.Ground);
        var plainStackId = InventoryActions.AddItem(fixture.ComponentManager, GridPlayerEntityId, BuiltInItemIds.ToxicIdol, quantity: 2);
        Assert.IsTrue(ToggleItemActions.TryToggle(fixture.ComponentManager, fixture.ItemCatalog, GridPlayerEntityId, plainStackId, out var litStackId));
        fixture.Refresh();

        Assert.IsTrue(MenuOption(fixture, fixture.Cells.Single(cell => cell.StackInstanceId == plainStackId), "Arm").Enabled);
        Assert.IsTrue(MenuOption(fixture, fixture.Cells.Single(cell => cell.StackInstanceId == litStackId), "Turn off").Enabled);
    }

    [TestMethod]
    public void FreeCastToggleItem_CanBeActivatedFromTheGridWhileActionLocked()
    {
        var fixture = BuildGrid(unlockedAtFrame: LockedUntilFrame);
        var stackId = InventoryActions.AddItem(fixture.ComponentManager, GridPlayerEntityId, BuiltInItemIds.ToxicIdol, quantity: 1);
        fixture.Refresh();
        var cell = fixture.Cells.Single();

        Assert.IsTrue(MenuOption(fixture, cell, "Turn on").Enabled);

        cell.HandleDoubleClick(cell.Rectangle.Center);

        CollectionAssert.AreEqual(new[] { stackId }, fixture.ActivateRequests);
    }
}
