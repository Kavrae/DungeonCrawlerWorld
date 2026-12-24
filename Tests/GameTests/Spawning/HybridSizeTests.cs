using Engine.Math;
using Engine.Tiles;
using Game.Blueprints;
using Game.Blueprints.NPCs.Generic;
using Game.Blueprints.Races;
using Game.Bootstrap;
using Game.Modules.Auras.Components;
using Game.Modules.Core.Components;
using Game.Spawning;
using Game.Terrain;
using Game.World;
using Tests.GameTests.Modules.Actions;

namespace Tests.GameTests.Spawning;

/// <summary>A creature of two races is the average of their sizes, rounded down, whether it spawns as both or gains the second, and the map follows a footprint that changes.</summary>
[TestClass]
public sealed class HybridSizeTests
{
    private const int Ground = (int)MapLayer.Ground;

    private static Vector3Int Tile(int x, int y) => new(x, y, Ground);

    private sealed class Scene
    {
        public GameSession Session { get; } = GameBootstrapper.Build(ValidatedMods.None, new Map(new MapBounds(0, 0, 32, 32, 3)), TestContent.Layers, sessionSeed: 1, initialEntityCapacity: 200, initialComponentCapacity: 100);

        public Game.World.World World => Session.World;

        public EntityFactory Factory => Session.Internals.Factory;

        public ushort Race(int width, int height)
        {
            var id = Guid.NewGuid();
            return Session.Catalogs.Definitions.Register(new BlueprintDefinition(id, $"Race {id}")
            {
                Race = new RaceFacet { SimpleMaximumHealth = 10 },
                Size = new Vector2Byte((byte)width, (byte)height),
                Appearance = new AppearanceFacet { Name = "Sized", Description = "A test race.", Glyph = "s", GlyphColor = Microsoft.Xna.Framework.Color.White, SpriteId = AppearanceFacet.NoSprite },
            });
        }

        public ushort Composite(Vector2Byte? size, params ushort[] races) =>
            Session.Catalogs.Definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Composite")
            {
                Includes = [.. races.Select(race => Session.Catalogs.Definitions.Get(race).Id)],
                Size = size,
            });

        public int Spawn(ushort blueprintId, int x = 10, int y = 10, Vector2Byte? size = null)
        {
            var entityId = Factory.Spawn(new SpawnRequest(blueprintId, x, y) { Size = size, Layer = MapLayer.Ground });
            Assert.AreNotEqual(EntityFactory.NoEntity, entityId);
            return entityId;
        }

        public TransformComponent TransformOf(int entityId) => Session.EcsContext.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(entityId);

        public void Wall(int x, int y) => World.SetStructure(Tile(x, y), new TerrainCell(World.Terrain.GetId(BuiltInTerrainIds.StoneWall)));

        /// <summary>Every tile of the map entityId blocks is one of its footprint's, and every tile of its footprint is one it blocks and is listed on.</summary>
        public void AssertCoversExactlyItsFootprint(int entityId)
        {
            var transform = TransformOf(entityId);
            for (var y = 0; y < 32; y++)
            {
                for (var x = 0; x < 32; x++)
                {
                    var isCovered = x >= transform.Position.X && x < transform.Position.X + transform.Size.X && y >= transform.Position.Y && y < transform.Position.Y + transform.Size.Y;
                    Assert.AreEqual(isCovered, World.GetEntityIdAt(Tile(x, y)) == entityId, $"Blocking at ({x}, {y}).");
                    Assert.AreEqual(isCovered, World.GetOccupantEntityIdsAt(Tile(x, y)).Contains(entityId), $"Occupying ({x}, {y}).");
                }
            }
        }
    }

    [TestMethod]
    [DataRow(1, 1, 2, 2, 1, 1)]
    [DataRow(1, 1, 3, 3, 2, 2)]
    [DataRow(2, 2, 3, 3, 2, 2)]
    [DataRow(3, 1, 1, 1, 2, 1)]
    public void TwoRaces_AverageTheirSizes_InEitherOrder_SpawnedOrGained(int firstWidth, int firstHeight, int secondWidth, int secondHeight, int width, int height)
    {
        var scene = new Scene();
        var first = scene.Race(firstWidth, firstHeight);
        var second = scene.Race(secondWidth, secondHeight);
        var expected = new Vector2Byte((byte)width, (byte)height);

        Assert.AreEqual(expected, scene.Session.Catalogs.Definitions.Resolve(scene.Composite(size: null, first, second)).Size);
        Assert.AreEqual(expected, scene.Session.Catalogs.Definitions.Resolve(scene.Composite(size: null, second, first)).Size);

        var firstGainsSecond = scene.Spawn(first, x: 5);
        scene.Factory.Apply(firstGainsSecond, second);
        Assert.AreEqual(expected, scene.TransformOf(firstGainsSecond).Size);
        scene.AssertCoversExactlyItsFootprint(firstGainsSecond);

        var secondGainsFirst = scene.Spawn(second, x: 15);
        scene.Factory.Apply(secondGainsFirst, first);
        Assert.AreEqual(expected, scene.TransformOf(secondGainsFirst).Size);
        scene.AssertCoversExactlyItsFootprint(secondGainsFirst);
    }

    [TestMethod]
    public void AtSpawn_ACompositesOwnSize_AndTheSpawnsOwn_WinOverTheAverage()
    {
        var scene = new Scene();
        var composite = scene.Composite(new Vector2Byte(3, 3), scene.Race(1, 1), scene.Race(2, 2));

        Assert.AreEqual(new Vector2Byte(3, 3), scene.TransformOf(scene.Spawn(composite, x: 5)).Size);
        Assert.AreEqual(new Vector2Byte(1, 2), scene.TransformOf(scene.Spawn(composite, x: 15, size: new Vector2Byte(1, 2))).Size);
    }

    [TestMethod]
    public void ASkeleton_HasTheAveragedSizeAlready_AndKeepsItOnceBuilt()
    {
        var scene = new Scene();
        scene.Session.Internals.ProcessingTierResolver.SetReferencePosition(new Vector3Int(100_000, 100_000, Ground));
        var hybrid = scene.Spawn(scene.Composite(size: null, scene.Race(1, 1), scene.Race(3, 3)));
        Assert.IsTrue(scene.Session.Internals.Skeletons.IsSkeleton(hybrid));
        Assert.AreEqual(new Vector2Byte(2, 2), scene.TransformOf(hybrid).Size);

        scene.Session.Internals.Skeletons.EnsureBuilt(hybrid);

        Assert.AreEqual(new Vector2Byte(2, 2), scene.TransformOf(hybrid).Size);
    }

    [TestMethod]
    public void AThirdRace_AndARaceItAlreadyHas_ChangeNoSize()
    {
        var scene = new Scene();
        var first = scene.Race(1, 1);
        var entityId = scene.Spawn(first);
        scene.Factory.Apply(entityId, scene.Race(3, 3));

        scene.Factory.Apply(entityId, scene.Race(3, 3));
        scene.Factory.Apply(entityId, first);

        Assert.AreEqual(new Vector2Byte(2, 2), scene.TransformOf(entityId).Size);
    }

    [TestMethod]
    public void AHugeFairyThatGainsHuman_ShrinksWhereItStands_AndFreesTheTilesItLeft()
    {
        var scene = new Scene();
        var definitions = scene.Session.Catalogs.Definitions;
        var fairy = scene.Spawn(definitions.GetId(Fairy.Id), size: new Vector2Byte(3, 3));

        scene.Factory.Apply(fairy, definitions.GetId(Human.Id));

        Assert.AreEqual(Tile(10, 10), scene.TransformOf(fairy).Position);
        Assert.AreEqual(new Vector2Byte(2, 2), scene.TransformOf(fairy).Size);
        scene.Spawn(scene.Race(1, 1), x: 12, y: 12);
    }

    [TestMethod]
    public void GrowingInTheOpen_KeepsTheOriginTile()
    {
        var scene = new Scene();
        var entityId = scene.Spawn(scene.Race(1, 1));

        scene.Factory.Apply(entityId, scene.Race(3, 3));

        Assert.AreEqual(Tile(10, 10), scene.TransformOf(entityId).Position);
        scene.AssertCoversExactlyItsFootprint(entityId);
    }

    [TestMethod]
    [DataRow(true, DisplayName = "Beside a wall")]
    [DataRow(false, DisplayName = "Beside a creature")]
    public void GrowingBesideSomethingInTheWay_ShiftsToStillCoverWhereItStood(bool isWall)
    {
        var scene = new Scene();
        var small = scene.Race(1, 1);
        var entityId = scene.Spawn(small);
        if (isWall)
        {
            scene.Wall(11, 10);
        }
        else
        {
            scene.Spawn(small, x: 11);
        }

        scene.Factory.Apply(entityId, scene.Race(3, 3));

        Assert.AreEqual(Tile(9, 10), scene.TransformOf(entityId).Position);
        scene.AssertCoversExactlyItsFootprint(entityId);
    }

    [TestMethod]
    public void GrowingWithNoRoomWhereItStands_MovesToTheNearestOpenPlace()
    {
        var scene = new Scene();
        var entityId = scene.Spawn(scene.Race(1, 1));
        foreach (var (x, y) in new[] { (9, 10), (11, 10) })
        {
            scene.Wall(x, y);
        }

        scene.Factory.Apply(entityId, scene.Race(3, 3));

        var transform = scene.TransformOf(entityId);
        Assert.AreEqual(new Vector2Byte(2, 2), transform.Size);
        Assert.AreEqual(Tile(10, 11), transform.Position);
        scene.AssertCoversExactlyItsFootprint(entityId);
    }

    [TestMethod]
    public void GrowingWithNoRoomWithinReach_KeepsItsSize()
    {
        var scene = new Scene();
        var entityId = scene.Spawn(scene.Race(1, 1));
        for (var y = 0; y < 32; y++)
        {
            for (var x = 0; x < 32; x++)
            {
                if ((x, y) != (10, 10) && x is >= 5 and <= 16 && y is >= 5 and <= 16)
                {
                    scene.Wall(x, y);
                }
            }
        }

        scene.Factory.Apply(entityId, scene.Race(3, 3));

        Assert.AreEqual(new Vector2Byte(1, 1), scene.TransformOf(entityId).Size);
        Assert.AreEqual(Tile(10, 10), scene.TransformOf(entityId).Position);
        scene.AssertCoversExactlyItsFootprint(entityId);
    }

    [TestMethod]
    public void GrowingWithTheOnlyRoomBehindAWall_KeepsItsSizeAndPlace()
    {
        var scene = new Scene();
        var entityId = scene.Spawn(scene.Race(1, 1));
        for (var y = 5; y <= 16; y++)
        {
            for (var x = 5; x <= 16; x++)
            {
                var isRoom = (x is 12 or 13) && (y is 10 or 11);
                if ((x, y) != (10, 10) && !isRoom)
                {
                    scene.Wall(x, y);
                }
            }
        }

        scene.Factory.Apply(entityId, scene.Race(3, 3));

        Assert.AreEqual(new Vector2Byte(1, 1), scene.TransformOf(entityId).Size);
        Assert.AreEqual(Tile(10, 10), scene.TransformOf(entityId).Position);
    }

    [TestMethod]
    public void AStationaryAuraCarrier_RadiatesFromItsNewCentre()
    {
        var scene = new PlayerSessionScene(Tile(4, 10));
        var definitions = scene.Session.Catalogs.Definitions;
        var dummy = scene.Session.Internals.Factory.Spawn(new SpawnRequest(definitions.GetId(TestDummyBlueprint.Id), 20, 10) { Size = new Vector2Byte(3, 3) });
        var auraId = scene.Session.Catalogs.Auras.GetId(Game.Modules.Auras.BuiltInAuraIds.TorchLight);
        scene.Session.EcsContext.ComponentManager.GetMultiPool<AuraSourceComponent>().Add(dummy, new AuraSourceComponent(auraId, power: 5, size: 4));
        scene.RunFrames(2);
        Assert.AreEqual(5, scene.Session.Views.AuraView.FieldPowerAt(21, 11, Ground, auraId));

        var rooted = definitions.Register(new BlueprintDefinition(Guid.NewGuid(), "Rooted race") { Race = new RaceFacet() });
        scene.Session.Internals.Factory.Apply(dummy, rooted);
        scene.RunFrames(2);

        Assert.AreEqual(5, scene.Session.Views.AuraView.FieldPowerAt(20, 10, Ground, auraId));
        Assert.IsLessThan(5, scene.Session.Views.AuraView.FieldPowerAt(21, 11, Ground, auraId));
    }

    [TestMethod]
    public void AWalkingPlayerThatShrinks_StillArrives()
    {
        var scene = new PlayerSessionScene(Tile(4, 10), playerSide: 3);
        scene.Commands.MoveTo(Tile(20, 14));
        scene.RunUntilMoved();

        scene.Session.Internals.Factory.Apply(scene.PlayerEntityId, scene.Session.Catalogs.Definitions.GetId(Goblin.Id));
        scene.RunUntilStopped();

        Assert.AreEqual(Tile(19, 13), scene.PlayerPosition);
        Assert.AreEqual(Game.Modules.Actions.PlayerWalkStop.Arrived, scene.Stops.Single());
    }
}
