using Engine.Math;

namespace Engine.Tiles;

/// <summary>What a path search over the grid walks by: which steps may be taken, what entering a tile costs, and where the walk ends.</summary>
/// <remarks>
/// A node is a walker's position (a footprint's origin, for a walker larger than one tile); the rules decide what that
/// position may step to and whether it has arrived, so the search knows nothing of walls, creatures or terrain. A step's cost
/// is its length (1 straight, √2 diagonal) times the cost of the tile it enters, so every cost must be above zero, and none
/// may be below CheapestEntryCost. DistanceToGoal must never be more than the length of the shortest walk to a goal, and must
/// change by no more than a step's length from one tile to the next (the octile distance to a goal set does both), which is
/// what keeps the search exact.
/// </remarks>
public interface IGridPathRules
{
    /// <summary>Whether a walker at from may step to to, one of the eight tiles around it on the same layer.</summary>
    bool CanStep(Vector3Int from, Vector3Int to);

    /// <summary>What entering tile costs per tile of step length: 1 is neutral, more is avoided, less is sought. Always above zero.</summary>
    float EntryCost(Vector3Int tile);

    /// <summary>The least EntryCost any tile of the search can have, above zero: the heuristic is scaled by it.</summary>
    float CheapestEntryCost { get; }

    /// <summary>Whether a walker at tile has arrived.</summary>
    bool IsGoal(Vector3Int tile);

    /// <summary>The octile distance, in tiles, from tile to the nearest goal: never more than the length of the shortest walk there.</summary>
    float DistanceToGoal(Vector3Int tile);

    /// <summary>A tile toward the goal: among equally cheap paths, the search takes the one nearest the straight line from the start to it, so a walk on open ground keeps to that line rather than taking its diagonals all at once.</summary>
    Vector3Int StraightLineEnd { get; }
}
