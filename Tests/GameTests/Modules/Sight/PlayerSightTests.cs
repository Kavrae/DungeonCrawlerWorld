using Engine.ECS.Components.Stores;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Game.Modules.Sight;
using Game.World;

namespace Tests.GameTests.Modules.Sight;

[TestClass]
public sealed class PlayerSightTests
{
    private const int PlayerEntityId = 7;
    private const int Ground = (int)MapLayer.Ground;

    private sealed class Walls : ISightBlockers
    {
        private readonly HashSet<(int X, int Y)> _tiles = [];

        public int Version { get; private set; }

        public void Add(int x, int y)
        {
            _tiles.Add((x, y));
            Version++;
        }

        public void Remove(int x, int y)
        {
            _tiles.Remove((x, y));
            Version++;
        }

        public bool BlocksSight(int x, int y, int z) => _tiles.Contains((x, y));
    }

    private sealed class Light : ILightLevels
    {
        private readonly HashSet<(int X, int Y)> _darkTiles = [];
        private bool _changed;

        public int Refreshes { get; private set; }

        public void Darken(int x, int y)
        {
            _darkTiles.Add((x, y));
            _changed = true;
        }

        public void Brighten(int x, int y)
        {
            _darkTiles.Remove((x, y));
            _changed = true;
        }

        public bool Refresh(int minX, int minY, int width, int height, int layer)
        {
            Refreshes++;
            var changed = _changed;
            _changed = false;
            return changed;
        }

        public void Clear()
        {
        }

        public float LevelAt(int x, int y, int layer) => _darkTiles.Contains((x, y)) ? 0f : 1f;

        public float SeenLightLevel => LightField.DefaultSeenLightLevel;

        public LightSample LightAt(int x, int y, int layer) => new(LevelAt(x, y, layer), Microsoft.Xna.Framework.Color.White);

        public bool IsLit(int x, int y, int layer) => LevelAt(x, y, layer) >= SeenLightLevel;

        public int LitReach { get; set; } = int.MaxValue;

        public int LitReachFrom(int footprintMinX, int footprintMinY, int footprintWidth, int footprintHeight) => LitReach;
    }

    private sealed class Scene
    {
        public Scene(Map map, Vector3Int playerAt, Vector2Byte playerSize)
        {
            Map = map;
            World = TestWorlds.Create(map, playerEntityId: PlayerEntityId);
            Transforms = new DirectComponentPool<TransformComponent>(128, static (ref existing, incoming) => existing = incoming);
            Transforms.Add(PlayerEntityId, new TransformComponent(playerAt, playerSize));
            Sight = new PlayerSight(World, Transforms, World, Walls, Light);
        }

        public Map Map { get; }

        public Game.World.World World { get; }

        public DirectComponentPool<TransformComponent> Transforms { get; }

        public Walls Walls { get; } = new();

        public Light Light { get; } = new();

        public PlayerSight Sight { get; }

        public void MovePlayer(Vector3Int position) => Place(PlayerEntityId, position, new Vector2Byte(1, 1));

        public void Place(int entityId, Vector3Int position, Vector2Byte size)
        {
            if (!Transforms.Has(entityId))
            {
                Transforms.Add(entityId, new TransformComponent(position, size));
                return;
            }

            using var write = Transforms.Write(entityId);
            write.Value.Position = position;
            write.Value.Size = size;
        }
    }

    private static Vector3Int Tile(int x, int y, int layer = Ground) => new(x, y, layer);

    private static Scene OpenRoom(int x = 50, int y = 50, int size = 1) =>
        new(new Map(new Vector3Int(200, 200, 3)), Tile(x, y), new Vector2Byte((byte)size, (byte)size));

    [TestMethod]
    public void BeforeTheFirstRefresh_NothingIsSeen()
    {
        var scene = OpenRoom();

        Assert.IsFalse(scene.Sight.IsSeen(Tile(50, 50)));
        Assert.IsFalse(scene.Sight.IsExplored(Tile(50, 50)));
    }

    [TestMethod]
    public void OpenGround_SeesOutToTheRadius_AndNoFurther()
    {
        var scene = OpenRoom();

        Assert.IsTrue(scene.Sight.Refresh());

        Assert.IsTrue(scene.Sight.IsSeen(Tile(50 + PlayerSight.RadiusTiles, 50)));
        Assert.IsFalse(scene.Sight.IsSeen(Tile(51 + PlayerSight.RadiusTiles, 50)));
        Assert.IsTrue(scene.Sight.IsExplored(Tile(50 - PlayerSight.RadiusTiles, 50 - PlayerSight.RadiusTiles)));
    }

    private static KnownWalls KnownWallsOf(Scene scene, MultiComponentPool<Game.Modules.Sight.Components.LayerSenseComponent>? senses = null) =>
        new(scene.World, scene.Walls, scene.Sight, new LayerSenses(senses ?? NewSensePool(), scene.Transforms, scene.Sight), scene.World, scene.Transforms);

    private static MultiComponentPool<Game.Modules.Sight.Components.LayerSenseComponent> NewSensePool() =>
        BuiltInTestComponents.RegisterAll(new Engine.ECS.Components.ComponentManager(100, 50)).GetMultiPool<Game.Modules.Sight.Components.LayerSenseComponent>();

    [TestMethod]
    public void KnownWalls_HoldAWallOnlyOnceItIsExplored_AndKeepItAfter()
    {
        var scene = OpenRoom();
        scene.Walls.Add(52, 50);
        scene.Light.Darken(51, 49);
        scene.Light.Darken(51, 50);
        scene.Light.Darken(51, 51);
        scene.Light.Darken(52, 49);
        scene.Light.Darken(52, 51);
        scene.Light.Darken(53, 49);
        scene.Light.Darken(53, 50);
        scene.Light.Darken(53, 51);
        var known = KnownWallsOf(scene);
        scene.Sight.Refresh();
        var darkVersion = known.Version;

        Assert.IsFalse(known.BlocksSight(52, 50, Ground), "In view, but too dark to see.");

        scene.Light.Brighten(51, 50);
        scene.Sight.Refresh();

        Assert.IsTrue(known.BlocksSight(52, 50, Ground));
        Assert.AreNotEqual(darkVersion, known.Version);

        scene.MovePlayer(Tile(150, 150));
        scene.Sight.Refresh();

        Assert.IsTrue(known.BlocksSight(52, 50, Ground), "Explored for the session.");
    }

    [TestMethod]
    public void KnownWalls_ChangeVersionOnlyWhenWhatIsKnownMay()
    {
        var scene = OpenRoom();
        var known = KnownWallsOf(scene);
        scene.Sight.Refresh();
        scene.MovePlayer(Tile(51, 50));
        scene.Sight.Refresh();
        var version = known.Version;

        scene.MovePlayer(Tile(50, 50));
        scene.Sight.Refresh();

        Assert.AreEqual(version, known.Version, "A step that explores nothing new.");

        scene.Walls.Add(70, 50);

        Assert.AreNotEqual(version, known.Version);
    }

    [TestMethod]
    public void KnownWalls_AreAllOfThem_WhileAdminModeSeesEverything_AndTheMapsEdgeAlwaysBlocks()
    {
        var scene = OpenRoom();
        scene.Walls.Add(150, 150);
        scene.Walls.Add(-1, 50);
        var known = KnownWallsOf(scene);
        scene.Sight.Refresh();
        var version = known.Version;

        Assert.IsFalse(known.BlocksSight(150, 150, Ground));
        Assert.IsTrue(known.BlocksSight(-1, 50, Ground));

        scene.Sight.SetSeesEverything(true);

        Assert.IsTrue(known.BlocksSight(150, 150, Ground));
        Assert.AreNotEqual(version, known.Version);
    }

    [TestMethod]
    public void KnownWalls_HoldTheWallsEarthSenseFeels_OnTheOtherLayer_InRange()
    {
        const int underGround = (int)MapLayer.UnderGround;
        var scene = OpenRoom();
        scene.Walls.Add(60, 50);
        scene.Walls.Add(50 + LayerSenses.RangeTiles + 1, 50);
        var senses = NewSensePool();
        var known = KnownWallsOf(scene, senses);
        scene.Sight.Refresh();

        Assert.IsFalse(known.BlocksSight(60, 50, underGround));
        var version = known.Version;

        LayerSenses.Grant(senses, PlayerEntityId, LayerSense.Earth, Game.Modules.Sight.Components.LayerSenseComponent.NoHeldGrantKey);

        Assert.IsTrue(known.BlocksSight(60, 50, underGround));
        Assert.IsFalse(known.BlocksSight(50 + LayerSenses.RangeTiles + 1, 50, underGround));
        Assert.AreNotEqual(version, known.Version);
    }

    [TestMethod]
    public void AWall_HidesWhatIsBehindIt_ButIsSeenItself()
    {
        var scene = OpenRoom();
        scene.Walls.Add(52, 50);

        scene.Sight.Refresh();

        Assert.IsTrue(scene.Sight.IsSeen(Tile(52, 50)));
        Assert.IsFalse(scene.Sight.IsSeen(Tile(54, 50)));
        Assert.IsFalse(scene.Sight.IsExplored(Tile(54, 50)));
    }

    [TestMethod]
    public void AWallLitOnlyFromBehind_IsNotSeen()
    {
        var scene = OpenRoom();
        for (var y = 45; y <= 55; y++)
        {
            scene.Walls.Add(52, y);
        }

        scene.Light.Darken(51, 49);
        scene.Light.Darken(51, 50);
        scene.Light.Darken(51, 51);
        scene.Sight.Refresh();

        Assert.IsTrue(scene.Sight.IsInView(Tile(52, 50)));
        Assert.IsFalse(scene.Sight.IsSeen(Tile(52, 50)));
    }

    [TestMethod]
    public void AWall_TakesItsLightFromTheBrightestOpenTileBesideItInView()
    {
        var scene = OpenRoom();
        for (var y = 45; y <= 55; y++)
        {
            scene.Walls.Add(52, y);
        }

        scene.Light.Darken(51, 49);
        scene.Light.Darken(51, 51);
        scene.Sight.Refresh();

        Assert.AreEqual(Tile(51, 50), scene.Sight.LightTileOf(Tile(52, 50)));
        Assert.AreEqual(Tile(51, 50), scene.Sight.LightTileOf(Tile(51, 50)));
    }

    [TestMethod]
    public void TheWallJustPastTheFarthestLitTile_IsInViewAndSeen()
    {
        var scene = OpenRoom();
        scene.Light.LitReach = 4;
        scene.Walls.Add(55, 50);
        for (var x = 55; x <= 60; x++)
        {
            scene.Light.Darken(x, 50);
        }

        scene.Sight.Refresh();

        Assert.IsTrue(scene.Sight.IsSeen(Tile(54, 50)), "The farthest lit floor tile.");
        Assert.IsTrue(scene.Sight.IsSeen(Tile(55, 50)), "The wall beyond it, in the floor's light.");
        Assert.IsFalse(scene.Sight.IsInView(Tile(56, 50)), "Nothing further is swept.");
    }

    [TestMethod]
    public void TheSweep_ReachesOneTilePastTheLight_WithinTheRadius()
    {
        Assert.AreEqual(0, PlayerSight.SweepRadiusFor(-1), "Nothing lit: only the footprint.");
        Assert.AreEqual(1, PlayerSight.SweepRadiusFor(0));
        Assert.AreEqual(5, PlayerSight.SweepRadiusFor(4));
        Assert.AreEqual(PlayerSight.RadiusTiles, PlayerSight.SweepRadiusFor(PlayerSight.RadiusTiles - 1));
        Assert.AreEqual(PlayerSight.RadiusTiles, PlayerSight.SweepRadiusFor(int.MaxValue));
    }

    [TestMethod]
    public void WithNoPlayer_AWallsBrightestLight_IsAnOpenTilesBesideIt_AndAnOpenTilesItsOwn()
    {
        var scene = OpenRoom();
        for (var y = 49; y <= 51; y++)
        {
            for (var x = 51; x <= 53; x++)
            {
                scene.Walls.Add(x, y);
            }
        }

        scene.Light.Darken(48, 48);
        var preview = new LightPreview(scene.Light, scene.Walls);

        Assert.AreEqual(1f, preview.BrightestLightAt(Tile(51, 50)).Level, "The floor west of the block lights its west wall.");
        Assert.AreEqual(0f, preview.BrightestLightAt(Tile(52, 50)).Level, "Walls on every side.");
        Assert.AreEqual(0f, preview.BrightestLightAt(Tile(48, 48)).Level, "An open tile takes no light from beside it.");
        foreach (var tile in new[] { Tile(51, 50), Tile(52, 50), Tile(48, 48), Tile(47, 47) })
        {
            Assert.AreEqual(preview.BrightestLightAt(tile).Level >= preview.SeenLightLevel, preview.IsLit(tile), $"{tile}");
        }
    }

    [TestMethod]
    public void AStepPastTheWall_RevealsWhatItHid_AndWhatWasSeenStaysExplored()
    {
        var scene = OpenRoom();
        scene.Walls.Add(52, 50);
        scene.Walls.Add(52, 49);
        scene.Walls.Add(52, 51);
        scene.Sight.Refresh();
        Assert.IsFalse(scene.Sight.IsSeen(Tile(54, 50)));

        scene.MovePlayer(Tile(53, 53));
        scene.Sight.Refresh();

        Assert.IsTrue(scene.Sight.IsSeen(Tile(54, 50)));
        Assert.IsTrue(scene.Sight.IsExplored(Tile(54, 50)));
        Assert.IsTrue(scene.Sight.IsExplored(Tile(20, 50)), "seen from the first tile, out of view now");
        Assert.IsFalse(scene.Sight.IsSeen(Tile(20, 50)));
    }

    [TestMethod]
    public void NothingChanged_IsNotWorkedOutAgain()
    {
        var scene = OpenRoom();
        scene.Sight.Refresh();
        var version = scene.Sight.Version;

        Assert.IsFalse(scene.Sight.Refresh());
        Assert.AreEqual(version, scene.Sight.Version);
    }

    [TestMethod]
    public void AWallChanging_IsWorkedOutAgain()
    {
        var scene = OpenRoom();
        scene.Walls.Add(52, 50);
        scene.Sight.Refresh();

        scene.Walls.Remove(52, 50);

        Assert.IsTrue(scene.Sight.Refresh());
        Assert.IsTrue(scene.Sight.IsSeen(Tile(54, 50)));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(5)]
    public void TheRadius_IsMeasuredFromTheWholeFootprint(int size)
    {
        var scene = OpenRoom(size: size);

        scene.Sight.Refresh();

        var farEdge = 50 + size - 1 + PlayerSight.RadiusTiles;
        Assert.IsTrue(scene.Sight.IsSeen(Tile(farEdge, 50 + size - 1)));
        Assert.IsFalse(scene.Sight.IsSeen(Tile(farEdge + 1, 50)));
    }

    [TestMethod]
    public void AGrowingFootprint_IsWorkedOutAgain_AndSeesPastAPillar()
    {
        var scene = OpenRoom();
        scene.Walls.Add(51, 50);
        scene.Sight.Refresh();
        Assert.IsFalse(scene.Sight.IsSeen(Tile(53, 50)));

        scene.Place(PlayerEntityId, Tile(49, 49), new Vector2Byte(2, 3));

        Assert.IsTrue(scene.Sight.Refresh());
        Assert.IsTrue(scene.Sight.IsSeen(Tile(53, 50)));
    }

    [TestMethod]
    public void TheFlyingLayer_SharesTheGroundsSight()
    {
        var scene = OpenRoom();
        scene.Walls.Add(52, 50);

        scene.Sight.Refresh();

        Assert.IsTrue(scene.Sight.IsSeen(Tile(51, 50, (int)MapLayer.Flying)));
        Assert.IsFalse(scene.Sight.IsSeen(Tile(54, 50, (int)MapLayer.Flying)));
        Assert.IsFalse(scene.Sight.IsSeen(Tile(51, 50, (int)MapLayer.UnderGround)));
    }

    [TestMethod]
    public void APlayerFlying_SeesTheGroundBelow()
    {
        var scene = new Scene(new Map(new Vector3Int(200, 200, 3)), Tile(50, 50, (int)MapLayer.Flying), new Vector2Byte(1, 1));

        scene.Sight.Refresh();

        Assert.IsTrue(scene.Sight.IsSeen(Tile(55, 50)));
        Assert.IsTrue(scene.Sight.IsExplored(Tile(55, 50, (int)MapLayer.Flying)));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    public void AnEntity_IsSeenWhenAnyTileOfItsFootprintIs(int size)
    {
        var scene = OpenRoom();
        scene.Walls.Add(52, 50);
        scene.Walls.Add(52, 51);
        scene.Sight.Refresh();
        const int Creature = 20;

        scene.Place(Creature, Tile(53, 50), new Vector2Byte((byte)size, (byte)size));

        Assert.AreEqual(size > 1, scene.Sight.CanSee(Creature));
        Assert.IsFalse(scene.Sight.CanSee(99), "no position");
    }

    [TestMethod]
    public void Sees_LimitsOnlyThePlayer_AndAdminSightSeesEveryEntity_ButNotTiles()
    {
        var scene = OpenRoom();
        scene.Walls.Add(52, 50);
        scene.Walls.Add(52, 51);
        scene.Sight.Refresh();
        const int Creature = 20;
        scene.Place(Creature, Tile(53, 50), new Vector2Byte(1, 1));

        Assert.IsFalse(scene.Sight.Sees(PlayerEntityId, Creature), "Behind the wall.");
        Assert.IsTrue(scene.Sight.Sees(Creature, PlayerEntityId), "Anyone but the player sees everything.");

        var version = scene.Sight.Version;
        scene.Sight.SetSeesEverything(true);

        Assert.AreNotEqual(version, scene.Sight.Version);
        Assert.IsTrue(scene.Sight.Sees(PlayerEntityId, Creature));
        Assert.IsTrue(scene.Sight.CanSee(Creature));
        Assert.IsFalse(scene.Sight.IsSeen(Tile(53, 50)), "Tiles keep the player's own sight, for Admin Mode's readout.");
    }

    [TestMethod]
    public void TryGetSeenLight_IsTheLightOfASeenTile_AndDarkForOneNotSeen()
    {
        var scene = OpenRoom();
        scene.Light.Darken(53, 50);
        scene.Sight.Refresh();

        Assert.IsTrue(scene.Sight.TryGetSeenLight(Tile(51, 50), out var seenLight));
        Assert.AreEqual(1f, seenLight.Level);
        Assert.IsFalse(scene.Sight.TryGetSeenLight(Tile(53, 50), out var darkLight), "In view but too dark.");
        Assert.AreEqual(LightSample.Dark, darkLight);
    }

    [TestMethod]
    public void ThePlayerLeavingTheMap_LosesTheView_ButKeepsWhatWasExplored()
    {
        var scene = OpenRoom();
        scene.Sight.Refresh();

        scene.MovePlayer(TransformComponent.UnplacedOn(MapLayer.Ground));

        Assert.IsTrue(scene.Sight.Refresh());
        Assert.IsFalse(scene.Sight.IsSeen(Tile(51, 50)));
        Assert.IsTrue(scene.Sight.IsExplored(Tile(51, 50)));
    }

    [TestMethod]
    public void ANeighborhoodUnloadedAndLoaded_KeepsWhatThePlayerExploredThere()
    {
        var map = Map.Unbounded(depth: 3);
        map.LoadNeighborhood(0, 0);
        var scene = new Scene(map, Tile(10, 10), new Vector2Byte(1, 1));
        scene.Sight.Refresh();
        Assert.IsTrue(scene.Sight.IsExplored(Tile(30, 10)));

        map.UnloadNeighborhood(0, 0);
        scene.Sight.Refresh();
        map.LoadNeighborhood(0, 0);
        scene.Sight.Refresh();

        Assert.IsTrue(scene.Sight.IsExplored(Tile(30, 10)));
        Assert.IsTrue(scene.Sight.IsSeen(Tile(30, 10)));
    }

    [TestMethod]
    public void TilesOffTheMap_AreNeverExplored()
    {
        var scene = OpenRoom(x: 2, y: 2);

        scene.Sight.Refresh();

        Assert.IsFalse(scene.Sight.IsExplored(Tile(-3, 2)));
    }

    [TestMethod]
    public void ATileInViewButDark_IsInView_ButNeitherSeenNorExplored()
    {
        var scene = OpenRoom();
        scene.Light.Darken(53, 50);

        scene.Sight.Refresh();

        Assert.IsTrue(scene.Sight.IsInView(Tile(53, 50)));
        Assert.IsFalse(scene.Sight.IsSeen(Tile(53, 50)));
        Assert.IsFalse(scene.Sight.IsExplored(Tile(53, 50)));
        Assert.IsTrue(scene.Sight.IsSeen(Tile(52, 50)));
    }

    [TestMethod]
    public void LightReachingADarkTile_ExploresItWithoutThePlayerMoving()
    {
        var scene = OpenRoom();
        scene.Light.Darken(53, 50);
        scene.Sight.Refresh();
        var version = scene.Sight.Version;

        scene.Light.Brighten(53, 50);

        Assert.IsTrue(scene.Sight.Refresh());
        Assert.AreNotEqual(version, scene.Sight.Version);
        Assert.IsTrue(scene.Sight.IsSeen(Tile(53, 50)));
        Assert.IsTrue(scene.Sight.IsExplored(Tile(53, 50)));
    }

    [TestMethod]
    public void ATileOnceSeen_StaysExplored_WhenItGoesDark()
    {
        var scene = OpenRoom();
        scene.Sight.Refresh();

        scene.Light.Darken(53, 50);
        scene.Sight.Refresh();

        Assert.IsFalse(scene.Sight.IsSeen(Tile(53, 50)));
        Assert.IsTrue(scene.Sight.IsExplored(Tile(53, 50)));
    }
}
