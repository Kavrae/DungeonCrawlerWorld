using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Terrain;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Auras;

/// <summary>A terrain source surrounded by terrain at least as strong isn't swept when it is loaded with the rest: the field must hold exactly what sweeping every source gives.</summary>
[TestClass]
public sealed class AuraFieldTerrainLoadTests
{
    private const int MapTiles = 48;

    private sealed class Scene
    {
        private readonly TerrainRegistry _terrain = new();
        private readonly AuraCatalog _auras = new();
        private readonly EventBus _eventBus = new();
        private readonly TerrainCell _wall;

        public Scene(AuraFalloff falloff, params (ushort Power, byte Size)[] radiatingTerrain)
        {
            var aura = new AuraDefinition(new Guid("00000000-0000-0000-0000-0000000000b1"), "Orange", Color.Orange) { Falloff = falloff };
            AuraId = _auras.Register(aura);
            _wall = new TerrainCell(_terrain.Register(TestTerrain.Define("test:wall", "Wall", BlocksMovement: true)));
            Radiating = [.. radiatingTerrain.Select((source, index) => new TerrainCell(_terrain.Register(
                TestTerrain.Define($"test:radiating{index}", "Radiating", Aura: new AuraSourceGrant(aura, source.Power, source.Size)))))];
            World = TestWorlds.Create(new Map(new MapBounds(0, 0, MapTiles, MapTiles, 1)), eventBus: _eventBus, terrain: _terrain);
            Field = new AuraField(World, World, _terrain, _auras, _eventBus);
        }

        public byte AuraId { get; }

        public TerrainCell[] Radiating { get; }

        public Game.World.World World { get; }

        public AuraField Field { get; }

        public void Radiate(int x, int y, int terrainIndex = 0) => World.PopulateTerrain(x, y, TerrainLayer.UnderGround, Radiating[terrainIndex]);

        public void Wall(int x, int y) => World.PopulateStructure(new Vector3Int(x, y, 0), _wall);

        public void ChangeWall(int x, int y, bool blocks) => World.SetStructure(new Vector3Int(x, y, 0), blocks ? _wall : new TerrainCell(TerrainRegistry.None));

        public void RemoveTerrain(int x, int y) => World.SetTerrain(x, y, TerrainLayer.UnderGround, new TerrainCell(TerrainRegistry.None));

        public TerrainAuraCell CellAt(int x, int y)
        {
            var position = new Vector3Int(x, y, 0);
            return new TerrainAuraCell(position, Assert.ContainsSingle(TerrainAuraSources.AurasOf(_terrain, _auras, World.GetTerrainAt(position).TypeId)));
        }

        public void LoadRowByRow()
        {
            for (var y = 0; y < MapTiles; y++)
            {
                var cells = new List<TerrainAuraCell>();
                for (var x = 0; x < MapTiles; x++)
                {
                    foreach (var aura in TerrainAuraSources.AurasOf(_terrain, _auras, World.GetTerrainAt(new Vector3Int(x, y, 0)).TypeId))
                    {
                        cells.Add(new TerrainAuraCell(new Vector3Int(x, y, 0), aura));
                    }
                }

                _eventBus.Publish(new TerrainLoadedEvent(new MapBounds(0, y, MapTiles, y + 1, 1), cells));
            }
        }

        public void AssertHoldsWhatSweepingEverySourceGives(string message)
        {
            var everySourceSwept = new AuraField(World, World, _terrain, _auras, new EventBus());
            TerrainAuraSources.ForEach(World, _terrain, _auras, everySourceSwept.AddSource);
            for (var y = 0; y < MapTiles; y++)
            {
                for (var x = 0; x < MapTiles; x++)
                {
                    var position = new Vector3Int(x, y, 0);
                    Assert.AreEqual(everySourceSwept.GetTotalPowerAt(position, AuraId), Field.GetTotalPowerAt(position, AuraId), $"{message}, tile {x},{y}");
                    Assert.AreEqual(everySourceSwept.AnyAuraReaches(position), Field.AnyAuraReaches(position), $"{message}, coverage at {x},{y}");
                }
            }
        }
    }

    [TestMethod]
    public void BuiltFromPlannedCells_ReadsThemAndNotTheMap()
    {
        var scene = new Scene(AuraFalloff.Linear, (8, 3));
        scene.Radiate(10, 10);
        scene.Radiate(30, 30);

        scene.Field.EnsureBuiltFrom([[scene.CellAt(10, 10)]]);

        Assert.AreEqual(8, scene.Field.GetTotalPowerAt(new Vector3Int(10, 10, 0), scene.AuraId));
        Assert.AreEqual(0, scene.Field.GetTotalPowerAt(new Vector3Int(30, 30, 0), scene.AuraId), "Not listed, so the map was never scanned.");
    }

    [TestMethod]
    public void TerrainChangedAfterThePlan_ScansTheMapInstead()
    {
        var scene = new Scene(AuraFalloff.Linear, (8, 3));
        scene.Radiate(10, 10);
        scene.Radiate(20, 20);
        var planned = new[] { scene.CellAt(10, 10), scene.CellAt(20, 20) };
        scene.RemoveTerrain(10, 10);

        scene.Field.EnsureBuiltFrom([planned]);

        Assert.AreEqual(0, scene.Field.GetTotalPowerAt(new Vector3Int(10, 10, 0), scene.AuraId));
        scene.AssertHoldsWhatSweepingEverySourceGives("after the change");
    }

    private static Scene RandomScene(int seed, AuraFalloff falloff)
    {
        var random = new Random(seed);
        var scene = new Scene(falloff, (8, 3), (12, 3), (8, 12));
        var wallShare = random.NextDouble() * 0.4;
        for (var y = 0; y < MapTiles; y++)
        {
            for (var x = 0; x < MapTiles; x++)
            {
                if (random.NextDouble() < wallShare)
                {
                    scene.Wall(x, y);
                }
            }
        }

        for (var pool = 0; pool < 8; pool++)
        {
            var (centerX, centerY, radius, terrainIndex) = (random.Next(MapTiles), random.Next(MapTiles), random.Next(1, 7), random.Next(scene.Radiating.Length));
            for (var y = Math.Max(0, centerY - radius); y <= Math.Min(MapTiles - 1, centerY + radius); y++)
            {
                for (var x = Math.Max(0, centerX - radius); x <= Math.Min(MapTiles - 1, centerX + radius); x++)
                {
                    scene.Radiate(x, y, terrainIndex);
                }
            }
        }

        return scene;
    }

    [TestMethod]
    [DataRow(AuraFalloff.Linear)]
    [DataRow(AuraFalloff.None)]
    public void PoolsAmongWalls_FirstScan_HoldsWhatSweepingEverySourceGives(AuraFalloff falloff)
    {
        for (var seed = 0; seed < 20; seed++)
        {
            var scene = RandomScene(seed, falloff);

            scene.Field.EnsureBuilt();

            scene.AssertHoldsWhatSweepingEverySourceGives($"seed {seed}");
        }
    }

    [TestMethod]
    public void PoolsAmongWalls_LoadedARowAtATimeThenChanged_HoldsWhatSweepingEverySourceGives()
    {
        for (var seed = 100; seed < 110; seed++)
        {
            var scene = new Scene(AuraFalloff.Linear, (8, 4));
            scene.Field.EnsureBuilt();
            var random = new Random(seed);
            for (var y = 10; y < 30; y++)
            {
                for (var x = 10; x < 30; x++)
                {
                    scene.Radiate(x, y);
                    if (random.Next(6) == 0)
                    {
                        scene.Wall(x, y);
                    }
                }
            }

            scene.LoadRowByRow();
            scene.AssertHoldsWhatSweepingEverySourceGives($"seed {seed}, loaded");

            for (var change = 0; change < 12; change++)
            {
                scene.RemoveTerrain(random.Next(10, 30), random.Next(10, 30));
                scene.ChangeWall(random.Next(8, 32), random.Next(8, 32), blocks: change % 2 == 0);
            }

            scene.AssertHoldsWhatSweepingEverySourceGives($"seed {seed}, changed");
        }
    }

    /// <summary>One line out of the source, through the diagonal tile alone: with only the four cardinal tiles radiating, the source must still be swept.</summary>
    [TestMethod]
    public void LongReachThroughADiagonalTile_IsStillSwept()
    {
        int[] columnByRow = [0, 1, 2, 2, 3, 4, 5];
        int[] diagonalRows = [1, 2, 4, 5, 6];
        var reachedOnlyFromTheSource = false;
        for (var openedSides = 0; openedSides < 1 << diagonalRows.Length; openedSides++)
        {
            var open = new HashSet<(int X, int Y)> { (11, 10), (10, 11) };
            for (var row = 0; row < columnByRow.Length; row++)
            {
                open.Add((10 + row, 10 + columnByRow[row]));
            }

            for (var index = 0; index < diagonalRows.Length; index++)
            {
                var row = diagonalRows[index];
                open.Add((openedSides >> index & 1) == 0 ? (10 + row, 10 + columnByRow[row - 1]) : (10 + row - 1, 10 + columnByRow[row]));
            }

            var scene = new Scene(AuraFalloff.Linear, (12, 12));
            for (var y = 0; y < MapTiles; y++)
            {
                for (var x = 0; x < MapTiles; x++)
                {
                    if (!open.Contains((x, y)))
                    {
                        scene.Wall(x, y);
                    }
                }
            }

            foreach (var (x, y) in new[] { (10, 10), (11, 10), (9, 10), (10, 11), (10, 9) })
            {
                scene.Radiate(x, y);
            }

            scene.Field.EnsureBuilt();

            reachedOnlyFromTheSource |= scene.Field.GetTotalPowerAt(new Vector3Int(16, 15, 0), scene.AuraId) == 2;
            scene.AssertHoldsWhatSweepingEverySourceGives($"layout {openedSides}");
        }

        Assert.IsTrue(reachedOnlyFromTheSource, "Precondition: in some layout no cardinal tile sees the tile, only the source does.");
    }
}
