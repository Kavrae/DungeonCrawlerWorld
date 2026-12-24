using Engine.ECS.Systems;
using Engine.Math;
using Engine.Modules;
using Engine.Settings;
using Game.Blueprints.Composites;
using Game.Blueprints.Objects;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
using Game.Modules.Sight;
using Game.Modules.Sight.Components;
using Game.Spawning;
using Game.World;
using Presentation.Input;
using Presentation.MapRendering;

namespace Tests.Presentation.MapRendering;

/// <summary>The player's sight as Presentation reads it, in a real session: a creature in the dark is neither seen nor marked, and Admin Mode sees everything.</summary>
[TestClass]
[DoNotParallelize]
public sealed class PlayerMapSightTests
{
    private const int Ground = (int)MapLayer.Ground;

    private static readonly Vector3Int PlayerPosition = new(10, 10, Ground);
    private static readonly Vector3Int LitTile = new(11, 14, Ground);
    private static readonly Vector3Int DarkTile = new(11, 24, Ground);

    private static (GameSession Session, int LitGoblinId, int DarkGoblinId) SessionWithGoblins()
    {
        var map = new Map(new Vector3Int(60, 60, 3));
        var session = GameBootstrapper.Build(ValidatedMods.None, map, TestContent.Layers, sessionSeed: 1, settingsSources: [new CommandLineSettingsSource([])], initialEntityCapacity: 100, initialComponentCapacity: 50);
        session.Internals.ProcessingTierResolver.SetReferencePosition(PlayerPosition);
        var playerEntityId = Spawn(session, Player.Id, PlayerPosition, new Vector2Byte(3, 3));
        session.World.PlayerEntityId = playerEntityId;
        var litGoblinId = Spawn(session, Goblin.Id, LitTile);
        var darkGoblinId = Spawn(session, Goblin.Id, DarkTile);
        session.EcsContext.SystemManager.Update(new EngineTime(TimeSpan.FromSeconds(1d / 60), TimeSpan.FromSeconds(1d / 60), false, 1));
        return (session, litGoblinId, darkGoblinId);
    }

    private static int Spawn(GameSession session, Guid blueprintId, Vector3Int position, Vector2Byte? size = null, MapLayer? layer = null) =>
        session.Internals.Factory.Spawn(SpawnRequest.At(session.Catalogs.Definitions.GetId(blueprintId), position) with { Seed = 1, Size = size, Layer = layer });

    private static void GrantSense(GameSession session, LayerSense sense) =>
        LayerSenses.Grant(session.EcsContext.ComponentManager.GetMultiPool<LayerSenseComponent>(), session.World.PlayerEntityId, sense, heldGrantKey: 0);

    [TestMethod]
    public void AnotherLayer_CanBeViewedOnlyWhileItIsSensed()
    {
        var (session, _, _) = SessionWithGoblins();
        var sight = new PlayerMapSight(session.Views.SightView, session.Views.LayerSenseView);
        Assert.IsTrue(sight.CanView(Ground));
        Assert.IsFalse(sight.CanView((int)MapLayer.Flying));
        Assert.IsFalse(sight.CanView((int)MapLayer.UnderGround));
        Assert.AreEqual(MapTileSight.Unexplored, sight.At(LitTile.X, LitTile.Y, (int)MapLayer.Flying));

        var version = sight.Version;
        GrantSense(session, LayerSense.Sky);
        Assert.IsTrue(sight.CanView((int)MapLayer.Flying));
        Assert.IsFalse(sight.CanView((int)MapLayer.UnderGround));
        Assert.AreNotEqual(version, sight.Version, "What is drawn from the sight is built again.");

        session.Internals.PlayerSight.SetSeesEverything(true);
        Assert.IsTrue(sight.CanView((int)MapLayer.UnderGround), "Admin Mode reaches every layer.");
    }

    [TestMethod]
    public void EarthSense_ShowsUnderground_UnlitAndUnexplored_AsFarAsItReaches()
    {
        const int underground = (int)MapLayer.UnderGround;
        var (session, _, _) = SessionWithGoblins();
        var near = Spawn(session, Goblin.Id, new Vector3Int(20, 20, underground), layer: MapLayer.UnderGround);
        var sight = new PlayerMapSight(session.Views.SightView, session.Views.LayerSenseView);
        Assert.IsFalse(sight.CanSee(near));

        GrantSense(session, LayerSense.Earth);

        Assert.IsTrue(sight.CanSee(near));
        var farthestSensedX = PlayerPosition.X + 2 + LayerSenses.RangeTiles;
        Assert.AreEqual(MapTileSight.FullyLit, sight.At(farthestSensedX, PlayerPosition.Y, underground));
        Assert.AreEqual(MapTileSight.Unexplored, sight.At(farthestSensedX + 1, PlayerPosition.Y, underground), "Black past the player's own range.");
        Assert.IsFalse(session.Views.SightView.IsExplored(new Vector3Int(20, 20, underground)), "Looking explores nothing.");
        Assert.IsTrue(sight.ShowsFlyingShadowsOn(Ground));
    }

    [TestMethod]
    public void EarthSense_FeelsLivingCreaturesUnderGround_InReach_AndNothingElse()
    {
        const int underground = (int)MapLayer.UnderGround;
        var (session, litGoblinId, _) = SessionWithGoblins();
        var below = Spawn(session, Goblin.Id, new Vector3Int(20, 20, underground), layer: MapLayer.UnderGround);
        var outOfReach = Spawn(session, Goblin.Id, new Vector3Int(PlayerPosition.X + 3 + LayerSenses.RangeTiles, PlayerPosition.Y, underground), layer: MapLayer.UnderGround);
        var chest = Spawn(session, TreasureChest.Id, new Vector3Int(22, 20, underground), layer: MapLayer.UnderGround);
        var sight = new PlayerMapSight(session.Views.SightView, session.Views.LayerSenseView);
        Assert.IsFalse(sight.FeelsBelowGround);
        Assert.IsFalse(sight.FeelsBelow(below));

        GrantSense(session, LayerSense.Earth);

        Assert.IsTrue(sight.FeelsBelowGround);
        Assert.IsTrue(sight.FeelsBelow(below));
        Assert.IsFalse(sight.FeelsBelow(outOfReach));
        Assert.IsFalse(sight.FeelsBelow(chest), "A chest doesn't move.");
        Assert.IsFalse(sight.FeelsBelow(litGoblinId), "On the player's own layer.");
        session.EcsContext.ComponentManager.Merge(below, new Game.Modules.Death.Components.DeadComponent(default, 0));
        Assert.IsFalse(sight.FeelsBelow(below), "A corpse doesn't either.");
    }

    [TestMethod]
    public void EarthSense_FromUnderground_FeelsLivingCreaturesOnGround_InReach_AndNothingElse()
    {
        const int underground = (int)MapLayer.UnderGround;
        const int ground = (int)MapLayer.Ground;
        var (session, litGoblinId, darkGoblinId) = SessionWithGoblins();
        var chest = Spawn(session, TreasureChest.Id, new Vector3Int(22, 20, ground), layer: MapLayer.Ground);
        var flyer = Spawn(session, Fairy.Id, new Vector3Int(20, 20, (int)MapLayer.Flying), layer: MapLayer.Flying);
        var beside = Spawn(session, Goblin.Id, new Vector3Int(20, 20, underground), layer: MapLayer.UnderGround);
        var outOfReach = Spawn(session, Goblin.Id, new Vector3Int(PlayerPosition.X + 3 + LayerSenses.RangeTiles, PlayerPosition.Y, ground), layer: MapLayer.Ground);
        var sight = new PlayerMapSight(session.Views.SightView, session.Views.LayerSenseView);
        GrantSense(session, LayerSense.Earth);
        Assert.IsFalse(sight.FeelsAboveUnderground, "The player stands on Ground.");

        Assert.IsTrue(session.Internals.Teleporter.TryTeleport(session.World.PlayerEntityId, PlayerPosition with { Z = underground }));

        Assert.IsTrue(sight.FeelsAboveUnderground);
        Assert.IsFalse(sight.FeelsBelowGround);
        Assert.IsTrue(sight.FeelsAbove(litGoblinId));
        Assert.IsTrue(sight.FeelsAbove(darkGoblinId), "Felt without light.");
        Assert.IsFalse(sight.FeelsAbove(outOfReach));
        Assert.IsFalse(sight.FeelsAbove(chest), "A chest doesn't move.");
        Assert.IsFalse(sight.FeelsAbove(flyer), "A flyer has no weight on the ground.");
        Assert.IsFalse(sight.FeelsAbove(beside), "On the player's own layer.");
        session.EcsContext.ComponentManager.Merge(litGoblinId, new Game.Modules.Death.Components.DeadComponent(default, 0));
        Assert.IsFalse(sight.FeelsAbove(litGoblinId), "A corpse doesn't move.");
    }

    [TestMethod]
    public void SkySense_FromFlying_MakesOutLivingCreaturesOnGround_WhereThePlayerSees_AndNothingElse()
    {
        const int flying = (int)MapLayer.Flying;
        var (session, litGoblinId, darkGoblinId) = SessionWithGoblins();
        var chest = Spawn(session, TreasureChest.Id, LitTile with { Y = LitTile.Y + 1 }, layer: MapLayer.Ground);
        var digger = Spawn(session, Goblin.Id, LitTile with { Z = (int)MapLayer.UnderGround }, layer: MapLayer.UnderGround);
        var beside = Spawn(session, Fairy.Id, LitTile with { Z = flying }, layer: MapLayer.Flying);
        var sight = new PlayerMapSight(session.Views.SightView, session.Views.LayerSenseView);
        GrantSense(session, LayerSense.Sky);
        Assert.IsFalse(sight.MakesOutGroundFromAbove, "The player stands on Ground.");

        Assert.IsTrue(session.Internals.Teleporter.TryTeleport(session.World.PlayerEntityId, PlayerPosition with { Z = flying }));

        Assert.IsTrue(sight.MakesOutGroundFromAbove);
        Assert.IsTrue(sight.MakesOutBelow(litGoblinId));
        Assert.IsFalse(sight.MakesOutBelow(darkGoblinId), "Nothing is made out in the dark.");
        Assert.IsFalse(sight.MakesOutBelow(chest), "Only creatures are.");
        Assert.IsFalse(sight.MakesOutBelow(digger), "Flying and Underground never detect each other.");
        Assert.IsFalse(sight.MakesOutBelow(beside), "On the player's own layer.");
        session.EcsContext.ComponentManager.Merge(litGoblinId, new Game.Modules.Death.Components.DeadComponent(default, 0));
        Assert.IsFalse(sight.MakesOutBelow(litGoblinId), "A corpse isn't a creature any more.");
    }

    [TestMethod]
    public void WithoutSkySense_AFlyerMakesOutNothingBelow()
    {
        var (session, litGoblinId, _) = SessionWithGoblins();
        var sight = new PlayerMapSight(session.Views.SightView, session.Views.LayerSenseView);
        Assert.IsTrue(session.Internals.Teleporter.TryTeleport(session.World.PlayerEntityId, PlayerPosition with { Z = (int)MapLayer.Flying }));

        Assert.IsFalse(sight.MakesOutGroundFromAbove);
        Assert.IsFalse(sight.MakesOutBelow(litGoblinId));
    }

    [TestMethod]
    public void SkySense_ShowsAFlyer_WhereThePlayerSees()
    {
        const int flying = (int)MapLayer.Flying;
        var (session, _, _) = SessionWithGoblins();
        var overLitTile = Spawn(session, Fairy.Id, LitTile with { Z = flying }, layer: MapLayer.Flying);
        var overDarkTile = Spawn(session, Fairy.Id, DarkTile with { Z = flying }, layer: MapLayer.Flying);
        var sight = new PlayerMapSight(session.Views.SightView, session.Views.LayerSenseView);
        Assert.IsFalse(sight.CanSee(overLitTile));

        GrantSense(session, LayerSense.Sky);

        Assert.IsTrue(sight.CanSee(overLitTile));
        Assert.IsFalse(sight.CanSee(overDarkTile));
        Assert.AreEqual(MapTileSightState.Seen, sight.At(LitTile.X, LitTile.Y, flying).State);
        Assert.AreEqual(MapTileSight.Unexplored, sight.At(DarkTile.X, DarkTile.Y, flying));
    }

    [TestMethod]
    public void ACreatureInTheDark_IsNeitherSeenNorMarked_UntilAdminSightSeesEverything()
    {
        var (session, litGoblinId, darkGoblinId) = SessionWithGoblins();
        var sight = new PlayerMapSight(session.Views.SightView, session.Views.LayerSenseView);
        var targeting = session.Views.TargetingView;
        var playerEntityId = session.World.PlayerEntityId;

        Assert.IsTrue(sight.CanSee(litGoblinId));
        Assert.IsFalse(sight.CanSee(darkGoblinId));
        Assert.AreEqual(MapTileSightState.Seen, sight.At(LitTile.X, LitTile.Y, Ground).State);
        Assert.AreEqual(MapTileSightState.Unexplored, sight.At(DarkTile.X, DarkTile.Y, Ground).State);
        Assert.AreEqual(MarkingPriority.Blocking, targeting.MarkingPriorityAt(playerEntityId, LitTile));
        Assert.IsNull(targeting.MarkingPriorityAt(playerEntityId, DarkTile), "Target mode marks only what the player sees.");
        Assert.AreEqual(MarkingPriority.Blocking, targeting.MarkingPriorityAt(litGoblinId, DarkTile), "Anyone else's aim isn't limited by the player's sight.");

        var version = sight.Version;
        Assert.AreEqual(version, sight.Version, "Nothing changed: the same version.");
        session.Internals.PlayerSight.SetSeesEverything(true);

        Assert.IsTrue(sight.CanSee(darkGoblinId));
        Assert.AreEqual(MapTileSight.FullyLit, sight.At(DarkTile.X, DarkTile.Y, Ground));
        Assert.AreEqual(MarkingPriority.Blocking, targeting.MarkingPriorityAt(playerEntityId, DarkTile));
        var adminVersion = sight.Version;
        Assert.AreNotEqual(version, adminVersion, "What is drawn from the sight is built again.");

        Assert.IsFalse(sight.IsInPlayersView(500, 500, (int)MapLayer.Ground), "Admin sight shows a far tile, but the player doesn't see it.");
        session.Internals.PlayerSight.SetSeesEverything(false);

        Assert.IsFalse(sight.CanSee(darkGoblinId));
        Assert.AreNotEqual(adminVersion, sight.Version, "Built again once Admin Mode ends.");
        Assert.AreNotEqual(version, sight.Version, "A version is never handed out for two different states.");
    }
}
