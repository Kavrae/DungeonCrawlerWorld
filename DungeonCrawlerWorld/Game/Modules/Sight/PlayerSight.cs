using Engine.ECS.Components.Stores;
using Engine.Math;
using Engine.Tiles;
using Game.Modules.Core.Components;
using Game.World;

namespace Game.Modules.Sight;

/// <summary>What the player can see now and what they have seen this session: the tiles in view from their footprint and lit, and every tile ever seen.</summary>
/// <remarks>
/// <para>
/// In view is the sight rule (LineOfSight.ComputeVisibleFromFootprint over the map's walls) from every tile of the player's
/// footprint, out to RadiusTiles -- inside Local's radius, so nothing in view is ever throttled or frozen. A tile in view
/// is seen when it is lit too (ILightLevels, the game's LightField; IMPLEMENTATION-NOTES "Field of view and darkness").
/// The view is swept only as far as the farthest tile lit enough to be seen (ILightLevels.LitReachFrom), since nothing
/// past it can be: in the dark, sight costs what the crawler's own light reaches. Refresh asks the light to work itself
/// out again over the RadiusTiles rectangle, and sweeps again only when the player, their footprint, their layer, the
/// walls or that reach have changed, so a frame where nothing changed costs a few comparisons.
/// </para>
/// <para>
/// Sight is held on one layer. What flies is over the ground under it, so the Flying layer shares the Ground layer's sight
/// (SightLayerOf), whichever of the two the player is on; Underground is its own.
/// </para>
/// <para>
/// A wall shows the light on the side the player sees, never its own (LightTileOf): sources on both sides of a wall reach
/// its tile, so its own light would let a torch behind it light its face, and a wall lit only from behind be seen in the
/// dark.
/// </para>
/// <para>
/// Explored is a bit per tile per layer, split by neighborhood (NeighborhoodBits), set for every tile on the map that is
/// seen and never cleared: a neighborhood unloaded and loaded again keeps what the player saw there, for the session.
/// </para>
/// <para>
/// The rules that act only on what the player sees ask it as an IEntitySight (Sees): Target mode's mark and which container
/// takes a drop. Admin Mode sets SeesEverything (SightAdminCommands), which makes CanSee and Sees true for every entity and
/// the map draw everything lit, while IsSeen, IsInView and IsExplored keep answering the player's own sight for Admin Mode's
/// readout.
/// </para>
/// </remarks>
public sealed class PlayerSight(IPlayerQuery playerQuery, DirectComponentPool<TransformComponent> transforms, IMapQuery map, ISightBlockers walls, ILightLevels light) : IEntitySight, IExploredTiles
{
    /// <summary>How far, in tiles of Chebyshev distance from the player's footprint, the player can see.</summary>
    public const int RadiusTiles = 32;

    private const int LayerCount = 3;

    private readonly TileVisibility _inView = new();
    private readonly NeighborhoodBits _explored = new(LayerCount);

    private bool _hasView;
    private int _viewedPlayerEntityId = -1;
    private Vector3Int _viewedPosition;
    private Vector2Byte _viewedSize;
    private int _viewedWallsVersion;
    private int _sweptRadius = -1;

    /// <summary>Changes whenever the view is worked out again or lost, or SeesEverything changes, so a cache of what is seen or explored can be kept until it does.</summary>
    public int Version { get; private set; }

    /// <summary>Changes whenever some tile is explored for the first time (IsExplored).</summary>
    public int ExploredVersion { get; private set; }

    /// <summary>Admin Mode's sight: the player sees every entity (CanSee, Sees) and the map is drawn all lit. Set through SightAdminCommands.</summary>
    public bool SeesEverything { get; private set; }

    /// <summary>The light level a tile in view must have to be seen.</summary>
    public float SeenLightLevel => light.SeenLightLevel;

    /// <summary>Turns Admin Mode's sight on or off.</summary>
    public void SetSeesEverything(bool seesEverything)
    {
        if (seesEverything != SeesEverything)
        {
            SeesEverything = seesEverything;
            Version++;
        }
    }

    /// <summary>Whether viewerEntityId can see entityId: the player only what they can see (CanSee), anyone else everything.</summary>
    public bool Sees(int viewerEntityId, int entityId) => viewerEntityId != playerQuery.PlayerEntityId || CanSee(entityId);

    /// <summary>The layer whose sight a tile on layer shares: Ground for Flying, else layer itself.</summary>
    public static int SightLayerOf(int layer) => layer == (int)MapLayer.Flying ? (int)MapLayer.Ground : layer;

    /// <summary>Works out what is in view again if the player, their footprint or the walls have changed since it last did, and what is lit if the light has.</summary>
    /// <returns>Whether anything seen or explored may have changed.</returns>
    public bool Refresh()
    {
        var playerEntityId = playerQuery.PlayerEntityId;
        if (playerEntityId < 0 || !transforms.TryGetReadonly(playerEntityId, out var transform) || !map.IsOnMap(transform.Position))
        {
            return ClearView();
        }

        var position = transform.Position with { Z = SightLayerOf(transform.Position.Z) };
        var width = Math.Max((int)transform.Size.X, 1);
        var height = Math.Max((int)transform.Size.Y, 1);
        var wallsVersion = walls.Version;
        var inputsChanged = !(_hasView && playerEntityId == _viewedPlayerEntityId && position == _viewedPosition && transform.Size == _viewedSize && wallsVersion == _viewedWallsVersion);
        if (inputsChanged)
        {
            _hasView = true;
            _viewedPlayerEntityId = playerEntityId;
            _viewedPosition = position;
            _viewedSize = transform.Size;
            _viewedWallsVersion = wallsVersion;
        }

        var lightChanged = light.Refresh(position.X - RadiusTiles, position.Y - RadiusTiles, width + (2 * RadiusTiles), height + (2 * RadiusTiles), position.Z);
        if (!inputsChanged && !lightChanged)
        {
            return false;
        }

        var sweepRadius = SweepRadiusFor(light.LitReachFrom(position.X, position.Y, width, height));
        if (inputsChanged || sweepRadius != _sweptRadius)
        {
            _sweptRadius = sweepRadius;
            LineOfSight.ComputeVisibleFromFootprint(position, transform.Size, sweepRadius, walls, _inView);
        }

        Explore();
        Version++;
        return true;
    }

    /// <summary>How far to sweep the view for a lit reach (ILightLevels.LitReachFrom): one tile past it, so the walls bounding the farthest lit tiles are in view and seen in their light (LightTileOf); never past RadiusTiles, and nothing when nothing is lit.</summary>
    public static int SweepRadiusFor(int litReach) =>
        litReach < 0 ? 0 : litReach >= RadiusTiles ? RadiusTiles : litReach + 1;

    /// <summary>Whether tile is seen: in the player's view and lit.</summary>
    public bool IsSeen(Vector3Int tile) => IsSeenOnSightLayer(tile.X, tile.Y, SightLayerOf(tile.Z));

    /// <summary>Whether tile is in the player's view, lit or not, out as far as anything is lit (past that the view isn't swept).</summary>
    public bool IsInView(Vector3Int tile) => _hasView && _inView.IsVisible(tile.X, tile.Y, SightLayerOf(tile.Z));

    /// <summary>The tile whose light tile is seen in: tile itself, or for a wall the brightest tile beside it that blocks no sight and is in view, so a wall shows only the light on the player's side.</summary>
    /// <returns>tile when it isn't a wall or there is no view; null for a wall with no such tile beside it.</returns>
    public Vector3Int? LightTileOf(Vector3Int tile)
    {
        var layer = SightLayerOf(tile.Z);
        if (!_hasView || !walls.BlocksSight(tile.X, tile.Y, layer))
        {
            return tile;
        }

        Vector3Int? brightest = null;
        var brightestLevel = -1f;
        for (var y = tile.Y - 1; y <= tile.Y + 1; y++)
        {
            for (var x = tile.X - 1; x <= tile.X + 1; x++)
            {
                if (walls.BlocksSight(x, y, layer) || !_inView.IsVisible(x, y, layer))
                {
                    continue;
                }

                var level = light.LevelAt(x, y, layer);
                if (level > brightestLevel)
                {
                    brightestLevel = level;
                    brightest = new Vector3Int(x, y, layer);
                }
            }
        }

        return brightest;
    }

    /// <summary>Whether tile is seen and, when it is, the light it is seen in (read where LightTileOf says): one look at the light for a reader that wants whether it is seen, its level and its colour for every tile in view.</summary>
    public bool TryGetSeenLight(Vector3Int tile, out LightSample seenLight)
    {
        var layer = SightLayerOf(tile.Z);
        if (_hasView && _inView.IsVisible(tile.X, tile.Y, layer) && LightTileOf(tile) is { } lightTile)
        {
            seenLight = light.LightAt(lightTile.X, lightTile.Y, layer);
            if (seenLight.Level >= light.SeenLightLevel)
            {
                return true;
            }
        }

        seenLight = LightSample.Dark;
        return false;
    }

    /// <summary>Whether tile has been seen at any time this session.</summary>
    public bool IsExplored(Vector3Int tile) => _explored.IsSet(tile with { Z = SightLayerOf(tile.Z) });

    /// <summary>Whether the player can see entityId: some tile of its footprint is seen, or every entity while SeesEverything is on. False for an entity with no position.</summary>
    public bool CanSee(int entityId)
    {
        if (SeesEverything)
        {
            return true;
        }

        if (!transforms.TryGetReadonly(entityId, out var transform))
        {
            return false;
        }

        var origin = transform.Position;
        var width = Math.Max((int)transform.Size.X, 1);
        var height = Math.Max((int)transform.Size.Y, 1);
        for (var y = origin.Y; y < origin.Y + height; y++)
        {
            for (var x = origin.X; x < origin.X + width; x++)
            {
                if (IsSeen(new Vector3Int(x, y, origin.Z)))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void Explore()
    {
        var hasExplored = false;
        var maxX = _inView.MinX + _inView.Width;
        var maxY = _inView.MinY + _inView.Height;
        for (var y = _inView.MinY; y < maxY; y++)
        {
            for (var x = _inView.MinX; x < maxX; x++)
            {
                var tile = new Vector3Int(x, y, _inView.Layer);
                if (!_explored.IsSet(tile) && IsSeenOnSightLayer(x, y, _inView.Layer) && map.IsOnMap(tile))
                {
                    _explored.Set(tile);
                    hasExplored = true;
                }
            }
        }

        if (hasExplored)
        {
            ExploredVersion++;
        }
    }

    private bool IsSeenOnSightLayer(int x, int y, int layer) =>
        _hasView && _inView.IsVisible(x, y, layer) && LightTileOf(new Vector3Int(x, y, layer)) is { } lightTile && light.IsLit(lightTile.X, lightTile.Y, layer);

    private bool ClearView()
    {
        light.Clear();
        if (!_hasView)
        {
            return false;
        }

        _hasView = false;
        _viewedPlayerEntityId = -1;
        Version++;
        return true;
    }
}
