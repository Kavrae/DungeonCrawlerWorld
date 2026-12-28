using Engine.Math;

namespace Engine.Tiles;

/// <summary>How a path search ended.</summary>
public enum GridPathOutcome : byte
{
    /// <summary>The path ends on a goal.</summary>
    ReachedGoal,

    /// <summary>No goal could be reached within the area and budget: the path ends on the tile nearest one, which may be the start (an empty path).</summary>
    StoppedShort,
}

/// <summary>What a path search found.</summary>
/// <param name="Outcome">Whether the path reaches a goal or stops at the nearest tile it could reach.</param>
/// <param name="End">The tile the path ends on: the start when the path is empty.</param>
/// <param name="Cost">The path's cost: each step's length times the cost of the tile it enters.</param>
/// <param name="NodesExpanded">How many tiles the search expanded.</param>
/// <param name="BudgetSpent">Whether the search stopped because it had expanded its whole node budget.</param>
public readonly record struct GridPathResult(GridPathOutcome Outcome, Vector3Int End, float Cost, int NodesExpanded, bool BudgetSpent);

/// <summary>A* over the tile grid: the cheapest walk from a start to the nearest goal, by the rules a caller gives it.</summary>
/// <remarks>
/// Steps go to the eight tiles around, a straight step costing 1 and a diagonal √2 times the entered tile's cost (IGridPathRules),
/// so with neutral costs a path's cost is how long it takes to walk. The heuristic is the rules' octile distance times their
/// cheapest entry cost, which never overstates, so the path found is the cheapest. Tiles are expanded by estimated total, then by
/// distance from the straight line from the start to the rules' StraightLineEnd, then the estimate to the goal, then tile order, so
/// the same search always gives the same path; of two equally cheap ways into a tile,
/// it keeps the one from the tile nearer that line. So on open ground a path
/// mixes its straight and diagonal steps along that line rather than taking every diagonal first.
///
/// A search reads only its area and expands at most NodeBudget tiles. When it reaches no goal it ends on the expanded tile
/// nearest one (by DistanceToGoal, then the cheaper walk, then tile order), so a goal that can't be reached gives a walk
/// toward it rather than nothing.
///
/// One instance keeps its node store and heap between searches, growing them only for a larger area, so a warm search
/// allocates nothing. It is not thread-safe: a thread searches with its own instance.
/// </remarks>
public sealed class GridPathSearch(int nodeBudget)
{
    /// <summary>A diagonal step's length: √2, the ground it covers against a straight one.</summary>
    public const float DiagonalStepLength = 1.41421356f;

    /// <summary>How near two costs from the start are to count as equal: a path of the same steps in another order sums them in another order.</summary>
    private const float EqualCostTolerance = 1e-4f;

    /// <summary>How finely estimated totals are told apart in the heap: steps of 1/1024 of a tile.</summary>
    private const float EstimateKeyScale = 1024f;

    private static readonly (int X, int Y)[] StepOffsets =
    [
        (0, -1), (1, 0), (0, 1), (-1, 0),
        (1, -1), (1, 1), (-1, 1), (-1, -1),
    ];

    private struct NodeRecord
    {
        public float CostFromStart;
        public int ParentIndex;
        public uint ReachedGeneration;
        public uint ClosedGeneration;
    }

    /// <summary>A tile waiting to be expanded: its estimated total in steps of 1/EstimateKeyScale, so totals that differ only by the order a sum was taken in are equal, then its distance from the straight line, its estimate to the goal and its index.</summary>
    private readonly record struct HeapEntry(long EstimatedTotalKey, long DistanceFromLine, float EstimateToGoal, int Index);

    private NodeRecord[] _nodes = [];
    private HeapEntry[] _heap = new HeapEntry[64];
    private int _heapCount;
    private uint _generation;
    private Vector3Int _lineStart;
    private int _lineDeltaX;
    private int _lineDeltaY;

    /// <summary>The most tiles one search expands before it stops at the nearest tile found.</summary>
    public int NodeBudget { get; } = nodeBudget > 0 ? nodeBudget : throw new ArgumentOutOfRangeException(nameof(nodeBudget));

    /// <summary>Finds the cheapest walk from start to a goal inside area, writing its steps -- every tile after start, in order -- into steps.</summary>
    /// <remarks>A start outside area, or one that is already a goal, gives an empty path.</remarks>
    public GridPathResult Search<TRules>(ref TRules rules, Vector3Int start, GridPathArea area, List<Vector3Int> steps)
        where TRules : struct, IGridPathRules
    {
        steps.Clear();
        if (!area.Contains(start))
        {
            return new GridPathResult(GridPathOutcome.StoppedShort, start, 0f, 0, false);
        }

        if (rules.IsGoal(start))
        {
            return new GridPathResult(GridPathOutcome.ReachedGoal, start, 0f, 0, false);
        }

        BeginSearch(area.TileCount);
        var lineEnd = rules.StraightLineEnd;
        _lineStart = start;
        _lineDeltaX = lineEnd.X - start.X;
        _lineDeltaY = lineEnd.Y - start.Y;

        var heuristicScale = rules.CheapestEntryCost;
        var startIndex = IndexOf(area, start);
        var startEstimate = rules.DistanceToGoal(start) * heuristicScale;
        Reach(startIndex, 0f, -1);
        Push(Entry(startEstimate, startEstimate, startIndex, start));

        var nearestIndex = startIndex;
        var nearestDistance = rules.DistanceToGoal(start);
        var nodesExpanded = 0;
        var budgetSpent = false;

        while (_heapCount > 0)
        {
            var current = Pop();
            ref var currentNode = ref _nodes[current.Index];
            if (currentNode.ClosedGeneration == _generation)
            {
                continue;
            }

            if (nodesExpanded == NodeBudget)
            {
                budgetSpent = true;
                break;
            }

            currentNode.ClosedGeneration = _generation;
            nodesExpanded++;
            var currentTile = TileAt(area, current.Index);

            if (rules.IsGoal(currentTile))
            {
                var goalCost = currentNode.CostFromStart;
                WriteSteps(area, current.Index, steps);
                return new GridPathResult(GridPathOutcome.ReachedGoal, currentTile, goalCost, nodesExpanded, false);
            }

            var currentDistance = rules.DistanceToGoal(currentTile);
            if (IsNearer(currentDistance, currentNode.CostFromStart, current.Index, nearestDistance, _nodes[nearestIndex].CostFromStart, nearestIndex))
            {
                nearestDistance = currentDistance;
                nearestIndex = current.Index;
            }

            ExpandNeighbours(ref rules, area, currentTile, current.Index, currentNode.CostFromStart, heuristicScale);
        }

        WriteSteps(area, nearestIndex, steps);
        return new GridPathResult(GridPathOutcome.StoppedShort, TileAt(area, nearestIndex), _nodes[nearestIndex].CostFromStart, nodesExpanded, budgetSpent);
    }

    private void ExpandNeighbours<TRules>(ref TRules rules, GridPathArea area, Vector3Int currentTile, int currentIndex, float currentCost, float heuristicScale)
        where TRules : struct, IGridPathRules
    {
        for (var offsetIndex = 0; offsetIndex < StepOffsets.Length; offsetIndex++)
        {
            var (offsetX, offsetY) = StepOffsets[offsetIndex];
            var neighbourTile = new Vector3Int(currentTile.X + offsetX, currentTile.Y + offsetY, currentTile.Z);
            if (!area.Contains(neighbourTile))
            {
                continue;
            }

            var neighbourIndex = IndexOf(area, neighbourTile);
            ref var neighbourNode = ref _nodes[neighbourIndex];
            if (neighbourNode.ClosedGeneration == _generation || !rules.CanStep(currentTile, neighbourTile))
            {
                continue;
            }

            var stepLength = offsetX != 0 && offsetY != 0 ? DiagonalStepLength : 1f;
            var neighbourCost = currentCost + (stepLength * rules.EntryCost(neighbourTile));
            if (neighbourNode.ReachedGeneration == _generation)
            {
                if (neighbourCost > neighbourNode.CostFromStart + EqualCostTolerance)
                {
                    continue;
                }

                if (neighbourCost >= neighbourNode.CostFromStart - EqualCostTolerance)
                {
                    if (DistanceFromStraightLine(currentTile) < DistanceFromStraightLine(TileAt(area, neighbourNode.ParentIndex)))
                    {
                        neighbourNode.ParentIndex = currentIndex;
                    }

                    continue;
                }
            }

            Reach(neighbourIndex, neighbourCost, currentIndex);
            var estimateToGoal = rules.DistanceToGoal(neighbourTile) * heuristicScale;
            Push(Entry(neighbourCost + estimateToGoal, estimateToGoal, neighbourIndex, neighbourTile));
        }
    }

    /// <summary>How far tile lies from the straight line from the search's start to its StraightLineEnd, scaled by the line's length: only ever compared with another tile's.</summary>
    private long DistanceFromStraightLine(Vector3Int tile) =>
        System.Math.Abs(((long)(tile.X - _lineStart.X) * _lineDeltaY) - ((long)(tile.Y - _lineStart.Y) * _lineDeltaX));

    private static bool IsNearer(float distance, float cost, int index, float nearestDistance, float nearestCost, int nearestIndex)
    {
        if (distance != nearestDistance)
        {
            return distance < nearestDistance;
        }

        if (cost != nearestCost)
        {
            return cost < nearestCost;
        }

        return index < nearestIndex;
    }

    private void BeginSearch(int tileCount)
    {
        if (_nodes.Length < tileCount)
        {
            _nodes = new NodeRecord[System.Math.Max(tileCount, _nodes.Length * 2)];
            _generation = 0;
        }

        _generation++;
        if (_generation == 0)
        {
            Array.Clear(_nodes);
            _generation = 1;
        }

        _heapCount = 0;
    }

    private void Reach(int index, float costFromStart, int parentIndex)
    {
        ref var node = ref _nodes[index];
        node.CostFromStart = costFromStart;
        node.ParentIndex = parentIndex;
        node.ReachedGeneration = _generation;
    }

    private void WriteSteps(GridPathArea area, int endIndex, List<Vector3Int> steps)
    {
        for (var index = endIndex; _nodes[index].ParentIndex >= 0; index = _nodes[index].ParentIndex)
        {
            steps.Add(TileAt(area, index));
        }

        steps.Reverse();
    }

    private static int IndexOf(GridPathArea area, Vector3Int tile) => ((tile.Y - area.MinY) * area.Width) + (tile.X - area.MinX);

    private static Vector3Int TileAt(GridPathArea area, int index) =>
        new(area.MinX + (index % area.Width), area.MinY + (index / area.Width), area.Layer);

    private HeapEntry Entry(float estimatedTotal, float estimateToGoal, int index, Vector3Int tile) =>
        new((long)MathF.Round(estimatedTotal * EstimateKeyScale), DistanceFromStraightLine(tile), estimateToGoal, index);

    private static bool Precedes(in HeapEntry first, in HeapEntry second)
    {
        if (first.EstimatedTotalKey != second.EstimatedTotalKey)
        {
            return first.EstimatedTotalKey < second.EstimatedTotalKey;
        }

        if (first.DistanceFromLine != second.DistanceFromLine)
        {
            return first.DistanceFromLine < second.DistanceFromLine;
        }

        if (first.EstimateToGoal != second.EstimateToGoal)
        {
            return first.EstimateToGoal < second.EstimateToGoal;
        }

        return first.Index < second.Index;
    }

    private void Push(HeapEntry entry)
    {
        if (_heapCount == _heap.Length)
        {
            Array.Resize(ref _heap, _heap.Length * 2);
        }

        var position = _heapCount++;
        while (position > 0)
        {
            var parentPosition = (position - 1) >> 1;
            if (!Precedes(entry, _heap[parentPosition]))
            {
                break;
            }

            _heap[position] = _heap[parentPosition];
            position = parentPosition;
        }

        _heap[position] = entry;
    }

    private HeapEntry Pop()
    {
        var top = _heap[0];
        var last = _heap[--_heapCount];
        var position = 0;
        while (true)
        {
            var childPosition = (position * 2) + 1;
            if (childPosition >= _heapCount)
            {
                break;
            }

            if (childPosition + 1 < _heapCount && Precedes(_heap[childPosition + 1], _heap[childPosition]))
            {
                childPosition++;
            }

            if (!Precedes(_heap[childPosition], last))
            {
                break;
            }

            _heap[position] = _heap[childPosition];
            position = childPosition;
        }

        _heap[position] = last;
        return top;
    }
}
