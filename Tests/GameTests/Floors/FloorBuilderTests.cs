using Engine.ECS.Context;
using Engine.Math;
using Engine.Tiles;
using Game.Bootstrap;
using Game.Spawning;
using Game.Floors;
using Game.Modules.Core.Components;
using Game.Modules.Crawler.Components;
using Game.Modules.Movement.Components;
using Game.Modules.ProcessingTier;
using Game.Modules.Auras;
using Game.Terrain;
using Game.World;
using Game.Blueprints;
using Game.Blueprints.Objects;

namespace Tests.GameTests.Floors;

[TestClass]
public sealed class FloorBuilderTests
{
    private static GameBuildPassResult Build(Map map) =>
        BuiltInTestModules.Build(map, sessionSeed: 1, initialEntityCapacity: 5000, initialComponentCapacity: 5000, crawlerNumbers: new UniqueNumberAllocator(1, 1, 24));

    /// <summary>
    /// The player must not be placed before/during TestMapBuilder.Populate (PlaceEntityOnMap
    /// has no free-space check, so an earlier player placement could be silently overwritten
    /// by a later wall/creature at the same cell) -- this confirms the player actually lands
    /// on a real, unoccupied, on-map cell once CreatePlayer runs (its id reserved separately
    /// via ReservePlayerEntity, before PopulateFloor -- see FloorBuilder's own doc comments for
    /// why: CreatePlayer's free-cell search needs the floor already populated, while reserving
    /// the id first is what lands the player on entity id 0), and that World.PlayerEntityId is
    /// wired to whatever id the player actually got (not any particular hardcoded value here --
    /// see ReservePlayerEntity_CalledFirst_ReturnsEntityIdZero below for that specific claim).
    /// </summary>
    [TestMethod]
    public void PopulateFloor_PlacesPlayerOnAFreeOnMapCellAndWiresPlayerEntityId()
    {
        var pass = Build(new Map(new Vector3Int(20, 20, 3)));
        var world = pass.World;
        var ecsContext = pass.EcsContext;
        var context = pass.Context;

        var playerEntityId = FloorBuilder.ReservePlayerEntity(ecsContext);
        var factory = pass.Factory;
        FloorBuilder.PopulateFloor(world, ecsContext, new NeighborhoodRecords(worldSeed: 1, floorNumber: FloorBuilder.FirstFloorNumber), factory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);
        FloorBuilder.CreatePlayer(world, ecsContext, sessionSeed: 1, factory, context.Definitions, context.EntityNaming, playerEntityId, FloorBuilder.PlayerSpawnOrigin(context.Areas));
        world.PlayerEntityId = playerEntityId;

        Assert.IsTrue(ecsContext.EntityManager.EntityExists(world.PlayerEntityId));

        var transform = ecsContext.ComponentManager.GetDirectPool<TransformComponent>().GetReadonly(world.PlayerEntityId);
        Assert.IsTrue(world.IsOnMap(transform.Position));
        Assert.AreEqual(world.PlayerEntityId, world.GetEntityIdAt(transform.Position));

        Assert.IsTrue(ecsContext.ComponentManager.GetPackedPool<MovementComponent>().Has(world.PlayerEntityId));

        // The player is always a Crawler, numbered by the session rather than by what it is built from.
        Assert.IsTrue(ecsContext.ComponentManager.GetPackedPool<CrawlerComponent>().Has(world.PlayerEntityId));
    }

    /// <summary>No crawler, the player or an NPC, has a class before floor 2.</summary>
    [TestMethod]
    public void PopulateFloor_TheFirstFloorsCrawlers_HaveNoClass()
    {
        var pass = Build(new Map(new Vector3Int(200, 200, 3)));
        var context = pass.Context;
        var playerEntityId = FloorBuilder.ReservePlayerEntity(pass.EcsContext);
        FloorBuilder.PopulateFloor(pass.World, pass.EcsContext, new NeighborhoodRecords(worldSeed: 1, floorNumber: FloorBuilder.FirstFloorNumber), pass.Factory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);
        FloorBuilder.CreatePlayer(pass.World, pass.EcsContext, sessionSeed: 1, pass.Factory, context.Definitions, context.EntityNaming, playerEntityId, FloorBuilder.PlayerSpawnOrigin(context.Areas));

        var spawnRecords = pass.EcsContext.ComponentManager.GetDirectPool<Game.Spawning.SpawnRecordComponent>();
        var crawlerBlueprints = Enumerable.Range(0, spawnRecords.Capacity)
            .Where(entityId => spawnRecords.Has(entityId) && spawnRecords.GetReadonly(entityId).Flags.HasFlag(Game.Spawning.SpawnFlags.Crawler))
            .Select(entityId => spawnRecords.GetReadonly(entityId).BlueprintId)
            .ToList();

        Assert.IsGreaterThan(1, crawlerBlueprints.Count, "The player and at least one NPC.");
        foreach (var blueprintId in crawlerBlueprints.Distinct())
        {
            Assert.IsEmpty(context.Definitions.Resolve(blueprintId).Classes, context.Definitions.Get(blueprintId).Name);
        }
    }

    [TestMethod]
    [DataRow(null, -1024, 2048)]
    [DataRow(3072, -1024, 2048)]
    [DataRow(1024, 0, 1024)]
    [DataRow(2000, -1024, 976)]
    public void CreateMap_IsCentredOnNeighborhoodZero(int? sizeOverride, int expectedMin, int expectedMax) =>
        Assert.AreEqual(new MapBounds(expectedMin, expectedMin, expectedMax, expectedMax, 3), FloorBuilder.CreateMap(floorNumber: 1, sizeOverride).Bounds);

    /// <summary>A creature whose footprint can't be placed (a 3x3 rolled beside another creature) is destroyed, not left existing off the map. Neighborhood -1 only, so no hand-placed fixture is involved.</summary>
    [TestMethod]
    public void PopulateFloor_EveryCreatureCreatedIsOnTheMap()
    {
        var pass = Build(new Map(new MapBounds(-1024, 0, 0, 1024, 3)));
        var world = pass.World;
        var ecsContext = pass.EcsContext;
        var context = pass.Context;

        FloorBuilder.PopulateFloor(world, ecsContext, new NeighborhoodRecords(worldSeed: 1, floorNumber: FloorBuilder.FirstFloorNumber), pass.Factory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);

        var transforms = ecsContext.ComponentManager.GetDirectPool<TransformComponent>();
        var creatures = 0;
        for (var entityId = 0; entityId < transforms.Capacity; entityId++)
        {
            if (transforms.TryGetReadonly(entityId, out var transform))
            {
                creatures++;
                Assert.IsTrue(IsIndexedAt(world, entityId, transform.Position), $"Entity {entityId} exists but isn't on the map.");
            }
        }

        Assert.IsGreaterThan(1_000, creatures, "Precondition: a real population.");
        Assert.AreEqual(creatures, ecsContext.EntityManager.LivingEntityCount);
    }

    [TestMethod]
    public void PopulateFloor_WallsAreStructuresAndNoOccupantStandsInOne()
    {
        var pass = Build(new Map(new Vector3Int(40, 40, 3)));
        var world = pass.World;
        var ecsContext = pass.EcsContext;
        var context = pass.Context;

        FloorBuilder.PopulateFloor(world, ecsContext, new NeighborhoodRecords(worldSeed: 1, floorNumber: FloorBuilder.FirstFloorNumber), pass.Factory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);

        var wallId = context.Terrain.GetId(BuiltInTerrainIds.StoneWall);
        Assert.AreEqual(wallId, world.GetStructureAt(new Vector3Int(10, 2, (int)MapLayer.Ground)).TypeId);
        Assert.IsTrue(world.GetStructureAt(new Vector3Int(0, 5, (int)MapLayer.Ground)).IsEmpty, "No border walls: the world has no edge.");
        Assert.IsTrue(world.GetStructureAt(new Vector3Int(0, 5, (int)MapLayer.UnderGround)).IsEmpty);

        for (var z = 0; z < 3; z++)
        {
            for (var y = 0; y < 40; y++)
            {
                for (var x = 0; x < 40; x++)
                {
                    var position = new Vector3Int(x, y, z);
                    if (!world.IsCellBlocked(position))
                    {
                        continue;
                    }

                    foreach (var occupant in world.GetOccupantEntityIdsAt(position))
                    {
                        Assert.IsTrue(world.IsPhasing(occupant), $"Entity {occupant} stands in the wall at {position}.");
                    }
                }
            }
        }
    }

    /// <summary>
    /// The actual point of ReservePlayerEntity existing as a separate, earlier call: reserving
    /// before PopulateFloor's NPC and wall entities exist lands the player on entity id 0
    /// (FreeIdPool.Rent's first call against a fresh pool always returns 0), not a high id
    /// assigned after population -- see ReservePlayerEntity's own doc comment for why that
    /// matters (Player-only component pool capacity).
    /// </summary>
    [TestMethod]
    public void ReservePlayerEntity_CalledFirst_ReturnsEntityIdZero()
    {
        var pass = Build(new Map(new Vector3Int(20, 20, 3)));
        var world = pass.World;
        var ecsContext = pass.EcsContext;
        var context = pass.Context;

        var playerEntityId = FloorBuilder.ReservePlayerEntity(ecsContext);

        Assert.AreEqual(0, playerEntityId);
    }

    /// <summary>
    /// End-to-end invariant for the tier rework, through the real population path: with the tier
    /// reference set to the player's spawn origin before population, every entity the map actually
    /// indexes -- movers, shops -- is born with the tier its position deserves, and
    /// stationary entities in particular are no longer left at the fail-open Beyond default (the
    /// bug the rework exists to fix: before it, only movers were ever tiered).
    /// </summary>
    /// <remarks>
    /// "Indexed by the map" rather than "has a TransformComponent": a multi-tile NPC whose placement
    /// fails (overlap) keeps its blueprint's placeholder position and is not on the map at all, so
    /// holding it to the invariant would test TestMapBuilder's overlap handling, not tiering. The map
    /// is wide enough (200 columns from a spawn origin at column 17) that part of it is beyond the
    /// Local radius, so Neighborhood is exercised too, not just Local vs Beyond-by-layer.
    /// </remarks>
    [TestMethod]
    public void PopulateFloor_WithTierResolver_EveryIndexedEntityIsBornCorrectlyTiered()
    {
        var pass = Build(new Map(new Vector3Int(200, 20, 3)));
        var world = pass.World;
        var ecsContext = pass.EcsContext;
        var context = pass.Context;
        var resolver = context.ProcessingTierResolver;
        world.EntityPlaced += resolver.EnsureTiered; // As GameBootstrapper wires it.

        var playerEntityId = FloorBuilder.ReservePlayerEntity(ecsContext);
        var origin = FloorBuilder.PlayerSpawnOrigin(context.Areas);
        resolver.SetReferencePosition(origin);

        var raisedDuringPopulation = new HashSet<int>();
        context.ProcessingTierEvents.TierChanged += (entityId, _) => raisedDuringPopulation.Add(entityId);

        var factory = pass.Factory;
        FloorBuilder.PopulateFloor(world, ecsContext, new NeighborhoodRecords(worldSeed: 1, floorNumber: FloorBuilder.FirstFloorNumber), factory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);
        FloorBuilder.CreatePlayer(world, ecsContext, sessionSeed: 1, factory, context.Definitions, context.EntityNaming, playerEntityId, FloorBuilder.PlayerSpawnOrigin(context.Areas), resolver);
        world.PlayerEntityId = playerEntityId;

        var transforms = ecsContext.ComponentManager.GetDirectPool<TransformComponent>();
        var tiers = ecsContext.ComponentManager.GetDirectPool<Game.Modules.ProcessingTier.Components.ProcessingTierComponent>();
        var sawNeighborhood = false;
        var sawStationaryLocal = false;
        var movers = ecsContext.ComponentManager.GetPackedPool<MovementComponent>();

        for (var entityId = 0; entityId < transforms.Capacity; entityId++)
        {
            if (!transforms.Has(entityId) || !IsIndexedAt(world, entityId, transforms.GetReadonly(entityId).Position))
            {
                continue;
            }

            Assert.IsTrue(tiers.Has(entityId), $"Entity {entityId} is on the map but was never tiered.");
            var actual = tiers.GetReadonly(entityId).Tier;

            if (entityId == playerEntityId)
            {
                Assert.AreEqual(Game.Modules.ProcessingTier.Components.ProcessingTierLevel.Local, actual);
                continue;
            }

            var expected = ProcessingTierResolver.ComputeTier(transforms.GetReadonly(entityId).Position, origin, previousTier: null);
            Assert.AreEqual(expected, actual, $"Entity {entityId} at {transforms.GetReadonly(entityId).Position}.");

            sawNeighborhood |= expected == Game.Modules.ProcessingTier.Components.ProcessingTierLevel.Neighborhood;
            sawStationaryLocal |= expected == Game.Modules.ProcessingTier.Components.ProcessingTierLevel.Local && !movers.Has(entityId);
        }

        Assert.IsTrue(sawNeighborhood, "Precondition: the map should extend past the Local radius.");
        Assert.IsTrue(sawStationaryLocal, "Precondition: a stationary entity (a wall or shop) near the spawn -- the case that used to be permanently Beyond.");

        // Terrain is cells, not entities: every floored cell holds some, and none of it needed a tier.
        for (var x = world.Map.Bounds.MinX; x < world.Map.Bounds.MaxX; x++)
        {
            for (var y = world.Map.Bounds.MinY; y < world.Map.Bounds.MaxY; y++)
            {
                Assert.IsFalse(world.Map.GetTerrain(x, y, TerrainLayer.Ground).IsEmpty, $"Ground at ({x},{y}) has no terrain.");
                Assert.IsFalse(world.Map.GetTerrain(x, y, TerrainLayer.UnderGround).IsEmpty, $"UnderGround at ({x},{y}) has no terrain.");
            }
        }

        // Every creature that decides, born Local, reached the roster without any TierChanged -- see
        // LocalTierRoster.OnEntityAdded.
        foreach (var deciderId in ecsContext.ComponentManager.GetPackedPool<Game.Modules.NpcBehavior.Components.NpcDecisionComponent>().EntityIds)
        {
            if (tiers.TryGetReadonly(deciderId, out var tier) && tier.Tier == Game.Modules.ProcessingTier.Components.ProcessingTierLevel.Local)
            {
                Assert.IsTrue(pass.LocalTierRoster.IsLocal(deciderId), $"Decider {deciderId} is Local but missing from LocalTierRoster.");
            }
        }
    }

    /// <summary>Whether the map's own index holds entityId at position -- as the Blocking occupant or a non-Blocking occupant.</summary>
    private static bool IsIndexedAt(Game.World.World world, int entityId, Vector3Int position) =>
        world.IsOnMap(position) &&
        (world.GetEntityIdAt(position) == entityId ||
         world.GetOccupantEntityIdsAt(position).Contains(entityId));

    /// <summary>A map reaching one neighborhood west of the starting one: a 30-row slice of neighborhood -1 beside a 40x30 corner of neighborhood 0.</summary>
    private static readonly MapBounds TwoNeighborhoodSlice = new(-1024, 0, 40, 30, 3);

    private static (Game.World.World World, EcsContext Ecs, Game.TestMapBuilder Builder, BlueprintRegistry Creatures, EntityFactory Factory, AuraCatalog Auras) BuildForGeneration(MapBounds bounds)
    {
        var pass = Build(new Map(bounds));
        var world = pass.World;
        var ecsContext = pass.EcsContext;
        var context = pass.Context;
        var factory = pass.Factory;
        var builder = new Game.TestMapBuilder(ecsContext.EntityManager, factory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);
        return (world, ecsContext, builder, context.Definitions, factory, context.Auras);
    }

    private static void Generate(Game.TestMapBuilder builder, Game.World.World world, NeighborhoodRecord record)
    {
        foreach (var _ in builder.GenerateNeighborhood(world, record))
        {
        }
    }

    private static List<(TerrainCell Ground, TerrainCell UnderGround, TerrainCell Wall)> LayoutOf(Game.World.World world, int minX, int maxX, int minY, int maxY)
    {
        var cells = new List<(TerrainCell, TerrainCell, TerrainCell)>();
        for (var y = minY; y < maxY; y++)
        {
            for (var x = minX; x < maxX; x++)
            {
                cells.Add((world.Map.GetTerrain(x, y, TerrainLayer.Ground), world.Map.GetTerrain(x, y, TerrainLayer.UnderGround), world.GetStructureAt(new Vector3Int(x, y, (int)MapLayer.Ground))));
            }
        }

        return cells;
    }

    private static List<bool> OccupancyOf(Game.World.World world, int minX, int maxX, int minY, int maxY)
    {
        var occupied = new List<bool>();
        for (var z = 0; z < 3; z++)
        {
            for (var y = minY; y < maxY; y++)
            {
                for (var x = minX; x < maxX; x++)
                {
                    occupied.Add(world.GetEntityIdAt(new Vector3Int(x, y, z)) != -1);
                }
            }
        }

        return occupied;
    }

    /// <summary>
    /// Neighborhood -1 comes out the same whether it is generated alone or after neighborhood 0: its
    /// layout everywhere, and its population away from the shared edge, where a creature of the
    /// neighborhood generated first can take a cell a multi-tile creature would otherwise straddle.
    /// </summary>
    [TestMethod]
    public void GenerateNeighborhood_DependsOnlyOnItsRecord_NotOnWhatWasGeneratedFirst()
    {
        var alone = BuildForGeneration(TwoNeighborhoodSlice);
        Generate(alone.Builder, alone.World, new NeighborhoodRecord(-1, 0, seed: 42));

        var afterAnother = BuildForGeneration(TwoNeighborhoodSlice);
        Generate(afterAnother.Builder, afterAnother.World, new NeighborhoodRecord(0, 0, seed: 7));
        Generate(afterAnother.Builder, afterAnother.World, new NeighborhoodRecord(-1, 0, seed: 42));

        CollectionAssert.AreEqual(LayoutOf(alone.World, -1024, 0, 0, 30), LayoutOf(afterAnother.World, -1024, 0, 0, 30));
        CollectionAssert.AreEqual(OccupancyOf(alone.World, -1024, -3, 0, 30), OccupancyOf(afterAnother.World, -1024, -3, 0, 30));
    }

    [TestMethod]
    public void GenerateNeighborhood_SameRecordAgain_RepeatsTheLayoutWithAFreshPopulation()
    {
        var record = new NeighborhoodRecord(-1, 0, seed: 42);
        var firstVisit = BuildForGeneration(TwoNeighborhoodSlice);
        Generate(firstVisit.Builder, firstVisit.World, record);
        var secondVisit = BuildForGeneration(TwoNeighborhoodSlice);
        Generate(secondVisit.Builder, secondVisit.World, record);

        Assert.AreEqual(2, record.PopulationCount);
        CollectionAssert.AreEqual(LayoutOf(firstVisit.World, -1024, 0, 0, 30), LayoutOf(secondVisit.World, -1024, 0, 0, 30));
        CollectionAssert.AreNotEqual(OccupancyOf(firstVisit.World, -1024, 0, 0, 30), OccupancyOf(secondVisit.World, -1024, 0, 0, 30));
    }

    [TestMethod]
    public void PopulateFloor_HallwayCrossAndShopsExistOnlyInTheStartingNeighborhood()
    {
        var (world, ecsContext, builder, _, _, _) = BuildForGeneration(TwoNeighborhoodSlice);
        var records = new NeighborhoodRecords(worldSeed: 1, floorNumber: FloorBuilder.FirstFloorNumber);

        builder.Populate(world, records);

        Assert.AreEqual(2, records.Count);
        Assert.IsTrue(records.TryGet(-1, 0, out _));
        Assert.IsFalse(world.GetStructureAt(new Vector3Int(10, 2, (int)MapLayer.Ground)).IsEmpty);
        Assert.IsTrue(LayoutOf(world, -1024, 0, 0, 30).All(static cell => cell.Wall.IsEmpty), "The hallway cross belongs to the starting neighborhood only.");

        var shops = ecsContext.ComponentManager.GetPackedPool<Game.Modules.Shops.Components.ShopComponent>();
        var transforms = ecsContext.ComponentManager.GetDirectPool<TransformComponent>();
        Assert.AreEqual(2, shops.Count);
        for (var denseIndex = 0; denseIndex < shops.Count; denseIndex++)
        {
            Assert.AreEqual(0, Neighborhoods.CellOf(transforms.GetReadonly(shops.GetEntityIdByDenseIndex(denseIndex)).Position.X));
        }
    }

    /// <summary>One yield once the whole layout is loaded, one per population row with the entities it created, and one for the starting neighborhood's fixtures -- together accounting for every entity generation created.</summary>
    [TestMethod]
    public void GenerateNeighborhood_StartingNeighborhood_HasOneCellOfHolyGroundBySpawn()
    {
        var (world, _, builder, _, _, _) = BuildForGeneration(new MapBounds(0, 0, 40, 30, 3));

        Generate(builder, world, new NeighborhoodRecord(0, 0, seed: 42));

        var holyGround = world.Terrain.GetId(BuiltInTerrainIds.HolyGround);
        var holyGroundCells = new List<(int X, int Y)>();
        for (var y = 0; y < 30; y++)
        {
            for (var x = 0; x < 40; x++)
            {
                if (world.GetTerrainAt(new Vector3Int(x, y, (int)MapLayer.Ground)).TypeId == holyGround)
                {
                    holyGroundCells.Add((x, y));
                }
            }
        }

        CollectionAssert.AreEqual(new[] { (14, 13) }, holyGroundCells);
    }

    /// <summary>Shrines are part of the place: rolled from the neighborhood's own seed, so a revisit that re-rolls the creatures finds every shrine where it was.</summary>
    [TestMethod]
    public void Plan_HealingShrines_AreTheSameOnEveryVisitAndAboutOneCellInAThousand()
    {
        var (world, _, builder, creatures, _, _) = BuildForGeneration(TwoNeighborhoodSlice);
        var healingShrine = creatures.GetId(HealingShrine.Id);
        var record = new NeighborhoodRecord(-1, 0, seed: 42);

        var firstVisit = builder.Plan(world.Map, record, populationSeed: 7).Spawns.Where(spawn => spawn.BlueprintId == healingShrine).ToList();
        var secondVisit = builder.Plan(world.Map, record, populationSeed: 8).Spawns.Where(spawn => spawn.BlueprintId == healingShrine).ToList();

        CollectionAssert.AreEqual(firstVisit, secondVisit);
        Assert.IsTrue(firstVisit.All(static spawn => spawn.Layer == MapLayer.Ground));

        // 1024 x 30 Ground cells at one in a thousand: about 31.
        Assert.IsInRange(10, 60, firstVisit.Count);
    }

    /// <summary>Every shrine is spawned before any creature, in batches: first so a creature rolled onto a shrine's cell is the one that doesn't fit, together so their entity ids are consecutive.</summary>
    [TestMethod]
    public void Plan_HealingShrines_AreSpawnedFirstInBatchesAndNeverOnAWall()
    {
        var (world, _, builder, creatures, _, _) = BuildForGeneration(new MapBounds(0, 0, 1024, 200, 3));
        var healingShrine = creatures.GetId(HealingShrine.Id);

        var plan = builder.Plan(world.Map, new NeighborhoodRecord(0, 0, seed: 42), populationSeed: 7);
        world.Map.LoadNeighborhood(plan.Layout);

        var randomShrineCount = plan.Spawns.TakeWhile(spawn => spawn.BlueprintId == healingShrine).Count();
        Assert.IsGreaterThan(64, randomShrineCount, "Precondition: more than one batch of shrines.");
        Assert.IsTrue(plan.Spawns.Skip(randomShrineCount + plan.Areas.Spawns.Count).All(spawn => spawn.BlueprintId != healingShrine), "A random shrine was planned after the area's spawns.");

        Assert.AreEqual(64, plan.SpawnRowEnds[0]);
        Assert.AreEqual(128, plan.SpawnRowEnds[1]);
        CollectionAssert.Contains(plan.SpawnRowEnds.ToList(), randomShrineCount);

        foreach (var shrine in plan.Spawns.Take(randomShrineCount))
        {
            Assert.IsFalse(world.IsCellBlocked(new Vector3Int(shrine.X, shrine.Y, (int)MapLayer.Ground)), $"Shrine planned on a wall at {shrine.X},{shrine.Y}.");
        }
    }

    /// <summary>Planning the shrines draws nothing from the population's sequence: with the shrines taken out, the plan's creatures are exactly the ones a different shrine seed leaves.</summary>
    [TestMethod]
    public void Plan_HealingShrines_ShiftNoCreaturesRoll()
    {
        var (world, _, builder, creatures, _, _) = BuildForGeneration(TwoNeighborhoodSlice);
        var healingShrine = creatures.GetId(HealingShrine.Id);

        var one = builder.Plan(world.Map, new NeighborhoodRecord(-1, 0, seed: 42), populationSeed: 7);
        var other = builder.Plan(world.Map, new NeighborhoodRecord(-1, 0, seed: 43), populationSeed: 7);

        CollectionAssert.AreNotEqual(
            one.Spawns.Where(spawn => spawn.BlueprintId == healingShrine).ToList(),
            other.Spawns.Where(spawn => spawn.BlueprintId == healingShrine).ToList(),
            "Precondition: the two layout seeds place different shrines.");
        CollectionAssert.AreEqual(
            one.Spawns.Where(spawn => spawn.BlueprintId != healingShrine).ToList(),
            other.Spawns.Where(spawn => spawn.BlueprintId != healingShrine).ToList());
    }

    [TestMethod]
    public void GenerateNeighborhood_YieldsARowAtATime()
    {
        var (world, ecsContext, builder, _, _, _) = BuildForGeneration(new MapBounds(0, 0, 40, 30, 3));
        var livingBefore = ecsContext.EntityManager.LivingEntityCount;

        var yields = builder.GenerateNeighborhood(world, new NeighborhoodRecord(0, 0, seed: 42)).ToList();

        Assert.HasCount(1 + 30 + 1, yields);
        Assert.AreEqual(0, yields[0]);
        Assert.AreEqual(ecsContext.EntityManager.LivingEntityCount - livingBefore, yields.Sum());
    }

    /// <summary>A plan decides the neighborhood alone: the same record and population seed give the same layout and the same spawns, however many times, on whichever thread.</summary>
    [TestMethod]
    public void Plan_SameRecordAndSeed_GivesTheSamePlanOnAnyThread()
    {
        var (world, _, builder, _, _, _) = BuildForGeneration(TwoNeighborhoodSlice);
        var record = new NeighborhoodRecord(-1, 0, seed: 42);

        var here = builder.Plan(world.Map, record, populationSeed: 7);
        var onWorkers = Enumerable.Range(0, 4).AsParallel().Select(_ => builder.Plan(world.Map, record, populationSeed: 7)).ToList();

        foreach (var plan in onWorkers)
        {
            CollectionAssert.AreEqual(here.Spawns.ToList(), plan.Spawns.ToList());
            CollectionAssert.AreEqual(here.SpawnRowEnds.ToList(), plan.SpawnRowEnds.ToList());
            for (var x = here.Layout.MinX; x < here.Layout.MaxX; x += 97)
            {
                for (var y = here.Layout.MinY; y < here.Layout.MaxY; y++)
                {
                    Assert.AreEqual(here.Layout.GetTerrain(x, y, TerrainLayer.Ground), plan.Layout.GetTerrain(x, y, TerrainLayer.Ground));
                    Assert.AreEqual(here.Layout.GetTerrain(x, y, TerrainLayer.UnderGround), plan.Layout.GetTerrain(x, y, TerrainLayer.UnderGround));
                }
            }
        }

        Assert.AreEqual(0, record.PopulationCount, "Planning draws no population seed of its own.");
    }

    [TestMethod]
    public void Plan_Cancelled_StopsWithOperationCanceled()
    {
        var (world, _, builder, _, _, _) = BuildForGeneration(TwoNeighborhoodSlice);

        Assert.ThrowsExactly<OperationCanceledException>(() => builder.Plan(world.Map, new NeighborhoodRecord(-1, 0, seed: 42), populationSeed: 7, new CancellationToken(canceled: true)));
    }

    [TestMethod]
    public void PopulateFloor_ReturnsEveryRadiatingCellOfTheMap()
    {
        var pass = Build(new Map(new MapBounds(-1024, 0, 1024, 40, 3)));
        var context = pass.Context;

        var planned = FloorBuilder.PopulateFloor(pass.World, pass.EcsContext, new NeighborhoodRecords(worldSeed: 1, floorNumber: FloorBuilder.FirstFloorNumber), pass.Factory, context.Terrain, context.Auras, context.Definitions, context.Areas, context.UniqueEntities);

        var scanned = new HashSet<TerrainAuraCell>();
        TerrainAuraSources.ForEach(pass.World, context.Terrain, context.Auras, (position, aura) => scanned.Add(new TerrainAuraCell(position, aura)));
        var listed = planned.SelectMany(row => row).ToList();
        Assert.IsNotEmpty(scanned, "Precondition: the floor has lava.");
        Assert.HasCount(scanned.Count, listed);
        Assert.IsTrue(scanned.SetEquals(listed));
    }

    /// <summary>The aura cells a plan lists for each row are exactly what scanning that row of the loaded neighborhood finds, in the same order -- so announcing them is the same as the handlers scanning.</summary>
    [TestMethod]
    public void Plan_AuraCellsByRow_MatchScanningTheLoadedRows()
    {
        var (world, _, builder, _, _, auras) = BuildForGeneration(TwoNeighborhoodSlice);
        var plan = builder.Plan(world.Map, new NeighborhoodRecord(-1, 0, seed: 42), populationSeed: 7);
        world.Map.LoadNeighborhood(plan.Layout);

        var listed = 0;
        for (var y = plan.Layout.MinY; y < plan.Layout.MaxY; y++)
        {
            var scanned = new List<TerrainAuraCell>();
            TerrainAuraSources.ForEach(world, world.Terrain, auras, new MapBounds(plan.Layout.MinX, y, plan.Layout.MaxX, y + 1, 3), (position, aura) => scanned.Add(new TerrainAuraCell(position, aura)));

            CollectionAssert.AreEqual(scanned, plan.AuraCellsByRow[y - plan.Layout.MinY].ToList(), $"Row {y}.");
            listed += scanned.Count;
        }

        Assert.IsGreaterThan(0, listed, "Precondition: the slice has lava.");
    }

    /// <summary>Loading a layout into a neighborhood that is already loaded writes its terrain and keeps whoever already stands there -- a neighbor's creature reaching across the border, at startup.</summary>
    [TestMethod]
    public void LoadNeighborhood_AlreadyLoaded_TakesTheLayoutAndKeepsItsOccupants()
    {
        var (world, _, builder, _, _, _) = BuildForGeneration(TwoNeighborhoodSlice);
        var occupied = new Vector3Int(-2, 5, (int)MapLayer.Ground);
        world.Map.SetBlockingEntityId(occupied, 99);
        world.Map.AddOccupantEntityId(occupied, 99);
        var plan = builder.Plan(world.Map, new NeighborhoodRecord(-1, 0, seed: 42), populationSeed: 7);

        world.Map.LoadNeighborhood(plan.Layout);

        Assert.AreEqual(99, world.GetEntityIdAt(occupied));
        Assert.IsFalse(world.Map.GetTerrain(-2, 5, TerrainLayer.Ground).IsEmpty);
    }
}
