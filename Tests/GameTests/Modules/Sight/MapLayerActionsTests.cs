using Engine.Math;
using Game.Blueprints.Races;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Sight;
using Game.Modules.Sight.Components;
using Game.Spawning;
using Tests.GameTests.Modules.Actions;

namespace Tests.GameTests.Modules.Sight;

/// <summary>Going up and down a map layer and sensing the layers beside one's own, with the player's own actions in a real session.</summary>
[TestClass]
public sealed class MapLayerActionsTests
{
    private const int Underground = (int)MapLayer.UnderGround;
    private const int Ground = (int)MapLayer.Ground;
    private const int Flying = (int)MapLayer.Flying;

    /// <summary>Longer than any lock or cooldown between two uses here.</summary>
    private const int FramesPerUse = 330;

    private static readonly Vector3Int PlayerTile = new(5, 12, Ground);

    private static void Use(PlayerSessionScene scene, Guid actionId, TargetingMode mode = TargetingMode.Target)
    {
        var views = scene.Session.Views;
        Assert.IsTrue(views.ActionStateView.TryGetEffectiveAction(scene.PlayerEntityId, actionId, out var action));
        scene.Commands.QueueAction(actionId, views.TargetingView.Select(scene.PlayerEntityId, action.Activator, mode, scene.PlayerPosition, scene.Session.SimulationClock.CurrentFrame));
        scene.RunFrames(FramesPerUse);
    }

    private static ActivationBlocker BlockerOf(PlayerSessionScene scene, Guid actionId) =>
        scene.Session.Views.ActionStateView.GetActionBlocker(scene.PlayerEntityId, actionId);

    private static int Spawn(PlayerSessionScene scene, Guid blueprintId, Vector3Int position) =>
        scene.Session.Internals.Factory.Spawn(SpawnRequest.At(scene.Session.Catalogs.Definitions.GetId(blueprintId), position) with { Layer = (MapLayer)position.Z });

    [TestMethod]
    public void AscendAndDescend_MoveOneLayer_OverTheSameTile()
    {
        var scene = new PlayerSessionScene(PlayerTile);

        Use(scene, BuiltInActionIds.Ascend);
        Assert.AreEqual(PlayerTile with { Z = Flying }, scene.PlayerPosition);

        Use(scene, BuiltInActionIds.Descend);
        Assert.AreEqual(PlayerTile, scene.PlayerPosition);

        Use(scene, BuiltInActionIds.Descend);
        Assert.AreEqual(PlayerTile with { Z = Underground }, scene.PlayerPosition);
    }

    [TestMethod]
    public void AtTheTopAndTheBottom_ThereIsNoLayerToGoTo()
    {
        var scene = new PlayerSessionScene(PlayerTile);

        Use(scene, BuiltInActionIds.Ascend);
        Assert.AreEqual(ActivationBlocker.NoLayerThere, BlockerOf(scene, BuiltInActionIds.Ascend));

        Use(scene, BuiltInActionIds.Descend);
        Use(scene, BuiltInActionIds.Descend);
        Assert.AreEqual(ActivationBlocker.NoLayerThere, BlockerOf(scene, BuiltInActionIds.Descend));
        Assert.AreEqual(ActivationBlocker.None, BlockerOf(scene, BuiltInActionIds.Ascend));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFlyer_CantLandOnAWallOrACreature_UnderAnyTileOfItsFootprint(bool isWall)
    {
        var scene = new PlayerSessionScene(PlayerTile, playerSide: 3);
        Use(scene, BuiltInActionIds.Ascend);
        Assert.AreEqual(ActivationBlocker.None, BlockerOf(scene, BuiltInActionIds.Descend));

        if (isWall)
        {
            scene.Wall(PlayerTile.X + 2, PlayerTile.Y + 2);
        }
        else
        {
            scene.Chest(PlayerTile.X + 2, PlayerTile.Y + 2);
        }

        Assert.AreEqual(ActivationBlocker.NoRoomThere, BlockerOf(scene, BuiltInActionIds.Descend));
        Use(scene, BuiltInActionIds.Descend);
        Assert.AreEqual(Flying, scene.PlayerPosition.Z);
    }

    [TestMethod]
    public void ChangingLayer_EndsAWalk()
    {
        var scene = new PlayerSessionScene(PlayerTile);
        scene.Commands.MoveTo(PlayerTile with { X = 40 });
        scene.RunFrames(1);
        Assert.IsTrue(scene.Walk.IsWalking);

        Use(scene, BuiltInActionIds.Ascend);

        Assert.AreEqual(Flying, scene.PlayerPosition.Z);
        Assert.IsFalse(scene.Walk.IsWalking);
    }

    [TestMethod]
    [DataRow(TargetingMode.Target)]
    [DataRow(TargetingMode.Ground)]
    public void ASenseToggle_HoldsItsSenseWhileOn_InEitherMode(TargetingMode mode)
    {
        var scene = new PlayerSessionScene(PlayerTile);
        var senses = scene.Session.Views.LayerSenseView;
        Assert.IsNull(senses.SenseOf(Flying));
        Assert.IsNull(senses.SenseOf(Underground));

        Use(scene, BuiltInActionIds.SkySense, mode);
        Assert.AreEqual(LayerSense.Sky, senses.SenseOf(Flying));
        Assert.IsNull(senses.SenseOf(Underground), "Each toggle holds only its own sense.");
        Assert.IsNull(senses.SenseOf(Ground), "Their own layer is seen, not sensed.");

        Use(scene, BuiltInActionIds.EarthSense, mode);
        Assert.AreEqual(LayerSense.Earth, senses.SenseOf(Underground));

        Use(scene, BuiltInActionIds.SkySense, mode);
        Assert.IsNull(senses.SenseOf(Flying));
        Assert.AreEqual(LayerSense.Earth, senses.SenseOf(Underground));
    }

    private static void UseOn(PlayerSessionScene scene, Guid actionId, Vector3Int tile, TargetingMode mode)
    {
        var views = scene.Session.Views;
        Assert.IsTrue(views.ActionStateView.TryGetEffectiveAction(scene.PlayerEntityId, actionId, out var action));
        scene.Commands.QueueAction(actionId, views.TargetingView.Select(scene.PlayerEntityId, action.Activator, mode, tile, scene.Session.SimulationClock.CurrentFrame));
        scene.RunFrames(3);
    }

    private static float ManaOf(PlayerSessionScene scene)
    {
        Assert.IsTrue(scene.Session.Views.ActionStateView.TryGetManaTotals(scene.PlayerEntityId, out var current, out _));
        return current;
    }

    [TestMethod]
    [DataRow(LayerSense.Sky, Flying, TargetingMode.Target)]
    [DataRow(LayerSense.Sky, Flying, TargetingMode.Ground)]
    [DataRow(LayerSense.Earth, Underground, TargetingMode.Target)]
    [DataRow(LayerSense.Earth, Underground, TargetingMode.Ground)]
    public void AMissile_HitsOnTheNextLayer_OnlyWithTheSense_AndCostsNothingWithout(LayerSense sense, int layer, TargetingMode mode)
    {
        var scene = new PlayerSessionScene(PlayerTile, isLit: true);
        var missile = sense == LayerSense.Sky ? BuiltInActionIds.MagicMissile : BuiltInActionIds.EarthMissile;
        var tile = PlayerTile with { X = PlayerTile.X + 4, Z = layer };
        var target = Spawn(scene, Goblin.Id, tile);
        scene.Session.EcsContext.ComponentManager.GetPackedPool<Game.Modules.Movement.Components.MovementComponent>().Remove(target);
        scene.RunFrames(1);
        var health = scene.Session.Views.HealthView;
        Assert.IsTrue(health.TryGetTotals(target, out var healthBefore, out _));
        var manaBefore = ManaOf(scene);

        UseOn(scene, missile, tile, mode);
        Assert.IsTrue(health.TryGetTotals(target, out var healthUnsensed, out _));
        Assert.AreEqual(healthBefore, healthUnsensed);
        Assert.IsGreaterThanOrEqualTo(manaBefore, ManaOf(scene));

        LayerSenses.Grant(scene.Session.EcsContext.ComponentManager.GetMultiPool<LayerSenseComponent>(), scene.PlayerEntityId, sense, heldGrantKey: 0);
        UseOn(scene, missile, tile, mode);
        Assert.IsTrue(health.TryGetTotals(target, out var healthSensed, out _));
        Assert.IsLessThan(healthBefore, healthSensed);
        Assert.IsLessThan(manaBefore, ManaOf(scene));
    }

    [TestMethod]
    public void AWalkIntoRangeOfAnotherLayer_StaysOnThePlayersOwn_AndStopsInRange()
    {
        var scene = new PlayerSessionScene(PlayerTile, isLit: true);
        LayerSenses.Grant(scene.Session.EcsContext.ComponentManager.GetMultiPool<LayerSenseComponent>(), scene.PlayerEntityId, LayerSense.Sky, heldGrantKey: 0);
        var spec = TestContent.Action(BuiltInActionIds.MagicMissile).Activator.Targeting;
        var tile = new Vector3Int(40, PlayerTile.Y, Flying);
        var resolution = scene.Session.Views.TargetingView;
        Assert.IsFalse(resolution.IsAimable(scene.PlayerEntityId, spec, tile));

        Assert.AreEqual(PlayerWalkRefusal.None, scene.Commands.MoveToUse(spec, TargetSelection.Ground(tile, spec)));
        Assert.AreEqual(tile with { Z = Ground }, scene.Walk.Destination);
        Assert.AreEqual(tile, scene.Walk.AimedTile);
        scene.RunUntilStopped();

        Assert.AreEqual(PlayerWalkStop.Arrived, scene.Stops.Single());
        Assert.AreEqual(Ground, scene.PlayerPosition.Z);
        Assert.IsTrue(resolution.IsAimable(scene.PlayerEntityId, spec, tile));
    }

    [TestMethod]
    public void WithBothSenses_UndergroundAndFlying_StillNeverSenseEachOther()
    {
        var scene = new PlayerSessionScene(PlayerTile);
        var senses = scene.Session.Views.LayerSenseView;
        var fairy = Spawn(scene, Fairy.Id, PlayerTile with { X = 8, Z = Flying });
        Use(scene, BuiltInActionIds.SkySense);
        Use(scene, BuiltInActionIds.EarthSense);

        Use(scene, BuiltInActionIds.Descend);

        Assert.AreEqual(Underground, scene.PlayerPosition.Z);
        Assert.AreEqual(LayerSense.Earth, senses.SenseOf(Ground));
        Assert.IsNull(senses.SenseOf(Flying));
        Assert.IsFalse(senses.Senses(fairy));
    }

    [TestMethod]
    [DataRow(32, true)]
    [DataRow(33, false)]
    public void EarthSense_FeelsACreatureInTheDark_AsFarAsThePlayerSees(int distance, bool isSensed)
    {
        var scene = new PlayerSessionScene(PlayerTile);
        var goblin = Spawn(scene, Goblin.Id, new Vector3Int(PlayerTile.X + distance, PlayerTile.Y, Underground));
        Assert.IsFalse(scene.Session.Views.LayerSenseView.Senses(goblin), "Without the sense, nothing is.");
        var senses = scene.Session.EcsContext.ComponentManager.GetMultiPool<LayerSenseComponent>();
        LayerSenses.Grant(senses, scene.PlayerEntityId, LayerSense.Earth, heldGrantKey: 0);

        Assert.AreEqual(isSensed, scene.Session.Views.LayerSenseView.Senses(goblin));
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SkySense_NeedsTheCreaturesTileToBeSeen(bool isLit)
    {
        var scene = new PlayerSessionScene(PlayerTile, isLit: isLit);
        var fairy = Spawn(scene, Fairy.Id, PlayerTile with { X = PlayerTile.X + 20, Z = Flying });
        LayerSenses.Grant(scene.Session.EcsContext.ComponentManager.GetMultiPool<LayerSenseComponent>(), scene.PlayerEntityId, LayerSense.Sky, heldGrantKey: 0);
        scene.RunFrames(1);

        Assert.AreEqual(isLit, scene.Session.Views.LayerSenseView.Senses(fairy));
    }

    [TestMethod]
    public void AFairy_SensesTheGroundByNature()
    {
        var scene = new PlayerSessionScene(PlayerTile);
        var fairy = Spawn(scene, Fairy.Id, PlayerTile with { X = 12, Z = Flying });
        scene.RunFrames(1);

        var held = scene.Session.EcsContext.ComponentManager.GetMultiPool<LayerSenseComponent>();

        Assert.AreEqual(1, held.CountForEntity(fairy));
        Assert.AreEqual(LayerSense.Sky, held.GetReadonlyByDenseIndex(held.GetFirstDenseIndex(fairy)).Sense);
    }
}
