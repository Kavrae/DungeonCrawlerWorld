using Engine.Math;

namespace Game.Modules.Actions;

/// <summary>The player's walk as code outside Game reads it: where it goes, what it follows and the steps still to take. It is started, steered and stopped only through PlayerCommands.</summary>
public interface IPlayerWalkView
{
    /// <summary>Whether the player is walking.</summary>
    bool IsWalking { get; }

    /// <summary>The tile the walk was asked to reach: the tile clicked, the aimed tile, or the origin of the entity walked to.</summary>
    Vector3Int Destination { get; }

    /// <summary>What the walk is for; kept after it ends, so a handler of Stopped can read it.</summary>
    PlayerWalkTarget Target { get; }

    /// <summary>The aimed tile of a walk into range, as the marked entity stands now; kept after the walk ends.</summary>
    Vector3Int AimedTile { get; }

    /// <summary>Whether the path being followed reaches the destination, rather than stopping as near it as it can.</summary>
    bool ReachesGoal { get; }

    /// <summary>The footprint origin the path ends on, and the walker's size: where the walk will stop as things stand.</summary>
    (Vector3Int Origin, Vector2Byte Size) End { get; }

    /// <summary>The steps still to take, each a footprint origin, nearest first; empty when not walking.</summary>
    ReadOnlySpan<Vector3Int> StepsAhead { get; }

    /// <summary>The entity the walk follows -- the one walked to, or the one a walk into range aims at -- while it exists; null for a walk to a tile.</summary>
    int? FollowedEntityId { get; }

    /// <summary>Whether the player knows tile can't be walked on: it is off the map, or a wall or something that can't move, a chest or a shop, is on it. Asked on the player's own layer, whatever layer tile names, since that is where a walk goes. A Force Move there is refused. No path is searched, and a creature on it doesn't count.</summary>
    bool IsKnownBlockedAt(Vector3Int tile);

    /// <summary>How many searches walks have made: a counter for tests and the walking benchmark.</summary>
    int SearchCount { get; }

    /// <summary>Raised when a walk ends, with why.</summary>
    event Action<PlayerWalkStop>? Stopped;
}
