using Engine.ECS.Systems;
using Engine.Math;
using Engine.Modules;
using Engine.Settings;
using Game.Blueprints.Composites;
using Game.Blueprints.Objects;
using Game.Bootstrap;
using Game.Modules.Core.Components;
using Game.Modules.Sight;
using Game.Spawning;
using Game.Terrain;
using Game.World;

namespace Tests.GameTests.Modules.Sight;

[TestClass]
public sealed class SightModuleTests
{
    private const int Ground = (int)MapLayer.Ground;

    private static readonly Vector3Int PlayerPosition = new(10, 10, Ground);

    private static Vector3Int Tile(int x, int y) => new(x, y, Ground);

    /// <summary>How close a level must come to the light curve's, given to two places.</summary>
    private const float LevelTolerance = 0.0061f;

    private static void RunFrame(GameSession session, uint frame) =>
        session.EcsContext.SystemManager.Update(new EngineTime(TimeSpan.FromSeconds(frame / 60d), TimeSpan.FromSeconds(1d / 60), false, frame));

    private static (GameSession Session, int PlayerEntityId) SessionWithPlayer(params string[] settings)
    {
        var map = new Map(new Vector3Int(60, 60, 3));
        var session = GameBootstrapper.Build(ValidatedMods.None, map, TestContent.Layers, sessionSeed: 1, settingsSources: [new CommandLineSettingsSource(settings)], initialEntityCapacity: 100, initialComponentCapacity: 50);
        var playerEntityId = session.Internals.Factory.Spawn(SpawnRequest.At(session.Catalogs.Definitions.GetId(Player.Id), PlayerPosition) with { Seed = 1, Size = new Vector2Byte(3, 3) });
        session.World.PlayerEntityId = playerEntityId;
        return (session, playerEntityId);
    }

    private static void Spawn(GameSession session, Guid blueprintId, int x, int y) =>
        session.Internals.Factory.Spawn(SpawnRequest.At(session.Catalogs.Definitions.GetId(blueprintId), Tile(x, y)));

    private static void Wall(GameSession session, int x, int y) =>
        session.World.SetStructure(Tile(x, y), new TerrainCell(session.World.Terrain.GetId(BuiltInTerrainIds.StoneWall)));

    [TestMethod]
    public void AGameSession_KeepsTheThreeByThreePlayersSight_OverItsWalls()
    {
        var (session, playerEntityId) = SessionWithPlayer();
        Assert.AreEqual(new Vector2Byte(3, 3), session.Views.TransformView.TryGetTransform(playerEntityId, out var playerTransform) ? playerTransform.Size : default);
        for (var y = 9; y <= 13; y++)
        {
            Wall(session, 14, y);
        }

        var sight = session.Views.SightView;

        RunFrame(session, 1);

        Assert.IsTrue(sight.IsSeen(Tile(14, 11)), "the wall itself");
        Assert.IsFalse(sight.IsInView(Tile(16, 11)), "behind the wall, from every row of the 3x3 player");
        Assert.IsTrue(sight.IsSeen(Tile(11, 15)));
        Assert.IsTrue(sight.CanSee(playerEntityId));

        var version = sight.Version;
        RunFrame(session, 2);
        Assert.AreEqual(version, sight.Version, "nothing changed");

        for (var x = 9; x <= 13; x++)
        {
            Wall(session, x, 14);
        }

        RunFrame(session, 3);

        Assert.AreNotEqual(version, sight.Version);
        Assert.IsFalse(sight.IsSeen(Tile(11, 15)));
        Assert.IsTrue(sight.IsExplored(Tile(11, 15)));
    }

    [TestMethod]
    public void TheCrawlersOwnLight_IsAllThatLightsTheDark_AndTheRestOfTheViewIsTooDarkToSee()
    {
        var (session, _) = SessionWithPlayer();
        var sight = session.Views.SightView;

        RunFrame(session, 1);

        Assert.IsTrue(sight.IsSeen(Tile(11, 15)), "four tiles from the crawler's light");
        Assert.IsFalse(sight.IsSeen(Tile(11, 20)), "past the crawler's light");
        Assert.IsFalse(sight.IsInView(Tile(11, 20)), "sight sweeps no further than anything is lit");
        Assert.IsFalse(sight.IsExplored(Tile(11, 20)));
        Assert.AreEqual(0f, sight.LightLevelAt(Tile(11, 20)));
    }

    [TestMethod]
    public void TheCrawlersLight_GoesWithThePlayer()
    {
        var (session, playerEntityId) = SessionWithPlayer();
        var sight = session.Views.SightView;
        RunFrame(session, 1);
        Assert.IsFalse(sight.IsSeen(Tile(11, 25)));

        Assert.IsTrue(session.Internals.Teleporter.TryTeleport(playerEntityId, Tile(10, 20)));
        RunFrame(session, 2);

        Assert.IsTrue(sight.IsSeen(Tile(11, 25)));
        Assert.IsFalse(sight.IsSeen(Tile(11, 11)), "where the player stood, now dark");
        Assert.IsTrue(sight.IsExplored(Tile(11, 11)));
    }

    [TestMethod]
    public void AWallTorch_LightsTheSideOfTheWallItStandsOn_AndNeverTheOther()
    {
        var (session, _) = SessionWithPlayer();
        for (var x = 23; x <= 27; x++)
        {
            Wall(session, x, 9);
        }

        Spawn(session, WallTorch.Id, 25, 8);
        var sight = session.Views.SightView;

        RunFrame(session, 1);

        Assert.AreEqual(0.92f, sight.LightLevelAt(Tile(25, 7)), LevelTolerance, "a tile from the torch, on its side");
        Assert.AreEqual(0f, sight.LightLevelAt(Tile(25, 10)), "two tiles from the torch, behind the wall");
        Assert.IsTrue(sight.IsInView(Tile(25, 10)));
        Assert.IsFalse(sight.IsSeen(Tile(25, 10)));
    }

    [TestMethod]
    public void LightFromTwoTorches_AddsUp_AndIsCappedAtFull()
    {
        var (session, _) = SessionWithPlayer();
        Spawn(session, WallTorch.Id, 30, 30);
        RunFrame(session, 1);
        var sight = session.Views.SightView;
        Assert.AreEqual(0.31f, sight.LightLevelAt(Tile(34, 30)), LevelTolerance, "one torch, four tiles away");
        Assert.AreEqual(0.92f, sight.LightLevelAt(Tile(31, 30)), LevelTolerance, "one torch, a tile away");

        Spawn(session, WallTorch.Id, 30, 30);
        RunFrame(session, 2);

        Assert.AreEqual(0.62f, sight.LightLevelAt(Tile(34, 30)), LevelTolerance, "two torches, four tiles away: twice as lit");
        Assert.AreEqual(1f, sight.LightLevelAt(Tile(31, 30)), "two torches, a tile away: more than full, capped");
    }

    [TestMethod]
    public void UncolouredLight_BrightensATile_WithoutWashingOutColouredLightsColour()
    {
        var (session, _) = SessionWithPlayer();
        session.World.SetTerrain(12, 10, TerrainLayer.Ground, new TerrainCell(session.World.Terrain.GetId(BuiltInTerrainIds.Lava)));
        RunFrame(session, 1);
        var sight = session.Views.SightView;
        Assert.IsTrue(sight.TryGetSeenLight(Tile(11, 10), out var lavaOnly));

        Spawn(session, WallTorch.Id, 11, 11);
        RunFrame(session, 2);
        Assert.IsTrue(sight.TryGetSeenLight(Tile(11, 10), out var lavaAndTorch));

        Assert.IsGreaterThan(lavaOnly.Color.B + 100, (int)lavaOnly.Color.R, "the lava's light is orange");
        Assert.AreEqual(lavaOnly.Color, lavaAndTorch.Color, "the torch's uncoloured light leaves the lava's colour as it was");
    }

    [TestMethod]
    public void AnAuraThatGivesNoLight_LeavesTheLightAsItWas_WhileATorchChangesIt()
    {
        var (session, _) = SessionWithPlayer();
        var sight = session.Views.SightView;
        RunFrame(session, 1);
        var lightVersion = sight.LightVersion;

        Spawn(session, HealingShrine.Id, 14, 14);
        RunFrame(session, 2);
        Assert.AreEqual(lightVersion, sight.LightVersion, "a healing shrine's aura is no light");

        Spawn(session, WallTorch.Id, 25, 14);
        RunFrame(session, 3);
        Assert.AreNotEqual(lightVersion, sight.LightVersion);
        Assert.AreEqual(0.92f, sight.LightLevelAt(Tile(26, 14)), LevelTolerance);
    }

    [TestMethod]
    public void ThePreviewsLight_OverTheFlyingLayer_IsTheGroundsBelowIt()
    {
        var (session, _) = SessionWithPlayer();
        Spawn(session, WallTorch.Id, 30, 30);

        RunFrame(session, 1);
        var preview = session.Internals.LightPreview;
        preview.Refresh(20, 20, 20, 20, (int)MapLayer.Flying);

        Assert.AreEqual(0.92f, preview.BrightestLightAt(new Vector3Int(31, 30, (int)MapLayer.Flying)).Level, LevelTolerance);
        Assert.AreEqual(0.92f, preview.BrightestLightAt(Tile(31, 30)).Level, LevelTolerance);
    }

    [TestMethod]
    public void LavasLight_PassesTheEdgeOfItsAura_WhoseReachStaysAsItWas()
    {
        var (session, _) = SessionWithPlayer();
        session.World.SetTerrain(30, 30, TerrainLayer.Ground, new TerrainCell(session.World.Terrain.GetId(BuiltInTerrainIds.Lava)));
        RunFrame(session, 1);
        var sight = session.Views.SightView;

        Assert.IsTrue(session.Views.AuraView.AnyAuraReaches(33, 30, Ground));
        Assert.IsFalse(session.Views.AuraView.AnyAuraReaches(34, 30, Ground), "past the lava's size");
        Assert.AreEqual(0.17f, sight.LightLevelAt(Tile(34, 30)), LevelTolerance);
        Assert.IsGreaterThan(0f, sight.LightLevelAt(Tile(33, 33)), "light is round: lit where the aura's diamond ends short");
        Assert.AreEqual(0f, sight.LightLevelAt(Tile(36, 30)), "at the light's radius");
    }

    [TestMethod]
    public void ALightCarriedAwayAndBack_LeavesEveryTilesLightAsItWas()
    {
        var (session, playerEntityId) = SessionWithPlayer();
        Spawn(session, WallTorch.Id, 14, 16);
        RunFrame(session, 1);
        var preview = session.Internals.LightPreview;
        LightSample[] Samples() => [.. Enumerable.Range(0, 40 * 40).Select(index => preview.BrightestLightAt(Tile(index % 40, index / 40)))];
        var before = Samples();

        Assert.IsTrue(session.Internals.Teleporter.TryTeleport(playerEntityId, Tile(13, 12)));
        RunFrame(session, 2);
        CollectionAssert.AreNotEqual(before, Samples());

        Assert.IsTrue(session.Internals.Teleporter.TryTeleport(playerEntityId, PlayerPosition));
        RunFrame(session, 3);
        CollectionAssert.AreEqual(before, Samples());
    }

    [TestMethod]
    public void ALightPastTheEdgeOfWhatIsWorkedOut_StillLightsTheTilesInsideIt()
    {
        var (session, _) = SessionWithPlayer();
        Spawn(session, WallTorch.Id, 30, 30);
        RunFrame(session, 1);
        var preview = session.Internals.LightPreview;

        preview.Refresh(52, 25, 5, 10, Ground);
        Assert.AreEqual(0.07f, preview.BrightestLightAt(Tile(36, 30)).Level, LevelTolerance, "a torch six tiles off the edge, past its aura's five");

        preview.Refresh(17, 9, 10, 5, Ground);
        Assert.IsGreaterThan(0f, preview.BrightestLightAt(Tile(17, 11)).Level, "the crawler's own light, six tiles from them");

        preview.Refresh(16, 15, 10, 5, Ground);
        Assert.IsGreaterThan(0f, preview.BrightestLightAt(Tile(16, 15)).Level, "and off the corner");
    }

    /// <summary>A lake is enough lights that walls are counted, and those with none near them skip their sweep; the light must be what sweeping each would give.</summary>
    [TestMethod]
    public void ALakeOfLava_BesideWalls_LightsEachTile_AsEveryLavaTileItSeesWould()
    {
        const int LavaPower = 8;
        const int LavaSize = 3;
        var (session, _) = SessionWithPlayer();
        var lava = new TerrainCell(session.World.Terrain.GetId(BuiltInTerrainIds.Lava));
        var lavaTiles = new List<Vector3Int>();
        for (var y = 30; y < 39; y++)
        {
            for (var x = 25; x < 45; x++)
            {
                session.World.SetTerrain(x, y, TerrainLayer.Ground, lava);
                lavaTiles.Add(Tile(x, y));
            }
        }

        for (var y = 26; y < 36; y++)
        {
            Wall(session, 24, y);
        }

        Wall(session, 35, 40);
        Wall(session, 36, 41);
        RunFrame(session, 1);
        var preview = session.Internals.LightPreview;
        preview.Refresh(15, 22, 40, 28, Ground);

        const int Radius = LavaSize + Game.Modules.Auras.AuraDefinition.DefaultLightExtension;
        var units = new LightFalloff().UnitsByDistanceSquared(LavaPower, Radius).ToArray();
        for (var y = 24; y < 47; y++)
        {
            for (var x = 17; x < 52; x++)
            {
                if (session.World.BlocksSight(x, y, Ground))
                {
                    continue;
                }

                var expected = 0;
                foreach (var source in lavaTiles)
                {
                    var distanceSquared = ((x - source.X) * (x - source.X)) + ((y - source.Y) * (y - source.Y));
                    if (distanceSquared < units.Length && Engine.Tiles.LineOfSight.IsVisible(source, Tile(x, y), session.World))
                    {
                        expected += units[distanceSquared];
                    }
                }

                Assert.AreEqual(Math.Min(1f, expected / (float)(LightField.FullLightPower * LightFalloff.UnitsPerPower)), preview.BrightestLightAt(Tile(x, y)).Level, 0.0001f, $"({x}, {y})");
            }
        }
    }

    [TestMethod]
    public void AmbientLight_LightsEveryTileInView()
    {
        var (session, _) = SessionWithPlayer("--setting=SightModule.AmbientLight=1");
        var sight = session.Views.SightView;

        RunFrame(session, 1);

        Assert.IsTrue(sight.IsSeen(Tile(11, 40)));
        Assert.AreEqual(1f, sight.LightLevelAt(Tile(11, 40)));
    }
}
