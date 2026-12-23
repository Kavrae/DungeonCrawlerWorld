using System.Runtime.InteropServices;
using Engine.Math;
using Microsoft.Xna.Framework;
using UIEngine.Rendering;
using UIEngine.TileMaps;

namespace Presentation.MapRendering;

/// <summary>Which of the planned walls' live pieces are drawn, and which walls are cut low so nobody and no floor is lost behind them.</summary>
/// <remarks>
/// <para>
/// A piece is drawn once the player has explored its wall and, for a slab, the tile it faces, so a wall never gives away a
/// room they haven't seen. A wall is cut, all its pieces together, while the player sees a floor it hides -- the tile a
/// near slab faces, or one a face or top covers -- or while one of its pieces stands in front of the player and over them.
/// </para>
/// <para>
/// What depends only on the walls and the sight is kept until either changes (MapWallPlan.Version, IMapSight.Version); only
/// what hides the player is asked every frame.
/// </para>
/// </remarks>
internal sealed class MapWallSight(TileMapCamera camera, MapWallPlan plan)
{
    private static readonly Vector2Byte OneTile = new(1, 1);

    private readonly List<TileWallSlab> _slabs = [];
    private readonly List<MapOverhang> _overhangs = [];
    private readonly List<Point> _wallsHidingSeenFloor = [];
    private readonly HashSet<Point> _cutWalls = [];
    private IMapSight? _sight;
    private int _planVersion;
    private int _sightVersion;
    private int _mapLayer;

    /// <summary>The slabs drawn this frame.</summary>
    public ReadOnlySpan<TileWallSlab> Slabs => CollectionsMarshal.AsSpan(_slabs);

    /// <summary>The live faces and tops drawn this frame.</summary>
    public ReadOnlySpan<MapOverhang> Overhangs => CollectionsMarshal.AsSpan(_overhangs);

    /// <summary>The walls cut low this frame; the one set, refilled, for as long as this lives.</summary>
    public HashSet<Point> CutWalls => _cutWalls;

    /// <param name="playerRectangle">Where the player is drawn, grown to what must stay visible around them (OverhangFade.PlayerRectangle); null when they aren't on the layer.</param>
    /// <param name="playerGround">The tiles they stand on.</param>
    public void Update(IMapSight sight, int mapLayer, Rectangle? playerRectangle, TileGround playerGround)
    {
        if (!ReferenceEquals(sight, _sight) || _planVersion != plan.Version || _sightVersion != sight.Version || _mapLayer != mapLayer)
        {
            _sight = sight;
            _planVersion = plan.Version;
            _sightVersion = sight.Version;
            _mapLayer = mapLayer;
            CollectShownPieces(sight);
        }

        _cutWalls.Clear();
        foreach (var wall in _wallsHidingSeenFloor)
        {
            _cutWalls.Add(wall);
        }

        if (playerRectangle is { } hidden)
        {
            CutWallsHiding(hidden, playerGround);
        }
    }

    public static Point WallOf(in TileWallSlab slab) => new(slab.Piece.WallX, slab.Piece.WallY);

    public static Point WallOf(in MapOverhang overhang) => new(overhang.WallX, overhang.WallY);

    /// <summary>What slab covers on the screen drawn as sprite (TileWallPiece.CoverOf).</summary>
    public Rectangle CoverOf(in TileWallSlab slab, SpriteView sprite)
    {
        var (topLeft, _) = TileWallSlab.RectangleOf(sprite, camera.TileToScreen(slab.Piece.PivotTile), camera.TileScale);
        return TileWallPiece.CoverOf(camera.BoundsOf(slab.Piece.Ground), topLeft.Y);
    }

    /// <summary>What overhang covers on the screen, standing at its full height.</summary>
    public Rectangle CoverOf(in MapOverhang overhang) =>
        OverhangFade.WatchedRectangle(camera.Projection, camera.FootprintOnScreen(new Point(overhang.AnchorX, overhang.AnchorY), new Point(1, 1)), OneTile, overhang.Visual.Sprite);

    /// <summary>Whether overhang's wall is on the viewer's side of ground.</summary>
    public bool IsInFrontOf(in MapOverhang overhang, TileGround ground) =>
        camera.Projection.IsInFrontOf(TileGround.Of(WallOf(overhang), new Point(1, 1)), ground);

    private void CollectShownPieces(IMapSight sight)
    {
        _slabs.Clear();
        _overhangs.Clear();
        _wallsHidingSeenFloor.Clear();
        foreach (ref readonly var slab in plan.Slabs)
        {
            var facing = slab.Piece.Facing;
            if (!sight.IsExplored(slab.Piece.WallX, slab.Piece.WallY, _mapLayer) || !sight.IsExplored(facing.X, facing.Y, _mapLayer))
            {
                continue;
            }

            _slabs.Add(slab);
            if (slab.Piece.IsNearSide && sight.IsInPlayersView(facing.X, facing.Y, _mapLayer))
            {
                _wallsHidingSeenFloor.Add(WallOf(slab));
            }
        }

        foreach (ref readonly var overhang in plan.Overhangs)
        {
            if (!sight.IsExplored(overhang.WallX, overhang.WallY, _mapLayer))
            {
                continue;
            }

            _overhangs.Add(overhang);
            if (overhang.HiddenTile is { } hiddenTile && sight.IsInPlayersView(hiddenTile.X, hiddenTile.Y, _mapLayer))
            {
                _wallsHidingSeenFloor.Add(WallOf(overhang));
            }
        }
    }

    private void CutWallsHiding(Rectangle playerRectangle, TileGround playerGround)
    {
        foreach (ref readonly var slab in Slabs)
        {
            if (camera.Projection.IsInFrontOf(slab.Piece.Ground, playerGround) && CoverOf(slab, slab.TallSprite).Intersects(playerRectangle))
            {
                _cutWalls.Add(WallOf(slab));
            }
        }

        foreach (ref readonly var overhang in Overhangs)
        {
            if (overhang.HiddenTile is not null && IsInFrontOf(overhang, playerGround) && CoverOf(overhang).Intersects(playerRectangle))
            {
                _cutWalls.Add(WallOf(overhang));
            }
        }
    }
}
