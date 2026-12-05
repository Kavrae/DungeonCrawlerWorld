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
using Game.Tags;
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

    private static (ActionTargetingController ActionTargeting, MapViewState MapViewState, ComponentManager ComponentManager, PlayerMovementController PlayerMovement, SimulationClock Clock, EventBus EventBus) Build(params Vector3Int[] wallTiles) =>
        BuildWithFootprint(new Vector2Byte(1, 1), wallTiles);

    private static (ActionTargetingController ActionTargeting, MapViewState MapViewState, ComponentManager ComponentManager, PlayerMovementController PlayerMovement, SimulationClock Clock, EventBus EventBus) BuildWithFootprint(Vector2Byte footprintSize, params Vector3Int[] wallTiles) =>
        BuildWithDodge(TestContent.Action(BuiltInActionIds.Dodge), footprintSize, wallTiles);

    /// <summary>A player holding dodge, bound to the attack slot, with footprintSize, beside wallTiles.</summary>
    private static (ActionTargetingController ActionTargeting, MapViewState MapViewState, ComponentManager ComponentManager, PlayerMovementController PlayerMovement, SimulationClock Clock, EventBus EventBus) BuildWithDodge(ActionDefinition dodge, Vector2Byte footprintSize, params Vector3Int[] wallTiles)
    {
        var world = TestWorlds.Create(new Game.World.Map(new Vector3Int(20, 20, 1)), playerEntityId: PlayerEntityId);
        if (wallTiles.Length > 0)
        {
            var wall = world.Terrain.Register(new Game.Terrain.TerrainDefinition("test:wall", "Wall", "", "#", Microsoft.Xna.Framework.Color.Gray, BlocksMovement: true));
            foreach (var wallPosition in wallTiles)
            {
                world.SetStructure(wallPosition, new Game.Terrain.TerrainCell(wall));
            }
        }

        var mapViewState = new MapViewState();

        var componentManager = BuiltInTestComponents.RegisterAll(new ComponentManager(20, 10));

        TestTransforms.Set(componentManager, PlayerEntityId, new TransformComponent(PlayerPosition, footprintSize));
        componentManager.Merge(PlayerEntityId, new MovementComponent(null, null));
        componentManager.Merge(PlayerEntityId, new ActionLockComponent(currentLockTotalFrames: 0, unlockedAtFrame: 0));
        componentManager.Merge(PlayerEntityId, new ActionInstanceComponent(dodge.Id, overrideDefinition: null));
        componentManager.Merge(PlayerEntityId, new HotkeyExpansionUnlockComponent(unlockedSlotCount: 5));
        componentManager.GetMultiPool<ActionHotkeyBindingComponent>().Add(PlayerEntityId, new ActionHotkeyBindingComponent(HotkeySlot.DefaultAttack, dodge.Id));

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
            eventBus);
        var actionTargeting = new ActionTargetingController(
            world,
            mapViewState,
            camera,
            new UiLayerStack(),
            itemCatalog,
            new TransformView(componentManager),
            new HotkeyBindingView(componentManager),
            new InventoryView(componentManager, itemCatalog),
            TestActionStateViews.Over(componentManager, actionCatalog, itemCatalog),
            TestActionStateViews.Targeting(componentManager, world, actionCatalog, itemCatalog),
            playerCommands, simulationClock: new SimulationClock(), dropPlacement: new TestPlayerItemDrops(), menuCommands: new MenuCommandCatalog());

        return (actionTargeting, mapViewState, componentManager, new PlayerMovementController(playerCommands), clock, eventBus);
    }

    /// <summary>What ActionActivationSystem does with a Dodge request that succeeds: consumes it and publishes the activation.</summary>
    private static void ActivateDodge(ComponentManager componentManager, EventBus eventBus)
    {
        componentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        eventBus.Publish(new Game.World.ActivationUsedEvent(PlayerEntityId, Game.Modules.Actions.ActivatableKind.Action, BuiltInActionIds.Dodge, TestContent.Action(BuiltInActionIds.Dodge).Tags));
    }

    [TestMethod]
    public void TryClaimDodgeDirectionalKey_DodgeArmed_StepsOnlyOnceTheDodgeActivates()
    {
        var (actionTargeting, mapViewState, componentManager, _, _, eventBus) = Build();
        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);
        Assert.AreEqual(BuiltInActionIds.Dodge, mapViewState.ArmedActionId, "Sanity check: Dodge must actually be armed before exercising the directional confirm.");
        var claimedKeys = new HashSet<Keys>();

        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.D), new KeyboardState(), claimedKeys);

        var movementPool = componentManager.GetPackedPool<MovementComponent>();
        Assert.IsNull(movementPool.GetReadonly(PlayerEntityId).NextMapPosition, "No step until the Dodge has actually activated.");
        Assert.Contains(Keys.D, claimedKeys, "The key must be claimed so PlayerMovementController doesn't also treat it as an ordinary move this frame.");

        ActivateDodge(componentManager, eventBus);

        Assert.AreEqual(new Vector3Int(6, 5, 0), movementPool.GetReadonly(PlayerEntityId).NextMapPosition);
        Assert.AreEqual(PlayerPosition, componentManager.GetDirectPool<TransformComponent>().GetReadonly(PlayerEntityId).Position,
            "TransformComponent.Position must be untouched until MovementSystem actually takes the step.");
    }

    [TestMethod]
    public void TryClaimDodgeDirectionalKey_WithdrawsAnyStalePreviouslyQueuedMove()
    {
        var (actionTargeting, _, componentManager, _, _, eventBus) = Build();
        var movementPool = componentManager.GetPackedPool<MovementComponent>();
        movementPool.TrySet(PlayerEntityId, movementPool.GetReadonly(PlayerEntityId) with { NextMapPosition = new Vector3Int(9, 9, 0) });

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);
        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.A), new KeyboardState(), []);
        Assert.IsNull(movementPool.GetReadonly(PlayerEntityId).NextMapPosition, "The stale step must be withdrawn the moment the Dodge is confirmed.");

        ActivateDodge(componentManager, eventBus);

        Assert.AreEqual(new Vector3Int(4, 5, 0), movementPool.GetReadonly(PlayerEntityId).NextMapPosition);
    }

    [TestMethod]
    public void DodgeConsumedWithoutActivating_NeverSteps()
    {
        var (actionTargeting, _, componentManager, playerMovement, clock, eventBus) = Build();

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);
        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.D), new KeyboardState(), []);
        componentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        clock.Advance(1);
        playerMovement.HandleInput(new KeyboardState(), new KeyboardState(), new HashSet<Keys>());
        eventBus.Publish(new Game.World.ActivationUsedEvent(PlayerEntityId, Game.Modules.Actions.ActivatableKind.Action, BuiltInActionIds.Dodge, TestContent.Action(BuiltInActionIds.Dodge).Tags));

        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition);
    }

    [TestMethod]
    public void ArmingDodge_BesideAWall_LeavesTheWallOutOfTheTilesItsHintsAreDrawnOn()
    {
        var (actionTargeting, mapViewState, _, _, _, _) = Build(new Vector3Int(6, 5, 0));

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);

        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.DoesNotContain(new Vector3Int(6, 5, 0), mapViewState.TargetableTiles);
        Assert.Contains(new Vector3Int(4, 5, 0), mapViewState.TargetableTiles);
    }

    [TestMethod]
    public void ArmingDodge_InACornerOfWalls_LeavesTheDiagonalThroughTheCornerOut()
    {
        var (actionTargeting, mapViewState, _, _, _, _) = Build(new Vector3Int(6, 5, 0), new Vector3Int(5, 6, 0));

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);

        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.DoesNotContain(new Vector3Int(6, 6, 0), mapViewState.TargetableTiles, "Both tiles flanking the diagonal are walls, so MovementSystem would refuse the step.");
        Assert.Contains(new Vector3Int(4, 4, 0), mapViewState.TargetableTiles);
        Assert.Contains(PlayerPosition, mapViewState.TargetableTiles, "Dodging in place is always offered.");
    }

    [TestMethod]
    public void ArmingDodge_BesideOneWall_StillOffersTheDiagonalPastIt()
    {
        var (actionTargeting, mapViewState, _, _, _, _) = Build(new Vector3Int(6, 5, 0));

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);

        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.Contains(new Vector3Int(6, 6, 0), mapViewState.TargetableTiles);
    }

    [TestMethod]
    public void HeldInPlace_ArmingDodge_OffersOnlyTheFootprint_AndClaimsNoMovementKey()
    {
        var (actionTargeting, mapViewState, componentManager, _, _, _) = Build();
        ActionLockGate.HoldInPlace(componentManager.GetPackedPool<ActionLockComponent>(), PlayerEntityId, now: 0, framesToHold: 300);

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);
        var claimedKeys = new HashSet<Keys>();
        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.D), new KeyboardState(), claimedKeys);

        Assert.AreEqual(BuiltInActionIds.Dodge, mapViewState.ArmedActionId);
        Assert.IsNotNull(mapViewState.TargetableTiles);
        CollectionAssert.AreEquivalent(new[] { PlayerPosition }, mapViewState.TargetableTiles.ToArray(), "Held in place, a dodge dodges where it stands.");
        Assert.IsEmpty(claimedKeys);
        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId));
    }

    [TestMethod]
    public void TryClaimDodgeDirectionalKey_IntoAWall_QueuesNothing_AndStaysArmed()
    {
        var (actionTargeting, mapViewState, componentManager, _, _, _) = Build(new Vector3Int(6, 5, 0));
        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);
        var claimedKeys = new HashSet<Keys>();

        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.D), new KeyboardState(), claimedKeys);

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId), "A step is a direction: into a wall it lands nowhere, never on a tile beside it.");
        Assert.AreEqual(BuiltInActionIds.Dodge, mapViewState.ArmedActionId);
        Assert.Contains(Keys.D, claimedKeys);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void ArmingDodge_OffersExactlyTheFootprintAndTheRingAroundIt(int footprintLength)
    {
        var (actionTargeting, mapViewState, _, _, _, _) = BuildWithFootprint(new Vector2Byte((byte)footprintLength, (byte)footprintLength));

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);

        var expected = new HashSet<Vector3Int>();
        for (var x = PlayerPosition.X - 1; x <= PlayerPosition.X + footprintLength; x++)
        {
            for (var y = PlayerPosition.Y - 1; y <= PlayerPosition.Y + footprintLength; y++)
            {
                expected.Add(new Vector3Int(x, y, PlayerPosition.Z));
            }
        }

        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.IsTrue(expected.SetEquals(mapViewState.TargetableTiles), $"Offered: {string.Join(", ", mapViewState.TargetableTiles)}");
    }

    [TestMethod]
    [DataRow(Keys.W, 0, -1)]
    [DataRow(Keys.S, 0, 1)]
    [DataRow(Keys.A, -1, 0)]
    [DataRow(Keys.D, 1, 0)]
    public void TryClaimDodgeDirectionalKey_HugePlayer_StepsTheWholeFootprintOneTileThatWay(Keys key, int stepX, int stepY)
    {
        var (actionTargeting, _, componentManager, _, _, eventBus) = BuildWithFootprint(new Vector2Byte(3, 3));
        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);

        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(key), new KeyboardState(), []);
        ActivateDodge(componentManager, eventBus);

        Assert.AreEqual(PlayerPosition + new Vector3Int(stepX, stepY, 0), componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition);
    }

    [TestMethod]
    public void ArmingDodge_HugePlayerWithAWallOnOneSide_OffersNothingOnThatSide_AndItsKeyQueuesNothing()
    {
        var wallBesideTheEastSide = new Vector3Int(PlayerPosition.X + 3, PlayerPosition.Y + 1, PlayerPosition.Z);
        var (actionTargeting, mapViewState, componentManager, _, _, _) = BuildWithFootprint(new Vector2Byte(3, 3), wallBesideTheEastSide);

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);

        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.IsFalse(mapViewState.TargetableTiles.Any(tile => tile.X == PlayerPosition.X + 3), "Every tile on the east side steps east, which the wall blocks.");
        Assert.Contains(new Vector3Int(PlayerPosition.X - 1, PlayerPosition.Y + 1, PlayerPosition.Z), mapViewState.TargetableTiles);

        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.D), new KeyboardState(), []);

        Assert.IsFalse(componentManager.GetPackedPool<PendingActionActivationComponent>().Has(PlayerEntityId));
    }

    [TestMethod]
    public void TryClaimDodgeDirectionalKey_DodgeNotArmed_DoesNothing()
    {
        var (actionTargeting, _, componentManager, _, _, _) = Build();
        var claimedKeys = new HashSet<Keys>();

        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.D), new KeyboardState(), claimedKeys);

        Assert.IsNull(componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition);
        Assert.IsEmpty(claimedKeys);
    }

    /// <summary>A dodge is what it does, not Dodge's Guid: an enhanced dodge (an NPC's, one learned later) offers the same step tiles and takes the same WASD confirm.</summary>
    [TestMethod]
    public void ADodgeUnderAnotherGuid_OffersTheStepTiles_AndStepsOnItsWasdConfirm()
    {
        var longStep = TestContent.Action(BuiltInActionIds.Dodge) with { Id = Guid.NewGuid(), Name = "Long Step" };
        var (actionTargeting, mapViewState, componentManager, _, _, eventBus) = BuildWithDodge(longStep, new Vector2Byte(1, 1), new Vector3Int(6, 5, 0));

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);

        Assert.IsTrue(mapViewState.ArmedActionIsDodge);
        Assert.IsNotNull(mapViewState.TargetableTiles);
        Assert.DoesNotContain(new Vector3Int(6, 5, 0), mapViewState.TargetableTiles, "The wall's step is left out, as Dodge's is.");

        var claimedKeys = new HashSet<Keys>();
        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.A), new KeyboardState(), claimedKeys);
        componentManager.GetPackedPool<PendingActionActivationComponent>().Remove(PlayerEntityId);
        eventBus.Publish(new Game.World.ActivationUsedEvent(PlayerEntityId, Game.Modules.Actions.ActivatableKind.Action, longStep.Id, longStep.Tags));

        Assert.Contains(Keys.A, claimedKeys);
        Assert.AreEqual(new Vector3Int(4, 5, 0), componentManager.GetPackedPool<MovementComponent>().GetReadonly(PlayerEntityId).NextMapPosition);
    }

    [TestMethod]
    public void ArmingSomethingThatIsntADodge_LeavesTheMovementKeysAlone()
    {
        var notADodge = TestContent.Action(BuiltInActionIds.Dodge) with { Id = Guid.NewGuid(), Name = "Stand Still", Effects = [] };
        var (actionTargeting, mapViewState, _, _, _, _) = BuildWithDodge(notADodge, new Vector2Byte(1, 1));
        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);
        var claimedKeys = new HashSet<Keys>();

        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.D), new KeyboardState(), claimedKeys);

        Assert.AreEqual(notADodge.Id, mapViewState.ArmedActionId);
        Assert.IsFalse(mapViewState.ArmedActionIsDodge);
        Assert.IsEmpty(claimedKeys);
    }

    /// <summary>
    /// Regression coverage for a second, real bug found once the above fix landed: with the move
    /// only queued (not yet applied), the *destination* tile is empty at the moment
    /// ActionActivationSystem processes the activation -- if PendingActionActivationComponent.
    /// TargetTiles named that empty destination, ActivationEffectResolver.Apply's own occupant lookup
    /// would find nobody there and DodgeActivation would never run at all (confirmed live: no
    /// DodgingComponent ever granted for a directional dodge). The stored TargetTiles must instead
    /// name the caster's own *current* tile, which is guaranteed occupied by the caster right now.
    /// </summary>
    [TestMethod]
    public void TryClaimDodgeDirectionalKey_QueuesEffectAgainstCastersCurrentTile_NotTheDestination()
    {
        var (actionTargeting, _, componentManager, _, _, _) = Build();
        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);

        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.D), new KeyboardState(), []);

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(BuiltInActionIds.Dodge, pending.ActionId);
        Assert.AreEqual(PlayerPosition, pending.Selection.AimedTile,
            "Must name the caster's own current tile (still occupied by the caster, since the move is only queued) -- not (6,5,0), the destination MovementSystem hasn't placed anyone at yet.");
    }

    /// <summary>
    /// Regression coverage for a real, confirmed bug: re-pressing Dodge's hotkey read as
    /// silently cancelling instead of activating. The old double-tap auto-target path
    /// filters the reachable set down to *occupied* tiles for ClosestPointSelector to pick from --
    /// exactly what QuickAttack/PowerAttack/ToxicStrike/MagicMissile want (auto-attack the nearest
    /// enemy), but Dodge's own reachable 3x3 block is normally all-empty, so that filter found no
    /// candidate, did nothing, and the caller's own "now that it fired, disarm" cleanup then made
    /// the re-press look like a cancel. A GameTags.TargetingSelf action always lands on the caster.
    /// </summary>
    [TestMethod]
    public void RePressingDodgeHotkey_ActivatesOnSelf_InsteadOfSilentlyDoingNothing()
    {
        var (actionTargeting, mapViewState, componentManager, _, _, _) = Build();

        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);
        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);

        var pending = componentManager.GetPackedPool<PendingActionActivationComponent>().GetReadonly(PlayerEntityId);
        Assert.AreEqual(BuiltInActionIds.Dodge, pending.ActionId);
        Assert.AreEqual(PlayerPosition, pending.Selection.AimedTile,
            "A re-pressed Dodge must activate on the caster's own tile, not silently fail to queue anything at all.");
        Assert.IsNull(mapViewState.ArmedActionId,
            "The pair's first press armed the slot; now that the second press has fired it, it should disarm -- but only after actually activating, not instead of activating.");
    }

    [TestMethod]
    public void DirectionalDodge_ReplacesMoveBufferedDuringTheLock()
    {
        var (actionTargeting, _, componentManager, playerMovement, clock, eventBus) = Build();
        var actionLocks = componentManager.GetPackedPool<ActionLockComponent>();
        ActionLockGate.Lock(actionLocks, PlayerEntityId, now: 0, framesToWait: 60);

        clock.Advance(50);
        playerMovement.HandleInput(new KeyboardState(Keys.W), new KeyboardState(), new HashSet<Keys>());
        actionTargeting.HandleHotkeySlotPress(HotkeySlot.DefaultAttack);
        actionTargeting.TryClaimDodgeDirectionalKey(new KeyboardState(Keys.D), new KeyboardState(), []);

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
