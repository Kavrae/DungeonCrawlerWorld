using Engine.ECS.Components.Stores;
using Engine.ECS.Entities;
using Engine.Utilities;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Auras;
using Game.Modules.Core.Components;
using Game.Modules.Movement;
using Game.Modules.Movement.Components;
using Game.Modules.Movement.Pathing;
using Game.Modules.Sight;
using Game.World;

namespace Game.Modules.Actions;

/// <summary>Why the player can't walk where they asked.</summary>
public enum PlayerWalkRefusal : byte
{
    None,

    /// <summary>Nothing to walk: the player already stands where the walk would stop. Not a refusal; any walk under way ends.</summary>
    AlreadyThere,

    /// <summary>The player is winding up: only a Dodge moves them then.</summary>
    DuringWindup,

    /// <summary>No tile nearer the destination can be reached from where the player stands.</summary>
    NoWayCloser,

    /// <summary>A Force Move onto a tile the player knows is blocked (IPlayerWalkView.IsKnownBlockedAt).</summary>
    TileBlocked,

    /// <summary>No place the player can reach allows the aim (its range, its sight): a walk to use something never walks short and uses it anyway.</summary>
    OutOfReach,

    /// <summary>The entity to walk to, or the marked one, is gone.</summary>
    TargetGone,
}

/// <summary>Why the player's walk ended.</summary>
public enum PlayerWalkStop : byte
{
    /// <summary>The destination was reached.</summary>
    Arrived,

    /// <summary>The walk got as near the destination as it could and stopped there, short of it.</summary>
    ArrivedShort,

    /// <summary>A newer command took over: a move or another walk.</summary>
    Replaced,

    /// <summary>Escape, a teleport, or something else that stops it on purpose.</summary>
    Stopped,

    /// <summary>The player died.</summary>
    Interrupted,

    /// <summary>Something stood in the way and didn't move within WaitForBlockerFrames.</summary>
    Blocked,

    /// <summary>The entity walked to, or the marked one, was destroyed.</summary>
    TargetGone,
}

/// <summary>The player's walk to a tile, an entity or into range of an aim (PlayerWalkTarget): the path, followed a step at a time by PlayerCommands, searched again only when it has gone stale.</summary>
/// <remarks>
/// <para>
/// A walk searches once when it starts, so a click that can get no closer is refused at once (PLAN-pathfinding-and-click-to-move.md,
/// Decision 5), and then only before a step, when something has marked the path stale (Decision 8): the walls or what the
/// player has seen changed and a step ahead no longer passes, a source of an aura with a path cost was placed or removed, the
/// player isn't where the path expects (a step refused), the path ran out short of the destination, a wall bumped into in
/// the dark, or the entity walked to moved. However much changed, that is one check and at most one search, on the frame of
/// the step.
/// </para>
/// <para>
/// Creatures aren't walls in a search. A step a creature stands in is searched around with every Blocking creature within
/// CreatureWallRadius counted as a wall; if there is still no way, the walk waits up to WaitForBlockerFrames for it to move,
/// then stops (PlayerWalkStop.Blocked).
/// </para>
/// <para>
/// An entity walked to, or marked by an aim, is followed: its footprint is read before every step, and a move or a change
/// of size rebuilds the goal and marks the path stale. A held button retargets the walk (Retarget) without searching: the
/// search waits for the next step, and a target that could get no closer is not searched for again until the target or the
/// player's position, the walls, the fixtures (PathFixtureChanges) or what the player has seen changes.
/// </para>
/// <para>
/// A search covers the box around the player and the goal and SearchMargin more, expanding at most NodeBudget tiles. When a
/// walk into range's first search reaches no place the aim is allowed from, it tries once more over WideSearchMargin with
/// WideNodeBudget (TrySearchWide), so an aim reached only by a long detour is walked into range of rather than refused Out of
/// Reach; a walk that needed it searches wide from then on. A walk to a tile or an entity never tries wide: one it can't
/// reach (a wall clicked) is walked as near as the first search gets, and a second try would only cost a frame.
/// </para>
/// </remarks>
public sealed class PlayerWalk : IExploredTiles, IPlayerWalkView
{
    public const int SearchMargin = 16;
    public const int NodeBudget = 4096;
    public const int WideSearchMargin = 64;
    public const int WideNodeBudget = 32768;
    public const int CreatureWallRadius = 3;
    public static readonly ushort WaitForBlockerFrames = GameTiming.FramesForSeconds(0.5f);

    private readonly Game.World.World _world;
    private readonly DirectComponentPool<TransformComponent> _transforms;
    private readonly PackedComponentPool<MovementComponent> _movements;
    private readonly IExploredTiles _explored;
    private readonly IEntitySight _sight;
    private readonly EntityKeys _entityKeys;
    private readonly HashSet<Vector3Int> _bumpedWalls = [];
    private readonly Func<int> _readSightVersion;
    private readonly PathFixtureChanges _fixtureChanges;
    private readonly AuraCatalog _auras;
    private readonly PathCostReader _costs;
    private readonly AimWalls _aimWalls;
    private readonly GridPathSearch _search = new(NodeBudget);
    private readonly GridPathSearch _wideSearch = new(WideNodeBudget);
    private readonly List<Vector3Int> _wideSteps = [];
    private readonly List<Vector3Int> _steps = [];
    /// <summary>Where a search lands before its path is followed: one that starts no walk, or finds no detour, leaves the path being followed as it was.</summary>
    private readonly List<Vector3Int> _detourSteps = [];

    private Vector3Int _destination;
    private PlayerWalkTarget _target;
    private Vector3Int _targetOrigin;
    private Vector2Byte _targetSize;
    private PathGoal _goal;
    private bool _reachesGoal;

    /// <summary>Whether the walk searches with WideSearchMargin and WideNodeBudget: a walk into range whose first search reached no goal and whose second, wide one did (TrySearchWide), so every search of the walk after it, a detour or a re-path, is wide too.</summary>
    private bool _searchesWide;
    private bool _isForceMove;
    /// <summary>The last walk refused, where the player stood and the walls, sight and fixtures it was refused over: the same ask again, with none of them changed, is refused without searching.</summary>
    private (PlayerWalkTarget Target, Vector3Int Position, Vector2Byte WalkerSize, int WallsVersion, int SightVersion, int FixturesVersion)? _lastRefusal;
    private int _walkerEntityId = -1;
    private int _nextStepIndex;
    private Vector3Int _expectedPosition;
    private Vector3Int _end;
    private Vector2Byte _walkerSize;

    /// <summary>The player's footprint _goal was built for.</summary>
    private Vector2Byte _goalWalkerSize;
    private bool _isStale;
    private int _wallsVersion;
    private int _sightVersion;
    private int _fixturesVersion;

    /// <summary>The area the last search covered: the area whose fixtures a path adopted from it was searched over.</summary>
    private GridPathArea _searchArea;

    /// <summary>The area the path being followed was searched over, whose fixtures NoteChanges watches (PathFixtureChanges.VersionIn).</summary>
    private GridPathArea _pathArea;
    private long? _waitingSinceFrame;
    private int _pathBoundsLayer;
    private Vector3Int _pathMinimum;
    private Vector3Int _pathMaximum;

    public PlayerWalk(Game.World.World world, DirectComponentPool<TransformComponent> transforms, PackedComponentPool<MovementComponent> movements, IExploredTiles explored, IEntitySight sight, Func<int> sightVersion, PathFixtureChanges fixtureChanges, AuraField auraField, AuraCatalog auras, EntityKeys entityKeys)
    {
        _world = world;
        _transforms = transforms;
        _movements = movements;
        _explored = explored;
        _sight = sight;
        _entityKeys = entityKeys;
        _readSightVersion = sightVersion;
        _fixtureChanges = fixtureChanges;
        _auras = auras;
        auraField.SourceReachChanged += OnAuraSourceReachChanged;
        _costs = new PathCostReader(world, auraField, auras);
        _aimWalls = new AimWalls(world);
    }

    /// <summary>The session's walk for its player, over the player's sight.</summary>
    public static PlayerWalk For(Game.World.World world, GameModuleContext context) =>
        new(
            world,
            context.ComponentManager.GetDirectPool<TransformComponent>(),
            context.ComponentManager.GetPackedPool<MovementComponent>(),
            context.PlayerSight,
            context.PlayerSight,
            () => context.PlayerSight.Version,
            context.PathFixtureChanges,
            context.AuraField,
            context.Auras,
            context.EntityKeys);

    /// <summary>Whether the player is walking.</summary>
    public bool IsWalking { get; private set; }

    /// <summary>The tile the walk was asked to reach: the tile clicked, the aimed tile, or the origin of the entity walked to.</summary>
    public Vector3Int Destination => _destination;

    /// <summary>What the walk is for; kept after it ends, so a handler of Stopped can read it.</summary>
    public PlayerWalkTarget Target => _target;

    /// <summary>The aimed tile of a walk into range, as the marked entity stands now; kept after the walk ends.</summary>
    public Vector3Int AimedTile => _goal.AnchorTile;

    /// <summary>Whether the path being followed reaches the destination, rather than stopping as near it as it can.</summary>
    public bool ReachesGoal => _reachesGoal;

    /// <summary>The footprint origin the path ends on, and the walker's size: where the walk will stop as things stand.</summary>
    public (Vector3Int Origin, Vector2Byte Size) End => (_end, _walkerSize);

    /// <summary>The steps still to take, each a footprint origin, nearest first; empty when not walking.</summary>
    public ReadOnlySpan<Vector3Int> StepsAhead =>
        IsWalking ? System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_steps)[_nextStepIndex..] : [];

    /// <summary>The entity the walk follows -- the one walked to, or the one a walk into range aims at -- while it exists; null for a walk to a tile.</summary>
    public int? FollowedEntityId =>
        _target.TargetEntity.IsNone || !_entityKeys.TryGetEntityId(_target.TargetEntity, out var entityId) ? null : entityId;

    /// <inheritdoc/>
    public bool IsKnownBlockedAt(Vector3Int tile)
    {
        var walkedTile = _transforms.TryGetReadonly(_world.PlayerEntityId, out var transform) ? tile with { Z = transform.Position.Z } : tile;
        return PathRules.IsKnownBlocked(_world, this, new PathFixtures(_world.PlayerEntityId, _fixtureChanges), walkedTile);
    }

    /// <summary>How many searches walks have made: a counter for tests and the walking benchmark.</summary>
    public int SearchCount { get; private set; }

    /// <summary>Raised when a walk ends, with why.</summary>
    public event Action<PlayerWalkStop>? Stopped;

    /// <summary>Starts a walk for playerEntityId until its footprint covers tile, searching at once; a refusal starts nothing and leaves any walk going.</summary>
    internal PlayerWalkRefusal Start(int playerEntityId, Vector3Int tile, bool isWindingUp) =>
        Start(playerEntityId, PlayerWalkTarget.ToTile(tile), isWindingUp);

    /// <summary>Starts a walk for playerEntityId toward target, searching at once; a refusal starts nothing and leaves any walk going.</summary>
    /// <remarks>An aim no reachable place allows is refused (OutOfReach); a tile or an entity that can't be reached is walked to as near as the player can get.</remarks>
    internal PlayerWalkRefusal Start(int playerEntityId, PlayerWalkTarget target, bool isWindingUp)
    {
        if (isWindingUp)
        {
            return PlayerWalkRefusal.DuringWindup;
        }

        if (!_transforms.TryGetReadonly(playerEntityId, out var transform))
        {
            return PlayerWalkRefusal.NoWayCloser;
        }

        if (!TryBuildGoal(target, transform.Position.Z, transform.Size, out var goal, out var targetOrigin, out var targetSize))
        {
            return PlayerWalkRefusal.TargetGone;
        }

        if (target.Kind == PlayerWalkTargetKind.Tile && target.IsForceMove && IsKnownBlockedAt(goal.AnchorTile))
        {
            return PlayerWalkRefusal.TileBlocked;
        }

        if (goal.IsReachedFrom(transform.Position))
        {
            Stop(playerEntityId, PlayerWalkStop.Replaced);
            _target = target;
            _goal = goal;
            return PlayerWalkRefusal.AlreadyThere;
        }

        var fixturesVersion = _fixtureChanges.VersionIn(GridPathArea.Around(transform.Position, goal.AnchorTile, WideSearchMargin));
        if (_lastRefusal is { } lastRefusal && lastRefusal == (target, transform.Position, transform.Size, _world.SightVersion, _readSightVersion(), fixturesVersion))
        {
            return RefusalFor(target);
        }

        _walkerEntityId = playerEntityId;
        var previous = (_target, _goal, _isForceMove, _searchesWide);
        _target = target;
        _goal = goal;
        _isForceMove = target.IsForceMove;
        _searchesWide = false;
        var result = Search(transform.Position, transform.Size, creatureWalls: default, _detourSteps);
        if (target.Kind == PlayerWalkTargetKind.Aim && result.Outcome != GridPathOutcome.ReachedGoal)
        {
            TrySearchWide(transform.Position, transform.Size, _detourSteps, ref result);
        }

        var isAimOutOfReach = target.Kind == PlayerWalkTargetKind.Aim && result.Outcome != GridPathOutcome.ReachedGoal;
        if (_detourSteps.Count == 0 || isAimOutOfReach)
        {
            (_target, _goal, _isForceMove, _searchesWide) = previous;
            _lastRefusal = (target, transform.Position, transform.Size, _world.SightVersion, _readSightVersion(), fixturesVersion);
            return RefusalFor(target);
        }

        _lastRefusal = null;
        _bumpedWalls.Clear();
        _steps.Clear();
        _steps.AddRange(_detourSteps);

        if (IsWalking)
        {
            Stopped?.Invoke(PlayerWalkStop.Replaced);
        }

        _targetOrigin = targetOrigin;
        _targetSize = targetSize;
        _goalWalkerSize = transform.Size;
        AdoptPath(transform.Position, transform.Size, result);
        IsWalking = true;
        _destination = DestinationOf(target, goal, targetOrigin, transform.Position.Z);
        _waitingSinceFrame = null;
        SetTarget(playerEntityId, _destination);
        return PlayerWalkRefusal.None;
    }

    /// <summary>Points the walk at tile instead, as a held button does every frame: no search until the next step. With no walk to a tile under way, starts one (Start).</summary>
    /// <remarks>Over the player's own footprint the walk stops (Arrived). The same tile as now changes nothing. A Force Move onto a tile known to be blocked is refused, as Start refuses it, and the walk keeps its destination.</remarks>
    internal PlayerWalkRefusal Retarget(int playerEntityId, Vector3Int tile, bool isForceMove, bool isWindingUp)
    {
        if (!IsWalking || _target.Kind != PlayerWalkTargetKind.Tile || !_transforms.TryGetReadonly(playerEntityId, out var transform))
        {
            return Start(playerEntityId, PlayerWalkTarget.ToTile(tile, isForceMove), isWindingUp);
        }

        var target = PlayerWalkTarget.ToTile(tile with { Z = transform.Position.Z }, isForceMove);
        if (target == _target)
        {
            return PlayerWalkRefusal.None;
        }

        if (isForceMove && IsKnownBlockedAt(target.Tile))
        {
            return PlayerWalkRefusal.TileBlocked;
        }

        var goal = PathGoal.Covering(target.Tile, transform.Size);
        if (goal.IsReachedFrom(transform.Position))
        {
            Stop(playerEntityId, PlayerWalkStop.Arrived);
            return PlayerWalkRefusal.AlreadyThere;
        }

        _target = target;
        _goal = goal;
        _goalWalkerSize = transform.Size;
        _isForceMove = isForceMove;
        _searchesWide = false;
        _destination = target.Tile;
        MarkStale();
        SetTarget(playerEntityId, _destination);
        return PlayerWalkRefusal.None;
    }

    /// <summary>Ends the walk, if any, for reason.</summary>
    internal void Stop(int playerEntityId, PlayerWalkStop reason)
    {
        if (!IsWalking)
        {
            return;
        }

        IsWalking = false;
        _steps.Clear();
        _nextStepIndex = 0;
        _waitingSinceFrame = null;
        SetTarget(playerEntityId, null);
        Stopped?.Invoke(reason);
    }

    /// <summary>Ends the walk the moment the player stands where it stops (Arrived), or its entity is gone (TargetGone), whether or not the player may step: an arrival purpose such as opening a chest never waits on the last step's cooldown.</summary>
    /// <param name="mayUse">Whether the player could use something now. A walk into range (PlayerWalkTargetKind.Aim) arrives only then, aimed at where its target stands by then, so what it uses on arrival is never refused.</param>
    internal void StopIfArrived(int playerEntityId, bool mayUse)
    {
        if (!IsWalking || (_target.Kind == PlayerWalkTargetKind.Aim && !mayUse) || !_transforms.TryGetReadonly(playerEntityId, out var transform))
        {
            return;
        }

        if (!FollowTarget(transform.Position.Z, transform.Size))
        {
            Stop(playerEntityId, PlayerWalkStop.TargetGone);
        }
        else if (_goal.IsReachedFrom(transform.Position))
        {
            Stop(playerEntityId, PlayerWalkStop.Arrived);
        }
    }

    /// <summary>Marks the path to be checked before the next step, whatever changed.</summary>
    internal void MarkStale() => _isStale = true;

    /// <summary>The tile to step to next, or null to wait this frame (or because the walk ended); called only once the player may step.</summary>
    /// <remarks>A walk into range waits where it would stop until the player can use something (StopIfArrived), following its target meanwhile.</remarks>
    internal Vector3Int? NextStep(int playerEntityId, long now)
    {
        if (!IsWalking || !_transforms.TryGetReadonly(playerEntityId, out var transform))
        {
            return null;
        }

        _walkerEntityId = playerEntityId;
        var position = transform.Position;
        if (!FollowTarget(position.Z, transform.Size))
        {
            Stop(playerEntityId, PlayerWalkStop.TargetGone);
            return null;
        }

        if (_goal.IsReachedFrom(position))
        {
            if (_target.Kind != PlayerWalkTargetKind.Aim)
            {
                Stop(playerEntityId, PlayerWalkStop.Arrived);
            }

            return null;
        }

        NoteChanges(position);
        if (_isStale || _nextStepIndex >= _steps.Count || position != _expectedPosition || transform.Size != _walkerSize)
        {
            _waitingSinceFrame = null;
            var result = Search(position, transform.Size, creatureWalls: default, _steps);
            if (_steps.Count == 0)
            {
                Stop(playerEntityId, PlayerWalkStop.ArrivedShort);
                return null;
            }

            AdoptPath(position, transform.Size, result);
        }

        var isBlocking = _world.IsBlocking(playerEntityId);
        var next = _steps[_nextStepIndex];
        if (!MovementCandidates.CanStep(_world, position, next, transform.Size, playerEntityId, isBlocking))
        {
            if (TryLearnBumpedWalls(position, next, transform.Size))
            {
                MarkStale();
                return null;
            }

            if (_waitingSinceFrame is null && TryDetourAroundCreatures(playerEntityId, position, transform.Size, isBlocking))
            {
                next = _steps[_nextStepIndex];
            }
            else
            {
                _waitingSinceFrame ??= now;
                if (now - _waitingSinceFrame.Value >= WaitForBlockerFrames)
                {
                    Stop(playerEntityId, PlayerWalkStop.Blocked);
                }

                return null;
            }
        }

        _waitingSinceFrame = null;
        _nextStepIndex++;
        _expectedPosition = next;
        return next;
    }

    /// <summary>Takes back the step NextStep last gave, which a use went ahead of: the walk gives it again, with no search, unless the player has moved by then.</summary>
    internal void ReturnStep(int playerEntityId)
    {
        if (IsWalking &&
            _nextStepIndex > 0 &&
            _transforms.TryGetReadonly(playerEntityId, out var transform) &&
            transform.Position != _expectedPosition)
        {
            _nextStepIndex--;
            _expectedPosition = transform.Position;
        }
    }

    /// <summary>The key that names entityId for as long as it lives, as a walk to it holds it.</summary>
    internal EntityKey KeyOf(int entityId) => _entityKeys.GetKey(entityId);

    /// <summary>The creature a walk into range follows when the selection marks none and the shape ignores where it is aimed (a melee swing at whatever was clicked): tile's blocking occupant other than the player, if the player sees it.</summary>
    internal int? CreatureToFollow(int playerEntityId, TargetingSpec effectiveSpec, Vector3Int tile)
    {
        if (!TargetShapeResolver.IsAimIndependent(effectiveSpec.Shape, effectiveSpec.Anchor))
        {
            return null;
        }

        var entityId = _world.GetEntityIdAt(tile);
        return entityId != -1 && entityId != playerEntityId && _sight.Sees(playerEntityId, entityId) ? entityId : null;
    }

    /// <summary>Tiles the player has bumped into on this walk count as explored, so a wall in the dark they walked into is a wall to the next search.</summary>
    public bool IsExplored(Vector3Int tile) => _explored.IsExplored(tile) || _bumpedWalls.Contains(tile);

    private static PlayerWalkRefusal RefusalFor(in PlayerWalkTarget target) =>
        target.Kind == PlayerWalkTargetKind.Aim ? PlayerWalkRefusal.OutOfReach : PlayerWalkRefusal.NoWayCloser;

    /// <summary>The tile a walk toward target names as its destination, on the walker's layer: the tile asked for, the aimed tile, or the entity's origin.</summary>
    private static Vector3Int DestinationOf(in PlayerWalkTarget target, in PathGoal goal, Vector3Int targetOrigin, int walkerLayer) =>
        (target.Kind == PlayerWalkTargetKind.Entity ? targetOrigin : goal.AnchorTile) with { Z = walkerLayer };

    /// <summary>Remembers each wall in the footprint the step to next enters, and in the flanks a diagonal step passes, that the player hadn't explored; returns whether there were any.</summary>
    private bool TryLearnBumpedWalls(Vector3Int position, Vector3Int next, Vector2Byte size)
    {
        var learned = false;
        var minimumX = System.Math.Min(position.X, next.X);
        var minimumY = System.Math.Min(position.Y, next.Y);
        var maximumX = System.Math.Max(position.X, next.X) + size.X - 1;
        var maximumY = System.Math.Max(position.Y, next.Y) + size.Y - 1;
        for (var y = minimumY; y <= maximumY; y++)
        {
            for (var x = minimumX; x <= maximumX; x++)
            {
                var tile = new Vector3Int(x, y, position.Z);
                if (_world.IsCellBlocked(tile) && !IsExplored(tile))
                {
                    _bumpedWalls.Add(tile);
                    learned = true;
                }
            }
        }

        return learned;
    }

    /// <summary>Searches again with the Blocking creatures near the player counted as walls, and follows that path instead when it gets as near the goal as the one it replaces and its first step can be taken now.</summary>
    private bool TryDetourAroundCreatures(int playerEntityId, Vector3Int position, Vector2Byte size, bool isBlocking)
    {
        var result = Search(position, size, new PathCreatureWalls(playerEntityId, position, CreatureWallRadius), _detourSteps);
        if (_detourSteps.Count == 0 ||
            _goal.DistanceFrom(result.End) > _goal.DistanceFrom(_end) ||
            !MovementCandidates.CanStep(_world, position, _detourSteps[0], size, playerEntityId, isBlocking))
        {
            return false;
        }

        _steps.Clear();
        _steps.AddRange(_detourSteps);
        AdoptPath(position, size, result);
        return true;
    }

    /// <summary>An aura source added or removed marks the path stale when its aura costs a path more or less than neutral (PathCosts) and it reaches the rectangle the path's footprints cover; Force Move pays no cost, so never.</summary>
    private void OnAuraSourceReachChanged(byte auraId, Vector3Int position, int reach)
    {
        if (!IsWalking || _isStale || _isForceMove || position.Z != _pathBoundsLayer || _auras.Get(auraId).PathCost == PathCosts.Neutral)
        {
            return;
        }

        var gapX = System.Math.Max(0, System.Math.Max(_pathMinimum.X - position.X, position.X - _pathMaximum.X));
        var gapY = System.Math.Max(0, System.Math.Max(_pathMinimum.Y - position.Y, position.Y - _pathMaximum.Y));
        if (gapX + gapY <= reach)
        {
            MarkStale();
        }
    }

    private void NoteChanges(Vector3Int position)
    {
        var wallsVersion = _world.SightVersion;
        var sightVersion = _readSightVersion();
        var fixturesVersion = _fixtureChanges.VersionIn(_pathArea);
        if (wallsVersion != _wallsVersion || sightVersion != _sightVersion || fixturesVersion != _fixturesVersion)
        {
            _wallsVersion = wallsVersion;
            _sightVersion = sightVersion;
            _fixturesVersion = fixturesVersion;
            if (!_isStale && !IsRemainingPathOpen(position))
            {
                MarkStale();
            }
        }
    }

    private bool IsRemainingPathOpen(Vector3Int position)
    {
        var rules = new PathRules(_world, _walkerSize, _goal, this, costs: null, fixtures: new PathFixtures(_walkerEntityId, _fixtureChanges));
        var from = position;
        for (var index = _nextStepIndex; index < _steps.Count; index++)
        {
            if (!rules.CanStep(from, _steps[index]))
            {
                return false;
            }

            from = _steps[index];
        }

        return true;
    }

    private GridPathResult Search(Vector3Int position, Vector2Byte size, PathCreatureWalls creatureWalls, List<Vector3Int> steps) =>
        _searchesWide
            ? Search(_wideSearch, WideSearchMargin, position, size, creatureWalls, steps)
            : Search(_search, SearchMargin, position, size, creatureWalls, steps);

    private GridPathResult Search(GridPathSearch search, int margin, Vector3Int position, Vector2Byte size, PathCreatureWalls creatureWalls, List<Vector3Int> steps)
    {
        var area = GridPathArea.Around(position, _goal.AnchorTile, margin);
        _searchArea = area;
        PathCostReader? costs = null;
        if (!_isForceMove)
        {
            _costs.PrepareForSearch(area);
            costs = _costs;
        }

        var rules = new PathRules(_world, size, _goal, this, costs, creatureWalls, new PathFixtures(_walkerEntityId, _fixtureChanges));
        SearchCount++;
        return search.Search(ref rules, position, area, steps);
    }

    /// <summary>The second try a walk into range's first search gets when it reaches no goal: WideSearchMargin around the player and the goal, and WideNodeBudget. When it reaches the goal its steps replace steps and the walk goes on searching wide; otherwise steps, the result and the area searched stay the first search's.</summary>
    private bool TrySearchWide(Vector3Int position, Vector2Byte size, List<Vector3Int> steps, ref GridPathResult result)
    {
        var narrowArea = _searchArea;
        var wideResult = Search(_wideSearch, WideSearchMargin, position, size, creatureWalls: default, _wideSteps);
        if (wideResult.Outcome != GridPathOutcome.ReachedGoal)
        {
            _searchArea = narrowArea;
            return false;
        }

        steps.Clear();
        steps.AddRange(_wideSteps);
        result = wideResult;
        _searchesWide = true;
        return true;
    }

    /// <summary>Makes _steps, searched from position for a walker of size as result says, the path being followed, fresh against every change it was searched over.</summary>
    private void AdoptPath(Vector3Int position, Vector2Byte size, GridPathResult result)
    {
        _reachesGoal = result.Outcome == GridPathOutcome.ReachedGoal;
        _nextStepIndex = 0;
        _isStale = false;
        _expectedPosition = position;
        _walkerSize = size;
        _end = result.End;
        _wallsVersion = _world.SightVersion;
        _sightVersion = _readSightVersion();
        _fixturesVersion = _fixtureChanges.VersionIn(_searchArea);
        _pathArea = _searchArea;
        _pathBoundsLayer = position.Z;
        _pathMinimum = new Vector3Int(position.X, position.Y, 0);
        _pathMaximum = new Vector3Int(position.X + size.X - 1, position.Y + size.Y - 1, 0);
        foreach (var step in _steps)
        {
            _pathMinimum = new Vector3Int(System.Math.Min(_pathMinimum.X, step.X), System.Math.Min(_pathMinimum.Y, step.Y), 0);
            _pathMaximum = new Vector3Int(System.Math.Max(_pathMaximum.X, step.X + size.X - 1), System.Math.Max(_pathMaximum.Y, step.Y + size.Y - 1), 0);
        }
    }

    /// <summary>Builds target's goal for a walker of walkerSize on layer, as the world stands now; false when its entity is gone, or on a layer out of the walk's reach.</summary>
    private bool TryBuildGoal(in PlayerWalkTarget target, int layer, Vector2Byte walkerSize, out PathGoal goal, out Vector3Int targetOrigin, out Vector2Byte targetSize)
    {
        goal = default;
        targetOrigin = default;
        targetSize = default;
        if (target.TargetEntity.IsNone)
        {
            var tile = target.ReachesLayer(layer, target.Tile.Z) ? target.Tile : target.Tile with { Z = layer };
            goal = target.Kind == PlayerWalkTargetKind.Aim
                ? PathGoal.AimingAt(tile, layer, walkerSize, target.AimRanges, target.AimLineOfSight, _aimWalls.Between(layer, tile.Z))
                : PathGoal.Covering(tile, walkerSize);
            return true;
        }

        if (!_entityKeys.TryGetEntityId(target.TargetEntity, out var entityId) || !_transforms.TryGetReadonly(entityId, out var targetTransform) || !target.ReachesLayer(layer, targetTransform.Position.Z))
        {
            return false;
        }

        targetOrigin = targetTransform.Position;
        targetSize = targetTransform.Size;
        goal = target.Kind == PlayerWalkTargetKind.Aim
            ? PathGoal.AimingAt(AimedTileOn(target, targetOrigin, targetSize), layer, walkerSize, target.AimRanges, target.AimLineOfSight, _aimWalls.Between(layer, targetOrigin.Z))
            : PathGoal.Touching(targetOrigin, targetSize, walkerSize);
        return true;
    }

    /// <summary>The tile of a marked entity's footprint at origin the aim names, kept inside the footprint if it has shrunk.</summary>
    private static Vector3Int AimedTileOn(in PlayerWalkTarget target, Vector3Int origin, Vector2Byte size) =>
        TargetResolution.FootprintTileAt(origin, size, target.MarkedFootprintOffset);

    /// <summary>Rebuilds the goal when the player has changed size, or the entity walked to has moved or changed size, marking the path stale; false when that entity is gone.</summary>
    private bool FollowTarget(int layer, Vector2Byte walkerSize)
    {
        if (_target.TargetEntity.IsNone && walkerSize == _goalWalkerSize)
        {
            return true;
        }

        if (!TryBuildGoal(_target, layer, walkerSize, out var goal, out var targetOrigin, out var targetSize))
        {
            return false;
        }

        if (targetOrigin != _targetOrigin || targetSize != _targetSize || walkerSize != _goalWalkerSize)
        {
            _goal = goal;
            _goalWalkerSize = walkerSize;
            _targetOrigin = targetOrigin;
            _targetSize = targetSize;
            _destination = DestinationOf(_target, goal, targetOrigin, layer);
            MarkStale();
        }

        return true;
    }

    private void SetTarget(int playerEntityId, Vector3Int? target)
    {
        using var movement = _movements.TryWrite(playerEntityId);
        if (movement.Found)
        {
            movement.Value.TargetMapPosition = target;
        }
    }
}
