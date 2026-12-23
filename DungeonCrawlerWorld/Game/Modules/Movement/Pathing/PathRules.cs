using Engine.Math;
using Engine.Tiles;
using Game.World;

namespace Game.Modules.Movement.Pathing;

/// <summary>The game's rules for a path search: the step rule over walls, what a footprint pays to enter tiles, and where the walk ends.</summary>
/// <remarks>
/// <para>
/// A step is allowed exactly when MovementCandidates.CanStep allows a non-Blocking walker of this size, as far as the
/// walker knows: a tile it hasn't explored is assumed open (PLAN-pathfinding-and-click-to-move.md, Decision 9), and a
/// tile off the map, unloaded included, is closed. A Blocking entity that can't move (a shrine, a fixture) on an explored
/// tile is a wall (PathFixtures); creatures are not, and the walk deals with them as it meets them (Decision 8). Only the tiles a step enters are read: the footprint it leaves was open when it was entered.
/// </para>
/// <para>
/// What a footprint pays to enter (Decision 4) is the costliest of its tiles when any costs more than neutral, else the
/// cheapest, so a large walker pays for lava under any of its tiles, as its contacts hit per tile, and gains from Holy
/// Ground under any. Unexplored tiles are neutral. Force Move pays nothing anywhere: every tile is neutral (Decision 11).
/// </para>
/// </remarks>
public readonly struct PathRules : IGridPathRules
{
    private readonly Game.World.World _world;
    private readonly Vector2Byte _size;
    private readonly PathGoal _goal;
    private readonly IExploredTiles? _explored;
    private readonly PathCostReader? _costs;
    private readonly PathCreatureWalls _creatureWalls;
    private readonly PathFixtures _fixtures;

    private static readonly Vector2Byte SingleTile = new(1, 1);

    /// <summary>Rules for a walker of size, seeing only the tiles explored holds (null: every tile), paying what costs reads (null: Force Move, every tile neutral), and treating creatureWalls' creatures and fixtures' entities as walls.</summary>
    /// <remarks>Call costs.PrepareForSearch with the search's area before searching with these rules.</remarks>
    public PathRules(Game.World.World world, Vector2Byte size, PathGoal goal, IExploredTiles? explored, PathCostReader? costs, PathCreatureWalls creatureWalls = default, PathFixtures fixtures = default)
    {
        _creatureWalls = creatureWalls;
        _fixtures = fixtures;
        _world = world;
        _size = size;
        _goal = goal;
        _explored = explored;
        _costs = costs;
    }

    public float CheapestEntryCost => _costs?.CheapestCost ?? PathCosts.Neutral;

    public bool CanStep(Vector3Int from, Vector3Int to)
    {
        if (!CanEnter(from, to))
        {
            return false;
        }

        if (from.X == to.X || from.Y == to.Y)
        {
            return true;
        }

        return CanEnter(from, new Vector3Int(to.X, from.Y, from.Z)) || CanEnter(from, new Vector3Int(from.X, to.Y, from.Z));
    }

    public float EntryCost(Vector3Int tile)
    {
        if (_costs is null)
        {
            return PathCosts.Neutral;
        }

        var costliest = PathCosts.Neutral;
        var cheapest = PathCosts.Neutral;
        for (var x = tile.X; x < tile.X + _size.X; x++)
        {
            for (var y = tile.Y; y < tile.Y + _size.Y; y++)
            {
                var cell = new Vector3Int(x, y, tile.Z);
                if (_explored is not null && !_explored.IsExplored(cell))
                {
                    continue;
                }

                var cost = _costs.CostOfTile(cell);
                costliest = System.Math.Max(costliest, cost);
                cheapest = System.Math.Min(cheapest, cost);
            }
        }

        return System.Math.Max(PathCosts.Minimum, costliest > PathCosts.Neutral ? costliest : cheapest);
    }

    public bool IsGoal(Vector3Int tile) => _goal.IsReachedFrom(tile);

    public float DistanceToGoal(Vector3Int tile) => _goal.DistanceFrom(tile);

    public Vector3Int StraightLineEnd => _goal.AnchorTile;

    /// <summary>Whether the footprint at from may move to to as far as its newly covered tiles go: each on the map and, if known, open.</summary>
    private bool CanEnter(Vector3Int from, Vector3Int to)
    {
        for (var x = to.X; x < to.X + _size.X; x++)
        {
            var insideFromColumn = x >= from.X && x < from.X + _size.X;
            for (var y = to.Y; y < to.Y + _size.Y; y++)
            {
                if (insideFromColumn && y >= from.Y && y < from.Y + _size.Y)
                {
                    continue;
                }

                if (IsClosed(new Vector3Int(x, y, to.Z)))
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Whether no walk can ever enter cell, as far as the walker knows: it is off the map, or explored (null: every tile is) and a wall or a fixture. A creature can move, so it doesn't count.</summary>
    public static bool IsKnownBlocked(Game.World.World world, IExploredTiles? explored, PathFixtures fixtures, Vector3Int cell) =>
        !world.IsOnMap(cell) ||
        ((explored is null || explored.IsExplored(cell)) && (world.IsCellBlocked(cell) || fixtures.IsFixtureAt(world, cell)));

    private bool IsClosed(Vector3Int cell)
    {
        if (IsKnownBlocked(_world, _explored, _fixtures, cell))
        {
            return true;
        }

        return _creatureWalls.Radius > 0 &&
            GridDistance.ChebyshevDistance(_creatureWalls.Origin, _size, cell, SingleTile) <= _creatureWalls.Radius &&
            _world.GetEntityIdAt(cell) is var occupantEntityId && occupantEntityId != -1 && occupantEntityId != _creatureWalls.WalkerEntityId;
    }
}

/// <summary>Blocking creatures a path treats as walls: those within Radius tiles of the walker's footprint at Origin, other than the walker itself.</summary>
/// <remarks>Only near ones: a creature further off will have moved by the time the walker gets there (PLAN-pathfinding-and-click-to-move.md, Decision 8). The default counts none.</remarks>
public readonly record struct PathCreatureWalls(int WalkerEntityId, Vector3Int Origin, int Radius);

/// <summary>Blocking entities a path treats as walls wherever they are known: fixtures (PathFixtureChanges.IsFixture: they can't move), other than the walker.</summary>
/// <remarks>A shrine or a fixture stays where it stands, so the search goes around it rather than meeting it (PLAN-pathfinding-and-click-to-move.md, Decision 8). The default counts none.</remarks>
public readonly record struct PathFixtures(int WalkerEntityId, PathFixtureChanges? Fixtures)
{
    /// <summary>Whether cell holds a Blocking entity other than the walker that can't move.</summary>
    public bool IsFixtureAt(Game.World.World world, Vector3Int cell) =>
        Fixtures is not null && world.GetEntityIdAt(cell) is var occupantEntityId && occupantEntityId != -1 && occupantEntityId != WalkerEntityId && Fixtures.IsFixture(occupantEntityId);
}
