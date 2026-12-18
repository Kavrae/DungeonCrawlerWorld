using Engine.Math;
using Engine.Tiles;

namespace Tests.EngineTests.Math;

[TestClass]
public sealed class GridPathSearchTests
{
    private const int NodeBudget = 4096;

    private struct FootprintRules(HashSet<(int X, int Y)> walls, Vector2Byte size, Vector3Int goalTile, Dictionary<(int X, int Y), float> costs, float cheapestEntryCost) : IGridPathRules
    {
        public readonly bool CanStep(Vector3Int from, Vector3Int to)
        {
            if (!CanOccupy(to))
            {
                return false;
            }

            if (from.X == to.X || from.Y == to.Y)
            {
                return true;
            }

            return CanOccupy(new Vector3Int(to.X, from.Y, from.Z)) || CanOccupy(new Vector3Int(from.X, to.Y, from.Z));
        }

        public readonly float EntryCost(Vector3Int tile) => costs.TryGetValue((tile.X, tile.Y), out var cost) ? cost : 1f;

        public readonly float CheapestEntryCost => cheapestEntryCost;

        public readonly bool IsGoal(Vector3Int tile) =>
            goalTile.X >= tile.X && goalTile.X < tile.X + size.X && goalTile.Y >= tile.Y && goalTile.Y < tile.Y + size.Y;

        public readonly float DistanceToGoal(Vector3Int tile) => GridDistance.OctileDistance(tile, NearestGoalOrigin(tile));

        public readonly Vector3Int StraightLineEnd => goalTile;

        public readonly bool CanOccupy(Vector3Int origin)
        {
            for (var x = origin.X; x < origin.X + size.X; x++)
            {
                for (var y = origin.Y; y < origin.Y + size.Y; y++)
                {
                    if (walls.Contains((x, y)))
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private readonly Vector3Int NearestGoalOrigin(Vector3Int tile) => new(
            System.Math.Clamp(tile.X, goalTile.X - size.X + 1, goalTile.X),
            System.Math.Clamp(tile.Y, goalTile.Y - size.Y + 1, goalTile.Y),
            tile.Z);
    }

    private static Vector3Int Tile(int x, int y) => new(x, y, 0);

    private static Vector2Byte Size(int side) => new((byte)side, (byte)side);

    private static FootprintRules Rules(HashSet<(int X, int Y)> walls, int side, Vector3Int goal, Dictionary<(int X, int Y), float>? costs = null, float cheapest = 1f) =>
        new(walls, Size(side), goal, costs ?? [], cheapest);

    private static HashSet<(int X, int Y)> RandomWalls(int seed, GridPathArea area, double density, Vector3Int keepOpenAround, int keepOpenSide)
    {
        var random = new Random(seed);
        var walls = new HashSet<(int X, int Y)>();
        for (var x = area.MinX; x < area.MinX + area.Width; x++)
        {
            for (var y = area.MinY; y < area.MinY + area.Height; y++)
            {
                var keptOpen = x >= keepOpenAround.X && x < keepOpenAround.X + keepOpenSide && y >= keepOpenAround.Y && y < keepOpenAround.Y + keepOpenSide;
                if (!keptOpen && random.NextDouble() < density)
                {
                    walls.Add((x, y));
                }
            }
        }

        return walls;
    }

    private static float CheapestCostByDijkstra(ref FootprintRules rules, Vector3Int start, GridPathArea area)
    {
        var best = new Dictionary<Vector3Int, float> { [start] = 0f };
        var queue = new PriorityQueue<Vector3Int, float>();
        queue.Enqueue(start, 0f);
        while (queue.TryDequeue(out var tile, out var cost))
        {
            if (cost > best[tile])
            {
                continue;
            }

            if (rules.IsGoal(tile))
            {
                return cost;
            }

            for (var offsetX = -1; offsetX <= 1; offsetX++)
            {
                for (var offsetY = -1; offsetY <= 1; offsetY++)
                {
                    var next = new Vector3Int(tile.X + offsetX, tile.Y + offsetY, tile.Z);
                    if (next == tile || !area.Contains(next) || !rules.CanStep(tile, next))
                    {
                        continue;
                    }

                    var length = offsetX != 0 && offsetY != 0 ? GridPathSearch.DiagonalStepLength : 1f;
                    var nextCost = cost + (length * rules.EntryCost(next));
                    if (!best.TryGetValue(next, out var known) || nextCost < known)
                    {
                        best[next] = nextCost;
                        queue.Enqueue(next, nextCost);
                    }
                }
            }
        }

        return float.PositiveInfinity;
    }

    private static float WalkCost(ref FootprintRules rules, Vector3Int start, List<Vector3Int> steps)
    {
        var cost = 0f;
        var from = start;
        foreach (var step in steps)
        {
            Assert.IsTrue(System.Math.Abs(step.X - from.X) <= 1 && System.Math.Abs(step.Y - from.Y) <= 1 && step != from, $"{from} to {step} is not one step");
            Assert.IsTrue(rules.CanStep(from, step), $"{from} to {step} breaks the step rule");
            cost += (from.X != step.X && from.Y != step.Y ? GridPathSearch.DiagonalStepLength : 1f) * rules.EntryCost(step);
            from = step;
        }

        return cost;
    }

    [TestMethod]
    [DataRow(10, 3)]
    [DataRow(3, 10)]
    [DataRow(-12, 5)]
    [DataRow(17, -16)]
    [DataRow(-20, -1)]
    public void OnOpenGround_ThePathKeepsWithinATileOfTheStraightLine_AtTheCheapestCost(int goalX, int goalY)
    {
        var start = Tile(0, 0);
        var goal = Tile(goalX, goalY);
        var rules = Rules([], 1, goal);
        var area = GridPathArea.Around(start, goal, 4);
        var steps = new List<Vector3Int>();

        var result = new GridPathSearch(4096).Search(ref rules, start, area, steps);

        Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome);
        Assert.AreEqual(GridDistance.OctileDistance(start, goal), WalkCost(ref rules, start, steps), 1e-3f);
        var lineLength = System.Math.Sqrt((goalX * goalX) + (goalY * goalY));
        foreach (var step in steps)
        {
            var distanceFromLine = System.Math.Abs((step.X * goalY) - (step.Y * goalX)) / lineLength;
            Assert.IsLessThanOrEqualTo(1.0, distanceFromLine, $"{step} strays {distanceFromLine:0.00} tiles from the straight line to {goal}.");
        }
    }

    [TestMethod]
    [DataRow(1, 1, 0.2)]
    [DataRow(1, 2, 0.35)]
    [DataRow(2, 3, 0.15)]
    [DataRow(2, 4, 0.25)]
    [DataRow(3, 5, 0.1)]
    [DataRow(3, 6, 0.2)]
    [DataRow(5, 7, 0.08)]
    public void FindsTheCheapestWalk_AsDijkstraDoes_AndEveryStepKeepsTheRule(int side, int seed, double density)
    {
        var area = new GridPathArea(-20, -20, 41, 41, 0);
        var search = new GridPathSearch(NodeBudget);
        var steps = new List<Vector3Int>();
        var random = new Random(seed * 101);

        for (var trial = 0; trial < 20; trial++)
        {
            var start = Tile(random.Next(-18, 18 - side), random.Next(-18, 18 - side));
            var goal = Tile(random.Next(-18, 18), random.Next(-18, 18));
            var walls = RandomWalls((seed * 1000) + trial, area, density, start, side);
            var rules = Rules(walls, side, goal);

            var result = search.Search(ref rules, start, area, steps);
            var dijkstra = CheapestCostByDijkstra(ref rules, start, area);

            var walked = WalkCost(ref rules, start, steps);
            Assert.AreEqual(result.Cost, walked, 0.001f);
            if (float.IsPositiveInfinity(dijkstra))
            {
                Assert.AreEqual(GridPathOutcome.StoppedShort, result.Outcome);
                continue;
            }

            Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome, $"trial {trial}");
            Assert.IsTrue(rules.IsGoal(result.End));
            Assert.AreEqual(dijkstra, result.Cost, 0.001f, $"trial {trial}");
        }
    }

    [TestMethod]
    [DataRow(1, 11)]
    [DataRow(2, 12)]
    [DataRow(3, 13)]
    public void FindsTheCheapestWalk_WithCostsAboveAndBelowNeutral(int side, int seed)
    {
        var area = new GridPathArea(-15, -15, 31, 31, 0);
        var search = new GridPathSearch(NodeBudget);
        var steps = new List<Vector3Int>();
        var random = new Random(seed);
        float[] choices = [0.25f, 0.5f, 2f, 4f, 8f];

        for (var trial = 0; trial < 20; trial++)
        {
            var start = Tile(random.Next(-13, 13 - side), random.Next(-13, 13 - side));
            var goal = Tile(random.Next(-13, 13), random.Next(-13, 13));
            var walls = RandomWalls((seed * 1000) + trial, area, 0.12, start, side);
            var costs = new Dictionary<(int X, int Y), float>();
            for (var tile = 0; tile < 200; tile++)
            {
                costs[(random.Next(-15, 16), random.Next(-15, 16))] = choices[random.Next(choices.Length)];
            }

            var rules = Rules(walls, side, goal, costs, cheapest: 0.25f);
            var result = search.Search(ref rules, start, area, steps);
            var dijkstra = CheapestCostByDijkstra(ref rules, start, area);

            Assert.AreEqual(result.Cost, WalkCost(ref rules, start, steps), 0.001f);
            if (!float.IsPositiveInfinity(dijkstra))
            {
                Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome, $"trial {trial}");
                Assert.AreEqual(dijkstra, result.Cost, 0.001f, $"trial {trial}");
            }
        }
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(5)]
    public void AFootprintPassesAGapAsWideAsItself_AndNotOneTileNarrower(int side)
    {
        var area = new GridPathArea(-10, -10, 21 + side, 21 + side, 0);
        var search = new GridPathSearch(NodeBudget);
        var steps = new List<Vector3Int>();
        var start = Tile(-8, -side / 2);
        var goal = Tile(8 + side - 1, 0);

        foreach (var gapWidth in new[] { side - 1, side })
        {
            var walls = new HashSet<(int X, int Y)>();
            for (var y = area.MinY; y < area.MinY + area.Height; y++)
            {
                if (y < 0 || y >= gapWidth)
                {
                    walls.Add((0, y));
                }
            }

            var rules = Rules(walls, side, goal);
            var result = search.Search(ref rules, start, area, steps);

            Assert.AreEqual(gapWidth >= side ? GridPathOutcome.ReachedGoal : GridPathOutcome.StoppedShort, result.Outcome, $"gap {gapWidth}");
            WalkCost(ref rules, start, steps);
        }
    }

    [TestMethod]
    public void NeverStepsDiagonallyBetweenTwoWallsTouchingAtTheirCorners()
    {
        var steps = new List<Vector3Int>();
        var oneFlankOpen = Rules([(1, 0)], 1, Tile(1, 1));
        var flankResult = new GridPathSearch(NodeBudget).Search(ref oneFlankOpen, Tile(0, 0), new GridPathArea(0, 0, 2, 2, 0), steps);

        Assert.AreEqual(GridPathOutcome.ReachedGoal, flankResult.Outcome);
        CollectionAssert.AreEqual(new[] { Tile(1, 1) }, steps);

        var cornered = new HashSet<(int X, int Y)> { (1, 0), (0, 1) };
        var cornerRules = Rules(cornered, 1, Tile(1, 1));
        var cornerResult = new GridPathSearch(NodeBudget).Search(ref cornerRules, Tile(0, 0), new GridPathArea(0, 0, 2, 2, 0), steps);

        Assert.AreEqual(GridPathOutcome.StoppedShort, cornerResult.Outcome);
        Assert.AreEqual(0, steps.Count);
    }

    [TestMethod]
    public void AGoalThatCannotBeReached_GivesTheWalkToTheNearestTile()
    {
        var walls = new HashSet<(int X, int Y)>();
        for (var x = 4; x <= 8; x++)
        {
            for (var y = -2; y <= 2; y++)
            {
                if (x == 4 || x == 8 || y == -2 || y == 2)
                {
                    walls.Add((x, y));
                }
            }
        }

        var area = new GridPathArea(-10, -10, 21, 21, 0);
        var rules = Rules(walls, 1, Tile(6, 0));
        var steps = new List<Vector3Int>();

        var result = new GridPathSearch(NodeBudget).Search(ref rules, Tile(-5, 0), area, steps);

        Assert.AreEqual(GridPathOutcome.StoppedShort, result.Outcome);
        Assert.IsFalse(result.BudgetSpent);
        Assert.AreEqual(Tile(3, 0), result.End);
        Assert.AreEqual(result.End, steps[^1]);
        Assert.AreEqual(8f, result.Cost, 0.001f);
    }

    [TestMethod]
    public void AStartAlreadyNearestTheGoal_GivesAnEmptyWalk()
    {
        var walls = new HashSet<(int X, int Y)> { (1, -1), (1, 0), (1, 1), (0, -1), (0, 1), (-1, -1), (-1, 0), (-1, 1) };
        var rules = Rules(walls, 1, Tile(5, 0));
        var steps = new List<Vector3Int> { Tile(9, 9) };

        var result = new GridPathSearch(NodeBudget).Search(ref rules, Tile(0, 0), new GridPathArea(-10, -10, 21, 21, 0), steps);

        Assert.AreEqual(GridPathOutcome.StoppedShort, result.Outcome);
        Assert.AreEqual(Tile(0, 0), result.End);
        Assert.AreEqual(0, steps.Count);
    }

    [TestMethod]
    public void AStartOnAGoal_ReachesItWithNoSteps()
    {
        var rules = Rules([], 3, Tile(2, 2));

        var result = new GridPathSearch(NodeBudget).Search(ref rules, Tile(0, 0), new GridPathArea(-5, -5, 11, 11, 0), new List<Vector3Int>());

        Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome);
        Assert.AreEqual(0, result.NodesExpanded);
    }

    [TestMethod]
    public void TheSameSearch_GivesTheSamePath_InAnyInstanceAndAfterOtherSearches()
    {
        var area = new GridPathArea(-20, -20, 41, 41, 0);
        var walls = RandomWalls(42, area, 0.2, Tile(-15, -15), 2);
        var rules = Rules(walls, 2, Tile(15, 12));
        var first = new List<Vector3Int>();
        var second = new List<Vector3Int>();
        var reused = new GridPathSearch(NodeBudget);

        reused.Search(ref rules, Tile(-15, -15), area, first);
        var otherRules = Rules([], 1, Tile(3, 3));
        reused.Search(ref otherRules, Tile(-3, -3), area, second);
        reused.Search(ref rules, Tile(-15, -15), area, second);
        var fresh = new List<Vector3Int>();
        new GridPathSearch(NodeBudget).Search(ref rules, Tile(-15, -15), area, fresh);

        CollectionAssert.AreEqual(first, second);
        CollectionAssert.AreEqual(first, fresh);
    }

    [TestMethod]
    public void ASpentBudget_StopsAtTheNearestTileExpanded()
    {
        var area = new GridPathArea(-40, -40, 81, 81, 0);
        var walls = new HashSet<(int X, int Y)>();
        for (var y = -30; y <= 30; y++)
        {
            walls.Add((5, y));
        }

        var rules = Rules(walls, 1, Tile(20, 0));
        var steps = new List<Vector3Int>();

        var result = new GridPathSearch(50).Search(ref rules, Tile(0, 0), area, steps);

        Assert.AreEqual(GridPathOutcome.StoppedShort, result.Outcome);
        Assert.IsTrue(result.BudgetSpent);
        Assert.AreEqual(50, result.NodesExpanded);
        Assert.AreEqual(Tile(4, 0), result.End);
        WalkCost(ref rules, Tile(0, 0), steps);
    }

    [TestMethod]
    public void NeverLeavesItsArea_AndAGoalOutsideItStopsShort()
    {
        var area = new GridPathArea(-5, -5, 11, 11, 0);
        var rules = Rules([], 1, Tile(20, 0));
        var steps = new List<Vector3Int>();

        var result = new GridPathSearch(NodeBudget).Search(ref rules, Tile(0, 0), area, steps);

        Assert.AreEqual(GridPathOutcome.StoppedShort, result.Outcome);
        Assert.AreEqual(Tile(5, 0), result.End);
        Assert.IsTrue(steps.TrueForAll(area.Contains));
    }

    [TestMethod]
    public void ACheapTile_PullsThePathAside_OnlyWhileTheDetourPays()
    {
        var area = new GridPathArea(-10, -10, 21, 21, 0);
        var steps = new List<Vector3Int>();
        var search = new GridPathSearch(NodeBudget);

        var nearbyShrine = new Dictionary<(int X, int Y), float> { [(0, 1)] = 0.25f, [(1, 1)] = 0.25f, [(-1, 1)] = 0.25f };
        var nearbyRules = Rules([], 1, Tile(5, 0), nearbyShrine, cheapest: 0.25f);
        search.Search(ref nearbyRules, Tile(-5, 0), area, steps);
        Assert.IsTrue(steps.Contains(Tile(0, 1)), "a shrine one row aside is crossed");

        var farShrine = new Dictionary<(int X, int Y), float> { [(0, 8)] = 0.25f };
        var farRules = Rules([], 1, Tile(5, 0), farShrine, cheapest: 0.25f);
        search.Search(ref farRules, Tile(-5, 0), area, steps);
        Assert.IsFalse(steps.Contains(Tile(0, 8)), "a shrine eight rows aside is not");
        Assert.IsTrue(steps.TrueForAll(step => step.Y == 0));
    }

    [TestMethod]
    public void ADearTile_IsWalkedAround_UnlessItIsTheOnlyWay()
    {
        var area = new GridPathArea(-10, -10, 21, 21, 0);
        var steps = new List<Vector3Int>();
        var lava = new Dictionary<(int X, int Y), float> { [(0, -1)] = 8f, [(0, 0)] = 8f, [(0, 1)] = 8f };

        var openRules = Rules([], 1, Tile(5, 0), lava);
        new GridPathSearch(NodeBudget).Search(ref openRules, Tile(-5, 0), area, steps);
        Assert.IsFalse(steps.Exists(step => lava.ContainsKey((step.X, step.Y))));

        var corridor = new HashSet<(int X, int Y)>();
        for (var x = -10; x <= 10; x++)
        {
            corridor.Add((x, -2));
            corridor.Add((x, 2));
        }

        var corridorRules = Rules(corridor, 1, Tile(5, 0), lava);
        var result = new GridPathSearch(NodeBudget).Search(ref corridorRules, Tile(-5, 0), area, steps);
        Assert.AreEqual(GridPathOutcome.ReachedGoal, result.Outcome);
        Assert.IsTrue(steps.Exists(step => lava.ContainsKey((step.X, step.Y))));
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    public void Searching_AllocatesNothing_OnceWarm(int side)
    {
        var area = new GridPathArea(-40, -40, 81, 81, 0);
        var walls = RandomWalls(7, area, 0.15, Tile(-35, -35), side);
        var rules = Rules(walls, side, Tile(35, 30));
        var steps = new List<Vector3Int>(512);
        var search = new GridPathSearch(NodeBudget);
        search.Search(ref rules, Tile(-35, -35), area, steps);

        var before = GC.GetAllocatedBytesForCurrentThread();
        search.Search(ref rules, Tile(-35, -35), area, steps);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
    }
}
