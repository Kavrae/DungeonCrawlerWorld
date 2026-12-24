using Engine.Math;
using Engine.Tiles;
using Game.Bootstrap;
using Game.Modules.Auras;
using Game.Modules.Core.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Pathing;
using Game.Terrain;
using Game.World;

namespace Tests.GameTests.Modules.Movement;

[TestClass]
public sealed class PathRulesTests
{
    private const int Ground = (int)MapLayer.Ground;
    private const int MapSide = 48;

    private sealed class ExploredSet : IExploredTiles
    {
        public HashSet<Vector3Int> Tiles { get; } = [];

        public bool IsExplored(Vector3Int tile) => Tiles.Contains(tile);
    }

    private sealed class Scene
    {
        public Scene()
        {
            Build = BuiltInTestModules.Build(new Map(new Vector3Int(MapSide, MapSide, 3)));
            Costs = new PathCostReader(World, Build.Context.AuraField, Build.Context.Auras);
        }

        public GameBuildPassResult Build { get; }

        public Game.World.World World => Build.World;

        public PathCostReader Costs { get; }

        public void Wall(int x, int y) => World.SetStructure(Tile(x, y), new TerrainCell(World.Terrain.GetId(BuiltInTerrainIds.StoneWall)));

        public void Floor(int x, int y, Guid terrainId) => World.SetTerrain(x, y, TerrainLayer.Ground, new TerrainCell(World.Terrain.GetId(terrainId)));

        public GridPathResult Walk(Vector3Int start, PathGoal goal, int side, List<Vector3Int> steps, IExploredTiles? explored = null, bool forceMove = false)
        {
            Build.Context.AuraField.EnsureBuilt();
            Costs.PrepareForSearch(new GridPathArea(0, 0, MapSide, MapSide, Ground));
            var rules = new PathRules(World, Size(side), goal, explored, forceMove ? null : Costs);
            return new GridPathSearch(4096).Search(ref rules, start, new GridPathArea(0, 0, MapSide, MapSide, Ground), steps);
        }
    }

    private static Vector3Int Tile(int x, int y) => new(x, y, Ground);

    private static Vector2Byte Size(int side) => new((byte)side, (byte)side);

    private static void AssertEveryStepIsOneTheWalkerMayTake(Scene scene, Vector3Int start, List<Vector3Int> steps, int side)
    {
        var from = start;
        foreach (var step in steps)
        {
            Assert.IsTrue(MovementCandidates.CanStep(scene.World, from, step, Size(side), entityId: 0, isBlocking: true), $"{from} to {step}");
            from = step;
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void AStepIsAllowed_ExactlyWhenTheMovementRuleAllowsIt(int side)
    {
        var scene = new Scene();
        var random = new Random(side);
        for (var wall = 0; wall < 400; wall++)
        {
            scene.Wall(random.Next(MapSide), random.Next(MapSide));
        }

        var rules = new PathRules(scene.World, Size(side), PathGoal.Covering(Tile(0, 0), Size(side)), explored: null, costs: null);
        var compared = 0;
        for (var x = -1; x <= MapSide; x++)
        {
            for (var y = -1; y <= MapSide; y++)
            {
                var from = Tile(x, y);
                if (!MovementCandidates.CanOccupy(scene.World, from, Size(side), entityId: 0, isBlocking: true))
                {
                    continue;
                }

                for (var offsetX = -1; offsetX <= 1; offsetX++)
                {
                    for (var offsetY = -1; offsetY <= 1; offsetY++)
                    {
                        var to = Tile(x + offsetX, y + offsetY);
                        if (to == from)
                        {
                            continue;
                        }

                        Assert.AreEqual(MovementCandidates.CanStep(scene.World, from, to, Size(side), entityId: 0, isBlocking: true), rules.CanStep(from, to), $"{from} to {to}");
                        compared++;
                    }
                }
            }
        }

        Assert.IsGreaterThan(1000, compared);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void APathAroundWalls_IsWalkedStepByStep_AndEndsCoveringTheClickedTile(int side)
    {
        var scene = new Scene();
        for (var y = 0; y < 40; y++)
        {
            scene.Wall(20, y);
        }

        var steps = new List<Vector3Int>();
        var result = scene.Walk(Tile(5, 10), PathGoal.Covering(Tile(35, 10), Size(side)), side, steps);

        Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome);
        AssertEveryStepIsOneTheWalkerMayTake(scene, Tile(5, 10), steps, side);
        Assert.IsTrue(result.End.X <= 35 && result.End.X + side > 35 && result.End.Y <= 10 && result.End.Y + side > 10, $"{result.End} covers (35, 10)");
    }

    [TestMethod]
    public void AThreeByThreeWalkingToAChest_StopsTouchingIt_NotOnIt()
    {
        var scene = new Scene();
        var chest = Tile(30, 20);
        var steps = new List<Vector3Int>();

        var result = scene.Walk(Tile(5, 18), PathGoal.Touching(chest, Size(2), Size(3)), 3, steps);

        Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome);
        Assert.AreEqual(1, GridDistance.ChebyshevDistance(result.End, Size(3), chest, Size(2)));
    }

    [TestMethod]
    public void AWallTheWalkerHasNotSeen_IsWalkedAt_AndOneItHasSeen_IsWalkedAround()
    {
        var scene = new Scene();
        for (var y = 0; y < MapSide; y++)
        {
            if (y < 30 || y > 32)
            {
                scene.Wall(20, y);
            }
        }

        var explored = new ExploredSet();
        var start = Tile(10, 10);
        var goal = PathGoal.Covering(Tile(30, 10), Size(1));
        var steps = new List<Vector3Int>();

        var unseen = scene.Walk(start, goal, 1, steps, explored);
        Assert.AreEqual(GridPathOutcome.ReachedGoal, unseen.Outcome);
        Assert.Contains(Tile(20, 10), steps, "Through the wall it hasn't seen.");

        for (var x = 0; x < MapSide; x++)
        {
            for (var y = 0; y < MapSide; y++)
            {
                explored.Tiles.Add(Tile(x, y));
            }
        }

        var seen = scene.Walk(start, goal, 1, steps, explored);
        Assert.AreEqual(GridPathOutcome.ReachedGoal, seen.Outcome);
        Assert.IsTrue(steps.Exists(step => step.X == 20 && step.Y is >= 30 and <= 32), "Through the gap.");
        AssertEveryStepIsOneTheWalkerMayTake(scene, start, steps, 1);
    }

    [TestMethod]
    public void LavaIsWalkedAround_UnlessItIsTheOnlyWay()
    {
        var scene = new Scene();
        for (var y = 5; y <= 15; y++)
        {
            scene.Floor(24, y, BuiltInTerrainIds.Lava);
        }

        var steps = new List<Vector3Int>();
        scene.Walk(Tile(10, 10), PathGoal.Covering(Tile(38, 10), Size(1)), 1, steps);
        Assert.IsFalse(steps.Exists(step => step.X == 24 && step.Y is >= 5 and <= 15), "Around the lava.");

        for (var y = 0; y < MapSide; y++)
        {
            if (y is < 5 or > 15)
            {
                scene.Wall(24, y);
            }
        }

        var result = scene.Walk(Tile(10, 10), PathGoal.Covering(Tile(38, 10), Size(1)), 1, steps);
        Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome);
        Assert.IsTrue(steps.Exists(step => step.X == 24), "Across the lava, the only way.");
    }

    [TestMethod]
    public void APathBendsToCrossHolyGround_WhenTheDetourIsShort_AndNotWhenItIsLong()
    {
        var near = new Scene();
        near.Floor(24, 11, BuiltInTerrainIds.HolyGround);
        var steps = new List<Vector3Int>();
        near.Walk(Tile(10, 10), PathGoal.Covering(Tile(38, 10), Size(1)), 1, steps);
        Assert.Contains(Tile(24, 11), steps, "One row aside.");

        var far = new Scene();
        far.Floor(24, 40, BuiltInTerrainIds.HolyGround);
        far.Walk(Tile(10, 10), PathGoal.Covering(Tile(38, 10), Size(1)), 1, steps);
        Assert.IsTrue(steps.TrueForAll(step => step.Y == 10), "Thirty rows aside: straight on.");
    }

    [TestMethod]
    public void ForceMove_GoesStraightThroughLavaAndPastHolyGround()
    {
        var scene = new Scene();
        for (var y = 0; y < MapSide; y++)
        {
            scene.Floor(24, y, BuiltInTerrainIds.Lava);
        }

        scene.Floor(17, 11, BuiltInTerrainIds.HolyGround);
        var steps = new List<Vector3Int>();

        var result = scene.Walk(Tile(10, 10), PathGoal.Covering(Tile(38, 10), Size(1)), 1, steps, forceMove: true);

        Assert.AreEqual(28f, result.Cost, 0.001f);
        Assert.IsTrue(steps.TrueForAll(step => step.Y == 10));
    }

    [TestMethod]
    public void TheAurasOfLavaAndHolyGround_ChangeWhatTilesAroundThemCost()
    {
        var scene = new Scene();
        scene.Floor(10, 10, BuiltInTerrainIds.Lava);
        scene.Floor(30, 30, BuiltInTerrainIds.HolyGround);
        scene.Build.Context.AuraField.EnsureBuilt();
        scene.Costs.PrepareForSearch(new GridPathArea(0, 0, MapSide, MapSide, Ground));
        var lava = TestContent.Terrain(BuiltInTerrainIds.Lava).PathCost;
        var lavaAura = TestContent.Aura(BuiltInAuraIds.Lava).PathCost;
        var holyGround = TestContent.Terrain(BuiltInTerrainIds.HolyGround).PathCost;
        var holyGroundAura = TestContent.Aura(BuiltInAuraIds.HolyGround).PathCost;

        Assert.AreEqual(lava * lavaAura, scene.Costs.CostOfTile(Tile(10, 10)), 0.0001f);
        Assert.AreEqual(lavaAura, scene.Costs.CostOfTile(Tile(12, 10)), 0.0001f);
        Assert.AreEqual(holyGround * holyGroundAura, scene.Costs.CostOfTile(Tile(30, 30)), 0.0001f);
        Assert.AreEqual(holyGroundAura, scene.Costs.CostOfTile(Tile(31, 31)), 0.0001f);
        Assert.AreEqual(PathCosts.Neutral, scene.Costs.CostOfTile(Tile(20, 20)));
        Assert.IsGreaterThan(PathCosts.Neutral, lava);
        Assert.IsLessThan(PathCosts.Neutral, holyGround);
    }

    [TestMethod]
    public void ATileTheWalkerHasNotSeen_CostsNeutral()
    {
        var scene = new Scene();
        scene.Floor(10, 10, BuiltInTerrainIds.Lava);
        scene.Build.Context.AuraField.EnsureBuilt();
        scene.Costs.PrepareForSearch(new GridPathArea(0, 0, MapSide, MapSide, Ground));
        var explored = new ExploredSet();

        var unseen = new PathRules(scene.World, Size(1), PathGoal.Covering(Tile(0, 0), Size(1)), explored, scene.Costs);
        Assert.AreEqual(PathCosts.Neutral, unseen.EntryCost(Tile(10, 10)));

        explored.Tiles.Add(Tile(10, 10));
        Assert.IsGreaterThan(PathCosts.Neutral, unseen.EntryCost(Tile(10, 10)));
    }

    [TestMethod]
    public void AFootprint_PaysForLavaUnderAnyOfItsTiles_AndGainsFromHolyGroundUnderAny()
    {
        var scene = new Scene();
        scene.Floor(12, 12, BuiltInTerrainIds.Lava);
        scene.Floor(32, 32, BuiltInTerrainIds.HolyGround);
        scene.Build.Context.AuraField.EnsureBuilt();
        scene.Costs.PrepareForSearch(new GridPathArea(0, 0, MapSide, MapSide, Ground));
        var rules = new PathRules(scene.World, Size(3), PathGoal.Covering(Tile(0, 0), Size(3)), explored: null, scene.Costs);

        Assert.AreEqual(scene.Costs.CostOfTile(Tile(12, 12)), rules.EntryCost(Tile(10, 10)), 0.0001f);
        Assert.AreEqual(System.Math.Max(PathCosts.Minimum, scene.Costs.CostOfTile(Tile(32, 32))), rules.EntryCost(Tile(30, 30)), 0.0001f);
    }

    [TestMethod]
    public void TheCheapestCost_IsTheSearchAreasOwn_SoHolyGroundElsewhereWeakensNoSearch()
    {
        var scene = new Scene();
        scene.Floor(40, 40, BuiltInTerrainIds.HolyGround);
        scene.Build.Context.AuraField.EnsureBuilt();

        scene.Costs.PrepareForSearch(new GridPathArea(0, 0, 20, 20, Ground));
        Assert.AreEqual(PathCosts.Neutral, scene.Costs.CheapestCost);

        scene.Costs.PrepareForSearch(new GridPathArea(30, 30, 18, 18, Ground));
        Assert.AreEqual(scene.Costs.CostOfTile(Tile(40, 40)), scene.Costs.CheapestCost, 0.0001f);
    }

    [TestMethod]
    public void NoTileCostsLessThanTheCheapestTheRulesDeclare()
    {
        var scene = new Scene();
        var random = new Random(3);
        for (var patch = 0; patch < 40; patch++)
        {
            scene.Floor(random.Next(MapSide), random.Next(MapSide), patch % 2 == 0 ? BuiltInTerrainIds.Lava : BuiltInTerrainIds.HolyGround);
        }

        scene.Build.Context.AuraField.EnsureBuilt();
        scene.Costs.PrepareForSearch(new GridPathArea(0, 0, MapSide, MapSide, Ground));
        var rules = new PathRules(scene.World, Size(1), PathGoal.Covering(Tile(0, 0), Size(1)), explored: null, scene.Costs);

        for (var x = 0; x < MapSide; x++)
        {
            for (var y = 0; y < MapSide; y++)
            {
                Assert.IsGreaterThanOrEqualTo(rules.CheapestEntryCost, rules.EntryCost(Tile(x, y)));
            }
        }
    }

    [TestMethod]
    public void ARangedAim_StopsAtItsRangeInSight_NeverBesideTheTarget()
    {
        var scene = new Scene();
        var target = Tile(30, 10);
        var ranges = new TargetRanges(MaximumRange: 6);
        var steps = new List<Vector3Int>();

        var result = scene.Walk(Tile(5, 10), PathGoal.AimingAt(target, target.Z, Size(1), ranges, LineOfSightRule.Required, scene.World), 1, steps);

        Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome);
        Assert.IsTrue(AimRule.IsAllowedFrom(ranges, LineOfSightRule.Required, result.End, Size(1), target, scene.World));
        Assert.AreEqual(6, GridDistance.ChebyshevDistance(result.End, Size(1), target, Size(1)), "It stops as soon as it is in range.");
    }

    [TestMethod]
    public void ARangedAim_WalksPastAWallUntilTheTargetIsInSight()
    {
        var scene = new Scene();
        var target = Tile(30, 20);
        for (var y = 14; y <= 26; y++)
        {
            scene.Wall(26, y);
        }

        var ranges = new TargetRanges(MaximumRange: 6);
        var steps = new List<Vector3Int>();
        var result = scene.Walk(Tile(15, 20), PathGoal.AimingAt(target, target.Z, Size(1), ranges, LineOfSightRule.Required, scene.World), 1, steps);

        Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome);
        Assert.IsTrue(LineOfSight.IsVisible(result.End, target, scene.World));
        Assert.IsTrue(ranges.IsInRangeBand(result.End, Size(1), target));
    }

    [TestMethod]
    public void AnAimWithAMinimumRange_WalksOutOfIt()
    {
        var scene = new Scene();
        var target = Tile(20, 20);
        var ranges = new TargetRanges(MaximumRange: 8, MinimumRange: 4);
        var steps = new List<Vector3Int>();

        var result = scene.Walk(Tile(21, 20), PathGoal.AimingAt(target, target.Z, Size(2), ranges, LineOfSightRule.NotRequired, scene.World), 2, steps);

        Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome);
        Assert.IsFalse(ranges.IsNearerThanMinimum(result.End, Size(2), target));
        Assert.IsTrue(ranges.IsInRangeBand(result.End, Size(2), target));
    }

    [TestMethod]
    public void TargetResolutionsAim_IsTheAimRule()
    {
        var scene = new Scene();
        scene.Wall(25, 20);
        var spec = TestContent.Action(Game.Modules.Actions.BuiltInActionIds.Fireball).Activator.Targeting;
        var caster = scene.Build.Factory.Spawn(Game.Blueprints.Races.Goblin.Id, 20, 20);
        Assert.IsTrue(scene.Build.EcsContext.ComponentManager.GetDirectPool<TransformComponent>().TryGetReadonly(caster, out var transform));

        for (var x = 0; x < MapSide; x++)
        {
            var tile = Tile(x, 20);
            Assert.AreEqual(
                scene.Build.Context.TargetResolution.IsAimable(caster, spec, tile),
                scene.Build.Context.TargetResolution.IsTargetableTile(caster, tile) && AimRule.IsAllowedFrom(spec.AimRanges, spec.AimLineOfSight, transform.Position, transform.Size, tile, scene.World),
                $"{tile}");
        }
    }

    [TestMethod]
    public void APathCostOutsideItsBounds_FailsTheTerrainAndTheAura()
    {
        var lava = TestContent.Terrain(BuiltInTerrainIds.Lava);
        var aura = TestContent.Aura(BuiltInAuraIds.Lava);

        Assert.IsEmpty(TerrainContentValidation.ProblemsOf(lava));
        Assert.IsEmpty(AuraContentValidation.ProblemsOf(aura));
        Assert.HasCount(1, TerrainContentValidation.ProblemsOf(lava with { PathCost = 0f }));
        Assert.HasCount(1, TerrainContentValidation.ProblemsOf(lava with { PathCost = PathCosts.Maximum + 1 }));
        Assert.HasCount(1, AuraContentValidation.ProblemsOf(aura with { PathCost = 0.1f }));
        Assert.HasCount(1, AuraContentValidation.ProblemsOf(aura with { PathCost = float.NaN }));
    }
}
