using Engine.Events;
using Engine.Math;
using Engine.Tiles;
using Game.Effects;
using Game.Modules.Auras;
using Game.Modules.Auras.Components;
using Game.Modules.Core.Components;
using Game.Terrain;
using Game.Views;
using Game.World;
using Microsoft.Xna.Framework;

namespace Tests.GameTests.Modules.Auras;

[TestClass]
public sealed class AuraFieldTests
{
    private const byte OrangeAuraId = 0;
    private const byte RedAuraId = 1;
    private const byte GreenAuraId = 2;

    private static readonly Guid OrangeAuraGuid = new("00000000-0000-0000-0000-0000000000a1");
    private static readonly AuraDefinition OrangeAura = new(OrangeAuraGuid, "Orange", Color.Orange);
    private static readonly Vector3Int MapSize = new(100, 100, 1);
    private static readonly Vector3Int SourcePosition = new(10, 10, 0);

    private static readonly TerrainDefinition GlowingTerrain = TestTerrain.Define(
        "test:glowing", "Glowing", "", "~", default,
        Aura: new AuraSourceGrant(OrangeAura, 8, 3));

    private static AuraCatalog BuildAuras()
    {
        var auras = new AuraCatalog();
        auras.Register(OrangeAura);
        auras.Register(new AuraDefinition(new Guid("00000000-0000-0000-0000-0000000000a3"), "Red", Color.Red));
        auras.Register(new AuraDefinition(new Guid("00000000-0000-0000-0000-0000000000a4"), "Green", Color.Green));
        return auras;
    }

    private static AuraField BuildField(Game.World.World? world = null, TerrainRegistry? terrain = null, EventBus? eventBus = null)
    {
        var fieldWorld = world ?? TestWorlds.Create(new Map(MapSize));
        return new(fieldWorld, fieldWorld, terrain ?? new TerrainRegistry(), BuildAuras(), eventBus ?? new EventBus());
    }

    [TestMethod]
    public void AddSource_ReachesWithItsPowerAtTheSource()
    {
        var field = BuildField();

        field.AddSource(SourcePosition, new AuraSourceComponent(OrangeAuraId, power: 8, size: 3));

        Assert.IsTrue(field.AnyAuraReaches(SourcePosition));
        Assert.AreEqual(8, field.GetTotalPowerAt(SourcePosition, OrangeAuraId));
    }

    [TestMethod]
    public void OutsideEverySourcesReach_NothingReaches()
    {
        var field = BuildField();
        field.AddSource(SourcePosition, new AuraSourceComponent(OrangeAuraId, power: 8, size: 3));

        Assert.IsFalse(field.AnyAuraReaches(new Vector3Int(SourcePosition.X + 50, SourcePosition.Y, SourcePosition.Z)));
    }

    [TestMethod]
    public void RemoveSource_LeavesNothingBehind()
    {
        var field = BuildField();
        var source = new AuraSourceComponent(OrangeAuraId, power: 8, size: 3);
        field.AddSource(SourcePosition, source);

        field.RemoveSource(SourcePosition, source);

        Assert.IsFalse(field.AnyAuraReaches(SourcePosition));
        Assert.AreEqual(0, field.GetTotalPowerAt(SourcePosition, OrangeAuraId));
    }

    [TestMethod]
    public void TwoAurasOverlapping_EachKeepsItsOwnPowerAtTheCell()
    {
        var field = BuildField();
        field.AddSource(SourcePosition, new AuraSourceComponent(RedAuraId, power: 8, size: 3));
        field.AddSource(new Vector3Int(SourcePosition.X + 2, SourcePosition.Y, SourcePosition.Z), new AuraSourceComponent(GreenAuraId, power: 4, size: 2));

        // At the first source: power 8 of Red (distance 0), 2 of Green (distance 2 of size 2: 4 * 1 / 3, rounded up).
        Assert.AreEqual(8, field.GetTotalPowerAt(SourcePosition, RedAuraId));
        Assert.AreEqual(2, field.GetTotalPowerAt(SourcePosition, GreenAuraId));
    }

    /// <summary>One source radiating two auras: each keeps its own reach, and taking one away leaves the other exactly as it was.</summary>
    [TestMethod]
    public void TwoAurasAtOnePosition_AreRemovedIndependently()
    {
        var field = BuildField();
        var redSource = new AuraSourceComponent(RedAuraId, power: 8, size: 3);
        var greenSource = new AuraSourceComponent(GreenAuraId, power: 2, size: 1);
        field.AddSource(SourcePosition, redSource);
        field.AddSource(SourcePosition, greenSource);

        var threeAway = new Vector3Int(SourcePosition.X + 3, SourcePosition.Y, SourcePosition.Z);
        Assert.AreEqual(2, field.GetTotalPowerAt(threeAway, RedAuraId), "Power 8 at the edge of size 3: 8 * 1 / 4.");
        Assert.AreEqual(0, field.GetTotalPowerAt(threeAway, GreenAuraId), "Only the stronger aura reaches this far.");
        Assert.AreEqual(8, field.GetTotalPowerAt(SourcePosition, RedAuraId));
        Assert.AreEqual(2, field.GetTotalPowerAt(SourcePosition, GreenAuraId));

        field.RemoveSource(SourcePosition, redSource);

        Assert.AreEqual(0, field.GetTotalPowerAt(SourcePosition, RedAuraId));
        Assert.AreEqual(2, field.GetTotalPowerAt(SourcePosition, GreenAuraId));
        Assert.IsFalse(field.AnyAuraReaches(threeAway));
    }

    /// <summary>The "any aura here at all" answer covers exactly the cells some aura reaches, and follows each aura leaving a cell on its own.</summary>
    [TestMethod]
    public void AnyAuraReaches_IsTrueWhileAtLeastOneAuraReachesTheCell()
    {
        var field = BuildField();
        var redSource = new AuraSourceComponent(RedAuraId, power: 8, size: 3);
        var greenSource = new AuraSourceComponent(GreenAuraId, power: 2, size: 1);
        var threeAway = new Vector3Int(SourcePosition.X + 3, SourcePosition.Y, SourcePosition.Z);
        var fourAway = new Vector3Int(SourcePosition.X + 4, SourcePosition.Y, SourcePosition.Z);
        Assert.IsFalse(field.AnyAuraReaches(SourcePosition));

        field.AddSource(SourcePosition, redSource);
        field.AddSource(SourcePosition, greenSource);
        Assert.IsTrue(field.AnyAuraReaches(SourcePosition));
        Assert.IsTrue(field.AnyAuraReaches(threeAway), "The stronger aura's edge.");
        Assert.IsFalse(field.AnyAuraReaches(fourAway));

        field.RemoveSource(SourcePosition, redSource);
        Assert.IsTrue(field.AnyAuraReaches(SourcePosition), "The weaker aura still reaches its own cell.");
        Assert.IsFalse(field.AnyAuraReaches(threeAway));

        field.RemoveSource(SourcePosition, greenSource);
        Assert.IsFalse(field.AnyAuraReaches(SourcePosition));
    }

    /// <summary>Two sources of one aura overlapping: a cell stays covered until the last of them is gone.</summary>
    [TestMethod]
    public void AnyAuraReaches_OverlappingSourcesOfOneAura_ClearsOnlyWhenTheLastLeaves()
    {
        var field = BuildField();
        var source = new AuraSourceComponent(OrangeAuraId, power: 8, size: 3);
        var beside = new Vector3Int(SourcePosition.X + 1, SourcePosition.Y, SourcePosition.Z);
        field.AddEntitySource(1, SourcePosition, source, ActionSource.Admin);
        field.AddEntitySource(2, beside, source, ActionSource.Admin);

        field.RemoveEntitySource(1, SourcePosition, source);
        Assert.IsTrue(field.AnyAuraReaches(SourcePosition));
        Assert.AreEqual(6, field.GetTotalPowerAt(SourcePosition, OrangeAuraId), "The source left beside it holds the cell again, at its own value one tile away.");

        field.RemoveEntitySource(2, beside, source);
        Assert.IsFalse(field.AnyAuraReaches(SourcePosition));
    }

    /// <summary>Strongest wins: two overlapping sources of one aura leave each cell at the larger value; taking the stronger away restores the weaker exactly, and taking the weaker away changes nothing.</summary>
    [TestMethod]
    public void TwoSourcesOfOneAura_EachCellHoldsTheStronger_AndRemovingEitherLeavesWhatTheOtherAloneGives()
    {
        var strong = new AuraSourceComponent(OrangeAuraId, power: 8, size: 3);
        var weak = new AuraSourceComponent(OrangeAuraId, power: 4, size: 4);
        var weakPosition = new Vector3Int(SourcePosition.X + 2, SourcePosition.Y, SourcePosition.Z);

        var field = BuildField();
        field.AddEntitySource(1, SourcePosition, strong, ActionSource.Admin);
        field.AddEntitySource(2, weakPosition, weak, ActionSource.Admin);
        Assert.AreEqual(8, field.GetTotalPowerAt(SourcePosition, OrangeAuraId), "8 against the weak source's 3 here.");
        Assert.AreEqual(4, field.GetTotalPowerAt(weakPosition, OrangeAuraId), "The weak source's 4 against the strong one's 4 two tiles out: equal.");

        field.RemoveEntitySource(2, weakPosition, weak);
        AssertCellsMatch(field, Fresh((SourcePosition, strong)), SourcePosition, radius: 8);

        field.AddEntitySource(2, weakPosition, weak, ActionSource.Admin);
        field.RemoveEntitySource(1, SourcePosition, strong);
        AssertCellsMatch(field, Fresh((weakPosition, weak)), SourcePosition, radius: 8);
    }

    /// <summary>Lava changed to plain and back beside another lava cell leaves exactly what a fresh build of the final terrain holds.</summary>
    [TestMethod]
    public void TerrainChangedToAndFromGlowing_BesideMoreOfIt_MatchesAFreshBuild()
    {
        var eventBus = new EventBus();
        var terrain = new TerrainRegistry();
        var glowing = new TerrainCell(terrain.Register(GlowingTerrain));
        var plain = new TerrainCell(terrain.Register(TestTerrain.Define("test:plain", "Plain", "", ".", default)));
        var world = TestWorlds.Create(new Map(MapSize), eventBus: eventBus);
        world.PopulateTerrain(SourcePosition.X, SourcePosition.Y, TerrainLayer.UnderGround, glowing);
        world.PopulateTerrain(SourcePosition.X + 1, SourcePosition.Y, TerrainLayer.UnderGround, glowing);
        var field = BuildField(world, terrain, eventBus);
        field.EnsureBuilt();

        world.SetTerrain(SourcePosition.X + 1, SourcePosition.Y, TerrainLayer.UnderGround, plain);
        var onlyOne = Fresh((SourcePosition, GlowingSource(terrain, glowing.TypeId)));
        AssertCellsMatch(field, onlyOne, SourcePosition, radius: 6);

        world.SetTerrain(SourcePosition.X + 1, SourcePosition.Y, TerrainLayer.UnderGround, glowing);
        var both = Fresh((SourcePosition, GlowingSource(terrain, glowing.TypeId)), (SourcePosition with { X = SourcePosition.X + 1 }, GlowingSource(terrain, glowing.TypeId)));
        AssertCellsMatch(field, both, SourcePosition, radius: 6);
    }

    private static AuraSourceComponent GlowingSource(TerrainRegistry terrain, ushort glowingTypeId)
    {
        var aura = Assert.ContainsSingle(TerrainAuraSources.AurasOf(terrain, BuildAuras(), glowingTypeId));
        return aura;
    }

    private static AuraField Fresh(params (Vector3Int Position, AuraSourceComponent Source)[] sources)
    {
        var fresh = BuildField();
        foreach (var (position, source) in sources)
        {
            fresh.AddSource(position, source);
        }

        return fresh;
    }

    private static void AssertCellsMatch(AuraField field, AuraField expected, Vector3Int center, int radius)
    {
        for (var y = center.Y - radius; y <= center.Y + radius; y++)
        {
            for (var x = center.X - radius; x <= center.X + radius; x++)
            {
                var cell = new Vector3Int(x, y, center.Z);
                Assert.AreEqual(expected.GetTotalPowerAt(cell, OrangeAuraId), field.GetTotalPowerAt(cell, OrangeAuraId), $"Cell {cell}");
                Assert.AreEqual(expected.AnyAuraReaches(cell), field.AnyAuraReaches(cell), $"Coverage at {cell}");
            }
        }
    }

    [TestMethod]
    public void AddAndRemove_EachChangeTheVersion()
    {
        var field = BuildField();
        var source = new AuraSourceComponent(OrangeAuraId, power: 8, size: 3);
        var initialVersion = field.Version;

        field.AddSource(SourcePosition, source);
        var versionAfterAdd = field.Version;
        field.RemoveSource(SourcePosition, source);

        Assert.AreNotEqual(initialVersion, versionAfterAdd);
        Assert.AreNotEqual(versionAfterAdd, field.Version);
    }

    /// <summary>Terrain cells aren't entities, so the field scans them when it is built -- lava laid down at population must glow from the first frame.</summary>
    [TestMethod]
    public void EnsureBuilt_GlowingTerrainAlreadyPlaced_IsInTheField()
    {
        var terrain = new TerrainRegistry();
        var world = TestWorlds.Create(new Map(MapSize));
        world.PopulateTerrain(SourcePosition.X, SourcePosition.Y, TerrainLayer.UnderGround, new TerrainCell(terrain.Register(GlowingTerrain)));
        var field = BuildField(world, terrain);

        field.EnsureBuilt();

        Assert.AreEqual(8, field.GetTotalPowerAt(SourcePosition, OrangeAuraId));
    }

    /// <summary>The power view needs no separate build: asking it anything is enough.</summary>
    [TestMethod]
    public void PowerView_BeforeAnythingBuiltTheField_SeesTerrainAuras()
    {
        var terrain = new TerrainRegistry();
        var world = TestWorlds.Create(new Map(MapSize));
        world.PopulateTerrain(SourcePosition.X, SourcePosition.Y, TerrainLayer.UnderGround, new TerrainCell(terrain.Register(GlowingTerrain)));
        var auras = BuildAuras();
        var auraView = TestAuraViews.Over(new AuraField(world, world, terrain, auras, new EventBus()), auras);

        Assert.IsTrue(auraView.AnyAuraReaches(SourcePosition.X, SourcePosition.Y, SourcePosition.Z));
        Assert.AreEqual(8, auraView.PowerAt(SourcePosition.X, SourcePosition.Y, SourcePosition.Z, OrangeAuraId));
        CollectionAssert.AreEqual(new[] { OrangeAuraId }, auraView.AuraIdsInField.ToArray());
        Assert.AreEqual(Color.Orange, auraView.GlowColorOf(OrangeAuraId));
    }

    /// <summary>A runtime terrain change swaps the cell's aura and says where, so exposures around it can follow.</summary>
    [TestMethod]
    public void TerrainChanged_SwapsTheCellsAuraAndAnnouncesIt()
    {
        var eventBus = new EventBus();
        var terrain = new TerrainRegistry();
        var glowing = terrain.Register(GlowingTerrain);
        var plain = terrain.Register(TestTerrain.Define("test:plain", "Plain", "", ".", default));
        var world = TestWorlds.Create(new Map(MapSize), eventBus: eventBus);
        world.PopulateTerrain(SourcePosition.X, SourcePosition.Y, TerrainLayer.UnderGround, new TerrainCell(glowing));
        var field = BuildField(world, terrain, eventBus);
        field.EnsureBuilt();
        var announced = new List<string>();
        field.TerrainAuraAdded += (position, source) => announced.Add($"added {position.X},{position.Y} power {source.Power} size {source.Size}");
        field.TerrainAuraRemoved += (position, source) => announced.Add($"removed {position.X},{position.Y} power {source.Power} size {source.Size}");

        world.SetTerrain(SourcePosition.X, SourcePosition.Y, TerrainLayer.UnderGround, new TerrainCell(plain));
        Assert.IsFalse(field.AnyAuraReaches(SourcePosition));

        world.SetTerrain(SourcePosition.X, SourcePosition.Y, TerrainLayer.UnderGround, new TerrainCell(glowing));
        Assert.IsTrue(field.AnyAuraReaches(SourcePosition));

        CollectionAssert.AreEqual(new[] { "removed 10,10 power 8 size 3", "added 10,10 power 8 size 3" }, announced);
    }

    /// <summary>Lava just inside neighborhood 1 reaches into neighborhood 0; unloading neighborhood 1 takes that away, and loading it again restores exactly what a fresh scan sees.</summary>
    [TestMethod]
    public void TerrainUnloadingThenLoaded_RemovesAndRestoresItsReach()
    {
        var eventBus = new EventBus();
        var terrain = new TerrainRegistry();
        var glowing = new TerrainCell(terrain.Register(GlowingTerrain));
        var world = TestWorlds.Create(new Map(new MapBounds(0, 0, 2048, 10, 1)));
        world.PopulateTerrain(1024, 5, TerrainLayer.UnderGround, glowing);
        var auras = BuildAuras();
        var field = new AuraField(world, world, terrain, auras, eventBus);
        field.EnsureBuilt();
        var acrossTheBorder = new Vector3Int(1022, 5, 0);
        var powerBefore = field.GetTotalPowerAt(acrossTheBorder, OrangeAuraId);
        Assert.IsGreaterThan(0, powerBefore, "Precondition: the aura reaches across the border.");

        eventBus.Publish(new TerrainUnloadingEvent(Neighborhoods.AreaOf(1, 0, 1)));
        world.Map.UnloadNeighborhood(1, 0);
        eventBus.Publish(new Game.Floors.NeighborhoodUnloadedEvent(1, 0));

        Assert.IsFalse(field.AnyAuraReaches(acrossTheBorder));

        world.Map.LoadNeighborhood(1, 0);
        world.PopulateTerrain(1024, 5, TerrainLayer.UnderGround, glowing);
        var aura = Assert.ContainsSingle(TerrainAuraSources.AurasOf(terrain, auras, glowing.TypeId));
        eventBus.Publish(new TerrainLoadedEvent(Neighborhoods.AreaOf(1, 0, 1), [new TerrainAuraCell(new Vector3Int(1024, 5, (int)MapLayer.UnderGround), aura)]));

        Assert.AreEqual(powerBefore, field.GetTotalPowerAt(acrossTheBorder, OrangeAuraId));
    }

    /// <summary>On an unbounded map, off the map stops lava at the edge of the only loaded neighborhood like a wall, and once the neighbor is populated its reach is raised across the seam.</summary>
    [TestMethod]
    public void UnboundedMap_NeighborLoadedLater_IsReachedFromAcrossTheSeamOncePopulated()
    {
        var (world, field, eventBus, _, _) = BuildUnboundedWithGlowingTerrainAtTheEasternEdge();
        var acrossTheSeam = new Vector3Int(1025, 5, 0);
        Assert.AreEqual(0, field.GetTotalPowerAt(acrossTheSeam, OrangeAuraId), "off the map blocks it");

        world.Map.LoadNeighborhood(1, 0);
        eventBus.Publish(new Game.Floors.NeighborhoodPopulatedEvent(1, 0, new Game.World.NeighborhoodRecord(1, 0, seed: 1)));

        Assert.AreEqual(4, field.GetTotalPowerAt(acrossTheSeam, OrangeAuraId));
    }

    /// <summary>Unloading the neighborhood that holds the lava takes its whole reach out of the neighbor loaded after it, and loading it again puts back exactly that.</summary>
    [TestMethod]
    public void UnboundedMap_SourceNeighborhoodUnloadedAndReloaded_LeavesNothingBehindAndRestoresItsReach()
    {
        var (world, field, eventBus, glowing, aura) = BuildUnboundedWithGlowingTerrainAtTheEasternEdge();
        var acrossTheSeam = new Vector3Int(1025, 5, 0);
        world.Map.LoadNeighborhood(1, 0);

        eventBus.Publish(new TerrainUnloadingEvent(Neighborhoods.AreaOf(0, 0, 1)));
        world.Map.UnloadNeighborhood(0, 0);
        eventBus.Publish(new Game.Floors.NeighborhoodUnloadedEvent(0, 0));

        Assert.AreEqual(0, field.GetTotalPowerAt(acrossTheSeam, OrangeAuraId));
        Assert.IsFalse(field.AnyAuraReaches(acrossTheSeam));
        Assert.AreEqual(0, field.TotalsChunkCount, "Every chunk the lava's reach used, in both neighborhoods, is freed.");

        world.Map.LoadNeighborhood(0, 0);
        world.PopulateTerrain(1023, 5, TerrainLayer.UnderGround, glowing);
        eventBus.Publish(new TerrainLoadedEvent(Neighborhoods.AreaOf(0, 0, 1), [new TerrainAuraCell(new Vector3Int(1023, 5, (int)MapLayer.UnderGround), aura)]));

        Assert.AreEqual(4, field.GetTotalPowerAt(acrossTheSeam, OrangeAuraId));
    }

    /// <summary>An entity source at the window's edge is taken out whole even though the rectangle around the loaded neighborhoods changed between adding and removing it.</summary>
    [TestMethod]
    public void UnboundedMap_SourceAddedBeforeTheNeighborLoadsAndRemovedAfter_LeavesNothingBehind()
    {
        var world = TestWorlds.Create(Map.Unbounded(depth: 1));
        world.Map.LoadNeighborhood(0, 0);
        var field = BuildField(world);
        var source = new AuraSourceComponent(OrangeAuraId, power: 8, size: 3);
        var sourcePosition = new Vector3Int(1023, 5, 0);
        var acrossTheSeam = new Vector3Int(1025, 5, 0);

        field.AddSource(sourcePosition, source);
        world.Map.LoadNeighborhood(1, 0);
        field.RemoveSource(sourcePosition, source);

        Assert.AreEqual(0, field.GetTotalPowerAt(acrossTheSeam, OrangeAuraId));
        Assert.IsFalse(field.AnyAuraReaches(acrossTheSeam));
        Assert.IsFalse(field.AnyAuraReaches(sourcePosition));
    }

    private static (Game.World.World World, AuraField Field, EventBus EventBus, TerrainCell Glowing, AuraSourceComponent Aura) BuildUnboundedWithGlowingTerrainAtTheEasternEdge()
    {
        var eventBus = new EventBus();
        var terrain = new TerrainRegistry();
        var glowing = new TerrainCell(terrain.Register(GlowingTerrain));
        var world = TestWorlds.Create(Map.Unbounded(depth: 1), eventBus: eventBus);
        world.Map.LoadNeighborhood(0, 0);
        world.PopulateTerrain(1023, 5, TerrainLayer.UnderGround, glowing);
        var auras = BuildAuras();
        var field = new AuraField(world, world, terrain, auras, eventBus);
        field.EnsureBuilt();
        var aura = Assert.ContainsSingle(TerrainAuraSources.AurasOf(terrain, auras, glowing.TypeId));

        return (world, field, eventBus, glowing, aura);
    }


    private static readonly AuraDefinition SteadyAura = new(new Guid("00000000-0000-0000-0000-0000000000a9"), "Steady", Color.Blue, Falloff: AuraFalloff.None);

    /// <summary>Every cell of a fresh field holding one source at each of positions, against what field holds now, around center.</summary>
    private static void AssertMatchesFreshField(AuraField field, byte auraId, AuraSourceComponent source, Vector3Int center, int radius, params Vector3Int[] positions)
    {
        var auras = new AuraCatalog();
        auras.Register(SteadyAura);
        auras.Register(OrangeAura);
        var fresh = new AuraField(TestWorlds.Create(new Map(MapSize)), EmptyPools.NoWalls, new TerrainRegistry(), auras, new EventBus());
        foreach (var position in positions)
        {
            fresh.AddSource(position, source);
        }

        for (var y = center.Y - radius; y <= center.Y + radius; y++)
        {
            for (var x = center.X - radius; x <= center.X + radius; x++)
            {
                var cell = new Vector3Int(x, y, center.Z);
                Assert.AreEqual(fresh.GetTotalPowerAt(cell, auraId), field.GetTotalPowerAt(cell, auraId), $"Cell {cell}");
                Assert.AreEqual(fresh.AnyAuraReaches(cell), field.AnyAuraReaches(cell), $"Coverage at {cell}");
            }
        }
    }

    /// <summary>A None aura is full power to its edge, and a move of one, past another source of the aura, leaves exactly what a fresh placement at the end would.</summary>
    [TestMethod]
    public void NoneFalloff_MovedSeveralTimes_MatchesASourcePlacedFreshWhereItEnded()
    {
        var auras = new AuraCatalog();
        var steadyAuraId = auras.Register(SteadyAura);
        var field = new AuraField(TestWorlds.Create(new Map(MapSize)), EmptyPools.NoWalls, new TerrainRegistry(), auras, new EventBus());
        var source = new AuraSourceComponent(steadyAuraId, power: 5, size: 6);
        var standing = new Vector3Int(30, 30, 0);
        var other = new AuraSourceComponent(steadyAuraId, power: 2, size: 3);
        var otherPosition = new Vector3Int(33, 30, 0);
        field.AddEntitySource(1, standing, source, ActionSource.Admin);
        field.AddEntitySource(2, otherPosition, other, ActionSource.Admin);

        Assert.AreEqual(5, field.GetTotalPowerAt(new Vector3Int(32, 30, 0), steadyAuraId), "Both reach it at full power; the stronger holds it.");
        Assert.AreEqual(5, field.GetTotalPowerAt(new Vector3Int(30, 36, 0), steadyAuraId), "The edge of size 6 is still power 5.");

        foreach (var next in new[] { new Vector3Int(31, 30, 0), new Vector3Int(31, 31, 0), new Vector3Int(40, 35, 0), new Vector3Int(39, 35, 0) })
        {
            field.MoveEntitySource(1, standing, next, source);
            standing = next;
        }

        field.RemoveEntitySource(2, otherPosition, other);
        AssertMatchesFreshField(field, steadyAuraId, source, standing, radius: 20, standing);
    }

    [TestMethod]
    public void LinearFalloff_Moved_MatchesASourcePlacedFreshWhereItEnded()
    {
        var auras = new AuraCatalog();
        auras.Register(SteadyAura);
        var orangeAuraId = auras.Register(OrangeAura);
        var field = new AuraField(TestWorlds.Create(new Map(MapSize)), EmptyPools.NoWalls, new TerrainRegistry(), auras, new EventBus());
        var source = new AuraSourceComponent(orangeAuraId, power: 16, size: 4);
        field.AddSource(new Vector3Int(30, 30, 0), source);

        field.MoveSource(new Vector3Int(30, 30, 0), new Vector3Int(32, 31, 0), source);

        AssertMatchesFreshField(field, orangeAuraId, source, new Vector3Int(32, 31, 0), radius: 10, new Vector3Int(32, 31, 0));
    }


    private static ActionSource EntitySource(int entityId)
    {
        var components = BuiltInTestComponents.RegisterAll(new Engine.ECS.Components.ComponentManager(16, 16));
        var keys = new Engine.ECS.Entities.EntityKeys();
        for (var id = 0; id <= entityId; id++)
        {
            keys.Issue(id);
        }

        return ActionSource.FromEntity(components, keys, entityId, new Game.Blueprints.BlueprintRegistry());
    }

    /// <summary>A terrain's effects may hold several aura grants: every cell of it radiates each, at its own power and size.</summary>
    [TestMethod]
    public void ATerrainRadiatingTwoAuras_ReachesWithBoth_AndChangingItAwayClearsBoth()
    {
        var red = new AuraDefinition(new Guid("00000000-0000-0000-0000-0000000000a3"), "Red", Color.Red);
        var terrain = new TerrainRegistry();
        var twoAuras = terrain.Register(GlowingTerrain with
        {
            Id = TestTerrain.IdOf("test:two-auras"),
            Effects = [new Effect([new AuraSourceGrant(OrangeAura, 8, 3)]), new Effect([new AuraSourceGrant(red, 6, 2)])],
        });
        var plain = terrain.Register(TestTerrain.Define("test:plain", "Plain"));
        var eventBus = new EventBus();
        var world = TestWorlds.Create(new Map(MapSize), eventBus: eventBus);
        world.PopulateTerrain(SourcePosition.X, SourcePosition.Y, TerrainLayer.UnderGround, new TerrainCell(twoAuras));
        var field = BuildField(world, terrain, eventBus);
        field.EnsureBuilt();

        Assert.AreEqual(8, field.GetTotalPowerAt(SourcePosition, OrangeAuraId));
        Assert.AreEqual(6, field.GetTotalPowerAt(SourcePosition, RedAuraId));
        Assert.IsTrue(field.AnyAuraReaches(SourcePosition + new Vector3Int(3, 0, 0)));
        Assert.AreEqual(0, field.GetTotalPowerAt(SourcePosition + new Vector3Int(3, 0, 0), RedAuraId), "Red reaches two tiles, Orange three.");

        world.SetTerrain(SourcePosition.X, SourcePosition.Y, TerrainLayer.UnderGround, new TerrainCell(plain));

        Assert.AreEqual(0, field.GetTotalPowerAt(SourcePosition, OrangeAuraId));
        Assert.AreEqual(0, field.GetTotalPowerAt(SourcePosition, RedAuraId));
    }

    private static (AuraField Field, ushort GlowingTypeId, TerrainRegistry Terrain, Game.World.World World) BuildFieldWithGlowingTerrainAt(Vector3Int position)
    {
        var terrain = new TerrainRegistry();
        var glowing = terrain.Register(GlowingTerrain);
        var eventBus = new EventBus();
        var world = TestWorlds.Create(new Map(MapSize), eventBus: eventBus);
        world.PopulateTerrain(position.X, position.Y, TerrainLayer.UnderGround, new TerrainCell(glowing));
        var field = BuildField(world, terrain, eventBus);
        field.EnsureBuilt();
        return (field, glowing, terrain, world);
    }

    [TestMethod]
    public void Attribute_EntitySourceStrongerThanTheTerrainShare_CreditsTheEntity()
    {
        var (field, _, _, _) = BuildFieldWithGlowingTerrainAt(new Vector3Int(20, 10, 0));
        var shrine = EntitySource(5);
        field.AddEntitySource(5, SourcePosition, new AuraSourceComponent(OrangeAuraId, power: 8, size: 3), shrine);

        Assert.AreEqual(shrine, field.Attribute(SourcePosition, OrangeAuraId, entityId: 9));
    }

    [TestMethod]
    public void Attribute_TerrainShareStronger_CreditsTheTerrainType()
    {
        var (field, glowingTypeId, _, _) = BuildFieldWithGlowingTerrainAt(SourcePosition);
        field.AddEntitySource(5, new Vector3Int(SourcePosition.X + 3, SourcePosition.Y, 0), new AuraSourceComponent(OrangeAuraId, power: 8, size: 3), EntitySource(5));

        Assert.AreEqual(ActionSource.FromTerrain(glowingTypeId), field.Attribute(SourcePosition, OrangeAuraId, entityId: 9), "Terrain 8 against the entity's 2 at its edge.");
    }

    [TestMethod]
    public void Attribute_EntityTiesTheTerrain_CreditsTheEntity()
    {
        var (field, _, _, _) = BuildFieldWithGlowingTerrainAt(SourcePosition);
        var holder = EntitySource(5);
        field.AddEntitySource(5, SourcePosition, new AuraSourceComponent(OrangeAuraId, power: 8, size: 3), holder);

        Assert.AreEqual(holder, field.Attribute(SourcePosition, OrangeAuraId, entityId: 9));
    }

    [TestMethod]
    public void Attribute_TwoTerrainTypesRadiateTheAura_CreditsTheAura()
    {
        var (field, _, terrain, world) = BuildFieldWithGlowingTerrainAt(SourcePosition);
        var otherGlowing = terrain.Register(GlowingTerrain with { Id = TestTerrain.IdOf("test:glowing-too") });
        world.SetTerrain(SourcePosition.X + 1, SourcePosition.Y, TerrainLayer.UnderGround, new TerrainCell(otherGlowing));

        Assert.AreEqual(ActionSource.FromAura(OrangeAuraId), field.Attribute(SourcePosition, OrangeAuraId, entityId: 9));
    }

    [TestMethod]
    public void Attribute_TheEntitysOwnSourceNeverCreditsItself()
    {
        var (field, glowingTypeId, _, _) = BuildFieldWithGlowingTerrainAt(new Vector3Int(SourcePosition.X + 3, SourcePosition.Y, 0));
        field.AddEntitySource(5, SourcePosition, new AuraSourceComponent(OrangeAuraId, power: 8, size: 3), EntitySource(5));

        Assert.AreEqual(ActionSource.FromTerrain(glowingTypeId), field.Attribute(SourcePosition, OrangeAuraId, entityId: 5), "Its own 8 is passed over for the terrain's 2.");
    }

    [TestMethod]
    public void Attribute_TwoEntitySourcesEqual_CreditsTheLowerKey()
    {
        var field = BuildField();
        var first = EntitySource(3);
        var second = EntitySource(7);
        field.AddEntitySource(7, new Vector3Int(SourcePosition.X + 1, SourcePosition.Y, 0), new AuraSourceComponent(OrangeAuraId, power: 8, size: 3), second);
        field.AddEntitySource(3, new Vector3Int(SourcePosition.X - 1, SourcePosition.Y, 0), new AuraSourceComponent(OrangeAuraId, power: 8, size: 3), first);

        Assert.AreEqual(first, field.Attribute(SourcePosition, OrangeAuraId, entityId: 9));
    }

    [TestMethod]
    public void Attribute_FollowsAMovedEntitySource_AndForgetsARemovedOne()
    {
        var field = BuildField();
        var mover = EntitySource(5);
        var source = new AuraSourceComponent(OrangeAuraId, power: 8, size: 3);
        field.AddEntitySource(5, new Vector3Int(60, 60, 0), source, mover);

        field.MoveEntitySource(5, new Vector3Int(60, 60, 0), SourcePosition, source);
        Assert.AreEqual(mover, field.Attribute(SourcePosition, OrangeAuraId, entityId: 9));

        field.RemoveEntitySource(5, SourcePosition, source);
        Assert.AreEqual(ActionSource.FromAura(OrangeAuraId), field.Attribute(SourcePosition, OrangeAuraId, entityId: 9));
    }

    /// <summary>An aura an entity set down on a tile reaches its placer like anyone else, and is credited to it -- unlike a source it carries. An aura that shouldn't hit its placer grants it an immunity first.</summary>
    [TestMethod]
    public void AnAnchorItPlaced_ReachesAndIsCreditedToItsPlacer()
    {
        var field = BuildField();
        var placer = EntitySource(5);
        field.AddEntitySource(6, SourcePosition, new AuraSourceComponent(OrangeAuraId, power: 8, size: 3), placer);

        Assert.AreEqual(8, field.PowerReaching(SourcePosition, OrangeAuraId, entityId: 5));
        Assert.AreEqual(placer, field.Attribute(SourcePosition, OrangeAuraId, entityId: 5));
    }

    [TestMethod]
    public void PowerView_CopyAurasAt_ListsEveryAuraReachingTheCellStrongestFirstWithItsCredit()
    {
        var auras = BuildAuras();
        var terrain = new TerrainRegistry();
        var glowing = terrain.Register(GlowingTerrain);
        var world = TestWorlds.Create(new Map(MapSize));
        world.PopulateTerrain(SourcePosition.X, SourcePosition.Y, TerrainLayer.UnderGround, new TerrainCell(glowing));
        var field = new AuraField(world, world, terrain, auras, new EventBus());
        field.EnsureBuilt();
        var shrine = EntitySource(5);
        field.AddEntitySource(5, SourcePosition, new AuraSourceComponent(RedAuraId, power: 12, size: 3), shrine);
        field.AddSource(SourcePosition, new AuraSourceComponent(GreenAuraId, power: 4, size: 3));
        var auraView = TestAuraViews.Over(field, auras);
        var aurasAtCell = new List<AuraAtCell>();

        auraView.CopyAurasAt(SourcePosition.X, SourcePosition.Y, SourcePosition.Z, aurasAtCell);

        CollectionAssert.AreEqual(
            new[]
            {
                new AuraAtCell(RedAuraId, 12, shrine),
                new AuraAtCell(OrangeAuraId, 8, ActionSource.FromTerrain(glowing)),
                new AuraAtCell(GreenAuraId, 4, ActionSource.FromAura(GreenAuraId)),
            },
            aurasAtCell);
    }

    [TestMethod]
    public void PowerView_CopyAurasAt_OutsideEveryReach_LeavesNothing()
    {
        var auras = BuildAuras();
        var field = new AuraField(TestWorlds.Create(new Map(MapSize)), EmptyPools.NoWalls, new TerrainRegistry(), auras, new EventBus());
        field.AddSource(SourcePosition, new AuraSourceComponent(OrangeAuraId, power: 8, size: 3));
        var aurasAtCell = new List<AuraAtCell> { new(RedAuraId, 1, ActionSource.FromAura(RedAuraId)) };

        TestAuraViews.Over(field, auras).CopyAurasAt(SourcePosition.X + 50, SourcePosition.Y, SourcePosition.Z, aurasAtCell);

        Assert.IsEmpty(aurasAtCell);
    }
}
