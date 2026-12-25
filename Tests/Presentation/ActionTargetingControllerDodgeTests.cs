using Engine.ECS.Components;
using Engine.ECS.Systems;
using Engine.Events;
using Engine.Math;
using Game.Modules.Actions;
using Game.Modules.Actions.Components;
using Game.Modules.Core.Components;
using Game.Modules.Inventory;
using Game.Modules.Inventory.Components;
using Game.Modules.Movement.Components;
using Game.Views;
using Microsoft.Xna.Framework.Input;
using Presentation.UI;
using Presentation.UI.Menus;
using UIEngine.UI;

namespace Tests.Presentation;

/// <summary>
/// A directional Dodge steps through MovementComponent.NextMapPosition, the path ordinary movement uses, and never
/// moves the entity directly. PlayerCommands writes the step only once the Dodge's ActivationUsedEvent arrives,
/// which ActivateDodge stands in for here -- these tests cover the Presentation side, not MovementSystem itself (see
/// MovementSystemTests for that).
/// </summary>
[TestClass]
public sealed class ActionTargetingControllerDodgeTests
{
    private const int PlayerEntityId = 1;
    private static readonly Vector3Int PlayerPosition = new(5, 5, 0);

    private static (ActionTargetingController ActionTargeting, MapViewState MapViewState, ComponentManager ComponentManager, PlayerMovementController PlayerMovement, SimulationClock Clock, EventBus EventBus, global::UIEngine.TileMaps.TileMapCamera Camera) Build(params Vector3Int[] wallTiles) =>
        BuildWithFootprint(new Vector2Byte(1, 1), wallTiles);

    private static (ActionTargetingController ActionTargeting, MapViewState MapViewState, ComponentManager ComponentManager, PlayerMovementController PlayerMovement, SimulationClock Clock, EventBus EventBus, global::UIEngine.TileMaps.TileMapCamera Camera) BuildWithFootprint(Vector2Byte footprintSize, params Vector3Int[] wallTiles) =>
        BuildWithDodge(TestContent.Action(BuiltInActionIds.Dodge), footprintSize, wallTiles);

    /// <summary>A player holding dodge, bound to the attack slot, with footprintSize, beside wallTiles.</summary>
    private static (ActionTargetingController ActionTargeting, MapViewState MapViewState, ComponentManager ComponentManager, PlayerMovementController PlayerMovement, SimulationClock Clock, EventBus EventBus, global::UIEngine.TileMaps.TileMapCamera Camera) BuildWithDodge(ActionDefinition dodge, Vector2Byte footprintSize, params Vector3Int[] wallTiles) =>
        BuildBesideTerrain(dodge, footprintSize, hazardTiles: [], wallTiles);

    /// <summary>BuildWithDodge with a floor a path avoids on each of hazardTiles.</summary>
    private static (ActionTargetingController ActionTargeting, MapViewState MapViewState, ComponentManager ComponentManager, PlayerMovementController PlayerMovement, SimulationClock Clock, EventBus EventBus, global::UIEngine.TileMaps.TileMapCamera Camera) BuildBesideTerrain(ActionDefinition dodge, Vector2Byte footprintSize, Vector3Int[] hazardTiles, Vector3Int[] wallTiles)
    {
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(20, 20, 1)), playerEntityId: PlayerEntityId);
        if (wallTiles.Length > 0)
        {
            var wall = world.Terrain.Register(TestTerrain.Define("test:wall", "Wall", "", "#", Microsoft.Xna.Framework.Color.Gray, BlocksMovement: true));
            foreach (var wallPosition in wallTiles)
            {
                world.SetStructure(wallPosition, new Game.Terrain.TerrainCell(wall));
            }
        }

        if (hazardTiles.Length > 0)
        {
            var hazard = world.Terrain.Register(TestTerrain.Define("test:hazard", "Hazard") with { PathCost = 2f });
            foreach (var hazardPosition in hazardTiles)
            {
                world.SetTerrain(hazardPosition.X, hazardPosition.Y, Game.World.Map.TerrainLayerFor(hazardPosition.Z)!.Value, new Game.Terrain.TerrainCell(hazard));
            }
        }

        var mapViewState = new MapViewState();

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(20, 10));

        TestTransforms.Set(componentManager, PlayerEntityId, new TransformComponent(PlayerPosition, footprintSize));
        componentManager.Merge(PlayerEntityId, new MovementComponent(null, null));
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(dodge.Id, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new HotkeyExpansionUnlockComponent(unlockedSlotCount: 5));
        componentManager.GetMultiPool<ActionHotkeyBindingComponent>().Add(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.Utility1, dodge.Id));

        var actionCatalog = new ActionCatalog();
        actionCatalog.Register(dodge);
        var itemCatalog = new ItemCatalog();

        var camera = TestMapCameras.Over(world);
        var clock = new SimulationClock();
        var eventBus = new EventBus();
        var playerCommands = new PlayerCommands(
            world,
            componentManager.GetDirectPool<TransformComponent>(),
            componentManager.GetPackedPool<MovementComponent>(),
            componentManager.GetPackedPool<ActionLockComponent>(),
            componentManager.GetPackedPool<PendingActionActivationComponent>(),
            componentManager.GetPackedPool<PendingItemActivationComponent>(),
            componentManager.GetPackedPool<PendingWindupComponent>(),
            componentManager.GetMultiPool<InventoryItemStackComponent>(),
            itemCatalog,
            clock,
            TestActionStateViews.EntityActions(componentManager, actionCatalog),
            TestActionStateViews.TargetResolution(componentManager, world, world.EntityKeys),
            eventBus);
        var actionTargeting = new ActionTargetingController(
            world,
            mapViewState,
            camera,
            new UiLayerStack(),
            itemCatalog,
            new TransformView(componentManager),
            new HotkeyBindingView(componentManager),
            new InventoryView(componentManager, itemCatalog, world),
            TestActionStateViews.Over(componentManager, actionCatalog, itemCatalog),
            TestActionStateViews.Targeting(componentManager, world, actionCatalog, itemCatalog),
            playerCommands, simulationClock: new SimulationClock(), dropPlacement: new TestPlayerItemDrops(), menuCommands: new MenuCommandCatalog());

        return (actionTargeting, mapViewState, componentManager, new PlayerMovementController(playerCommands, playerWalk: null, camera), clock, eventBus, camera);
    }

    /// <summary>What ActionActivationSystem does with a Dodge request that succeeds: consumes it and publishes the activation.</summary>
    private static void ActivateDodge(ComponentManager componentManager, EventBus eventBus)
    {
        componentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        eventBus.Publish(new Game.World.ActivationUsedEvent(PlayerEntityId, Game.Modules.Actions.ActivatableKind.Action, BuiltInActionIds.Dodge, TestContent.Action(BuiltInActionIds.Dodge).Tags));
    }

    private static Vector3Int? PendingStep(ComponentManager componentManager, EventBus eventBus)
    {
        if (!componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId))
        {
            return null;
        }

        ActivateDodge(componentManager, eventBus);
        return componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition;
    }

    private static void AssertDodgedInPlace(ComponentManager componentManager, EventBus eventBus)
    {
        var pendingActivations = componentManager.GetPackedPool<PendingActionActivationComponent>();
        Assert.IsTrue(pendingActivations.Has(PlayerEntityId), "A dodge with no way to go still dodges.");
        Assert.AreEqual(BuiltInActionIds.Dodge, pendingActivations.GetReadonly(PlayerEntityId).ActionId);
        ActivateDodge(componentManager, eventBus);
        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition, "It dodges where the player stands.");
    }

    private static void PressDodgeHolding(ActionTargetingController actionTargeting, params Keys[] heldKeys) =>
        actionTargeting.HandleHotbarHotkeys(new KeyboardState([Keys.F, .. heldKeys]), new KeyboardState());

    private static void PointAt(ActionTargetingController actionTargeting, global::UIEngine.TileMaps.TileMapCamera camera, Vector3Int tile) =>
        PointAtPosition(actionTargeting, camera, tile.X + 0.5f, tile.Y + 0.5f);

    private static void PointAtPosition(ActionTargetingController actionTargeting, global::UIEngine.TileMaps.TileMapCamera camera, float tileX, float tileY)
    {
        camera.Initialize(new Microsoft.Xna.Framework.Vector2(4000, 4000));
        camera.CenterOn(new Microsoft.Xna.Framework.Point(PlayerPosition.X, PlayerPosition.Y));
        var screen = camera.TileToScreen(new Microsoft.Xna.Framework.Vector2(tileX, tileY));
        actionTargeting.UpdateHoveredTile(new Microsoft.Xna.Framework.Point((int)screen.X, (int)screen.Y), Microsoft.Xna.Framework.Vector2.Zero);
    }

    [TestMethod]
    public void ADodgeKeyWithAMovementKeyHeld_StepsThatWay_OnlyOnceTheDodgeActivates()
    {
        var (actionTargeting, mapViewState, componentManager, _, _, eventBus, _) = Build();

        PressDodgeHolding(actionTargeting, Keys.D);

        var movementPool = componentManager.GetPackedPool<MovementComponent>();
        Assert.IsNull(movementPool.GetReadonly(PlayerEntityId).NextMapPosition, "No step until the Dodge has actually activated.");
        Assert.IsNull(mapViewState.ArmedActionId, "A dodge never arms.");

        ActivateDodge(componentManager, eventBus);

        Assert.AreEqual(new Vector3Int(6, 5, 0), movementPool.GetReadonly(PlayerEntityId).NextMapPosition);
        Assert.AreEqual(PlayerPosition, componentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId).Position);
    }

    [TestMethod]
    public void ADodge_ClaimsTheMovementKeysItSteppedAlong_SoAFreshPressOfOneMovesNothing()
    {
        var (actionTargeting, _, componentManager, playerMovement, _, _, _) = Build();
        var keyboardState = new KeyboardState(Keys.F, Keys.D);

        actionTargeting.HandleHotbarHotkeys(keyboardState, new KeyboardState());
        var claimedKeys = new HashSet<Keys>();
        actionTargeting.ClaimKeysOfThisFramesDodge(keyboardState, claimedKeys);
        playerMovement.HandleInput(keyboardState, new KeyboardState(), claimedKeys);

        Assert.Contains(Keys.D, claimedKeys);
        Assert.IsTrue(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId), "The dodge stays queued; D was its direction, not a move.");
    }

    [TestMethod]
    public void ADodgeTowardTheCursor_ClaimsNoMovementKey()
    {
        var (actionTargeting, _, _, _, _, _, camera) = Build();
        PointAt(actionTargeting, camera, new Vector3Int(8, 5, 0));

        PressDodgeHolding(actionTargeting);
        var claimedKeys = new HashSet<Keys>();
        actionTargeting.ClaimKeysOfThisFramesDodge(new KeyboardState(Keys.D), claimedKeys);

        Assert.IsEmpty(claimedKeys);
    }

    [TestMethod]
    public void ADodge_WithdrawsAnyStalePreviouslyQueuedMove()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, _) = Build();
        var movementPool = componentManager.GetPackedPool<MovementComponent>();
        movementPool.TrySet(PlayerEntityId, movementPool.GetReadonly(PlayerEntityId) with { NextMapPosition = new Vector3Int(9, 9, 0) });

        PressDodgeHolding(actionTargeting, Keys.A);
        Assert.IsNull(movementPool.GetReadonly(PlayerEntityId).NextMapPosition, "The stale step must be withdrawn the moment the Dodge is queued.");

        ActivateDodge(componentManager, eventBus);

        Assert.AreEqual(new Vector3Int(4, 5, 0), movementPool.GetReadonly(PlayerEntityId).NextMapPosition);
    }

    [TestMethod]
    public void DodgeConsumedWithoutActivating_NeverSteps()
    {
        var (actionTargeting, _, componentManager, playerMovement, clock, eventBus, _) = Build();

        PressDodgeHolding(actionTargeting, Keys.D);
        componentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        clock.Advance(1);
        playerMovement.HandleInput(new KeyboardState(), new KeyboardState(), new HashSet<Keys>());
        eventBus.Publish(new Game.World.ActivationUsedEvent(PlayerEntityId, Game.Modules.Actions.ActivatableKind.Action, BuiltInActionIds.Dodge, TestContent.Action(BuiltInActionIds.Dodge).Tags));

        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition);
    }

    [TestMethod]
    [DataRow(1, -1, -1)]
    [DataRow(1, 0, -1)]
    [DataRow(1, 1, -1)]
    [DataRow(1, -1, 0)]
    [DataRow(1, 1, 0)]
    [DataRow(1, -1, 1)]
    [DataRow(1, 0, 1)]
    [DataRow(1, 1, 1)]
    [DataRow(2, -1, -1)]
    [DataRow(2, 0, -1)]
    [DataRow(2, 1, 0)]
    [DataRow(2, 1, 1)]
    [DataRow(3, -1, -1)]
    [DataRow(3, 0, -1)]
    [DataRow(3, 1, -1)]
    [DataRow(3, -1, 0)]
    [DataRow(3, 1, 0)]
    [DataRow(3, -1, 1)]
    [DataRow(3, 0, 1)]
    [DataRow(3, 1, 1)]
    public void ADodgeKey_StepsTheWholeFootprintOneTileTowardTheCursor(int footprintLength, int stepX, int stepY)
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, camera) = BuildWithFootprint(new Vector2Byte((byte)footprintLength, (byte)footprintLength));
        var cursorX = stepX < 0 ? PlayerPosition.X - 3 : stepX > 0 ? PlayerPosition.X + footprintLength + 2 : PlayerPosition.X + footprintLength - 1;
        var cursorY = stepY < 0 ? PlayerPosition.Y - 3 : stepY > 0 ? PlayerPosition.Y + footprintLength + 2 : PlayerPosition.Y;
        PointAt(actionTargeting, camera, new Vector3Int(cursorX, cursorY, 0));

        PressDodgeHolding(actionTargeting);

        Assert.AreEqual(PlayerPosition + new Vector3Int(stepX, stepY, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    public void HeldMovementKeys_BeatTheCursor()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, camera) = Build();
        PointAt(actionTargeting, camera, new Vector3Int(8, 5, 0));

        PressDodgeHolding(actionTargeting, Keys.A);

        Assert.AreEqual(new Vector3Int(4, 5, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    public void TwoMovementKeysHeld_DodgeDiagonally()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, _) = Build();

        PressDodgeHolding(actionTargeting, Keys.W, Keys.D);

        Assert.AreEqual(new Vector3Int(6, 4, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    public void OppositeMovementKeys_CancelOut_AndTheCursorDecides()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, camera) = Build();
        PointAt(actionTargeting, camera, new Vector3Int(5, 8, 0));

        PressDodgeHolding(actionTargeting, Keys.A, Keys.D);

        Assert.AreEqual(new Vector3Int(5, 6, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    public void TheCursorOverThePlayer_WithNoKeyHeld_DodgesInPlace_AndSaysWhy()
    {
        var (actionTargeting, mapViewState, componentManager, _, _, eventBus, camera) = Build();
        var refusals = 0;
        actionTargeting.DodgeRefused += () => refusals++;
        PointAt(actionTargeting, camera, PlayerPosition);

        PressDodgeHolding(actionTargeting);

        AssertDodgedInPlace(componentManager, eventBus);
        Assert.AreEqual(1, refusals);
        Assert.IsNull(mapViewState.ArmedActionId, "A dodge never arms.");
    }

    [TestMethod]
    public void TheCursorOverAWindow_WithNoKeyHeld_DodgesWhereThePlayerStands()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, _) = Build();
        var refusals = 0;
        actionTargeting.DodgeRefused += () => refusals++;

        PressDodgeHolding(actionTargeting);

        AssertDodgedInPlace(componentManager, eventBus);
        Assert.AreEqual(0, refusals, "With the pointer off the map (the Dodge slot clicked), nothing was in the way.");
    }

    [TestMethod]
    public void ADodgeIntoAFlatWall_DodgesInPlace_AndSaysWhy()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, _) = Build(new Vector3Int(6, 4, 0), new Vector3Int(6, 5, 0), new Vector3Int(6, 6, 0));
        var refusals = 0;
        actionTargeting.DodgeRefused += () => refusals++;

        PressDodgeHolding(actionTargeting, Keys.D);

        AssertDodgedInPlace(componentManager, eventBus);
        Assert.AreEqual(1, refusals);
    }

    [TestMethod]
    [DataRow(5.75f, 6)]
    [DataRow(5.25f, 4)]
    public void ABlockedDodge_TurnsToTheSideThePointerLeansTo(float pointerX, int expectedX)
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, camera) = Build(new Vector3Int(5, 6, 0));
        var refusals = 0;
        actionTargeting.DodgeRefused += () => refusals++;
        PointAtPosition(actionTargeting, camera, pointerX, 8.5f);

        PressDodgeHolding(actionTargeting);

        Assert.AreEqual(new Vector3Int(expectedX, 6, 0), PendingStep(componentManager, eventBus));
        Assert.AreEqual(0, refusals);
    }

    [TestMethod]
    public void ABlockedDodge_WithHazardousTerrainOnThePointersSide_TurnsToTheSafeOne()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, camera) = BuildBesideTerrain(
            TestContent.Action(BuiltInActionIds.Dodge), new Vector2Byte(1, 1), hazardTiles: [new Vector3Int(6, 6, 0)], wallTiles: [new Vector3Int(5, 6, 0)]);
        PointAtPosition(actionTargeting, camera, 5.75f, 8.5f);

        PressDodgeHolding(actionTargeting);

        Assert.AreEqual(new Vector3Int(4, 6, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    public void ADodgeAimedAtHazardousTerrain_StillGoesThere()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, _) = BuildBesideTerrain(
            TestContent.Action(BuiltInActionIds.Dodge), new Vector2Byte(1, 1), hazardTiles: [new Vector3Int(6, 5, 0)], wallTiles: []);

        PressDodgeHolding(actionTargeting, Keys.D);

        Assert.AreEqual(new Vector3Int(6, 5, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    public void ABlockedDodge_WithThePointersSideBlockedToo_TurnsToTheOther()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, camera) = Build(new Vector3Int(5, 6, 0), new Vector3Int(6, 6, 0));
        PointAtPosition(actionTargeting, camera, 5.75f, 8.5f);

        PressDodgeHolding(actionTargeting);

        Assert.AreEqual(new Vector3Int(4, 6, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    [DataRow(8.9f, 8.5f, 6, 5)]
    [DataRow(8.5f, 8.9f, 5, 6)]
    public void ABlockedDiagonalDodge_TurnsToTheNearerStraightDirection(float pointerX, float pointerY, int expectedX, int expectedY)
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, camera) = Build(new Vector3Int(6, 6, 0));
        PointAtPosition(actionTargeting, camera, pointerX, pointerY);

        PressDodgeHolding(actionTargeting);

        Assert.AreEqual(new Vector3Int(expectedX, expectedY, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    [DataRow(8.5f, 6)]
    [DataRow(2.5f, 4)]
    public void ABlockedDodgeAlongAMovementKey_TurnsToThePointersSide(float pointerX, int expectedX)
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, camera) = Build(new Vector3Int(5, 4, 0));
        PointAtPosition(actionTargeting, camera, pointerX, 9.5f);

        PressDodgeHolding(actionTargeting, Keys.W);

        Assert.AreEqual(new Vector3Int(expectedX, 4, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    public void ABlockedDodgeAlongAMovementKey_WithThePointerOffTheMap_TurnsClockwise()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, _) = Build(new Vector3Int(6, 5, 0));

        PressDodgeHolding(actionTargeting, Keys.D);

        Assert.AreEqual(new Vector3Int(6, 6, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    [DataRow(8.9f, 8.5f, 6, 5)]
    [DataRow(8.5f, 8.9f, 5, 6)]
    public void InTheIsometricView_ABlockedDodgeTurnsToThePointersSide(float pointerX, float pointerY, int expectedX, int expectedY)
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, camera) = Build(new Vector3Int(6, 6, 0));
        camera.SetProjection(new global::UIEngine.TileMaps.IsometricProjection());
        PointAtPosition(actionTargeting, camera, pointerX, pointerY);

        PressDodgeHolding(actionTargeting, Keys.S);

        Assert.AreEqual(new Vector3Int(expectedX, expectedY, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    public void ADiagonalDodgeThroughACornerOfWalls_DodgesInPlace_ButPastOneWallSteps()
    {
        var (cornered, _, corneredComponents, _, _, corneredEvents, corneredCamera) = Build(new Vector3Int(6, 5, 0), new Vector3Int(5, 6, 0));
        PointAt(cornered, corneredCamera, new Vector3Int(8, 8, 0));
        PressDodgeHolding(cornered);
        AssertDodgedInPlace(corneredComponents, corneredEvents);

        var (besideOne, _, besideOneComponents, _, _, besideOneEvents, besideOneCamera) = Build(new Vector3Int(6, 5, 0));
        PointAt(besideOne, besideOneCamera, new Vector3Int(8, 8, 0));
        PressDodgeHolding(besideOne);
        Assert.AreEqual(new Vector3Int(6, 6, 0), PendingStep(besideOneComponents, besideOneEvents));
    }

    [TestMethod]
    public void AHugePlayerWithAWallOnOneSide_DodgesInPlaceThatWay()
    {
        var wallBesideTheEastSide = new Vector3Int(PlayerPosition.X + 3, PlayerPosition.Y + 1, PlayerPosition.Z);
        var (actionTargeting, _, componentManager, _, _, eventBus, _) = BuildWithFootprint(new Vector2Byte(3, 3), wallBesideTheEastSide);

        PressDodgeHolding(actionTargeting, Keys.D);
        AssertDodgedInPlace(componentManager, eventBus);

        PressDodgeHolding(actionTargeting, Keys.A);
        Assert.AreEqual(new Vector3Int(4, 5, 0), PendingStep(componentManager, eventBus));
    }

    [TestMethod]
    public void HeldInPlace_ADodgeGoesWhereThePlayerStands()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus, _) = Build();
        ActionLockGate.HoldInPlace(componentManager.GetPackedPool<ActionLockComponent>(), PlayerEntityId, now: 0, framesToHold: 300);

        PressDodgeHolding(actionTargeting, Keys.D);

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(BuiltInActionIds.Dodge, pending.ActionId);
        ActivateDodge(componentManager, eventBus);
        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition, "Held in place, a dodge dodges where it stands.");
    }

    /// <summary>A dodge is what it does, not Dodge's Guid: an enhanced dodge (an NPC's, one learned later) goes at once the same way.</summary>
    [TestMethod]
    public void ADodgeUnderAnotherGuid_GoesAtOnceTheSameWay()
    {
        var longStep = TestContent.Action(BuiltInActionIds.Dodge) with { Id = Guid.NewGuid(), Name = "Long Step" };
        var (actionTargeting, mapViewState, componentManager, _, _, eventBus, _) = BuildWithDodge(longStep, new Vector2Byte(1, 1));

        PressDodgeHolding(actionTargeting, Keys.A);
        componentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        eventBus.Publish(new Game.World.ActivationUsedEvent(PlayerEntityId, Game.Modules.Actions.ActivatableKind.Action, longStep.Id, longStep.Tags));

        Assert.IsNull(mapViewState.ArmedActionId);
        Assert.AreEqual(new Vector3Int(4, 5, 0), componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition);
    }

    [TestMethod]
    public void SomethingThatIsntADodge_StillArms_AndClaimsNoMovementKey()
    {
        var notADodge = TestContent.Action(BuiltInActionIds.Dodge) with { Id = Guid.NewGuid(), Name = "Stand Still", Effects = [] };
        var (actionTargeting, mapViewState, _, _, _, _, _) = BuildWithDodge(notADodge, new Vector2Byte(1, 1));

        PressDodgeHolding(actionTargeting, Keys.D);
        var claimedKeys = new HashSet<Keys>();
        actionTargeting.ClaimKeysOfThisFramesDodge(new KeyboardState(Keys.D), claimedKeys);

        Assert.AreEqual(notADodge.Id, mapViewState.ArmedActionId);
        Assert.IsEmpty(claimedKeys);
    }

    [TestMethod]
    public void ADodgeFromTheActionsWindow_GoesAtOnceTowardTheHeldKeys()
    {
        var (actionTargeting, mapViewState, componentManager, _, _, eventBus, _) = Build();
        actionTargeting.HandleHotbarHotkeys(new KeyboardState(Keys.S), new KeyboardState());

        actionTargeting.ArmActionFromWindow(BuiltInActionIds.Dodge);

        Assert.IsNull(mapViewState.ArmedActionId);
        Assert.AreEqual(new Vector3Int(5, 6, 0), PendingStep(componentManager, eventBus));
    }

    /// <summary>
    /// The queued activation names the caster's own current tile, not the destination: with the move only queued, the
    /// destination is empty when ActionActivationSystem looks for occupants, so DodgeActivation would never run.
    /// </summary>
    [TestMethod]
    public void ADodge_QueuesItsEffectAgainstTheCastersCurrentTile_NotTheDestination()
    {
        var (actionTargeting, _, componentManager, _, _, _, _) = Build();

        PressDodgeHolding(actionTargeting, Keys.D);

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(BuiltInActionIds.Dodge, pending.ActionId);
        Assert.AreEqual(PlayerPosition, pending.Selection.AimedTile);
    }

    [TestMethod]
    public void ADodge_DisarmsWhateverWasArmed()
    {
        var (actionTargeting, mapViewState, _, _, _, _, _) = Build();
        mapViewState.ArmedActionId = BuiltInActionIds.QuickAttack;

        PressDodgeHolding(actionTargeting, Keys.D);

        Assert.IsNull(mapViewState.ArmedActionId);
    }

    [TestMethod]
    public void DirectionalDodge_ReplacesMoveBufferedDuringTheLock()
    {
        var (actionTargeting, _, componentManager, playerMovement, clock, eventBus, _) = Build();
        var actionLocks = componentManager.GetPackedPool<ActionLockComponent>();
        ActionLockGate.Lock(actionLocks, PlayerEntityId, now: 0, framesToWait: 60);

        clock.Advance(50);
        playerMovement.HandleInput(new KeyboardState(Keys.W), new KeyboardState(), new HashSet<Keys>());
        PressDodgeHolding(actionTargeting, Keys.D);

        clock.Advance(51);
        ActivateDodge(componentManager, eventBus);
        ActionLockGate.Release(actionLocks, PlayerEntityId, now: 51);
        playerMovement.HandleInput(new KeyboardState(), new KeyboardState(), new HashSet<Keys>());
        Assert.AreEqual(new Vector3Int(6, 5, 0), componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition);

        clock.Advance(60);
        playerMovement.HandleInput(new KeyboardState(), new KeyboardState(), new HashSet<Keys>());

        Assert.AreEqual(new Vector3Int(6, 5, 0), componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition);
    }
}
