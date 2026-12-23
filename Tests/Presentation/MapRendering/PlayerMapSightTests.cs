using Engine.ECS.Systems;
using Engine.Math;
using Engine.Modules;
using Engine.Settings;
using Game.Blueprints.Composites;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Actions;
using Game.Modules.Core.Components;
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

    private static int Spawn(GameSession session, Guid blueprintId, Vector3Int position, Vector2Byte? size = null) =>
        session.Internals.Factory.Spawn(SpawnRequest.At(session.Catalogs.Definitions.GetId(blueprintId), position) with { Seed = 1, Size = size });

    [TestMethod]
    public void ACreatureInTheDark_IsNeitherSeenNorMarked_UntilAdminSightSeesEverything()
    {
        var (session, litGoblinId, darkGoblinId) = SessionWithGoblins();
        var sight = new PlayerMapSight(session.Views.SightView);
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
