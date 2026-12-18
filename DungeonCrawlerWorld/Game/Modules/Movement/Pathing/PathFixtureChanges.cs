using Engine.ECS.Components.Stores;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Movement.Components;
using Game.Spawning;
using Game.World;

namespace Game.Modules.Movement.Pathing;

/// <summary>Which Blocking entities a path treats as walls -- fixtures, which can't move -- and a count, per neighborhood, of their comings and goings, so a walker can tell by a few numbers whether a path it refused or found over an area might now be different.</summary>
/// <remarks>
/// <para>
/// A fixture is a Blocking entity with no MovementComponent that isn't a creature skeleton: a skeleton is a creature not yet
/// built, which will move once it is. Its counts are written as World places a Blocking entity or one stops blocking
/// (World.BlockingEntityPlaced, World.BlockingEntityLeft) and as a skeleton is built where it stands (CreatureSkeletons.Built), once
/// for every neighborhood the fixture's footprint covers. Creatures spawning, dying, walking or streaming in as skeletons
/// never change a count, and a neighborhood's fixtures never change another's, so a walker comparing only the
/// neighborhoods its search area covers (VersionIn) is never told of what happens out of its reach.
/// </para>
/// <para>
/// A walker compares the sum with the one it searched over (PlayerWalk), at no cost per walker beyond its few
/// neighborhoods and with no subscription of its own: counts only rise, so the sum changes exactly when one of them does.
/// Moves aren't counted: a fixture doesn't move.
/// </para>
/// <para>
/// MovementModule starts the counting in RegisterBehavior (Track); until then nothing is a fixture and nothing is counted.
/// </para>
/// </remarks>
public sealed class PathFixtureChanges(Game.World.World world)
{
    private readonly Dictionary<(int CellX, int CellY), int> _changesByNeighborhood = [];
    private PackedComponentPool<MovementComponent>? _movers;
    private CreatureSkeletons? _skeletons;

    /// <summary>The sum of the counts of every neighborhood area covers: changes whenever a fixture is placed there, taken away, stops blocking, or is built from a skeleton.</summary>
    public int VersionIn(GridPathArea area)
    {
        var version = 0;
        if (_changesByNeighborhood.Count == 0)
        {
            return version;
        }

        var maximumCellX = Neighborhoods.CellOf(area.MinX + area.Width - 1);
        var maximumCellY = Neighborhoods.CellOf(area.MinY + area.Height - 1);
        for (var cellY = Neighborhoods.CellOf(area.MinY); cellY <= maximumCellY; cellY++)
        {
            for (var cellX = Neighborhoods.CellOf(area.MinX); cellX <= maximumCellX; cellX++)
            {
                version += _changesByNeighborhood.GetValueOrDefault((cellX, cellY));
            }
        }

        return version;
    }

    /// <summary>Whether entityId, if it blocks, is a fixture now: it can't move and isn't a creature skeleton.</summary>
    public bool IsFixture(int entityId) =>
        _movers is { } movers && _skeletons is { } skeletons && !movers.Has(entityId) && !skeletons.IsSkeleton(entityId);

    /// <summary>Starts counting, telling fixtures from creatures by movers and skeletons.</summary>
    internal void Track(PackedComponentPool<MovementComponent> movers, CreatureSkeletons skeletons)
    {
        _movers = movers;
        _skeletons = skeletons;
        world.BlockingEntityPlaced += CountIfFixture;
        world.BlockingEntityLeft += CountIfFixture;
        skeletons.Built += (entityId, position, size) =>
        {
            if (world.IsOnMap(position) && world.IsBlocking(entityId) && IsFixture(entityId))
            {
                Count(position, size);
            }
        };
    }

    private void CountIfFixture(int entityId, Vector3Int position, Vector2Byte size)
    {
        if (IsFixture(entityId))
        {
            Count(position, size);
        }
    }

    private void Count(Vector3Int position, Vector2Byte size)
    {
        var maximumCellX = Neighborhoods.CellOf(position.X + size.X - 1);
        var maximumCellY = Neighborhoods.CellOf(position.Y + size.Y - 1);
        for (var cellY = Neighborhoods.CellOf(position.Y); cellY <= maximumCellY; cellY++)
        {
            for (var cellX = Neighborhoods.CellOf(position.X); cellX <= maximumCellX; cellX++)
            {
                _changesByNeighborhood[(cellX, cellY)] = _changesByNeighborhood.GetValueOrDefault((cellX, cellY)) + 1;
            }
        }
    }
}
